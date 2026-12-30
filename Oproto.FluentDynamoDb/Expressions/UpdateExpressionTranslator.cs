using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Utility;

namespace Oproto.FluentDynamoDb.Expressions;

/// <summary>
/// Translates C# lambda expressions to DynamoDB update expression syntax.
/// Supports SET, ADD, REMOVE, and DELETE actions with automatic parameter generation.
/// </summary>
/// <remarks>
/// <para>
/// This translator analyzes C# expression trees and converts them to DynamoDB update expression syntax.
/// It processes lambda expressions that use source-generated UpdateExpressions and UpdateModel classes
/// to provide type-safe update operations with compile-time validation.
/// </para>
/// 
/// <para><strong>Supported Expression Patterns:</strong></para>
/// <list type="bullet">
/// <item><description><strong>Simple SET:</strong> Property = value (e.g., Name = "John")</description></item>
/// <item><description><strong>Arithmetic SET:</strong> Property = x.Property + value (e.g., Score = x.Score + 10)</description></item>
/// <item><description><strong>ADD Operation:</strong> Property = x.Property.Add(value) for atomic increment/decrement</description></item>
/// <item><description><strong>ADD to Set:</strong> Property = x.Property.Add(elements) for set union</description></item>
/// <item><description><strong>REMOVE Operation:</strong> Property = x.Property.Remove() to delete attributes</description></item>
/// <item><description><strong>DELETE from Set:</strong> Property = x.Property.Delete(elements) to remove set elements</description></item>
/// <item><description><strong>if_not_exists:</strong> Property = x.Property.IfNotExists(defaultValue)</description></item>
/// <item><description><strong>list_append:</strong> Property = x.Property.ListAppend(elements)</description></item>
/// <item><description><strong>list_prepend:</strong> Property = x.Property.ListPrepend(elements)</description></item>
/// </list>
/// 
/// <para><strong>Features:</strong></para>
/// <list type="bullet">
/// <item><description>Automatic parameter name generation (:p0, :p1, etc.)</description></item>
/// <item><description>Automatic attribute name placeholder generation (#attr0, #attr1, etc.)</description></item>
/// <item><description>Format string application from entity metadata</description></item>
/// <item><description>Type validation for operations (e.g., arithmetic only on numeric types)</description></item>
/// <item><description>Key property validation (prevents updating partition/sort keys)</description></item>
/// <item><description>Captured variable evaluation (supports closures)</description></item>
/// <item><description>Sensitive data redaction in logs</description></item>
/// </list>
/// 
/// <para><strong>Validation Rules:</strong></para>
/// <list type="bullet">
/// <item><description>Expression body must be a MemberInitExpression (object initializer syntax) or a single list operation (<c>Append</c>, <c>Prepend</c>, <c>AppendRange</c>, <c>PrependRange</c>, <c>ListAppend</c>, <c>ListPrepend</c>, <c>SetAt</c>, <c>RemoveAt</c>) or a <c>HashSet</c> <c>Add</c>/<c>Delete</c> on a property, such as <c>x =&gt; x.Tags.Append("a")</c>. Every other helper (numeric <c>Add</c>, <c>Remove</c>, <c>IfNotExists</c>, <c>NoUpdate</c>) needs the object initializer</description></item>
/// <item><description>Only property assignments are supported (no method calls except extension methods)</description></item>
/// <item><description>Partition key and sort key properties cannot be updated</description></item>
/// <item><description>Properties must be mapped to DynamoDB attributes in entity metadata</description></item>
/// <item><description>Arithmetic operations only supported on numeric types</description></item>
/// <item><description>Delete() only supported on set types (HashSet&lt;T&gt;)</description></item>
/// <item><description>ListAppend/ListPrepend only supported on list types (List&lt;T&gt;)</description></item>
/// </list>
/// 
/// <para><strong>Error Handling:</strong></para>
/// <para>
/// The translator throws specific exceptions for different error conditions:
/// </para>
/// <list type="bullet">
/// <item><description><see cref="UnsupportedExpressionException"/>: Expression pattern not supported</description></item>
/// <item><description><see cref="InvalidUpdateOperationException"/>: Attempting to update key properties</description></item>
/// <item><description><see cref="UnmappedPropertyException"/>: Property not mapped to DynamoDB attribute</description></item>
/// <item><description><see cref="EncryptionRequiredException"/>: Encrypted property without encryptor</description></item>
/// <item><description><see cref="ExpressionTranslationException"/>: General translation errors</description></item>
/// <item><description><see cref="FormatException"/>: Invalid format string for property type</description></item>
/// </list>
/// 
/// <para><strong>AOT Compatibility:</strong></para>
/// <para>
/// This translator is fully AOT-compatible. It uses expression tree analysis without runtime code generation
/// or reflection. All type information is resolved at compile time through source generation.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Create translator
/// var translator = new UpdateExpressionTranslator(
///     logger: myLogger,
///     isSensitiveField: fieldName => fieldName.Contains("password"),
///     fieldEncryptor: null,
///     encryptionContextId: null);
/// 
/// // Create expression context
/// var context = new ExpressionContext(
///     attributeValueHelper,
///     attributeNameHelper,
///     entityMetadata,
///     ExpressionValidationMode.None);
/// 
/// // Translate expression
/// Expression&lt;Func&lt;UserUpdateExpressions, UserUpdateModel&gt;&gt; expr = 
///     x => new UserUpdateModel 
///     {
///         Name = "John",
///         LoginCount = x.LoginCount.Add(1),
///         TempData = x.TempData.Remove()
///     };
/// 
/// var updateExpression = translator.TranslateUpdateExpression(expr, context);
/// // Result: "SET #attr0 = :p0 ADD #attr1 :p1 REMOVE #attr2"
/// </code>
/// </example>
public class UpdateExpressionTranslator
{
    private readonly IDynamoDbLogger? _logger;
    private readonly Func<string, bool>? _isSensitiveField;
    private readonly IFieldEncryptor? _fieldEncryptor;
    private readonly string? _encryptionContextId;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateExpressionTranslator"/> class.
    /// </summary>
    /// <param name="logger">Optional logger for expression translation diagnostics. Used to log parameter captures and translation steps.</param>
    /// <param name="isSensitiveField">Optional function to check if a field is sensitive. Used for redacting sensitive data in logs.</param>
    /// <param name="fieldEncryptor">Optional field encryptor for encrypted properties. Used to mark parameters that require encryption.</param>
    /// <param name="encryptionContextId">Optional encryption context identifier. Used when encrypting field values.</param>
    /// <remarks>
    /// <para>
    /// The logger parameter enables diagnostic logging of expression translation steps, including
    /// parameter captures and operation classifications. Sensitive fields (as determined by isSensitiveField)
    /// are automatically redacted in log output.
    /// </para>
    /// 
    /// <para><strong>Encryption Behavior:</strong></para>
    /// <para>
    /// When a property marked with <c>[Encrypted]</c> is updated via an update expression, the translator
    /// uses a deferred encryption approach to handle the asynchronous nature of the IFieldEncryptor interface:
    /// </para>
    /// <list type="number">
    /// <item><description><strong>Parameter Metadata Tracking:</strong> The translator marks parameters that require encryption
    /// by adding entries to the ExpressionContext.ParameterMetadata collection. These entries include the parameter name,
    /// property name, attribute name, and a flag indicating encryption is required.</description></item>
    /// <item><description><strong>Deferred Encryption:</strong> The actual encryption is deferred to the request builder layer
    /// (e.g., UpdateItemRequestBuilder, TransactUpdateBuilder) where async operations are natural. The request builder
    /// checks for marked parameters before sending the request to DynamoDB.</description></item>
    /// <item><description><strong>Async Encryption:</strong> The request builder calls IFieldEncryptor.EncryptAsync for each
    /// marked parameter, properly awaiting the encryption operation without blocking.</description></item>
    /// <item><description><strong>Value Replacement:</strong> After encryption, the request builder replaces the plaintext
    /// AttributeValue in ExpressionAttributeValues with the encrypted (base64-encoded) value.</description></item>
    /// </list>
    /// <para>
    /// This architectural approach ensures proper async handling, maintains separation of concerns (translator builds
    /// expressions, request builder handles I/O), and avoids performance compromises from blocking async calls.
    /// </para>
    /// 
    /// <para><strong>Encryption Requirements:</strong></para>
    /// <list type="bullet">
    /// <item><description>If an encrypted property is updated but no IFieldEncryptor is configured, the request builder
    /// will throw an InvalidOperationException with guidance on configuring the encryptor.</description></item>
    /// <item><description>The IFieldEncryptor must be configured in the DynamoDbOperationContext passed to the table instance.</description></item>
    /// <item><description>Encryption is applied automatically - no manual encryption calls are needed in update expressions.</description></item>
    /// </list>
    /// 
    /// <para><strong>Example with Encrypted Property:</strong></para>
    /// <code>
    /// // Entity with encrypted property
    /// public class User
    /// {
    ///     [DynamoDbAttribute("ssn")]
    ///     [Encrypted]
    ///     public string SocialSecurityNumber { get; set; }
    /// }
    /// 
    /// // Update expression - encryption happens automatically
    /// await table.Update
    ///     .WithKey("pk", userId)
    ///     .Set(x => new UserUpdateModel 
    ///     { 
    ///         SocialSecurityNumber = newSsn  // Marked for encryption, encrypted by request builder
    ///     })
    ///     .ExecuteAsync();
    /// </code>
    /// </remarks>
    public UpdateExpressionTranslator(
        IDynamoDbLogger? logger,
        Func<string, bool>? isSensitiveField,
        IFieldEncryptor? fieldEncryptor,
        string? encryptionContextId)
    {
        _logger = logger;
        _isSensitiveField = isSensitiveField;
        _fieldEncryptor = fieldEncryptor;
        _encryptionContextId = encryptionContextId;
    }

    /// <summary>
    /// Translates an update expression to DynamoDB syntax.
    /// </summary>
    /// <typeparam name="TUpdateExpressions">The UpdateExpressions parameter type (e.g., UserUpdateExpressions).</typeparam>
    /// <typeparam name="TUpdateModel">The UpdateModel return type (e.g., UserUpdateModel).</typeparam>
    /// <param name="expression">The lambda expression to translate. Must be in the form: x => new TUpdateModel { Property = value, ... }</param>
    /// <param name="context">Expression context with metadata and parameter tracking. Contains attribute name/value helpers and entity metadata.</param>
    /// <returns>The DynamoDB update expression string combining SET, ADD, REMOVE, and DELETE clauses as needed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when expression or context is null.</exception>
    /// <exception cref="UnsupportedExpressionException">Thrown when the expression body is not a MemberInitExpression or contains unsupported patterns.</exception>
    /// <exception cref="InvalidUpdateOperationException">Thrown when attempting to update partition key or sort key properties.</exception>
    /// <exception cref="UnmappedPropertyException">Thrown when a property in the expression is not mapped to a DynamoDB attribute.</exception>
    /// <exception cref="ExpressionTranslationException">Thrown when expression evaluation fails or contains parameter references.</exception>
    /// <exception cref="FormatException">Thrown when a format string is invalid for the property type.</exception>
    /// <remarks>
    /// <para>
    /// This method analyzes the expression tree and classifies each property assignment into one of four
    /// DynamoDB update action types: SET, ADD, REMOVE, or DELETE. The resulting expression string combines
    /// all actions in the correct order.
    /// </para>
    /// 
    /// <para><strong>Expression Requirements:</strong></para>
    /// <list type="bullet">
    /// <item><description>Expression body must be a MemberInitExpression (object initializer) or a single list operation (<c>Append</c>, <c>Prepend</c>, <c>AppendRange</c>, <c>PrependRange</c>, <c>ListAppend</c>, <c>ListPrepend</c>, <c>SetAt</c>, <c>RemoveAt</c>) or a <c>HashSet</c> <c>Add</c>/<c>Delete</c> on a property, such as <c>x =&gt; x.Tags.Append("a")</c>. Every other helper (numeric <c>Add</c>, <c>Remove</c>, <c>IfNotExists</c>, <c>NoUpdate</c>) needs the object initializer</description></item>
    /// <item><description>Only MemberAssignment bindings are supported (no method bindings or list bindings)</description></item>
    /// <item><description>Property names must match properties in the UpdateModel type</description></item>
    /// <item><description>Values can be constants, captured variables, or method calls to extension methods</description></item>
    /// </list>
    /// 
    /// <para><strong>Operation Classification:</strong></para>
    /// <list type="bullet">
    /// <item><description><strong>SET:</strong> Simple assignments, arithmetic operations, if_not_exists, list_append, list_prepend</description></item>
    /// <item><description><strong>ADD:</strong> x.Property.Add(value) for atomic increment or set union</description></item>
    /// <item><description><strong>REMOVE:</strong> x.Property.Remove() to delete entire attributes</description></item>
    /// <item><description><strong>DELETE:</strong> x.Property.Delete(elements) to remove set elements</description></item>
    /// </list>
    /// 
    /// <para><strong>Output Format:</strong></para>
    /// <para>
    /// The returned string combines all operations in DynamoDB's required order:
    /// "SET #attr0 = :p0, #attr1 = :p1 ADD #attr2 :p2 REMOVE #attr3 DELETE #attr4 :p3"
    /// </para>
    /// 
    /// <para><strong>Parameter and Attribute Name Generation:</strong></para>
    /// <para>
    /// The method automatically generates parameter names (:p0, :p1, etc.) and attribute name placeholders
    /// (#attr0, #attr1, etc.) and adds them to the context's attribute value and name helpers.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Simple SET operations
    /// var expr1 = x => new UserUpdateModel { Name = "John", Status = "Active" };
    /// var result1 = translator.TranslateUpdateExpression(expr1, context);
    /// // Result: "SET #attr0 = :p0, #attr1 = :p1"
    /// 
    /// // Atomic ADD operation
    /// var expr2 = x => new UserUpdateModel { LoginCount = x.LoginCount.Add(1) };
    /// var result2 = translator.TranslateUpdateExpression(expr2, context);
    /// // Result: "ADD #attr0 :p0"
    /// 
    /// // Arithmetic in SET
    /// var expr3 = x => new UserUpdateModel { Score = x.Score + 10 };
    /// var result3 = translator.TranslateUpdateExpression(expr3, context);
    /// // Result: "SET #attr0 = #attr0 + :p0"
    /// 
    /// // Combined operations
    /// var expr4 = x => new UserUpdateModel 
    /// {
    ///     Name = "John",
    ///     LoginCount = x.LoginCount.Add(1),
    ///     TempData = x.TempData.Remove(),
    ///     Tags = x.Tags.Delete("old-tag")
    /// };
    /// var result4 = translator.TranslateUpdateExpression(expr4, context);
    /// // Result: "SET #attr0 = :p0 ADD #attr1 :p1 REMOVE #attr2 DELETE #attr3 :p2"
    /// 
    /// // With captured variables
    /// var newName = "John Doe";
    /// var increment = 5;
    /// var expr5 = x => new UserUpdateModel 
    /// {
    ///     Name = newName,
    ///     Score = x.Score + increment
    /// };
    /// var result5 = translator.TranslateUpdateExpression(expr5, context);
    /// // Result: "SET #attr0 = :p0, #attr1 = #attr1 + :p1"
    /// </code>
    /// </example>
    public string TranslateUpdateExpression<TUpdateExpressions, TUpdateModel>(
        Expression<Func<TUpdateExpressions, TUpdateModel>> expression,
        ExpressionContext context)
    {
        if (expression == null)
            throw new ArgumentNullException(nameof(expression));
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        // An entity that has a blind index: a lambda that is rejected half way (the third assignment is an IfNotExists on the
        // source, a dynamic field names the index attribute) must not leave the values and names that its first assignments
        // captured in the builder (specification 5.5, W26 and C14). Other entities behave as before.
        // The DateTimeEnforcement.Strict check of a value names the entity: the update model is named <Entity>UpdateModel
        context.EntityTypeName = EntityNameOf(typeof(TUpdateExpressions), typeof(TUpdateModel));
        if (!HasBlindIndex(context.EntityMetadata) && !HasStrictDateTime(context.EntityMetadata))
        {
            return TranslateUpdateExpressionCore(expression, context);
        }

        var valueKeys = context.AttributeValues.AttributeValues.Keys.ToHashSet();
        var nameKeys = context.AttributeNames.AttributeNames.Keys.ToHashSet();
        var metadataCount = context.ParameterMetadata.Count;
        try
        {
            return TranslateUpdateExpressionCore(expression, context);
        }
        catch
        {
            foreach (var key in context.AttributeValues.AttributeValues.Keys.Where(k => !valueKeys.Contains(k)).ToList())
            {
                context.AttributeValues.AttributeValues.Remove(key);
            }
            foreach (var key in context.AttributeNames.AttributeNames.Keys.Where(k => !nameKeys.Contains(k)).ToList())
            {
                context.AttributeNames.AttributeNames.Remove(key);
            }
            context.ParameterMetadata.RemoveRange(metadataCount, context.ParameterMetadata.Count - metadataCount);
            throw;
        }
    }

    /// <summary>
    /// The entity name for the message of the Strict check: the generated update expressions class is named
    /// <c>&lt;Entity&gt;UpdateExpressions</c> and the update model <c>&lt;Entity&gt;UpdateModel</c> (a bare list operation such as
    /// <c>x.Tags.Append(v)</c> has the list type as its model, so the expressions class is read first). Null for any other name.
    /// </summary>
    private static string? EntityNameOf(Type updateExpressions, Type updateModel)
    {
        foreach (var (type, suffix) in new[] { (updateExpressions, "UpdateExpressions"), (updateModel, "UpdateModel") })
        {
            var name = type.Name;
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
            {
                return name.Substring(0, name.Length - suffix.Length);
            }
        }
        return null;
    }

    /// <summary>
    /// An entity with a <c>DateTimeEnforcement.Strict</c> property: a lambda that is rejected half way (the second assignment holds a value with
    /// the wrong <c>Kind</c>) must not leave the values and names that its first assignments captured in the builder.
    /// </summary>
    private static bool HasStrictDateTime(EntityMetadata? metadata)
    {
        if (metadata == null)
        {
            return false;
        }
        foreach (var property in metadata.Properties)
        {
            if (property.DateTimeEnforcement == DateTimeEnforcement.Strict)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasBlindIndex(EntityMetadata? metadata)
    {
        if (metadata == null)
        {
            return false;
        }
        foreach (var property in metadata.Properties)
        {
            if (property.BlindIndex != null)
            {
                return true;
            }
        }
        return false;
    }

    private string TranslateUpdateExpressionCore<TUpdateExpressions, TUpdateModel>(
        Expression<Func<TUpdateExpressions, TUpdateModel>> expression,
        ExpressionContext context)
    {
        var parameter = expression.Parameters[0];
        // The body is either an object initializer (any number of properties) or a single update
        // call on one property, such as x => x.Tags.Append("a"). Both are reduced to
        // (property name, value expression) pairs and share the code below.
        var assignments = new List<(string PropertyName, Expression ValueExpression)>();
        if (expression.Body is MemberInitExpression memberInit)
        {
            foreach (var binding in memberInit.Bindings)
            {
                if (binding is not MemberAssignment assignment)
                {
                    throw new UnsupportedExpressionException(
                        $"Only property assignments are supported in update expressions. Found: {binding.BindingType}",
                        memberInit);
                }
                assignments.Add((assignment.Member.Name, assignment.Expression));
            }
        }
        else if (TryGetBareUpdateCallProperty(expression.Body, parameter, out var bareProperty))
        {
            assignments.Add((bareProperty, expression.Body));
        }
        else
        {
            var modelName = typeof(TUpdateModel).Name.EndsWith("UpdateModel", StringComparison.Ordinal)
                ? typeof(TUpdateModel).Name
                : "ItemUpdateModel";
            throw new UnsupportedExpressionException(
                $"Expression body must be an object initializer (new {modelName} {{ ... }}) " +
                $"or a single list operation (Append, Prepend, AppendRange, PrependRange, ListAppend, ListPrepend, SetAt, RemoveAt) " +
                $"or a HashSet Add/Delete on a property, such as x => x.Tags.Append(\"a\"). " +
                $"Every other helper (numeric Add, Remove, IfNotExists, NoUpdate) needs the object initializer. " +
                $"The one exception is a numeric Add on a member of a nested map, such as x => x.Meta.Counter.Add(1). " +
                $"Example: Set(x => new {modelName} {{ Name = \"value\", Tags = x.Tags.Append(\"a\") }}). " +
                $"Found: {expression.Body.NodeType}",
                expression.Body);
        }
        // Group operations by type
        var setOperations = new List<string>();
        var addOperations = new List<string>();
        var removeOperations = new List<string>();
        var deleteOperations = new List<string>();
        
        // Track pending computed field source property assignments for later recomputation
        var pendingComputedAssignments = new Dictionary<string, object?>();
        
        // Track properties that went through the normal SET/ADD/REMOVE/DELETE flow
        // (used to detect mixed direct + source assignment for computed fields)
        var directlyAssignedProperties = new HashSet<string>();

        // Process each property assignment
        foreach (var (propertyName, valueExpression) in assignments)
        {

            // Special handling for DynamicFields property
            if (propertyName == "DynamicFields")
            {
                var dynamicFieldOperations = TranslateDynamicFieldsAssignment(valueExpression, context);
                foreach (var op in dynamicFieldOperations)
                {
                    switch (op.Type)
                    {
                        case OperationType.Set:
                            setOperations.Add(op.Expression);
                            break;
                        case OperationType.Remove:
                            removeOperations.Add(op.Expression);
                            break;
                    }
                }
                continue;
            }

            // Check if this is a source/extracted property of a computed field
            if (context.EntityMetadata != null && IsComputedSourceProperty(propertyName, context))
            {
                // FDDB071: Validate the value does not reference the entity parameter.
                // Computed fields are evaluated client-side and require known values at translation time.
                if (ReferencesEntityParameter(valueExpression, parameter))
                {
                    ComputedFieldDiagnostics.ThrowEntityParameterReference(propertyName);
                }

                // Evaluate and store for later recomputation — do NOT generate a SET
                var evaluatedValue = EvaluateExpression(valueExpression);
                // DateTimeEnforcement.Strict: the raw value of a source property, before the key text and the column value are built
                evaluatedValue = CheckDateTimeKind(evaluatedValue, GetPropertyMetadata(propertyName, context), context);
                pendingComputedAssignments[propertyName] = evaluatedValue;
                continue; // Skip normal operation classification
            }

            // Determine operation type and translate. The property of a blind index and the source of one follow their own rules:
            // the index is only maintained through its source (specification 5.5, W5).
            var blindIndexProperty = context.EntityMetadata?.Properties.FirstOrDefault(p => p.PropertyName == propertyName);
            if (blindIndexProperty?.BlindIndex != null)
            {
                throw RejectIndexAssignment(blindIndexProperty, valueExpression);
            }
            var operation = blindIndexProperty is { BoundBlindIndexes.Count: > 0 }
                ? TranslateBlindIndexedSource(valueExpression, parameter, blindIndexProperty, context)
                : ClassifyOperation(valueExpression, parameter, propertyName, context);
            
            // Track this property as directly assigned (for computed field mixed-assignment detection)
            directlyAssignedProperties.Add(propertyName);
            
            // A nested update model can produce SET, ADD, REMOVE and DELETE parts for one assignment
            foreach (var part in operation.Flatten())
            {
                switch (part.Type)
                {
                    case OperationType.Set:
                        setOperations.Add(part.Expression);
                        break;
                    case OperationType.Add:
                        addOperations.Add(part.Expression);
                        break;
                    case OperationType.Remove:
                        removeOperations.Add(part.Expression);
                        break;
                    case OperationType.Delete:
                        deleteOperations.Add(part.Expression);
                        break;
                    case OperationType.Skip:
                        // Property should be skipped - do not add any operation
                        break;
                }
            }
        }

        // Post-processing: Validate and process computed field assignments
        // This is called after all bindings have been processed to check completeness
        // and generate the recomputed SET expression for computed fields.
        if (context.EntityMetadata != null && pendingComputedAssignments.Count > 0)
        {
            ValidateAndProcessComputedFields(pendingComputedAssignments, directlyAssignedProperties, context, setOperations);
        }

        // Build combined expression
        var parts = new List<string>();
        
        if (setOperations.Any())
            parts.Add("SET " + string.Join(", ", setOperations));
        
        if (addOperations.Any())
            parts.Add("ADD " + string.Join(", ", addOperations));
        
        if (removeOperations.Any())
            parts.Add("REMOVE " + string.Join(", ", removeOperations));
        
        if (deleteOperations.Any())
            parts.Add("DELETE " + string.Join(", ", deleteOperations));

        return string.Join(" ", parts);
    }

    /// <summary>
    /// Recognizes the bare form <c>x => x.Tags.Append("a")</c>: a call to one of the update extension methods
    /// (<see cref="UpdateExpressionPropertyExtensions"/> or <see cref="ListOperationExtensions"/>) whose receiver, after
    /// walking down any chained calls such as <c>SetAt(0, "a").SetAt(1, "b")</c>, is a property of the lambda parameter.
    /// </summary>
    /// <param name="body">The lambda body.</param>
    /// <param name="parameter">The update expressions lambda parameter.</param>
    /// <param name="propertyName">The name of the property the call updates.</param>
    /// <returns>True when the body is a single update call on a property of <paramref name="parameter"/>.</returns>
    private static bool TryGetBareUpdateCallProperty(Expression body, ParameterExpression parameter, out string propertyName)
    {
        propertyName = string.Empty;
        var current = body;
        var sawUpdateCall = false;
        var sawNumericAdd = false;
        while (current is MethodCallExpression call
               && call.Method.IsStatic
               && call.Arguments.Count > 0
               && call.Method.DeclaringType is { } declaringType
               && (declaringType == typeof(UpdateExpressionPropertyExtensions) || declaringType == typeof(ListOperationExtensions))
               && (IsListOrSetUpdateCall(call.Method) || IsNumericAddCall(call.Method)))
        {
            sawUpdateCall = true;
            sawNumericAdd |= IsNumericAddCall(call.Method);
            current = call.Arguments[0];
        }
        // x.Tags, or a member of a nested map such as x.Meta.Keywords. The translator reads the full path from the call.
        if (sawUpdateCall && TryGetParameterMemberPath(current, parameter, out var path))
        {
            // A numeric Add is accepted on its own only on a member of a nested map (x.Meta.Counter.Add(1)).
            // On a top-level property it still needs the object initializer, as before.
            if (sawNumericAdd && path.Length < 2)
            {
                return false;
            }
            propertyName = path[0];
            return true;
        }
        return false;
    }
    /// <summary>
    /// Reads the member names of a chain such as <c>x.Meta.Inner.Hits</c> that starts at the lambda parameter.
    /// </summary>
    /// <returns>True when <paramref name="expression"/> is a chain of at least one member access on <paramref name="parameter"/>.</returns>
    private static bool TryGetParameterMemberPath(Expression? expression, ParameterExpression parameter, out string[] path)
    {
        var segments = new List<string>();
        var current = expression;
        while (current is MemberExpression member)
        {
            segments.Insert(0, member.Member.Name);
            current = member.Expression;
        }
        path = segments.ToArray();
        return segments.Count > 0 && current == parameter;
    }

    /// <summary>
    /// True for the numeric overloads of <c>Add</c> (the ones whose receiver is not an <see cref="HashSet{T}"/> property).
    /// </summary>
    private static bool IsNumericAddCall(System.Reflection.MethodInfo method)
    {
        return method.Name == "Add"
            && method.DeclaringType == typeof(UpdateExpressionPropertyExtensions)
            && !IsListOrSetUpdateCall(method);
    }
    /// <summary>
    /// True for the list operations (<c>Append</c>, <c>Prepend</c>, <c>AppendRange</c>, <c>PrependRange</c>,
    /// <c>ListAppend</c>, <c>ListPrepend</c>, <c>SetAt</c>, <c>RemoveAt</c>) and the <see cref="HashSet{T}"/> overloads of
    /// <c>Add</c> and <c>Delete</c>. Other helpers (numeric <c>Add</c>, <c>Remove</c>, <c>IfNotExists</c>, <c>NoUpdate</c>,
    /// the dynamic field helpers) are not accepted as the whole body of a lambda.
    /// </summary>
    private static bool IsListOrSetUpdateCall(System.Reflection.MethodInfo method)
    {
        switch (method.Name)
        {
            case "Append":
            case "Prepend":
            case "AppendRange":
            case "PrependRange":
            case "ListAppend":
            case "ListPrepend":
            case "SetAt":
            case "RemoveAt":
                return true;
            case "Add":
            case "Delete":
                // Set Add/Delete take UpdateExpressionProperty<HashSet<T>>; numeric Add takes UpdateExpressionProperty<int> etc.
                var parameters = method.GetParameters();
                return parameters.Length > 0
                    && parameters[0].ParameterType is { IsGenericType: true } propertyType
                    && propertyType.GetGenericArguments()[0] is { IsGenericType: true } elementType
                    && elementType.GetGenericTypeDefinition() == typeof(HashSet<>);
            default:
                return false;
        }
    }

    private Operation ClassifyOperation(
        Expression valueExpression,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        return ClassifyOperationWithPath(valueExpression, parameter, propertyName, context, Array.Empty<string>());
    }

    /// <summary>
    /// Classifies an operation with support for nested property paths.
    /// </summary>
    /// <param name="valueExpression">The value expression to classify.</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <param name="propertyName">The property name being updated.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="pathPrefix">The path prefix for nested properties (e.g., ["Address"] for Address.City).</param>
    /// <returns>An operation representing the update.</returns>
    private Operation ClassifyOperationWithPath(
        Expression valueExpression,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[] pathPrefix)
    {
        // Unwrap Convert expressions (e.g., when assigning int to int?)
        var unwrapped = valueExpression;
        while (unwrapped is UnaryExpression unary && 
               (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.ConvertChecked))
        {
            unwrapped = unary.Operand;
        }

        // Handle conditional expressions (ternary operator)
        if (unwrapped is ConditionalExpression conditional)
        {
            return HandleConditionalUpdateWithPath(conditional, parameter, propertyName, context, pathPrefix);
        }

        // Check for nested MemberInitExpression (nested object initializer)
        // e.g., ShippingAddress = new AddressUpdateModel { City = "Portland" }
        if (unwrapped is MemberInitExpression nestedInit)
        {
            return TranslateNestedMemberInit(nestedInit, parameter, propertyName, context, pathPrefix);
        }

        // Check for method calls (Add, Remove, Delete, IfNotExists, NoUpdate, etc.)
        if (unwrapped is MethodCallExpression methodCall)
        {
            // Check for NoUpdate() first - this signals the property should be skipped
            if (IsNoUpdateMethodCall(methodCall))
            {
                return new Operation
                {
                    Type = OperationType.Skip,
                    Expression = string.Empty
                };
            }
            
            return TranslateMethodCallWithPath(methodCall, parameter, propertyName, context, pathPrefix);
        }

        // Check for binary operations (arithmetic)
        if (unwrapped is BinaryExpression binary)
        {
            return TranslateBinaryOperationWithPath(binary, parameter, propertyName, context, pathPrefix);
        }

        // Simple value assignment - SET operation
        return TranslateSimpleSetWithPath(valueExpression, parameter, propertyName, context, pathPrefix);
    }

    /// <summary>
    /// Handles conditional expressions (ternary operator) in update expressions.
    /// </summary>
    /// <param name="conditional">The conditional expression.</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <param name="propertyName">The property being updated.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>An operation representing the update, or Skip if the property should be skipped via NoUpdate().</returns>
    /// <remarks>
    /// <para>
    /// This method handles patterns like:
    /// </para>
    /// <list type="bullet">
    /// <item><description><c>Property = flag ? value : null</c> - SET NULL when flag is false (consistent null handling)</description></item>
    /// <item><description><c>Property = flag ? value : x.Property.NoUpdate()</c> - Skip property when flag is false</description></item>
    /// <item><description><c>Property = flag ? valueA : valueB</c> - Use appropriate value based on flag</description></item>
    /// </list>
    /// <para>
    /// The condition must not reference the entity parameter - it must be evaluable at translation time.
    /// Null values in either branch will generate SET NULL operations. Use NoUpdate() to skip updates.
    /// </para>
    /// </remarks>
    private Operation HandleConditionalUpdate(
        ConditionalExpression conditional,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        return HandleConditionalUpdateWithPath(conditional, parameter, propertyName, context, Array.Empty<string>());
    }

    /// <summary>
    /// Handles conditional expressions (ternary operator) in update expressions with path support.
    /// </summary>
    private Operation HandleConditionalUpdateWithPath(
        ConditionalExpression conditional,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[] pathPrefix)
    {
        // Process the appropriate branch based on the condition result
        // Note: null values in either branch will generate SET NULL operations (consistent null handling)
        var branchToProcess = SelectConditionalBranch(conditional, parameter, propertyName);
        return ClassifyOperationWithPath(branchToProcess, parameter, propertyName, context, pathPrefix);
    }

    /// <summary>
    /// Evaluates the test of a conditional assignment at translation time and returns the branch that is taken.
    /// </summary>
    private Expression SelectConditionalBranch(ConditionalExpression conditional, ParameterExpression parameter, string propertyName)
    {
        // The condition must not reference the entity parameter - it must be evaluable at translation time
        if (ReferencesEntityParameter(conditional.Test, parameter))
        {
            throw new UnsupportedExpressionException(
                "Conditional test cannot reference entity properties. " +
                "Use captured variables or constants for the condition. " +
                "Example: 'Property = flag ? value : null' is valid, " +
                "but 'Property = x.SomeProperty ? valueA : valueB' is not.",
                conditional);
        }

        // Evaluate the test condition at translation time
        bool testResult;
        try
        {
            var testValue = EvaluateExpression(conditional.Test);
            testResult = testValue is bool b ? b : Convert.ToBoolean(testValue);
        }
        catch (Exception ex)
        {
            throw new ExpressionTranslationException(
                $"Failed to evaluate conditional test expression for property '{propertyName}': {ex.Message}",
                conditional);
        }

        return testResult ? conditional.IfTrue : conditional.IfFalse;
    }

    // ---- blind index (specification 5.5, W5, W26) -----------------------------------------------------------------------------

    /// <summary>
    /// Translates the assignment of the source of a blind index. The source is handled as it is today (a value is set and
    /// encrypted, <c>null</c> stores NULL, <c>Remove()</c> removes it, <c>NoUpdate()</c> skips it) and every bound index follows:
    /// a value sets the index attribute (the stored text is computed at execution from a pending parameter), <c>null</c> and a
    /// value that is empty after normalization remove only the index attribute, <c>Remove()</c> removes the index attribute with
    /// the source, <c>NoUpdate()</c> touches none. <c>IfNotExists</c>, arithmetic and the collection helpers are rejected
    /// (decision 15).
    /// </summary>
    private Operation TranslateBlindIndexedSource(
        Expression valueExpression,
        ParameterExpression parameter,
        PropertyMetadata source,
        ExpressionContext context)
    {
        var propertyName = source.PropertyName;
        var unwrapped = UnwrapConvert(valueExpression);
        while (unwrapped is ConditionalExpression conditional)
        {
            unwrapped = UnwrapConvert(SelectConditionalBranch(conditional, parameter, propertyName));
        }

        if (unwrapped is MethodCallExpression call && IsNoUpdateMethodCall(call))
        {
            return new Operation { Type = OperationType.Skip, Expression = string.Empty };
        }

        if (unwrapped is MethodCallExpression remove
            && remove.Method.Name == "Remove"
            && GetUpdateExtensionReceiverPath(remove, parameter) is { Length: 1 })
        {
            var parts = new List<Operation> { TranslateRemoveOperation(remove, parameter, propertyName, context) };
            foreach (var index in source.BoundBlindIndexes!)
            {
                parts.Add(new Operation { Type = OperationType.Remove, Expression = CreateNamePlaceholder(index.Label, context) });
            }
            return new Operation { Type = OperationType.Multiple, Parts = parts };
        }

        if (unwrapped is BinaryExpression binary)
        {
            throw RejectSourceForm(source, "arithmetic (" + binary.NodeType + ")", context);
        }
        if (unwrapped is MethodCallExpression other && ReferencesEntityParameter(other, parameter))
        {
            throw RejectSourceForm(source, other.Method.Name + "()", context);
        }
        if (ReferencesEntityParameter(unwrapped, parameter))
        {
            throw RejectSourceForm(source, "a value that reads the entity", context);
        }

        // A value, or null
        ValidateNotKeyProperty(propertyName, context, unwrapped);
        var value = EvaluateExpression(unwrapped);
        if (value != null && value is not string)
        {
            throw new UnsupportedExpressionException(
                $"Property '{propertyName}' has a blind index and takes a string value in an update.");
        }
        var text = (string?)value;

        // The normalized text decides, here and now, whether the item has an index (the normalizers are synchronous). An invalid
        // text throws BlindIndexException before anything is captured. The hash of the text is computed at execution.
        var normalized = new string?[source.BoundBlindIndexes!.Count];
        for (var i = 0; i < normalized.Length; i++)
        {
            normalized[i] = BlindIndexAlgorithm.Normalize(text, source.BoundBlindIndexes[i].Normalization);
        }

        var attributeName = GetAttributeName(propertyName, context, unwrapped);
        var placeholder = CaptureValue(text, context, source);
        var operations = new List<Operation>
        {
            new Operation { Type = OperationType.Set, Expression = $"{attributeName} = {placeholder}" }
        };
        for (var i = 0; i < normalized.Length; i++)
        {
            var index = source.BoundBlindIndexes[i];
            var indexAttribute = CreateNamePlaceholder(index.Label, context);
            if (string.IsNullOrEmpty(normalized[i]))
            {
                operations.Add(new Operation { Type = OperationType.Remove, Expression = indexAttribute });
                continue;
            }

            var parameterName = context.ParameterGenerator.GenerateParameterName();
            var pending = new AttributeValue { S = text };
            context.AttributeValues.AttributeValues.Add(parameterName, pending);
            context.ParameterMetadata.Add(new ParameterMetadata
            {
                ParameterName = parameterName,
                Value = pending,
                RequiresBlindIndexHash = true,
                BlindIndex = index,
                PropertyName = source.PropertyName,
                AttributeName = index.Label
            });
            operations.Add(new Operation { Type = OperationType.Set, Expression = $"{indexAttribute} = {parameterName}" });
        }
        return new Operation { Type = OperationType.Multiple, Parts = operations };
    }

    private static Expression UnwrapConvert(Expression expression)
    {
        while (expression is UnaryExpression unary
               && (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.ConvertChecked))
        {
            expression = unary.Operand;
        }
        return expression;
    }

    private static string DescribeIndexProperties(PropertyMetadata source, ExpressionContext context)
    {
        var labels = source.BoundBlindIndexes!.Select(i => i.Label).ToHashSet(StringComparer.Ordinal);
        var names = context.EntityMetadata!.Properties
            .Where(p => p.BlindIndex != null && labels.Contains(p.BlindIndex.Label))
            .Select(p => "'" + p.PropertyName + "'");
        return string.Join(", ", names);
    }

    // The messages name the property and never a value. The expression is not attached: it holds the value.
    private static UnsupportedExpressionException RejectSourceForm(PropertyMetadata source, string form, ExpressionContext context) =>
        new UnsupportedExpressionException(
            $"Property '{source.PropertyName}' (DynamoDB attribute: '{source.AttributeName}') has a blind index ({DescribeIndexProperties(source, context)}). " +
            $"In an update it can be assigned a value or null, removed with Remove() or skipped with NoUpdate(); {form} is not supported on it, " +
            "because the index attribute could not follow.");

    private UnsupportedExpressionException RejectIndexAssignment(PropertyMetadata index, Expression valueExpression) =>
        new UnsupportedExpressionException(
            $"Property '{index.PropertyName}' (DynamoDB attribute: '{index.AttributeName}') is a blind index of '{index.BlindIndex!.SourcePropertyName}' " +
            "and cannot be assigned in an update. The index is maintained when its source property is assigned.");

    /// <summary>
    /// W26: a typed dynamic-field update of an entity that has a blind index cannot name the attribute of a blind index or of
    /// the source of one, because it would set or remove the index, or overwrite the encrypted source with a plaintext value.
    /// </summary>
    private static void RejectBlindIndexDynamicFieldName(string fieldName, ExpressionContext context)
    {
        if (context.EntityMetadata == null)
        {
            return;
        }
        foreach (var property in context.EntityMetadata.Properties)
        {
            var reserved = property.BlindIndex != null || property.BoundBlindIndexes is { Count: > 0 };
            if (reserved && string.Equals(property.AttributeName, fieldName, StringComparison.Ordinal))
            {
                throw new UnsupportedExpressionException(
                    $"The dynamic field name '{fieldName}' is the DynamoDB attribute of property '{property.PropertyName}', which " +
                    (property.BlindIndex != null ? "is a blind index" : "is the source of a blind index") +
                    ". A dynamic field update cannot set or remove it. Assign the property itself, so that the index follows.");
            }
        }
    }

    /// <summary>
    /// Translates a nested MemberInitExpression to multiple SET operations.
    /// </summary>
    /// <param name="nestedInit">The nested MemberInitExpression.</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <param name="propertyName">The property name being updated.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="pathPrefix">The path prefix for nested properties.</param>
    /// <returns>An operation containing all nested SET expressions combined, or a multiple operation when a nested member uses ADD, REMOVE or DELETE.</returns>
    /// <remarks>
    /// <para>
    /// This method handles nested object initializers like:
    /// </para>
    /// <code>
    /// ShippingAddress = new AddressUpdateModel { City = "Portland", State = "OR" }
    /// </code>
    /// <para>
    /// Which generates: SET #address.#city = :v0, #address.#state = :v1
    /// </para>
    /// <para>
    /// Multi-level nesting is also supported:
    /// </para>
    /// <code>
    /// ShippingAddress = new AddressUpdateModel { Country = new CountryUpdateModel { Code = "US" } }
    /// </code>
    /// <para>
    /// Which generates: SET #address.#country.#code = :v0
    /// </para>
    /// </remarks>
    private Operation TranslateNestedMemberInit(
        MemberInitExpression nestedInit,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[] pathPrefix)
    {
        // Build the new path prefix including this property
        var currentPath = pathPrefix.Append(propertyName).ToArray();
        
        // Collect the operations of the nested bindings
        var parts = new List<Operation>();
        foreach (var binding in nestedInit.Bindings)
        {
            if (binding is not MemberAssignment assignment)
            {
                throw new UnsupportedExpressionException(
                    $"Only property assignments are supported in nested update expressions. Found: {binding.BindingType}",
                    nestedInit);
            }
            var nestedPropertyName = assignment.Member.Name;
            var nestedValueExpression = assignment.Expression;
            // Recursively classify the operation with the updated path
            var operation = ClassifyOperationWithPath(nestedValueExpression, parameter, nestedPropertyName, context, currentPath);
            // A skipped property adds nothing. A nested update model can also produce ADD, REMOVE and DELETE parts
            // (x.Meta.Counter.Add(1), x.Meta.Note.Remove(), x.Meta.Keywords.RemoveAt(0)), which the caller sorts into clauses.
            parts.AddRange(operation.Flatten().Where(part => part.Type != OperationType.Skip));
        }
        // If no operations were generated (all skipped), return Skip
        if (parts.Count == 0)
        {
            return new Operation
            {
                Type = OperationType.Skip,
                Expression = string.Empty
            };
        }
        // Only SET parts: one combined SET operation
        if (parts.All(part => part.Type == OperationType.Set))
        {
            return new Operation
            {
                Type = OperationType.Set,
                Expression = string.Join(", ", parts.Select(part => part.Expression))
            };
        }
        return new Operation
        {
            Type = OperationType.Multiple,
            Parts = parts
        };
    }
    /// <summary>
    /// Checks if a method call expression is a call to the NoUpdate() extension method.
    /// </summary>
    /// <param name="methodCall">The method call expression to check.</param>
    /// <returns>True if the method call is NoUpdate(), false otherwise.</returns>
    /// <remarks>
    /// <para>
    /// The NoUpdate() method is an extension method on UpdateExpressionProperty&lt;T&gt; that signals
    /// the property should not be updated. When detected, the translator returns a Skip operation,
    /// leaving the existing value unchanged in DynamoDB.
    /// </para>
    /// </remarks>
    private bool IsNoUpdateMethodCall(MethodCallExpression methodCall)
    {
        if (methodCall.Method.Name != "NoUpdate")
        {
            return false;
        }
        return methodCall.Method.DeclaringType == typeof(UpdateExpressionPropertyExtensions) || IsNestedNoUpdateMethodCall(methodCall);
    }
    /// <summary>
    /// True for <c>x.MailingAddress.NoUpdate()</c>: the instance method that the generator emits on the update expressions class of a
    /// nested map type (<c>AddressUpdateExpressions.NoUpdate()</c> returns <c>AddressUpdateModel</c>), which skips the nested map (issue #452).
    /// </summary>
    private static bool IsNestedNoUpdateMethodCall(MethodCallExpression methodCall)
    {
        const string ExpressionsSuffix = "UpdateExpressions";
        const string ModelSuffix = "UpdateModel";
        var method = methodCall.Method;
        if (methodCall.Object == null || method.IsStatic || method.GetParameters().Length != 0)
        {
            return false;
        }
        var declaringName = method.DeclaringType?.Name;
        var modelName = method.ReturnType.Name;
        return declaringName != null
               && declaringName.EndsWith(ExpressionsSuffix, StringComparison.Ordinal)
               && modelName.EndsWith(ModelSuffix, StringComparison.Ordinal)
               && declaringName.Length - ExpressionsSuffix.Length == modelName.Length - ModelSuffix.Length
               && string.CompareOrdinal(declaringName, 0, modelName, 0, declaringName.Length - ExpressionsSuffix.Length) == 0
               && method.DeclaringType!.Namespace == method.ReturnType.Namespace;
    }

    /// <summary>
    /// Checks if an expression references the entity parameter.
    /// </summary>
    /// <param name="expression">The expression to check.</param>
    /// <param name="entityParameter">The entity parameter to look for.</param>
    /// <returns>True if the expression references the entity parameter, false otherwise.</returns>
    private bool ReferencesEntityParameter(Expression expression, ParameterExpression entityParameter)
    {
        var visitor = new EntityParameterReferenceVisitor(entityParameter);
        visitor.Visit(expression);
        return visitor.ContainsReference;
    }

    private class EntityParameterReferenceVisitor : ExpressionVisitor
    {
        private readonly ParameterExpression _entityParameter;
        public bool ContainsReference { get; private set; }

        public EntityParameterReferenceVisitor(ParameterExpression entityParameter)
        {
            _entityParameter = entityParameter;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (node == _entityParameter)
            {
                ContainsReference = true;
            }
            return base.VisitParameter(node);
        }
    }

    /// <summary>
    /// Determines whether a property is a source property or extracted property of a non-key computed field.
    /// </summary>
    /// <remarks>
    /// A property is considered a computed source property if any of these conditions are true:
    /// <list type="bullet">
    /// <item><description>Its <see cref="PropertyMetadata.ComputedFieldTargets"/> has elements (it is a direct source of one or more computed fields)</description></item>
    /// <item><description>Its <see cref="PropertyMetadata.ExtractedField"/> is set and the extracted source property is a non-key computed field</description></item>
    /// </list>
    /// <para>
    /// This check is used to intercept source property assignments in the binding loop so that their
    /// values are stored for later recomputation of the computed field, rather than generating
    /// individual SET operations. It also enables FDDB071 validation: source properties of computed
    /// fields must be assigned constant or local values and cannot reference the entity lambda parameter.
    /// </para>
    /// </remarks>
    private static bool IsComputedSourceProperty(string propertyName, ExpressionContext context)
    {
        if (context.EntityMetadata == null)
            return false;

        var propertyMetadata = context.EntityMetadata.Properties
            .FirstOrDefault(p => p.PropertyName == propertyName);

        if (propertyMetadata == null)
            return false;

        // Check if this property is a direct source of a computed field
        if (propertyMetadata.ComputedFieldTargets?.Length > 0)
            return true;

        // Check if this property is an extracted property targeting a non-key computed field
        if (propertyMetadata.ExtractedField != null)
        {
            var sourceProperty = context.EntityMetadata.Properties
                .FirstOrDefault(p => p.PropertyName == propertyMetadata.ExtractedField.SourceProperty);

            // If the source is a non-key computed field, this extracted property is a computed source
            if (sourceProperty?.ComputedField != null && !sourceProperty.IsPartitionKey && !sourceProperty.IsSortKey)
                return true;
        }

        return false;
    }

    private Operation TranslateSimpleSet(
        Expression valueExpression,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        return TranslateSimpleSetWithPath(valueExpression, parameter, propertyName, context, Array.Empty<string>());
    }

    private Operation TranslateSimpleSetWithPath(
        Expression valueExpression,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[] pathPrefix)
    {
        // Validate property is not a key (only for top-level properties)
        if (pathPrefix.Length == 0)
        {
            ValidateNotKeyProperty(propertyName, context, valueExpression);
        }

        // Get property metadata: the property of the entity, or the property of a nested map from the generated nested metadata
        PropertyMetadata? propertyMetadata = pathPrefix.Length == 0
            ? GetPropertyMetadata(propertyName, context)
            : GetNestedValueMetadata(pathPrefix.Append(propertyName).ToArray(), context);
        
        // Get attribute name with path support
        var attributeName = GetAttributeNameWithPath(propertyName, context, pathPrefix, valueExpression);
        
        // Evaluate the value expression
        var value = EvaluateExpression(valueExpression);
        // A nested update model reaches this point only when it was not written inline (an inline one is a MemberInitExpression and
        // becomes nested paths): the value would be stored as the type name (issue #452)
        RejectNestedUpdateModelValue(value, valueExpression, propertyName, pathPrefix, propertyMetadata);
        // DateTimeEnforcement.Strict: the raw value (a scalar, a whole List<DateTime> or a whole Dictionary<string, DateTime>), before the
        // declared-kind conversion, Format and the AttributeValue conversion. An assignment into a nested map has no metadata of the
        // type it belongs to and is not checked (decision D12, b1).
        if (pathPrefix.Length == 0)
        {
            value = CheckDateTimeKind(value, propertyMetadata, context);
        }
        // A value for an [Encrypted] member of a nested map would be captured without encryption (issue #392)
        if (pathPrefix.Length > 0 && value != null)
        {
            RejectValueForEncryptedNestedMember(pathPrefix.Append(propertyName).ToArray(), context);
        }
        
        // The [TimeToLive] property is the Unix seconds of the UTC instant in an N, whatever Format and DateTimeKind it declares:
        // the mapper writes that, and the TTL sweeper ignores a text (issue #391). Any other property: the declared DateTimeKind
        // first, then the format, the order of a Put (issue #378).
        if (TimeToLiveValue.TryConvert(value, propertyMetadata, context.EntityMetadata, out var ttlSeconds))
        {
            value = ttlSeconds;
        }
        else
        {
            value = DeclaredDateTimeKind.Apply(value, propertyMetadata);

            // Apply format if specified (an [Encrypted] property applies it for the types that a Put applies it to, see AppliesFormat)
            if (AppliesFormat(propertyMetadata) && value != null)
            {
                value = ApplyFormat(value, propertyMetadata!.Format!, propertyName);
            }
        }
        
        // Capture the value (encryption will be marked in CaptureValue if needed). This is the whole value of the property, so an
        // empty dictionary or list is stored as an empty map or list (issue #471).
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata, wholeAssignmentOf: propertyName);
        
        // Build SET expression
        var expression = $"{attributeName} = {valuePlaceholder}";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    /// <summary>
    /// Throws when the value assigned to a member is an instance of a generated nested update model (<c>AddressUpdateModel</c>) that did not
    /// come from an inline <c>new AddressUpdateModel { ... }</c>: a variable captured by the lambda, a field or property of another object, the
    /// result of a method call, or a <c>new AddressUpdateModel()</c> without an object initializer. The translator expands a nested model into
    /// nested paths only from the object initializer, where it sees which members are assigned. Any other instance would be stored with
    /// <c>ToString()</c>, the type name, as an <c>S</c> attribute that the mapper cannot read back as a map (issue #452).
    /// A <c>null</c> value is not rejected: it stays <c>SET attr = NULL</c>. The message names the member and the type and never a value.
    /// </summary>
    /// <remarks>
    /// The member is a nested map when its generated metadata has nested metadata: then any other value is an update model. Otherwise (hand-written
    /// metadata) the declared type of the assigned expression, and the type of the value with its base types, decide: a class named
    /// <c>*UpdateModel</c>. A subclass of a generated model is found through its base type, whatever its own name.
    /// </remarks>
    private static void RejectNestedUpdateModelValue(
        object? value, Expression valueExpression, string propertyName, string[] pathPrefix, PropertyMetadata? propertyMetadata)
    {
        if (value == null)
        {
            return;
        }
        var modelName = FindGeneratedUpdateModelName(valueExpression.Type) ?? FindGeneratedUpdateModelName(value.GetType());
        if (modelName == null && propertyMetadata?.NestedMetadata == null)
        {
            return;
        }
        modelName ??= value.GetType().Name;
        var member = string.Join(".", pathPrefix.Append(propertyName));
        var skipPath = "x." + member;
        throw new UnsupportedExpressionException(
            $"Member '{member}' is assigned an instance of {modelName} that is not built inline in the Set() lambda (a variable, field, property or method result). " +
            $"Only an inline 'new {modelName} {{ ... }}' becomes nested paths. Any other instance would be written as the text \"{modelName}\", not as a map. " +
            $"Build it inline: {propertyName} = new {modelName} {{ ... }}. " +
            $"To update it only sometimes, skip it with {skipPath}.NoUpdate(): " +
            $"{propertyName} = flag ? new {modelName} {{ ... }} : {skipPath}.NoUpdate(). " +
            $"A null value is still written as DynamoDB NULL.");
    }
    /// <summary>
    /// The name of the generated update model (a class named <c>*UpdateModel</c>) that <paramref name="type"/> is or derives from, or null.
    /// The base-most match wins, so a subclass of a generated model reports the generated type.
    /// </summary>
    private static string? FindGeneratedUpdateModelName(Type type)
    {
        string? found = null;
        for (var current = type; current != null && current != typeof(object); current = current.BaseType)
        {
            if (current.IsClass && current != typeof(string) && current.Name.EndsWith("UpdateModel", StringComparison.Ordinal))
            {
                found = current.Name;
            }
        }
        return found;
    }

    private Operation TranslateBinaryOperation(
        BinaryExpression binary,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        // Validate property is not a key
        ValidateNotKeyProperty(propertyName, context, binary);

        // Only support Add and Subtract for arithmetic
        if (binary.NodeType != ExpressionType.Add && binary.NodeType != ExpressionType.Subtract)
        {
            throw new UnsupportedExpressionException(
                $"Binary operator '{binary.NodeType}' is not supported in update expressions. " +
                $"Only addition (+) and subtraction (-) are supported for arithmetic operations on numeric properties. " +
                $"For other operations, compute the value before the expression or use string-based update expressions.",
                binary.NodeType,
                binary);
        }

        // Check if left side is an IfNotExists method call - common pattern for counters with non-zero defaults
        // e.g., x.Count.IfNotExists(100) + 1 => SET #count = if_not_exists(#count, :default) + :increment
        if (IsIfNotExistsMethodCall(binary.Left, parameter))
        {
            return TranslateIfNotExistsWithArithmetic(binary, parameter, propertyName, context);
        }

        // Check if left side is UpdateExpressionProperty access
        if (!IsUpdateExpressionPropertyAccess(binary.Left, parameter))
        {
            throw new UnsupportedExpressionException(
                $"Left side of arithmetic operation must be an UpdateExpressionProperty access (e.g., x.PropertyName) " +
                $"or an IfNotExists call (e.g., x.PropertyName.IfNotExists(0)). " +
                $"Found: {binary.Left.NodeType}. " +
                $"Examples: x.Count + 5, x.Count.IfNotExists(0) + 1",
                binary);
        }

        // Get property metadata
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        
        // Validate property type is numeric
        if (propertyMetadata != null && !IsNumericType(propertyMetadata.PropertyType))
        {
            throw new UnsupportedExpressionException(
                $"Arithmetic operations are only supported on numeric properties. " +
                $"Property '{propertyName}' (DynamoDB attribute: '{propertyMetadata.AttributeName}') has type '{propertyMetadata.PropertyType.Name}'. " +
                $"Supported numeric types: byte, short, int, long, float, double, decimal and their nullable variants.",
                binary);
        }
        
        // Get attribute name
        var attributeName = GetAttributeName(propertyName, context, binary);
        
        // Evaluate the right side value
        var value = EvaluateExpression(binary.Right);
        
        // Validate the value is numeric
        if (value != null && !IsNumericType(value.GetType()))
        {
            throw new UnsupportedExpressionException(
                $"Right side of arithmetic operation must evaluate to a numeric value. " +
                $"Found type: {value.GetType().Name}.",
                binary);
        }
        
        // Apply format if specified (an [Encrypted] property applies it for the types that a Put applies it to, see AppliesFormat)
        if (AppliesFormat(propertyMetadata) && value != null)
        {
            value = ApplyFormat(value, propertyMetadata!.Format!, propertyName);
        }
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build SET expression with arithmetic
        var op = binary.NodeType == ExpressionType.Add ? "+" : "-";
        var expression = $"{attributeName} = {attributeName} {op} {valuePlaceholder}";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    /// <summary>
    /// Checks if an expression is an IfNotExists method call on an UpdateExpressionProperty.
    /// </summary>
    /// <param name="expression">The expression to check.</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <returns>True if the expression is x.Property.IfNotExists(defaultValue); otherwise, false.</returns>
    private bool IsIfNotExistsMethodCall(Expression expression, ParameterExpression parameter)
    {
        // Unwrap Convert expressions
        var unwrapped = expression;
        while (unwrapped is UnaryExpression unary && 
               (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.ConvertChecked))
        {
            unwrapped = unary.Operand;
        }

        if (unwrapped is not MethodCallExpression methodCall)
            return false;

        if (methodCall.Method.Name != "IfNotExists")
            return false;

        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        if (methodCall.Arguments.Count < 1)
            return false;

        // Check that the 'this' argument is a property access on the parameter
        return IsUpdateExpressionPropertyAccess(methodCall.Arguments[0], parameter);
    }

    /// <summary>
    /// Translates an IfNotExists call combined with arithmetic to DynamoDB syntax.
    /// </summary>
    /// <param name="binary">The binary expression (e.g., x.Count.IfNotExists(0) + 1).</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <param name="propertyName">The property name being updated.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>An operation representing SET #attr = if_not_exists(#attr, :default) +/- :value.</returns>
    /// <remarks>
    /// <para>
    /// This method handles the common counter pattern where you want to initialize a counter
    /// to a non-zero default value if it doesn't exist, then perform arithmetic on it.
    /// </para>
    /// <para>
    /// Example: <c>x.Count.IfNotExists(100) + 1</c> generates:
    /// <c>SET #count = if_not_exists(#count, :p0) + :p1</c>
    /// where :p0 = 100 (default) and :p1 = 1 (increment)
    /// </para>
    /// <para>
    /// For simple zero-default counters, consider using <c>x.Count.Add(1)</c> instead,
    /// which generates a DynamoDB ADD operation that automatically initializes to 0.
    /// </para>
    /// </remarks>
    private Operation TranslateIfNotExistsWithArithmetic(
        BinaryExpression binary,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        // Unwrap Convert expressions from the left side
        var leftUnwrapped = binary.Left;
        while (leftUnwrapped is UnaryExpression unary && 
               (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.ConvertChecked))
        {
            leftUnwrapped = unary.Operand;
        }

        var methodCall = (MethodCallExpression)leftUnwrapped;

        // Get property metadata
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        
        // Validate property type is numeric
        if (propertyMetadata != null && !IsNumericType(propertyMetadata.PropertyType))
        {
            throw new UnsupportedExpressionException(
                $"Arithmetic operations are only supported on numeric properties. " +
                $"Property '{propertyName}' (DynamoDB attribute: '{propertyMetadata.AttributeName}') has type '{propertyMetadata.PropertyType.Name}'. " +
                $"Supported numeric types: byte, short, int, long, float, double, decimal and their nullable variants.",
                binary);
        }
        
        // Get attribute name
        var attributeName = GetAttributeName(propertyName, context, binary);
        
        // Get the default value from IfNotExists (Arguments[1] is the default value)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"IfNotExists() method requires a default value argument. " +
                $"Example: x.Count.IfNotExists(0) + 1",
                "IfNotExists",
                methodCall);
        }
        
        var defaultValueArg = methodCall.Arguments[1];
        var defaultValue = EvaluateExpression(defaultValueArg);
        
        // Validate the default value is numeric
        if (defaultValue != null && !IsNumericType(defaultValue.GetType()))
        {
            throw new UnsupportedExpressionException(
                $"Default value in IfNotExists() must be numeric when used with arithmetic. " +
                $"Found type: {defaultValue.GetType().Name}.",
                binary);
        }
        
        // Apply format if specified (an [Encrypted] property applies it for the types that a Put applies it to, see AppliesFormat)
        if (AppliesFormat(propertyMetadata) && defaultValue != null)
        {
            defaultValue = ApplyFormat(defaultValue, propertyMetadata!.Format!, propertyName);
        }
        
        // Capture the default value
        var defaultPlaceholder = CaptureValue(defaultValue, context, propertyMetadata);
        
        // Evaluate the right side value (the arithmetic operand)
        var incrementValue = EvaluateExpression(binary.Right);
        
        // Validate the increment value is numeric
        if (incrementValue != null && !IsNumericType(incrementValue.GetType()))
        {
            throw new UnsupportedExpressionException(
                $"Right side of arithmetic operation must evaluate to a numeric value. " +
                $"Found type: {incrementValue.GetType().Name}.",
                binary);
        }
        
        // Apply format if specified (an [Encrypted] property applies it for the types that a Put applies it to, see AppliesFormat)
        if (AppliesFormat(propertyMetadata) && incrementValue != null)
        {
            incrementValue = ApplyFormat(incrementValue, propertyMetadata!.Format!, propertyName);
        }
        
        // Capture the increment value
        var incrementPlaceholder = CaptureValue(incrementValue, context, propertyMetadata);
        
        // Build SET expression: #attr = if_not_exists(#attr, :default) +/- :increment
        var op = binary.NodeType == ExpressionType.Add ? "+" : "-";
        var expression = $"{attributeName} = if_not_exists({attributeName}, {defaultPlaceholder}) {op} {incrementPlaceholder}";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    private Operation TranslateBinaryOperationWithPath(
        BinaryExpression binary,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[] pathPrefix)
    {
        // A nested property is read from the lambda parameter (x.Meta.Counter + 1) and has no property metadata
        if (pathPrefix.Length > 0)
        {
            return TranslateNestedBinaryOperation(binary, parameter, propertyName, context, pathPrefix);
        }
        // Delegate to the non-path version for top-level properties
        return TranslateBinaryOperation(binary, parameter, propertyName, context);
    }

    /// <summary>
    /// Translates arithmetic on a member of a nested map: <c>Counter = x.Meta.Counter + 1</c> inside the nested update model
    /// (<c>SET #meta.#counter = #meta.#counter + :p0</c>), also with <c>IfNotExists</c> on the left side.
    /// The left side must read the member that is assigned.
    /// </summary>
    private Operation TranslateNestedBinaryOperation(
        BinaryExpression binary,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[] pathPrefix)
    {
        var targetPath = pathPrefix.Append(propertyName).ToArray();
        if (binary.NodeType != ExpressionType.Add && binary.NodeType != ExpressionType.Subtract)
        {
            throw new UnsupportedExpressionException(
                $"Binary operator '{binary.NodeType}' is not supported in update expressions. " +
                $"Only addition (+) and subtraction (-) are supported for arithmetic operations on numeric properties. " +
                $"For other operations, compute the value before the expression or use string-based update expressions.",
                binary.NodeType,
                binary);
        }
        var left = binary.Left;
        while (left is UnaryExpression unary &&
               (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.ConvertChecked))
        {
            left = unary.Operand;
        }
        // x.Meta.Counter.IfNotExists(100) + 1: the receiver of IfNotExists is the member that is read
        MethodCallExpression? ifNotExists = null;
        if (left is MethodCallExpression leftCall && IsUpdateExtensionCall(leftCall, "IfNotExists") && leftCall.Arguments.Count > 0)
        {
            if (leftCall.Arguments.Count < 2)
            {
                throw new UnsupportedExpressionException(
                    "IfNotExists() method requires a default value argument. Example: x.Meta.Counter.IfNotExists(0) + 1",
                    "IfNotExists",
                    leftCall);
            }
            ifNotExists = leftCall;
            left = leftCall.Arguments[0];
        }
        RequireSameNestedPath(left, parameter, targetPath, binary);
        RejectEncryptedNestedMember(left, parameter, "arithmetic", binary);
        var attributeName = GetAttributeNameWithPath(propertyName, context, pathPrefix, binary);
        string? defaultPlaceholder = null;
        if (ifNotExists != null)
        {
            var defaultValue = EvaluateExpression(ifNotExists.Arguments[1]);
            if (defaultValue != null && !IsNumericType(defaultValue.GetType()))
            {
                throw new UnsupportedExpressionException(
                    $"Default value in IfNotExists() must be numeric when used with arithmetic. " +
                    $"Found type: {defaultValue.GetType().Name}.",
                    binary);
            }
            defaultPlaceholder = CaptureValue(defaultValue, context, null);
        }
        var value = EvaluateExpression(binary.Right);
        if (value != null && !IsNumericType(value.GetType()))
        {
            throw new UnsupportedExpressionException(
                $"Right side of arithmetic operation must evaluate to a numeric value. " +
                $"Found type: {value.GetType().Name}.",
                binary);
        }
        var valuePlaceholder = CaptureValue(value, context, null);
        var op = binary.NodeType == ExpressionType.Add ? "+" : "-";
        var source = defaultPlaceholder == null ? attributeName : $"if_not_exists({attributeName}, {defaultPlaceholder})";
        return new Operation
        {
            Type = OperationType.Set,
            Expression = $"{attributeName} = {source} {op} {valuePlaceholder}"
        };
    }

    /// <summary>
    /// True for a call of the named static extension method of <see cref="UpdateExpressionPropertyExtensions"/>.
    /// </summary>
    private static bool IsUpdateExtensionCall(MethodCallExpression methodCall, string methodName)
    {
        return methodCall.Method.Name == methodName
               && methodCall.Method.IsStatic
               && methodCall.Method.DeclaringType == typeof(UpdateExpressionPropertyExtensions);
    }

    /// <summary>
    /// Throws unless <paramref name="read"/> is the member chain <paramref name="targetPath"/> of the lambda parameter.
    /// A nested update reads the member it assigns: <c>Counter = x.Meta.Counter + 1</c> inside <c>Meta = new MetaUpdateModel { ... }</c>.
    /// </summary>
    private static void RequireSameNestedPath(Expression? read, ParameterExpression parameter, string[] targetPath, Expression source)
    {
        if (read != null && TryGetParameterMemberPath(read, parameter, out var readPath) && readPath.SequenceEqual(targetPath))
        {
            return;
        }
        var readText = read != null && TryGetParameterMemberPath(read, parameter, out var found) ? string.Join(".", found) : read?.ToString() ?? "(none)";
        throw new UnsupportedExpressionException(
            $"A nested update must read the member that it assigns. Assigned member: '{string.Join(".", targetPath)}'. " +
            $"Member read: '{readText}'. " +
            $"Example: Meta = new MetaUpdateModel {{ Counter = x.Meta.Counter + 1 }}.",
            source);
    }
    /// <summary>
    /// Throws when <paramref name="receiver"/> is a member of a nested map that is marked <c>[Encrypted]</c>.
    /// The generated nested update expressions classes carry <see cref="Oproto.FluentDynamoDb.Attributes.EncryptedAttribute"/> on the members that are encrypted on the
    /// map type. The value of an arithmetic, <c>Add</c>, <c>Delete</c> or list operation on such a member would be sent to DynamoDB
    /// unencrypted (the entity metadata describes top-level properties only, so the request builder is not told to encrypt it),
    /// and DynamoDB cannot compute on ciphertext. The check runs before any value is captured, so a rejected lambda leaves nothing behind.
    /// A top-level <c>[Encrypted]</c> property is handled through the entity metadata.
    /// </summary>
    private static void RejectEncryptedNestedMember(Expression? receiver, ParameterExpression parameter, string operation, Expression source)
    {
        var members = new List<MemberExpression>();
        var current = receiver;
        while (current is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
        {
            current = unary.Operand;
        }
        while (current is MemberExpression member)
        {
            members.Insert(0, member);
            current = member.Expression;
        }
        if (current != parameter)
        {
            return;
        }
        // members[0] is the top-level property (checked through the entity metadata); the rest are members of nested maps
        for (var i = 1; i < members.Count; i++)
        {
            if (members[i].Member.IsDefined(typeof(Oproto.FluentDynamoDb.Attributes.EncryptedAttribute), inherit: true))
            {
                var path = string.Join(".", members.Take(i + 1).Select(m => m.Member.Name));
                throw new UnsupportedExpressionException(
                    $"Member '{path}' of a nested map is marked [Encrypted], so {operation} cannot be used on it in an update expression. " +
                    "The value would be sent to DynamoDB unencrypted, and DynamoDB cannot do arithmetic or list operations on ciphertext. " +
                    "Assign the value, or store the sensitive values in separate [Encrypted] string properties of the entity.",
                    operation,
                    source);
            }
        }
    }

    private Operation TranslateMethodCall(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        return TranslateMethodCallWithPath(methodCall, parameter, propertyName, context, Array.Empty<string>());
    }

    private Operation TranslateMethodCallWithPath(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[] pathPrefix)
    {
        var methodName = methodCall.Method.Name;
        
        // Check if this is a list operation extension method from UpdateExpressionPropertyExtensions
        // These methods are called on the UpdateExpressionProperty<List<T>>, so we need to extract the path from Arguments[0]
        if (IsListOperationExtensionMethodOnList(methodCall))
        {
            return TranslateListOperationExtensionMethod(methodCall, parameter, context, pathPrefix, propertyName);
        }
        
        // Check if the method call references the entity parameter
        // If it doesn't, it's a local method call that can be evaluated at translation time
        // Examples: TransactionStatus.Active.ToString(), myVar.Trim().ToUpper(), guid.ToString()
        if (!ReferencesEntityParameter(methodCall, parameter))
        {
            // Evaluate the method call and treat it as a simple value assignment
            return TranslateSimpleSetWithPath(methodCall, parameter, propertyName, context, pathPrefix);
        }
        
        // A member of a nested map: x.Meta.Labels.Add("a") (bare form) or Labels = x.Meta.Labels.Add("a") inside the nested update model
        var receiverPath = GetUpdateExtensionReceiverPath(methodCall, parameter);
        if (pathPrefix.Length > 0 || receiverPath is { Length: > 1 })
        {
            return TranslateMethodCallOnNestedPath(methodCall, parameter, propertyName, context, pathPrefix, receiverPath);
        }
        return methodName switch
        {
            "Add" => TranslateAddOperation(methodCall, parameter, propertyName, context),
            "Remove" => TranslateRemoveOperation(methodCall, parameter, propertyName, context),
            "Delete" => TranslateDeleteOperation(methodCall, parameter, propertyName, context),
            "IfNotExists" => TranslateIfNotExistsFunction(methodCall, parameter, propertyName, context),
            "ListAppend" => TranslateListAppendFunction(methodCall, parameter, propertyName, context),
            "ListPrepend" => TranslateListPrependFunction(methodCall, parameter, propertyName, context),
            "Append" => TranslateAppendFunction(methodCall, parameter, propertyName, context),
            "Prepend" => TranslatePrependFunction(methodCall, parameter, propertyName, context),
            "AppendRange" => TranslateAppendRangeFunction(methodCall, parameter, propertyName, context),
            "PrependRange" => TranslatePrependRangeFunction(methodCall, parameter, propertyName, context),
            "SetDynamicField" => TranslateSetDynamicFieldOperation(methodCall, parameter, context),
            "RemoveDynamicField" => TranslateRemoveDynamicFieldOperation(methodCall, parameter, context),
            _ => throw new UnsupportedExpressionException(
                $"Method '{methodName}' is not supported in update expressions. " +
                $"Supported methods: Add, Remove, Delete, IfNotExists, ListAppend, ListPrepend, Append, Prepend, AppendRange, PrependRange, SetDynamicField, RemoveDynamicField.",
                methodName,
                methodCall)
        };
    }

    /// <summary>
    /// The attribute name (a placeholder or a document path) that an operation writes: the property of the entity,
    /// or the full document path when the operation is on a member of a nested map.
    /// </summary>
    private string GetOperationAttributeName(string propertyName, ExpressionContext context, Expression expression, string[]? nestedPath)
    {
        return nestedPath == null
            ? GetAttributeName(propertyName, context, expression)
            : GetAttributeNameWithPath(nestedPath[nestedPath.Length - 1], context, nestedPath.Take(nestedPath.Length - 1).ToArray(), expression);
    }

    /// <summary>
    /// The member chain that the receiver (the <c>this</c> argument) of an update extension call reads from the lambda parameter,
    /// or null when the call is not an update extension call on a member of the parameter.
    /// </summary>
    private static string[]? GetUpdateExtensionReceiverPath(MethodCallExpression methodCall, ParameterExpression parameter)
    {
        if (!methodCall.Method.IsStatic
            || methodCall.Method.DeclaringType != typeof(UpdateExpressionPropertyExtensions)
            || methodCall.Arguments.Count == 0)
        {
            return null;
        }
        return TryGetParameterMemberPath(methodCall.Arguments[0], parameter, out var path) ? path : null;
    }

    /// <summary>
    /// Translates <c>Add</c>, <c>Remove</c> and <c>Delete</c> on a member of a nested map (<c>x.Meta.Counter.Add(1)</c>,
    /// <c>x.Meta.Note.Remove()</c>, <c>x.Meta.Labels.Delete("a")</c>) to a clause on the document path. Every other method is
    /// rejected, because it would otherwise be applied to the map attribute instead of the member.
    /// </summary>
    private Operation TranslateMethodCallOnNestedPath(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[] pathPrefix,
        string[]? receiverPath)
    {
        var methodName = methodCall.Method.Name;
        var assignedPath = pathPrefix.Length > 0 ? pathPrefix.Append(propertyName).ToArray() : receiverPath!;
        if (receiverPath == null || methodName is not ("Add" or "Remove" or "Delete"))
        {
            throw new UnsupportedExpressionException(
                $"Method '{methodName}' is not supported for nested properties. " +
                $"Property path: '{string.Join(".", assignedPath)}'. " +
                $"Supported on a nested member: Add, Remove, Delete, the list operations (Append, Prepend, AppendRange, PrependRange, SetAt, RemoveAt) and arithmetic. " +
                $"Use simple value assignment for other updates of nested properties.",
                methodName,
                methodCall);
        }
        if (pathPrefix.Length > 0)
        {
            RequireSameNestedPath(methodCall.Arguments[0], parameter, assignedPath, methodCall);
        }
        return methodName switch
        {
            "Add" => TranslateAddOperation(methodCall, parameter, propertyName, context, assignedPath),
            "Remove" => TranslateRemoveOperation(methodCall, parameter, propertyName, context, assignedPath),
            _ => TranslateDeleteOperation(methodCall, parameter, propertyName, context, assignedPath)
        };
    }

    private Operation TranslateAddOperation(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[]? nestedPath = null)
    {
        if (nestedPath != null && methodCall.Arguments.Count > 0)
        {
            RejectEncryptedNestedMember(methodCall.Arguments[0], parameter, "Add()", methodCall);
        }
        // Get attribute name
        var attributeName = GetOperationAttributeName(propertyName, context, methodCall, nestedPath);
        
        // Get property metadata
        var propertyMetadata = nestedPath == null ? GetPropertyMetadata(propertyName, context) : null;
        
        // Get the value argument
        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        // and Arguments[1] is the actual first argument (the value to add)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"Add() method requires a value argument. " +
                $"For numeric properties: x.Count.Add(5). " +
                $"For set properties: x.Tags.Add(\"tag1\", \"tag2\").",
                "Add",
                methodCall);
        }
        
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        // DateTimeEnforcement.Strict: the raw value, before Format, WrapInList and ConvertToList
        value = CheckDateTimeKind(value, propertyMetadata, context);
        
        // Validate the value is appropriate for ADD operation
        if (value != null)
        {
            var valueType = value.GetType();
            var isNumeric = IsNumericType(valueType);
            var isSet = (valueType.IsGenericType && valueType.GetGenericTypeDefinition() == typeof(HashSet<>)) ||
                        valueType.IsArray;
            
            if (!isNumeric && !isSet)
            {
                throw new UnsupportedExpressionException(
                    $"Add() operation requires a numeric value or a set. " +
                    $"Found type: {valueType.Name}. " +
                    $"For numeric properties, use Add(number). For set properties, use Add(element1, element2, ...).",
                    "Add",
                    methodCall);
            }
        }
        
        // Apply format if specified (an [Encrypted] property applies it for the types that a Put applies it to, see AppliesFormat)
        if (AppliesFormat(propertyMetadata) && value != null)
        {
            value = ApplyFormat(value, propertyMetadata!.Format!, propertyName);
        }
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build ADD expression
        var expression = $"{attributeName} {valuePlaceholder}";
        
        return new Operation
        {
            Type = OperationType.Add,
            Expression = expression
        };
    }

    private Operation TranslateRemoveOperation(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[]? nestedPath = null)
    {
        // Validate property is not a key
        if (nestedPath == null)
        {
            ValidateNotKeyProperty(propertyName, context, methodCall);
        }
        
        // Get attribute name
        var attributeName = GetOperationAttributeName(propertyName, context, methodCall, nestedPath);
        
        // Build REMOVE expression (no value needed)
        return new Operation
        {
            Type = OperationType.Remove,
            Expression = attributeName
        };
    }

    private Operation TranslateDeleteOperation(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context,
        string[]? nestedPath = null)
    {
        if (nestedPath != null && methodCall.Arguments.Count > 0)
        {
            RejectEncryptedNestedMember(methodCall.Arguments[0], parameter, "Delete()", methodCall);
        }
        // Get attribute name
        var attributeName = GetOperationAttributeName(propertyName, context, methodCall, nestedPath);
        
        // Get property metadata
        var propertyMetadata = nestedPath == null ? GetPropertyMetadata(propertyName, context) : null;
        
        // Validate property type is a set
        if (propertyMetadata != null)
        {
            var propertyType = propertyMetadata.PropertyType;
            var isSet = propertyType.IsGenericType && 
                       propertyType.GetGenericTypeDefinition() == typeof(HashSet<>);
            
            if (!isSet)
            {
                throw new UnsupportedExpressionException(
                    $"Delete() operation is only supported on set properties (HashSet<T>). " +
                    $"Property '{propertyName}' (DynamoDB attribute: '{propertyMetadata.AttributeName}') has type '{propertyType.Name}'. " +
                    $"To remove an entire attribute, use Remove() instead.",
                    "Delete",
                    methodCall);
            }
        }
        
        // Get the elements to delete (arguments to Delete method)
        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        // and Arguments[1] is the actual first argument (the elements to delete)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"Delete() method requires at least one element to delete from the set. " +
                $"Example: x.Tags.Delete(\"tag1\", \"tag2\").",
                "Delete",
                methodCall);
        }
        
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        // DateTimeEnforcement.Strict: the raw value, before Format, WrapInList and ConvertToList
        value = CheckDateTimeKind(value, propertyMetadata, context);
        
        // Validate the value is a set or array
        if (value != null)
        {
            var valueType = value.GetType();
            var isSet = valueType.IsGenericType && valueType.GetGenericTypeDefinition() == typeof(HashSet<>);
            var isArray = valueType.IsArray;
            
            if (!isSet && !isArray)
            {
                throw new UnsupportedExpressionException(
                    $"Delete() operation requires a set of elements to delete. " +
                    $"Found type: {valueType.Name}.",
                    "Delete",
                    methodCall);
            }
        }
        
        // Apply format if specified (for set element types)
        // Note: Format strings are typically not used for set elements, but we support it for consistency
        if (propertyMetadata?.Format != null && value != null)
        {
            value = ApplyFormatToSetElements(value, propertyMetadata.Format, propertyName);
        }
        
        // Capture the value as a set
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build DELETE expression
        var expression = $"{attributeName} {valuePlaceholder}";
        
        return new Operation
        {
            Type = OperationType.Delete,
            Expression = expression
        };
    }

    private Operation TranslateIfNotExistsFunction(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        // Validate property is not a key
        ValidateNotKeyProperty(propertyName, context, methodCall);
        
        // Get attribute name
        var attributeName = GetAttributeName(propertyName, context, methodCall);
        
        // Get property metadata
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        
        // Get the default value argument
        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        // and Arguments[1] is the actual first argument (the default value)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"IfNotExists() method requires a default value argument. " +
                $"Example: x.ViewCount.IfNotExists(0) sets ViewCount to 0 if it doesn't exist.",
                "IfNotExists",
                methodCall);
        }
        
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        // DateTimeEnforcement.Strict: the raw value, before Format, WrapInList and ConvertToList
        value = CheckDateTimeKind(value, propertyMetadata, context);
        
        // The [TimeToLive] property is the Unix seconds of the UTC instant in an N, whatever Format and DateTimeKind it declares:
        // the mapper writes that, and the TTL sweeper ignores a text (issue #391). Any other property: the declared DateTimeKind
        // first, then the format, the order of a Put (issue #378).
        if (TimeToLiveValue.TryConvert(value, propertyMetadata, context.EntityMetadata, out var ttlSeconds))
        {
            value = ttlSeconds;
        }
        else
        {
            value = DeclaredDateTimeKind.Apply(value, propertyMetadata);

            // Apply format if specified (an [Encrypted] property applies it for the types that a Put applies it to, see AppliesFormat)
            if (AppliesFormat(propertyMetadata) && value != null)
            {
                value = ApplyFormat(value, propertyMetadata!.Format!, propertyName);
            }
        }
        
        // Capture the value (encryption will be marked in CaptureValue if needed)
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build SET expression with if_not_exists function
        var expression = $"{attributeName} = if_not_exists({attributeName}, {valuePlaceholder})";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    private Operation TranslateListAppendFunction(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        // Validate property is not a key
        ValidateNotKeyProperty(propertyName, context, methodCall);
        
        // Get attribute name
        var attributeName = GetAttributeName(propertyName, context, methodCall);
        
        // Get property metadata
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        
        // Validate property type is a list
        if (propertyMetadata != null)
        {
            var propertyType = propertyMetadata.PropertyType;
            var isList = propertyType.IsGenericType && 
                        propertyType.GetGenericTypeDefinition() == typeof(List<>);
            
            if (!isList)
            {
                throw new UnsupportedExpressionException(
                    $"ListAppend() operation is only supported on list properties (List<T>). " +
                    $"Property '{propertyName}' (DynamoDB attribute: '{propertyMetadata.AttributeName}') has type '{propertyType.Name}'.",
                    "ListAppend",
                    methodCall);
            }
        }
        
        // Get the elements to append
        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        // and Arguments[1] is the actual first argument (the elements to append)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"ListAppend() method requires at least one element to append. " +
                $"Example: x.History.ListAppend(\"event1\", \"event2\").",
                "ListAppend",
                methodCall);
        }
        
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        // DateTimeEnforcement.Strict: the raw value, before Format, WrapInList and ConvertToList
        value = CheckDateTimeKind(value, propertyMetadata, context);
        
        // For list operations, ensure the value is a List, not a set
        // Convert array to list if needed
        if (value is Array array)
        {
            var list = new List<object>();
            foreach (var item in array)
            {
                list.Add(item);
            }
            value = list;
        }
        
        // Apply format if specified (for list element types)
        // Note: Format strings are typically not used for list elements, but we support it for consistency
        if (propertyMetadata?.Format != null && value != null)
        {
            value = ApplyFormatToListElements(value, propertyMetadata.Format, propertyName);
        }
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build SET expression with list_append function
        var expression = $"{attributeName} = list_append({attributeName}, {valuePlaceholder})";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    private Operation TranslateListPrependFunction(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        // Validate property is not a key
        ValidateNotKeyProperty(propertyName, context, methodCall);
        
        // Get attribute name
        var attributeName = GetAttributeName(propertyName, context, methodCall);
        
        // Get property metadata
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        
        // Validate property type is a list
        if (propertyMetadata != null)
        {
            var propertyType = propertyMetadata.PropertyType;
            var isList = propertyType.IsGenericType && 
                        propertyType.GetGenericTypeDefinition() == typeof(List<>);
            
            if (!isList)
            {
                throw new UnsupportedExpressionException(
                    $"ListPrepend() operation is only supported on list properties (List<T>). " +
                    $"Property '{propertyName}' (DynamoDB attribute: '{propertyMetadata.AttributeName}') has type '{propertyType.Name}'.",
                    "ListPrepend",
                    methodCall);
            }
        }
        
        // Get the elements to prepend
        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        // and Arguments[1] is the actual first argument (the elements to prepend)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"ListPrepend() method requires at least one element to prepend. " +
                $"Example: x.History.ListPrepend(\"event1\", \"event2\").",
                "ListPrepend",
                methodCall);
        }
        
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        // DateTimeEnforcement.Strict: the raw value, before Format, WrapInList and ConvertToList
        value = CheckDateTimeKind(value, propertyMetadata, context);
        
        // For list operations, ensure the value is a List, not a set
        // Convert array to list if needed
        if (value is Array array)
        {
            var list = new List<object>();
            foreach (var item in array)
            {
                list.Add(item);
            }
            value = list;
        }
        
        // Apply format if specified (for list element types)
        // Note: Format strings are typically not used for list elements, but we support it for consistency
        if (propertyMetadata?.Format != null && value != null)
        {
            value = ApplyFormatToListElements(value, propertyMetadata.Format, propertyName);
        }
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build SET expression with list_append function (reversed order for prepend)
        var expression = $"{attributeName} = list_append({valuePlaceholder}, {attributeName})";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    /// <summary>
    /// Translates an Append method call on UpdateExpressionProperty&lt;List&lt;T&gt;&gt; to DynamoDB list_append.
    /// </summary>
    private Operation TranslateAppendFunction(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        // Validate property is not a key
        ValidateNotKeyProperty(propertyName, context, methodCall);
        
        // Get attribute name
        var attributeName = GetAttributeName(propertyName, context, methodCall);
        
        // Get property metadata
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        
        // Get the item to append
        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        // and Arguments[1] is the actual first argument (the item to append)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"Append() method requires an item to append. " +
                $"Example: x.Tags.Append(\"new-tag\").",
                "Append",
                methodCall);
        }
        
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        // DateTimeEnforcement.Strict: the raw value, before Format, WrapInList and ConvertToList
        value = CheckDateTimeKind(value, propertyMetadata, context);
        
        // Wrap single item in a list for list_append
        value = WrapInList(value);
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build SET expression with list_append function
        var expression = $"{attributeName} = list_append({attributeName}, {valuePlaceholder})";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    /// <summary>
    /// Translates a Prepend method call on UpdateExpressionProperty&lt;List&lt;T&gt;&gt; to DynamoDB list_append.
    /// </summary>
    private Operation TranslatePrependFunction(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        // Validate property is not a key
        ValidateNotKeyProperty(propertyName, context, methodCall);
        
        // Get attribute name
        var attributeName = GetAttributeName(propertyName, context, methodCall);
        
        // Get property metadata
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        
        // Get the item to prepend
        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        // and Arguments[1] is the actual first argument (the item to prepend)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"Prepend() method requires an item to prepend. " +
                $"Example: x.Tags.Prepend(\"priority-tag\").",
                "Prepend",
                methodCall);
        }
        
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        // DateTimeEnforcement.Strict: the raw value, before Format, WrapInList and ConvertToList
        value = CheckDateTimeKind(value, propertyMetadata, context);
        
        // Wrap single item in a list for list_append
        value = WrapInList(value);
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build SET expression with list_append function (reversed order for prepend)
        var expression = $"{attributeName} = list_append({valuePlaceholder}, {attributeName})";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    /// <summary>
    /// Translates an AppendRange method call on UpdateExpressionProperty&lt;List&lt;T&gt;&gt; to DynamoDB list_append.
    /// </summary>
    private Operation TranslateAppendRangeFunction(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        // Validate property is not a key
        ValidateNotKeyProperty(propertyName, context, methodCall);
        
        // Get attribute name
        var attributeName = GetAttributeName(propertyName, context, methodCall);
        
        // Get property metadata
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        
        // Get the items to append
        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        // and Arguments[1] is the actual first argument (the items to append)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"AppendRange() method requires items to append. " +
                $"Example: x.Tags.AppendRange(new[] {{ \"tag1\", \"tag2\" }}).",
                "AppendRange",
                methodCall);
        }
        
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        // DateTimeEnforcement.Strict: the raw value, before Format, WrapInList and ConvertToList
        value = CheckDateTimeKind(value, propertyMetadata, context);
        
        // Convert to list if needed
        value = ConvertToList(value);
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build SET expression with list_append function
        var expression = $"{attributeName} = list_append({attributeName}, {valuePlaceholder})";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    /// <summary>
    /// Translates a PrependRange method call on UpdateExpressionProperty&lt;List&lt;T&gt;&gt; to DynamoDB list_append.
    /// </summary>
    private Operation TranslatePrependRangeFunction(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        string propertyName,
        ExpressionContext context)
    {
        // Validate property is not a key
        ValidateNotKeyProperty(propertyName, context, methodCall);
        
        // Get attribute name
        var attributeName = GetAttributeName(propertyName, context, methodCall);
        
        // Get property metadata
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        
        // Get the items to prepend
        // For extension methods, Arguments[0] is the 'this' parameter (the property itself)
        // and Arguments[1] is the actual first argument (the items to prepend)
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"PrependRange() method requires items to prepend. " +
                $"Example: x.Tags.PrependRange(new[] {{ \"tag1\", \"tag2\" }}).",
                "PrependRange",
                methodCall);
        }
        
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        // DateTimeEnforcement.Strict: the raw value, before Format, WrapInList and ConvertToList
        value = CheckDateTimeKind(value, propertyMetadata, context);
        
        // Convert to list if needed
        value = ConvertToList(value);
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, propertyMetadata);
        
        // Build SET expression with list_append function (reversed order for prepend)
        var expression = $"{attributeName} = list_append({valuePlaceholder}, {attributeName})";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    /// <summary>
    /// Checks if a method call is a list operation extension method.
    /// </summary>
    /// <param name="methodCall">The method call expression to check.</param>
    /// <returns>True if the method is from UpdateExpressionPropertyExtensions or ListOperationExtensions.</returns>
    /// <remarks>
    /// <para>
    /// The first operation in a chain uses UpdateExpressionPropertyExtensions (on UpdateExpressionProperty&lt;List&lt;T&gt;&gt;).
    /// Subsequent chained operations use ListOperationExtensions (on List&lt;T&gt;, the return type).
    /// </para>
    /// </remarks>
    private static bool IsListOperationExtensionMethodOnList(MethodCallExpression methodCall)
    {
        var methodName = methodCall.Method.Name;
        if (methodName is not ("Append" or "Prepend" or "AppendRange" or "PrependRange" or "SetAt" or "RemoveAt"))
            return false;
        
        // Check if the method is from UpdateExpressionPropertyExtensions (first operation in chain)
        // or ListOperationExtensions (subsequent chained operations on List<T>)
        var declaringType = methodCall.Method.DeclaringType;
        return declaringType?.Name == nameof(UpdateExpressionPropertyExtensions) ||
               declaringType?.Name == nameof(ListOperationExtensions);
    }

    /// <summary>
    /// Checks if a method name is a list operation extension method.
    /// </summary>
    /// <param name="methodName">The method name to check.</param>
    /// <returns>True if the method is a list operation extension method.</returns>
    private static bool IsListOperationExtensionMethod(string methodName)
    {
        return methodName is "Append" or "Prepend" or "AppendRange" or "PrependRange" or "SetAt" or "RemoveAt";
    }

    /// <summary>
    /// Validates that a list operation is not chained with an incompatible operation.
    /// DynamoDB does not allow multiple operations on overlapping document paths in a single update expression.
    /// </summary>
    /// <param name="listExpression">The expression representing the list (Arguments[0] of the method call).</param>
    /// <param name="currentOperation">The name of the current operation being translated.</param>
    /// <param name="sourceExpression">The source expression for error reporting.</param>
    /// <exception cref="UnsupportedExpressionException">Thrown when overlapping operations are detected.</exception>
    /// <remarks>
    /// <para><strong>Allowed Chaining:</strong></para>
    /// <list type="bullet">
    /// <item><description>Multiple SetAt calls with different indices: x.Tags.SetAt(0, "a").SetAt(1, "b")</description></item>
    /// </list>
    /// <para><strong>Disallowed Chaining:</strong></para>
    /// <list type="bullet">
    /// <item><description>SetAt + Append/Prepend: overlapping paths (index access + whole list)</description></item>
    /// <item><description>SetAt + RemoveAt: overlapping paths (SET + REMOVE on same attribute)</description></item>
    /// <item><description>Append/Prepend + RemoveAt: overlapping paths</description></item>
    /// <item><description>Any combination that mixes index operations with whole-list operations</description></item>
    /// </list>
    /// </remarks>
    private static void ValidateNoOverlappingListOperations(
        Expression listExpression,
        string currentOperation,
        Expression sourceExpression)
    {
        // Check if the list expression is another list operation method call
        if (listExpression is not MethodCallExpression chainedCall)
            return;

        // Check if it's a list operation extension method (from either class)
        var declaringType = chainedCall.Method.DeclaringType;
        if (declaringType?.Name != nameof(ListOperationExtensions) &&
            declaringType?.Name != nameof(UpdateExpressionPropertyExtensions))
            return;

        var chainedMethodName = chainedCall.Method.Name;
        
        // SetAt can only be chained with other SetAt calls (handled separately in CollectChainedSetAtOperations)
        // All other combinations are disallowed
        
        // Determine the type of the current operation
        var isCurrentIndexOperation = currentOperation is "SetAt" or "RemoveAt";
        var isCurrentWholeListOperation = currentOperation is "Append" or "Prepend" or "AppendRange" or "PrependRange";
        
        // Determine the type of the chained operation
        var isChainedIndexOperation = chainedMethodName is "SetAt" or "RemoveAt";
        var isChainedWholeListOperation = chainedMethodName is "Append" or "Prepend" or "AppendRange" or "PrependRange";
        
        // SetAt chained with SetAt is allowed (handled by CollectChainedSetAtOperations)
        if (currentOperation == "SetAt" && chainedMethodName == "SetAt")
            return;
        
        // All other combinations are disallowed due to DynamoDB's overlapping document path restriction
        string errorMessage;
        
        if (isCurrentIndexOperation && isChainedWholeListOperation)
        {
            // e.g., x.Tags.Append("a").SetAt(0, "b") or x.Tags.Append("a").RemoveAt(0)
            errorMessage = $"Cannot chain {currentOperation}() with {chainedMethodName}() on the same list. " +
                           "DynamoDB does not allow multiple operations on overlapping document paths. " +
                           $"The {chainedMethodName}() operation modifies the entire list while {currentOperation}() targets a specific index. " +
                           "Use separate update operations instead.";
        }
        else if (isCurrentWholeListOperation && isChainedIndexOperation)
        {
            // e.g., x.Tags.SetAt(0, "a").Append("b") or x.Tags.RemoveAt(0).Append("b")
            errorMessage = $"Cannot chain {currentOperation}() with {chainedMethodName}() on the same list. " +
                           "DynamoDB does not allow multiple operations on overlapping document paths. " +
                           $"The {currentOperation}() operation modifies the entire list while {chainedMethodName}() targets a specific index. " +
                           "Use separate update operations instead.";
        }
        else if (isCurrentWholeListOperation && isChainedWholeListOperation)
        {
            // e.g., x.Tags.Append("a").Prepend("b")
            errorMessage = $"Cannot chain {currentOperation}() with {chainedMethodName}() on the same list. " +
                           "DynamoDB does not allow multiple operations on overlapping document paths. " +
                           "Both operations modify the entire list. " +
                           "Use separate update operations instead.";
        }
        else if (currentOperation == "RemoveAt" && chainedMethodName == "SetAt")
        {
            // e.g., x.Tags.SetAt(0, "a").RemoveAt(1)
            errorMessage = "Cannot chain RemoveAt() with SetAt() on the same list. " +
                           "DynamoDB does not allow SET and REMOVE operations on overlapping document paths. " +
                           "Use separate update operations instead.";
        }
        else if (currentOperation == "SetAt" && chainedMethodName == "RemoveAt")
        {
            // e.g., x.Tags.RemoveAt(0).SetAt(1, "a")
            errorMessage = "Cannot chain SetAt() with RemoveAt() on the same list. " +
                           "DynamoDB does not allow SET and REMOVE operations on overlapping document paths. " +
                           "Use separate update operations instead.";
        }
        else
        {
            // Generic fallback for any other combination
            errorMessage = $"Cannot chain {currentOperation}() with {chainedMethodName}() on the same list. " +
                           "DynamoDB does not allow multiple operations on overlapping document paths. " +
                           "Use separate update operations instead.";
        }
        
        throw new UnsupportedExpressionException(errorMessage, sourceExpression);
    }

    /// <summary>
    /// Translates a list operation extension method call (Append, Prepend, AppendRange, PrependRange).
    /// These methods are called on the list property itself, so we need to extract the path from Arguments[0].
    /// </summary>
    /// <param name="methodCall">The method call expression.</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="pathPrefix">The path prefix for nested properties.</param>
    /// <param name="propertyName">The property name (may be overridden by extracting from the method call).</param>
    /// <returns>An operation representing the list operation.</returns>
    /// <remarks>
    /// <para>
    /// List operation extension methods are called on the list property itself:
    /// </para>
    /// <list type="bullet">
    /// <item><description><c>x.Tags.Append("item")</c> - top-level list</description></item>
    /// <item><description><c>x.Metadata.Keywords.Append("sale")</c> - list in a nested map (the generated update expressions class of the entity types a map property as the update expressions class of the map type, so the member can be read)</description></item>
    /// </list>
    /// <para>
    /// For extension methods, Arguments[0] is the 'this' parameter (the list property)
    /// and Arguments[1] is the item(s) to append/prepend.
    /// </para>
    /// </remarks>
    private Operation TranslateListOperationExtensionMethod(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        ExpressionContext context,
        string[] pathPrefix,
        string propertyName)
    {
        var methodName = methodCall.Method.Name;
        
        // Handle SetAt and RemoveAt separately as they have different argument patterns
        if (methodName == "SetAt")
        {
            return TranslateSetAtOperation(methodCall, parameter, context, pathPrefix, propertyName);
        }
        
        if (methodName == "RemoveAt")
        {
            return TranslateRemoveAtOperation(methodCall, parameter, context, pathPrefix, propertyName);
        }
        
        // For extension methods, Arguments[0] is the 'this' parameter (the list property)
        // and Arguments[1] is the item(s) to append/prepend
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                $"{methodName}() method requires an item to {methodName.ToLowerInvariant()}. " +
                $"Example: x.Tags.{methodName}(\"item\").",
                methodName,
                methodCall);
        }
        
        // Extract the list property path from Arguments[0]
        var listExpression = methodCall.Arguments[0];
        
        // Validate no overlapping list operations (e.g., x.Tags.SetAt(0, "a").Append("b") is not allowed)
        ValidateNoOverlappingListOperations(listExpression, methodName, methodCall);
        
        RejectEncryptedNestedMember(listExpression, parameter, methodName + "()", methodCall);
        var (listPath, listPropertyName) = ExtractListPropertyPath(listExpression, parameter, context);
        
        // Combine the path prefix with the extracted path
        var fullPath = CombineListPath(pathPrefix, listPath, listPropertyName, propertyName, methodCall);
        
        // The value of these operations is captured without the property metadata, so it would not be encrypted
        if (fullPath.Length == 0)
        {
            RejectUnencryptedValueForEncryptedProperty(listPropertyName, context, methodCall, methodName);
        }
        
        // Get the attribute name with the full path
        var attributeName = GetAttributeNameWithPath(listPropertyName, context, fullPath, methodCall);
        
        // Get the value argument
        var valueArg = methodCall.Arguments[1];
        var value = EvaluateExpression(valueArg);
        
        // DateTimeEnforcement.Strict: the raw value, before the wrapping. The value is captured without metadata below, so the
        // metadata of a top-level list is looked up for the check only.
        if (fullPath.Length == 0)
        {
            value = CheckDateTimeKind(value, GetPropertyMetadata(listPropertyName, context), context);
        }
        
        // For single item methods (Append, Prepend), wrap the value in a list
        if (methodName is "Append" or "Prepend")
        {
            value = WrapInList(value);
        }
        else
        {
            // For range methods (AppendRange, PrependRange), convert to list if needed
            value = ConvertToList(value);
        }
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, null);
        
        // Build SET expression with list_append function
        // For Append/AppendRange: list_append(#attr, :val) - adds to end
        // For Prepend/PrependRange: list_append(:val, #attr) - adds to beginning
        string expression;
        if (methodName is "Append" or "AppendRange")
        {
            expression = $"{attributeName} = list_append({attributeName}, {valuePlaceholder})";
        }
        else // Prepend or PrependRange
        {
            expression = $"{attributeName} = list_append({valuePlaceholder}, {attributeName})";
        }
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    /// <summary>
    /// Translates a SetAt method call to a DynamoDB SET expression with list index.
    /// Supports chained SetAt calls: x.Tags.SetAt(0, "a").SetAt(1, "b")
    /// </summary>
    /// <param name="methodCall">The SetAt method call expression.</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="pathPrefix">The path prefix for nested properties.</param>
    /// <returns>An operation representing the SET expression(s).</returns>
    /// <remarks>
    /// <para>
    /// SetAt translates to: SET #attr[index] = :val
    /// </para>
    /// <para>
    /// For extension methods:
    /// - Arguments[0] is the 'this' parameter (the list property or another SetAt call)
    /// - Arguments[1] is the index
    /// - Arguments[2] is the value to set
    /// </para>
    /// <para>
    /// Chained SetAt calls are supported:
    /// x.Tags.SetAt(0, "a").SetAt(1, "b") generates: SET #tags[0] = :v0, #tags[1] = :v1
    /// </para>
    /// <para>
    /// Duplicate indices in a chain will throw UnsupportedExpressionException.
    /// </para>
    /// </remarks>
    private Operation TranslateSetAtOperation(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        ExpressionContext context,
        string[] pathPrefix,
        string propertyName)
    {
        // SetAt has 3 arguments: list (this), index, value
        if (methodCall.Arguments.Count < 3)
        {
            throw new UnsupportedExpressionException(
                "SetAt() method requires an index and a value. " +
                "Example: x.Tags.SetAt(0, \"updated\").",
                "SetAt",
                methodCall);
        }
        
        // Collect all SetAt operations from the chain
        var setAtOperations = CollectChainedSetAtOperations(methodCall, parameter, context);
        
        // Validate no duplicate indices
        var indices = setAtOperations.Select(op => op.Index).ToList();
        var duplicateIndices = indices.GroupBy(i => i).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicateIndices.Any())
        {
            throw new UnsupportedExpressionException(
                $"Chained SetAt operations cannot have duplicate indices. " +
                $"Duplicate index found: {duplicateIndices[0]}. " +
                "Each SetAt in a chain must target a different index.",
                methodCall);
        }
        
        // Get the list property path from the base of the chain
        var baseListExpression = setAtOperations[0].BaseListExpression;
        RejectEncryptedNestedMember(baseListExpression, parameter, "SetAt()", methodCall);
        var (listPath, listPropertyName) = ExtractListPropertyPath(baseListExpression, parameter, context);
        
        // Combine the path prefix with the extracted path
        var fullPath = CombineListPath(pathPrefix, listPath, listPropertyName, propertyName, methodCall);
        
        // The value of SetAt is captured without the property metadata, so it would not be encrypted
        if (fullPath.Length == 0)
        {
            RejectUnencryptedValueForEncryptedProperty(listPropertyName, context, methodCall, "SetAt");
        }
        
        // Get the attribute name with the full path
        var attributeName = GetAttributeNameWithPath(listPropertyName, context, fullPath, methodCall);
        
        // Build SET expressions for all operations in the chain
        var expressions = new List<string>();
        var setAtMetadata = fullPath.Length == 0 ? GetPropertyMetadata(listPropertyName, context) : null;
        foreach (var op in setAtOperations)
        {
            // DateTimeEnforcement.Strict: the raw value of each SetAt of the chain
            CheckDateTimeKind(op.Value, setAtMetadata, context);

            // Capture the value
            var valuePlaceholder = CaptureValue(op.Value, context, null);
            
            // Build SET expression: #attr[index] = :val
            expressions.Add($"{attributeName}[{op.Index}] = {valuePlaceholder}");
        }
        
        // Combine all expressions with comma separator
        var combinedExpression = string.Join(", ", expressions);
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = combinedExpression
        };
    }

    /// <summary>
    /// Represents a single SetAt operation in a chain.
    /// </summary>
    private class SetAtOperationInfo
    {
        public int Index { get; set; }
        public object? Value { get; set; }
        public Expression BaseListExpression { get; set; } = null!;
    }

    /// <summary>
    /// Collects all SetAt operations from a chained expression.
    /// Walks the chain from outermost to innermost, collecting index/value pairs.
    /// </summary>
    /// <param name="methodCall">The outermost SetAt method call.</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>A list of SetAt operations with the base list expression.</returns>
    private List<SetAtOperationInfo> CollectChainedSetAtOperations(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        ExpressionContext context)
    {
        var operations = new List<SetAtOperationInfo>();
        var current = methodCall;
        Expression? baseListExpression = null;
        
        while (current != null)
        {
            // Validate SetAt has correct number of arguments
            if (current.Arguments.Count < 3)
            {
                throw new UnsupportedExpressionException(
                    "SetAt() method requires an index and a value. " +
                    "Example: x.Tags.SetAt(0, \"updated\").",
                    "SetAt",
                    current);
            }
            
            // Get the index argument and evaluate it
            var indexArg = current.Arguments[1];
            var index = EvaluateIndexExpression(indexArg, parameter, current);
            
            // Validate index is non-negative
            ValidateListIndex(index, indexArg);
            
            // Get the value argument
            var valueArg = current.Arguments[2];
            var value = EvaluateExpression(valueArg);
            
            // Add this operation to the list
            operations.Add(new SetAtOperationInfo
            {
                Index = index,
                Value = value
            });
            
            // Check if Arguments[0] is another SetAt call (chained)
            var listExpression = current.Arguments[0];
            if (listExpression is MethodCallExpression chainedCall && 
                chainedCall.Method.Name == "SetAt" &&
                (chainedCall.Method.DeclaringType?.Name == nameof(ListOperationExtensions) ||
                 chainedCall.Method.DeclaringType?.Name == nameof(UpdateExpressionPropertyExtensions)))
            {
                // Continue walking the chain
                current = chainedCall;
            }
            else
            {
                // Validate no overlapping list operations before accepting as base expression
                // This catches cases like x.Tags.Append("a").SetAt(0, "b")
                ValidateNoOverlappingListOperations(listExpression, "SetAt", current);
                
                // This is the base list expression (e.g., x.Tags)
                baseListExpression = listExpression;
                current = null;
            }
        }
        
        // Set the base list expression on all operations
        foreach (var op in operations)
        {
            op.BaseListExpression = baseListExpression!;
        }
        
        // Reverse the list so operations are in the order they appear in the chain
        // (innermost first, which is the natural order for DynamoDB)
        operations.Reverse();
        
        return operations;
    }

    /// <summary>
    /// Translates a RemoveAt method call to a DynamoDB REMOVE expression with list index.
    /// </summary>
    /// <param name="methodCall">The RemoveAt method call expression.</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="pathPrefix">The path prefix for nested properties.</param>
    /// <returns>An operation representing the REMOVE expression.</returns>
    /// <remarks>
    /// <para>
    /// RemoveAt translates to: REMOVE #attr[index]
    /// </para>
    /// <para>
    /// For extension methods:
    /// - Arguments[0] is the 'this' parameter (the list property)
    /// - Arguments[1] is the index
    /// </para>
    /// </remarks>
    private Operation TranslateRemoveAtOperation(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        ExpressionContext context,
        string[] pathPrefix,
        string propertyName)
    {
        // RemoveAt has 2 arguments: list (this), index
        if (methodCall.Arguments.Count < 2)
        {
            throw new UnsupportedExpressionException(
                "RemoveAt() method requires an index. " +
                "Example: x.Tags.RemoveAt(2).",
                "RemoveAt",
                methodCall);
        }
        
        // Extract the list property path from Arguments[0]
        var listExpression = methodCall.Arguments[0];
        
        // Validate no overlapping list operations (e.g., x.Tags.SetAt(0, "a").RemoveAt(1) is not allowed)
        ValidateNoOverlappingListOperations(listExpression, "RemoveAt", methodCall);
        
        var (listPath, listPropertyName) = ExtractListPropertyPath(listExpression, parameter, context);
        
        // Combine the path prefix with the extracted path
        var fullPath = CombineListPath(pathPrefix, listPath, listPropertyName, propertyName, methodCall);
        
        // Get the attribute name with the full path
        var attributeName = GetAttributeNameWithPath(listPropertyName, context, fullPath, methodCall);
        
        // Get the index argument and evaluate it
        var indexArg = methodCall.Arguments[1];
        var index = EvaluateIndexExpression(indexArg, parameter, methodCall);
        
        // Validate index is non-negative
        ValidateListIndex(index, indexArg);
        
        // Build REMOVE expression: #attr[index]
        var expression = $"{attributeName}[{index}]";
        
        return new Operation
        {
            Type = OperationType.Remove,
            Expression = expression
        };
    }

    /// <summary>
    /// Evaluates an index expression to get the integer value.
    /// Supports constants, variables, property access, and method calls.
    /// Throws if the expression references the entity parameter.
    /// </summary>
    /// <param name="indexExpr">The index expression to evaluate.</param>
    /// <param name="entityParameter">The entity parameter to check for references.</param>
    /// <param name="sourceExpression">The source expression for error reporting.</param>
    /// <returns>The evaluated integer index value.</returns>
    private int EvaluateIndexExpression(Expression indexExpr, ParameterExpression entityParameter, Expression sourceExpression)
    {
        // Fast path: constant expression
        if (indexExpr is ConstantExpression constant && constant.Value is int constIndex)
        {
            return constIndex;
        }
        
        // Check if expression references entity parameter
        if (ReferencesEntityParameter(indexExpr, entityParameter))
        {
            throw new UnsupportedExpressionException(
                "List index cannot reference the entity parameter. " +
                "Use a local variable, property, or method call that doesn't depend on the entity. " +
                "Example: int idx = GetIndex(); .Set(x => x.Tags.SetAt(idx, \"value\"))",
                sourceExpression);
        }
        
        // Evaluate the expression
        try
        {
            var lambda = Expression.Lambda<Func<int>>(indexExpr);
            var compiled = lambda.Compile();
            return compiled();
        }
        catch (Exception ex)
        {
            throw new UnsupportedExpressionException(
                $"Failed to evaluate list index expression: {ex.Message}. " +
                "Ensure the index is a constant, variable, property, or method call that can be evaluated at translation time.",
                sourceExpression);
        }
    }

    /// <summary>
    /// Validates that a list index is non-negative.
    /// </summary>
    /// <param name="index">The index value to validate.</param>
    /// <param name="sourceExpr">The source expression for error reporting.</param>
    private void ValidateListIndex(int index, Expression sourceExpr)
    {
        if (index < 0)
        {
            // No actual value: the BCL appends "Actual value was <n>." for it with the current culture
            throw new ArgumentOutOfRangeException(
                "index",
                $"List index must be non-negative. Got: {index.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }
    }

    /// <summary>
    /// Combines the path of a nested update model with the path that a list operation reads.
    /// </summary>
    /// <remarks>
    /// <para>Outside a nested update model (<paramref name="pathPrefix"/> is empty) the list expression carries the whole path:
    /// <c>x.Tags</c> or <c>x.Meta.Keywords</c>.</para>
    /// <para>Inside one (<c>Meta = new MetaUpdateModel { Keywords = x.Meta.Keywords.Append("a") }</c>) the expression already
    /// carries the whole path, and it must be the member that is assigned. A list expression of a single member
    /// (<c>Keywords = x.Tags.Append("a")</c>) is the form that compiled before nested members could be read: it is
    /// read as a member of the assigned map, as it always was.</para>
    /// </remarks>
    private static string[] CombineListPath(
        string[] pathPrefix,
        string[] listPath,
        string listPropertyName,
        string assignedPropertyName,
        Expression source)
    {
        if (pathPrefix.Length == 0)
        {
            return listPath;
        }
        if (listPath.Length == 0)
        {
            return pathPrefix;
        }
        var assignedPath = pathPrefix.Append(assignedPropertyName).ToArray();
        var readPath = listPath.Append(listPropertyName).ToArray();
        if (!readPath.SequenceEqual(assignedPath))
        {
            throw new UnsupportedExpressionException(
                $"A nested update must read the member that it assigns. Assigned member: '{string.Join(".", assignedPath)}'. " +
                $"Member read: '{string.Join(".", readPath)}'. " +
                $"Example: Meta = new MetaUpdateModel {{ Keywords = x.Meta.Keywords.Append(\"a\") }}.",
                source);
        }
        return listPath;
    }

    /// <summary>
    /// Extracts the property path from a list expression.
    /// </summary>
    /// <param name="expression">The expression representing the list property.</param>
    /// <param name="parameter">The update expressions parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>A tuple containing the path segments and the final property name.</returns>
    private (string[] Path, string PropertyName) ExtractListPropertyPath(
        Expression expression,
        ParameterExpression parameter,
        ExpressionContext context)
    {
        var pathSegments = new List<string>();
        var current = expression;
        
        // Walk up the expression tree to collect all member accesses
        while (current is MemberExpression memberExpr)
        {
            pathSegments.Insert(0, memberExpr.Member.Name);
            current = memberExpr.Expression;
        }
        
        // The last segment is the property name, the rest are the path
        if (pathSegments.Count == 0)
        {
            throw new UnsupportedExpressionException(
                "Could not extract property path from list expression. " +
                "Expected a member access expression (e.g., x.Tags or x.Metadata.Keywords).",
                expression);
        }
        
        var propertyName = pathSegments[^1];
        var path = pathSegments.Take(pathSegments.Count - 1).ToArray();
        
        return (path, propertyName);
    }

    /// <summary>
    /// Wraps a single value in a list for list_append operations.
    /// </summary>
    /// <param name="value">The value to wrap.</param>
    /// <returns>A list containing the single value.</returns>
    private static object? WrapInList(object? value)
    {
        if (value == null)
            return new List<object?> { null };
        
        var list = new List<object> { value };
        return list;
    }

    /// <summary>
    /// Converts a value to a list for list_append operations.
    /// </summary>
    /// <param name="value">The value to convert (array or enumerable).</param>
    /// <returns>A list containing the values.</returns>
    private static object? ConvertToList(object? value)
    {
        if (value == null)
            return new List<object?>();
        
        if (value is Array array)
        {
            var list = new List<object>();
            foreach (var item in array)
            {
                list.Add(item);
            }
            return list;
        }
        
        // If it's already a list or enumerable, convert to List<object>
        if (value is System.Collections.IEnumerable enumerable && value is not string)
        {
            var list = new List<object>();
            foreach (var item in enumerable)
            {
                list.Add(item);
            }
            return list;
        }
        
        // If it's a single value, wrap it in a list
        return new List<object> { value };
    }

    private Operation TranslateSetDynamicFieldOperation(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        ExpressionContext context)
    {
        // SetDynamicField can be called as:
        // - Instance method: x.DynamicFields.SetDynamicField(fieldName, value) - Arguments has 2 elements
        // - Extension method: SetDynamicField(accessor, fieldName, value) - Arguments has 3 elements
        
        Expression fieldNameArg;
        Expression valueArg;
        
        if (methodCall.Object != null)
        {
            // Instance method call: x.DynamicFields.SetDynamicField(fieldName, value)
            if (methodCall.Arguments.Count < 2)
            {
                throw new UnsupportedExpressionException(
                    $"SetDynamicField() method requires a field name and value. " +
                    $"Example: x.DynamicFields.SetDynamicField(\"customField\", value).",
                    "SetDynamicField",
                    methodCall);
            }
            fieldNameArg = methodCall.Arguments[0];
            valueArg = methodCall.Arguments[1];
        }
        else
        {
            // Extension method call: SetDynamicField(accessor, fieldName, value)
            if (methodCall.Arguments.Count < 3)
            {
                throw new UnsupportedExpressionException(
                    $"SetDynamicField() method requires a field name and value. " +
                    $"Example: x.DynamicFields.SetDynamicField(\"customField\", value).",
                    "SetDynamicField",
                    methodCall);
            }
            fieldNameArg = methodCall.Arguments[1];
            valueArg = methodCall.Arguments[2];
        }
        
        var fieldName = EvaluateExpression(fieldNameArg) as string;
        
        if (string.IsNullOrEmpty(fieldName))
        {
            throw new UnsupportedExpressionException(
                $"SetDynamicField() requires a non-empty field name. " +
                $"Example: x.DynamicFields.SetDynamicField(\"customField\", value).",
                "SetDynamicField",
                methodCall);
        }
        
        RejectBlindIndexDynamicFieldName(fieldName, context);
        var value = EvaluateExpression(valueArg);
        
        // Generate attribute name placeholder for the dynamic field
        var attributeNamePlaceholder = GetDynamicFieldAttributeName(fieldName, context);
        
        // Capture the value
        var valuePlaceholder = CaptureValue(value, context, null);
        
        // Build SET expression
        var expression = $"{attributeNamePlaceholder} = {valuePlaceholder}";
        
        return new Operation
        {
            Type = OperationType.Set,
            Expression = expression
        };
    }

    private Operation TranslateRemoveDynamicFieldOperation(
        MethodCallExpression methodCall,
        ParameterExpression parameter,
        ExpressionContext context)
    {
        // RemoveDynamicField can be called as:
        // - Instance method: x.DynamicFields.RemoveDynamicField(fieldName) - Arguments has 1 element
        // - Extension method: RemoveDynamicField(accessor, fieldName) - Arguments has 2 elements
        
        Expression fieldNameArg;
        
        if (methodCall.Object != null)
        {
            // Instance method call: x.DynamicFields.RemoveDynamicField(fieldName)
            if (methodCall.Arguments.Count < 1)
            {
                throw new UnsupportedExpressionException(
                    $"RemoveDynamicField() method requires a field name. " +
                    $"Example: x.DynamicFields.RemoveDynamicField(\"customField\").",
                    "RemoveDynamicField",
                    methodCall);
            }
            fieldNameArg = methodCall.Arguments[0];
        }
        else
        {
            // Extension method call: RemoveDynamicField(accessor, fieldName)
            if (methodCall.Arguments.Count < 2)
            {
                throw new UnsupportedExpressionException(
                    $"RemoveDynamicField() method requires a field name. " +
                    $"Example: x.DynamicFields.RemoveDynamicField(\"customField\").",
                    "RemoveDynamicField",
                    methodCall);
            }
            fieldNameArg = methodCall.Arguments[1];
        }
        
        var fieldName = EvaluateExpression(fieldNameArg) as string;
        
        if (string.IsNullOrEmpty(fieldName))
        {
            throw new UnsupportedExpressionException(
                $"RemoveDynamicField() requires a non-empty field name. " +
                $"Example: x.DynamicFields.RemoveDynamicField(\"customField\").",
                "RemoveDynamicField",
                methodCall);
        }
        
        RejectBlindIndexDynamicFieldName(fieldName, context);

        // Generate attribute name placeholder for the dynamic field
        var attributeNamePlaceholder = GetDynamicFieldAttributeName(fieldName, context);
        
        // Build REMOVE expression (no value needed)
        return new Operation
        {
            Type = OperationType.Remove,
            Expression = attributeNamePlaceholder
        };
    }

    /// <summary>
    /// Gets or creates an attribute name placeholder for a dynamic field.
    /// Dynamic fields use the #dynField prefix to distinguish them from mapped properties.
    /// </summary>
    private string GetDynamicFieldAttributeName(string fieldName, ExpressionContext context)
    {
        // Generate attribute name placeholder for dynamic field
        var count = context.AttributeNames.AttributeNames.Count;
        var attributeNamePlaceholder = count < 10 
            ? string.Concat("#dynField", count.ToString()) 
            : $"#dynField{count}";
        
        context.AttributeNames.WithAttribute(attributeNamePlaceholder, fieldName);
        return attributeNamePlaceholder;
    }

    /// <summary>
    /// Translates a DynamicFields property assignment to SET and REMOVE operations.
    /// </summary>
    /// <param name="valueExpression">The expression representing the DynamicFieldCollection value.</param>
    /// <param name="context">The expression context for parameter and attribute name tracking.</param>
    /// <returns>A list of operations (SET for each field, REMOVE for each removed field).</returns>
    /// <remarks>
    /// <para>
    /// When a DynamicFields property is assigned a DynamicFieldCollection in an update model expression,
    /// this method generates:
    /// </para>
    /// <list type="bullet">
    /// <item><description>SET clauses for each field in the collection</description></item>
    /// <item><description>REMOVE clauses for each field in the RemovedFields set</description></item>
    /// </list>
    /// <para>
    /// If the DynamicFieldCollection is null, no operations are generated.
    /// </para>
    /// </remarks>
    private List<Operation> TranslateDynamicFieldsAssignment(
        Expression valueExpression,
        ExpressionContext context)
    {
        var operations = new List<Operation>();
        
        // Evaluate the expression to get the DynamicFieldCollection
        var value = EvaluateExpression(valueExpression);
        
        // If null, skip processing (no dynamic field changes)
        if (value == null)
        {
            return operations;
        }
        
        // Verify the value is a DynamicFieldCollection
        if (value is not DynamicFieldCollection collection)
        {
            throw new UnsupportedExpressionException(
                $"DynamicFields property must be assigned a DynamicFieldCollection or null. " +
                $"Found type: {value.GetType().Name}.",
                valueExpression);
        }
        
        // W26: every name is checked before the first value is captured
        foreach (var name in collection.FieldNames)
        {
            RejectBlindIndexDynamicFieldName(name, context);
        }
        foreach (var name in collection.RemovedFields)
        {
            RejectBlindIndexDynamicFieldName(name, context);
        }

        // Generate SET clauses for each field in the collection
        foreach (var kvp in collection)
        {
            var fieldName = kvp.Key;
            var attributeValue = kvp.Value;
            
            // Generate attribute name placeholder for the dynamic field
            var attributeNamePlaceholder = GetDynamicFieldAttributeName(fieldName, context);
            
            // Generate value placeholder and add to context
            var valuePlaceholder = context.ParameterGenerator.GenerateParameterName();
            context.AttributeValues.AttributeValues.Add(valuePlaceholder, attributeValue);
            
            // Build SET expression
            operations.Add(new Operation
            {
                Type = OperationType.Set,
                Expression = $"{attributeNamePlaceholder} = {valuePlaceholder}"
            });
        }
        
        // Generate REMOVE clauses for each field in RemovedFields
        foreach (var removedFieldName in collection.RemovedFields)
        {
            // Generate attribute name placeholder for the removed field
            var attributeNamePlaceholder = GetDynamicFieldAttributeName(removedFieldName, context);
            
            // Build REMOVE expression
            operations.Add(new Operation
            {
                Type = OperationType.Remove,
                Expression = attributeNamePlaceholder
            });
        }
        
        return operations;
    }

    // Helper methods

    private void ValidateNotKeyProperty(string propertyName, ExpressionContext context, Expression expression)
    {
        if (context.EntityMetadata == null)
            return;

        var propertyMetadata = context.EntityMetadata.Properties
            .FirstOrDefault(p => p.PropertyName == propertyName);

        if (propertyMetadata != null && (propertyMetadata.IsPartitionKey || propertyMetadata.IsSortKey))
        {
            var keyType = propertyMetadata.IsPartitionKey ? "partition key" : "sort key";
            throw new InvalidUpdateOperationException(
                $"Cannot update key property '{propertyName}'. " +
                $"The {keyType} property (DynamoDB attribute: '{propertyMetadata.AttributeName}') cannot be modified in update operations. " +
                $"Key properties are immutable after item creation. To change a key value, delete the old item and create a new one with the new key.",
                propertyName,
                expression);
        }
    }

    /// <summary>
    /// Validates and processes computed field assignments after all bindings have been collected.
    /// Checks FDDB072 (partial assignment) and FDDB073 (mixed assignment), then recomputes
    /// the concatenated value and generates a SET expression for the computed field.
    /// Each computed field is validated independently (Req 5.5).
    /// </summary>
    /// <param name="pendingComputedAssignments">Dictionary of source property names to their evaluated values.</param>
    /// <param name="directlyAssignedProperties">Set of property names that were assigned in the normal SET/ADD/REMOVE/DELETE flow.</param>
    /// <param name="context">The expression context containing entity metadata.</param>
    /// <param name="setOperations">The list of SET operations to append the recomputed value to.</param>
    private void ValidateAndProcessComputedFields(
        Dictionary<string, object?> pendingComputedAssignments,
        HashSet<string> directlyAssignedProperties,
        ExpressionContext context,
        List<string> setOperations)
    {
        var computedProperties = context.EntityMetadata!.Properties
            .Where(p => p.ComputedField != null)
            .ToList();

        foreach (var computedProp in computedProperties)
        {
            var cf = computedProp.ComputedField!;
            var computedFieldName = computedProp.PropertyName;

            // Gather which source properties have been assigned
            var assignedSources = new Dictionary<string, object?>();

            // Check direct source properties (those with ComputedFieldTargets pointing to this field)
            foreach (var sourceName in cf.SourceProperties)
            {
                if (pendingComputedAssignments.ContainsKey(sourceName))
                {
                    assignedSources[sourceName] = pendingComputedAssignments[sourceName];
                }
            }

            // Also check extracted properties targeting this computed field
            var extractedProps = context.EntityMetadata.Properties
                .Where(p => p.ExtractedField?.SourceProperty == computedFieldName);
            foreach (var extracted in extractedProps)
            {
                if (pendingComputedAssignments.ContainsKey(extracted.PropertyName))
                {
                    // Map extracted property to its corresponding source property by index
                    var sourceIndex = extracted.ExtractedField!.Index;
                    if (sourceIndex < cf.SourceProperties.Length)
                    {
                        var sourceName = cf.SourceProperties[sourceIndex];
                        assignedSources[sourceName] = pendingComputedAssignments[extracted.PropertyName];
                    }
                }
            }

            bool directlyAssigned = directlyAssignedProperties.Contains(computedFieldName);
            bool anySourceAssigned = assignedSources.Count > 0;

            // FDDB073: Mixed direct + source assignment
            if (directlyAssigned && anySourceAssigned)
            {
                ComputedFieldDiagnostics.ThrowMixedAssignment(computedFieldName);
            }

            if (anySourceAssigned)
            {
                // FDDB072: Partial source assignment
                var missingSources = cf.SourceProperties
                    .Where(s => !assignedSources.ContainsKey(s))
                    .ToList();
                if (missingSources.Count > 0)
                {
                    ComputedFieldDiagnostics.ThrowPartialSourceAssignment(computedFieldName, missingSources);
                }

                // Recompute the computed field value using string.Format.
                //
                // Format specifiers (e.g., {0:yyyy-MM-dd}) require typed values so that
                // string.Format can call IFormattable.ToString(format, provider) on them.
                // If we called .ToString() first, the format specifier would have nothing
                // to work with — "2024-03-15" can't be re-formatted to "03/15/2024".
                //
                // When no format specifiers are present ({0}#{1}), we preserve the legacy
                // behavior of pre-stringifying values for backwards compatibility.
                object[] parts;
                string recomputedValue;

                if (FormatSpecifierHelper.HasAnyFormatSpecifier(cf.Format))
                {
                    // At least one placeholder has a format specifier (e.g., {0:D4}).
                    // Keep all values as their original types (DateOnly, int, enum, etc.)
                    // so string.Format can apply the specifier via IFormattable.
                    // InvariantCulture ensures consistent output regardless of machine locale.
                    // A TimeSpan placeholder without its own specifier is written as its tick count,
                    // the same form Keys.Pk/Keys.Sk and the entity mapper use.
                    // A component without its own specifier is written as the key text the mapper writes
                    // (KeyTextHelper), so that this update and a Put write the same text.
                    parts = cf.SourceProperties
                        .Select((s, i) => FormatSpecifierHelper.HasFormatSpecifierForIndex(cf.Format, i)
                            ? assignedSources[s] ?? (object)string.Empty
                            : KeyTextHelper.ToKeyText(assignedSources[s]))
                        .ToArray();
                    recomputedValue = string.Format(
                        CultureInfo.InvariantCulture, cf.Format, parts);
                }
                else
                {
                    // No format specifiers — simple placeholders like {0}#{1}.
                    // Convert values to the key text the mapper writes (KeyTextHelper).
                    parts = cf.SourceProperties
                        .Select(s => (object)KeyTextHelper.ToKeyText(assignedSources[s]))
                        .ToArray();
                    recomputedValue = string.Format(CultureInfo.InvariantCulture, cf.Format, parts);
                }

                // Generate SET for the computed field's DynamoDB attribute
                var attributeName = GetAttributeName(computedFieldName, context);
                var paramName = CaptureValue(recomputedValue, context, computedProp);
                setOperations.Add($"{attributeName} = {paramName}");

                // Also generate SET for source properties that have their own DynamoDB attribute.
                // A source property with a non-empty AttributeName has an independent column in DynamoDB
                // and must be updated alongside the computed field.
                foreach (var sourceName in cf.SourceProperties)
                {
                    var sourcePropertyMetadata = context.EntityMetadata.Properties
                        .FirstOrDefault(p => p.PropertyName == sourceName);
                    if (sourcePropertyMetadata != null &&
                        !string.IsNullOrEmpty(sourcePropertyMetadata.AttributeName))
                    {
                        var sourceAttrName = GetAttributeName(sourceName, context);
                        var sourceValue = assignedSources[sourceName];
                        var sourceParamName = CaptureValue(PrepareDateTimeColumnValue(sourceValue, sourcePropertyMetadata), context, sourcePropertyMetadata);
                        setOperations.Add($"{sourceAttrName} = {sourceParamName}");
                    }
                }

                // Also generate SET for extracted properties that have their own DynamoDB attribute
                // and were assigned (they map to a source property by index but may have their own column)
                foreach (var extracted in extractedProps)
                {
                    if (pendingComputedAssignments.ContainsKey(extracted.PropertyName) &&
                        !string.IsNullOrEmpty(extracted.AttributeName))
                    {
                        var extractedAttrName = GetAttributeName(extracted.PropertyName, context);
                        var extractedValue = pendingComputedAssignments[extracted.PropertyName];
                        var extractedParamName = CaptureValue(PrepareDateTimeColumnValue(extractedValue, extracted), context, extracted);
                        setOperations.Add($"{extractedAttrName} = {extractedParamName}");
                    }
                }
            }
        }
    }

    /// <summary>
    /// The value that is written to the column of a source property of a computed key when the update recomputes the key:
    /// a <see cref="DateTime"/> is converted to the declared kind and then formatted, as a Put writes the column (issue #378).
    /// The key text is built from the unconverted value, as the mapper builds it. The column of an <c>[Encrypted]</c> source of any type
    /// that applies a <c>Format</c> before encryption (see <see cref="AppliesFormat"/>) is written as the text of that <c>Format</c>, as a
    /// Put writes it (issue #425). Any other value is returned as it is (a column that is not encrypted keeps the behavior it had).
    /// </summary>
    private object? PrepareDateTimeColumnValue(object? value, PropertyMetadata metadata)
    {
        if (value is not DateTime)
        {
            return value != null && metadata.IsEncrypted && AppliesFormat(metadata)
                ? ApplyFormat(value, metadata.Format!, metadata.PropertyName)
                : value;
        }

        value = DeclaredDateTimeKind.Apply(value, metadata);
        // An [Encrypted] column is written as a Put writes it: the text of its Format for a type that applies one (issue #425, see AppliesFormat)
        return AppliesFormat(metadata) ? ApplyFormat(value!, metadata.Format!, metadata.PropertyName) : value;
    }

    /// <summary>
    /// Throws when <paramref name="path"/> (the C# property names from the entity down to the assigned member) ends at an
    /// <c>[Encrypted]</c> member of a nested map. The request builder encrypts the parameters that the metadata of a top-level
    /// property marks, and the nested mapper of such a type has no sync form, so a Put cannot write the member either: the value
    /// would be stored in clear text (issue #392). Called with a non-null value only, before the value is captured, so a rejected
    /// lambda leaves nothing behind. The exception names the path, never the value, and carries no expression (the expression
    /// can hold the value as a literal).
    /// </summary>
    private static void RejectValueForEncryptedNestedMember(string[] path, ExpressionContext context)
    {
        if (NestedPropertyMetadata.Resolve(context.EntityMetadata, path) is not { IsEncrypted: true })
        {
            return;
        }
        throw new UnsupportedExpressionException(
            $"Member '{string.Join(".", path)}' of a nested map is marked [Encrypted], so a value cannot be assigned to it in an update expression. " +
            "The value would be stored in DynamoDB unencrypted, because only the [Encrypted] properties of the entity are encrypted by an update, " +
            "and a Put cannot write an [Encrypted] member of a nested map either. " +
            "Store the sensitive value in an [Encrypted] property of the entity (or in one encrypted string such as serialized JSON), " +
            "or remove the attribute with Remove().",
            ExpressionType.MemberInit);
    }
    /// <summary>
    /// The metadata that a value assigned to a nested property is converted with (declared kind, format, sensitivity), or null
    /// when the generated nested metadata does not describe the path. An <c>[Encrypted]</c> nested member gets none: only a null
    /// value reaches the capture for such a member (<see cref="RejectValueForEncryptedNestedMember"/> rejects every other value).
    /// </summary>
    private static PropertyMetadata? GetNestedValueMetadata(string[] path, ExpressionContext context)
    {
        var metadata = NestedPropertyMetadata.Resolve(context.EntityMetadata, path);
        return metadata is { IsEncrypted: true } ? null : metadata;
    }

    private PropertyMetadata? GetPropertyMetadata(string propertyName, ExpressionContext context)
    {
        if (context.EntityMetadata == null)
            return null;

        var propertyMetadata = context.EntityMetadata.Properties
            .FirstOrDefault(p => p.PropertyName == propertyName);

        return propertyMetadata;
    }

    private PropertyMetadata GetRequiredPropertyMetadata(string propertyName, ExpressionContext context, Expression expression)
    {
        if (context.EntityMetadata == null)
        {
            throw new InvalidOperationException(
                $"Entity metadata is required for expression-based update operations but was not provided. " +
                $"Ensure the entity type is properly configured with metadata.");
        }

        var propertyMetadata = context.EntityMetadata.Properties
            .FirstOrDefault(p => p.PropertyName == propertyName);

        if (propertyMetadata == null)
        {
            throw new UnmappedPropertyException(
                propertyName,
                typeof(object), // We don't have entity type in metadata
                expression);
        }

        return propertyMetadata;
    }

    private string GetAttributeName(string propertyName, ExpressionContext context, Expression? expression = null)
    {
        var attributeName = propertyName;

        // Use DynamoDB attribute name from metadata if available
        if (context.EntityMetadata != null)
        {
            var propertyMetadata = context.EntityMetadata.Properties
                .FirstOrDefault(p => p.PropertyName == propertyName);

            if (propertyMetadata == null)
            {
                throw new UnmappedPropertyException(
                    propertyName,
                    typeof(object), // We don't have entity type in metadata
                    expression);
            }

            attributeName = propertyMetadata.AttributeName;
        }

        return CreateNamePlaceholder(attributeName, context);
    }

    /// <summary>Registers a new placeholder (<c>#attrN</c>) for a DynamoDB attribute name and returns it.</summary>
    private string CreateNamePlaceholder(string attributeName, ExpressionContext context)
    {
        var count = context.AttributeNames.AttributeNames.Count;
        var attributeNamePlaceholder = count < 10 
            ? string.Concat("#attr", count.ToString()) 
            : $"#attr{count}";
        
        context.AttributeNames.WithAttribute(attributeNamePlaceholder, attributeName);
        return attributeNamePlaceholder;
    }

    /// <summary>
    /// Gets the attribute name with path support for nested properties.
    /// </summary>
    /// <param name="propertyName">The property name.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="pathPrefix">The path prefix for nested properties.</param>
    /// <param name="expression">The expression for error reporting.</param>
    /// <returns>The DynamoDB document path (e.g., "#address.#city").</returns>
    private string GetAttributeNameWithPath(string propertyName, ExpressionContext context, string[] pathPrefix, Expression? expression = null)
    {
        // If no path prefix, use the simple version
        if (pathPrefix.Length == 0)
        {
            return GetAttributeName(propertyName, context, expression);
        }

        // Build document path using DocumentPathBuilder
        var pathBuilder = new DocumentPathBuilder(context.AttributeNames);

        // The attribute name of each segment comes from the generated nested metadata, the name that the mapper of the nested
        // type writes (issue #382). A segment that the metadata does not resolve keeps the fallback below.
        var fullPath = pathPrefix.Append(propertyName).ToArray();
        var resolvedNames = NestedPropertyMetadata.ResolveAttributeNames(context.EntityMetadata, fullPath);
        for (var i = 0; i < fullPath.Length; i++)
        {
            // Without nested metadata the property name is the attribute name with a lower-case first letter (camelCase convention)
            var attributeName = resolvedNames[i] ?? GetNestedAttributeName(fullPath[i], context);
            pathBuilder.AddProperty(fullPath[i], attributeName);
        }
        
        return pathBuilder.Build();
    }

    /// <summary>
    /// Gets the DynamoDB attribute name for a nested property.
    /// </summary>
    /// <param name="propertyName">The property name.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>The DynamoDB attribute name.</returns>
    /// <remarks>
    /// For nested properties, we first check if the property exists in the entity metadata
    /// (for the root property). If not found, we convert the property name to lowercase
    /// following DynamoDB naming conventions.
    /// </remarks>
    private string GetNestedAttributeName(string propertyName, ExpressionContext context)
    {
        // First, check if this property exists in entity metadata (for root properties)
        if (context.EntityMetadata != null)
        {
            var propertyMetadata = context.EntityMetadata.Properties
                .FirstOrDefault(p => p.PropertyName == propertyName);
            
            if (propertyMetadata != null)
            {
                return propertyMetadata.AttributeName;
            }
        }
        
        // For nested properties without metadata, convert to lowercase (camelCase convention)
        // This matches the typical DynamoDB attribute naming convention
        if (string.IsNullOrEmpty(propertyName))
            return propertyName;
        
        // Convert first character to lowercase
        return char.ToLowerInvariant(propertyName[0]) + propertyName.Substring(1);
    }

    private bool IsUpdateExpressionPropertyAccess(Expression expression, ParameterExpression parameter)
    {
        // Check if this is a member access on the parameter (x.PropertyName)
        if (expression is not MemberExpression member)
            return false;

        return member.Expression == parameter;
    }

    private bool IsNumericType(Type type)
    {
        // Handle nullable types
        var underlyingType = Nullable.GetUnderlyingType(type) ?? type;
        
        return underlyingType == typeof(byte) ||
               underlyingType == typeof(sbyte) ||
               underlyingType == typeof(short) ||
               underlyingType == typeof(ushort) ||
               underlyingType == typeof(int) ||
               underlyingType == typeof(uint) ||
               underlyingType == typeof(long) ||
               underlyingType == typeof(ulong) ||
               underlyingType == typeof(float) ||
               underlyingType == typeof(double) ||
               underlyingType == typeof(decimal);
    }

    /// <summary>
    /// Throws when a value would be sent to DynamoDB unencrypted to an <c>[Encrypted]</c> top-level property.
    /// The list operations Append, Prepend, AppendRange, PrependRange and SetAt capture their value without the
    /// property metadata, so the request builder would not encrypt it. The other operations pass the metadata
    /// and mark their value for encryption.
    /// </summary>
    private void RejectUnencryptedValueForEncryptedProperty(string propertyName, ExpressionContext context, Expression expression, string operation)
    {
        var propertyMetadata = GetPropertyMetadata(propertyName, context);
        if (propertyMetadata != null && IsEncryptedProperty(propertyMetadata))
        {
            throw new UnsupportedExpressionException(
                $"Property '{propertyName}' (DynamoDB attribute: '{propertyMetadata.AttributeName}') is marked [Encrypted], so {operation}() " +
                "cannot be used on it in an update expression. The value would be sent to DynamoDB unencrypted, and DynamoDB cannot " +
                "append to or index into ciphertext, and a collection has no encrypted form. Store the sensitive values in separate [Encrypted] string properties, " +
                "or in one encrypted string such as serialized JSON.",
                operation,
                expression);
        }
    }

    /// <summary>
    /// Determines whether a property requires encryption based on its metadata.
    /// </summary>
    /// <param name="propertyMetadata">The property metadata to check.</param>
    /// <returns>True if the property is marked as encrypted; otherwise, false.</returns>
    /// <remarks>
    /// This method checks the PropertyMetadata.IsEncrypted flag to determine if a property
    /// requires encryption. When true, the CaptureValue method will mark the parameter
    /// for deferred encryption by the request builder.
    /// </remarks>
    private bool IsEncryptedProperty(PropertyMetadata propertyMetadata)
    {
        return propertyMetadata.IsEncrypted;
    }

    /// <summary>
    /// Whether the <c>Format</c> of the property is applied to a scalar value that an update assigns (issue #425). It is, as a Put
    /// applies it, for a property that is not encrypted, and for an <c>[Encrypted]</c> property whose type applies a <c>Format</c> before the
    /// value is encrypted: <see cref="DateTime"/>, <see cref="DateTimeOffset"/>, <see cref="DateOnly"/>, <see cref="TimeOnly"/>, a number type,
    /// and an enum with the format <c>D</c>, <c>G</c> or <c>F</c> (the types of which a property that is not encrypted stores the text of its
    /// <c>Format</c>, nullable forms included). Any other encrypted type (<c>string</c>, <see cref="Guid"/>, <see cref="TimeSpan"/>,
    /// <c>bool</c>, <c>char</c>, <c>byte[]</c>, an enum with another format) ignores the <c>Format</c> in the mapper of a Put, so the update
    /// writes the same invariant text. This repeats the decision of the generator (<c>ScalarConversionEmitter.EncryptedFormatApplies</c>); the
    /// runtime library cannot reference the generator, and a unit test keeps the two equal.
    /// </summary>
    private static bool AppliesFormat(PropertyMetadata? propertyMetadata)
    {
        if (propertyMetadata?.Format == null)
        {
            return false;
        }
        if (!propertyMetadata.IsEncrypted)
        {
            return true;
        }
        var format = propertyMetadata.Format;
        if (format.Length == 0)
        {
            return false;
        }
        var type = Nullable.GetUnderlyingType(propertyMetadata.PropertyType) ?? propertyMetadata.PropertyType;
        if (type.IsEnum)
        {
            return format.ToUpperInvariant() is "D" or "G" or "F";
        }
        return type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(DateOnly) || type == typeof(TimeOnly)
            || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
            || type == typeof(float) || type == typeof(double) || type == typeof(decimal);
    }

    private object? ApplyEncryption(object? value, string propertyName, string attributeName, Expression expression)
    {
        if (value == null)
            return null;

        if (_fieldEncryptor == null)
        {
            throw new EncryptionRequiredException(
                $"Property '{propertyName}' (DynamoDB attribute: '{attributeName}') is marked as encrypted but no IFieldEncryptor is configured. " +
                $"To fix this issue: " +
                $"1. Implement the IFieldEncryptor interface (e.g., using AWS KMS or another encryption provider). " +
                $"2. Pass the encryptor via FluentDynamoDbOptions when creating the table, or " +
                $"3. Set it in the DynamoDbOperationContext before executing update operations. " +
                $"Example: new FluentDynamoDbOptions().WithEncryption(fieldEncryptor). " +
                $"Alternatively, use string-based update expressions with pre-encrypted values.",
                propertyName,
                attributeName,
                expression);
        }

        // Note: Encryption is async, but update expression translation is sync
        // This is a limitation that will need to be addressed in the design
        // For now, we'll throw an exception indicating encryption must be handled differently
        throw new NotSupportedException(
            $"Synchronous encryption is not supported in update expressions. " +
            $"Property '{propertyName}' (DynamoDB attribute: '{attributeName}') is marked as encrypted. " +
            $"Consider using string-based update expressions with pre-encrypted values, " +
            $"or encrypt the value before passing it to the expression.");
    }

    private object? EvaluateExpression(Expression expression)
    {
        try
        {
            // For constant expressions, just return the value
            if (expression is ConstantExpression constant)
                return constant.Value;

            // Handle type conversions
            if (expression is UnaryExpression unary && 
                (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.ConvertChecked))
            {
                // Check if the operand is a method call to one of our extension methods
                // If so, don't try to evaluate it - it should be handled by the translator
                if (unary.Operand is MethodCallExpression methodCall)
                {
                    var methodName = methodCall.Method.Name;
                    if (methodName == "Add" || methodName == "Remove" || methodName == "Delete" ||
                        methodName == "IfNotExists" || methodName == "ListAppend" || methodName == "ListPrepend")
                    {
                        throw new ExpressionTranslationException(
                            $"Cannot evaluate extension method '{methodName}' directly. " +
                            $"This method should be handled by the translator, not evaluated as a value.",
                            expression);
                    }
                }
                
                return EvaluateExpression(unary.Operand);
            }

            // Handle member access on constants (captured variables from closures)
            if (expression is MemberExpression member && member.Expression is ConstantExpression memberConstant)
            {
                var container = memberConstant.Value;
                if (container == null)
                    return null;

                if (member.Member is System.Reflection.FieldInfo field)
                    return field.GetValue(container);
                
                if (member.Member is System.Reflection.PropertyInfo property)
                    return property.GetValue(container);
            }

            // Handle NewArrayExpression (params arrays)
            // Use AOT-compatible array creation for common types
            if (expression is NewArrayExpression newArray)
            {
                var elementType = newArray.Type.GetElementType()!;
                var count = newArray.Expressions.Count;
                
                // Evaluate all elements first
                var elements = new object?[count];
                for (int i = 0; i < count; i++)
                {
                    elements[i] = EvaluateExpression(newArray.Expressions[i]);
                }
                
                // Create typed array for common types (AOT-compatible)
                return CreateTypedArray(elementType, elements);
            }

            // Handle method calls that don't reference parameters
            // This is needed for cases like x.Property.SomeMethod(constant)
            // where we need to evaluate SomeMethod(constant) but not x.Property
            if (expression is MethodCallExpression methodCallExpr)
            {
                // Check if this is a method call we should NOT evaluate
                // (i.e., it's one of our extension methods like Add, Remove, etc.)
                var methodName = methodCallExpr.Method.Name;
                if (methodName == "Add" || methodName == "Remove" || methodName == "Delete" ||
                    methodName == "IfNotExists" || methodName == "ListAppend" || methodName == "ListPrepend")
                {
                    // These are our extension methods - don't try to evaluate them
                    throw new ExpressionTranslationException(
                        $"Cannot evaluate extension method '{methodName}' directly. " +
                        $"This method should be handled by the translator, not evaluated as a value.",
                        expression);
                }
            }

            // Try to compile and execute the expression
            // If it contains parameter references, the compilation will fail
            try
            {
                var lambda = Expression.Lambda<Func<object?>>(
                    Expression.Convert(expression, typeof(object)));
                var compiled = lambda.Compile();
                return compiled();
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("variable") && ex.Message.Contains("not defined"))
            {
                // This exception indicates the expression references a parameter that's not in scope
                throw new ExpressionTranslationException(
                    $"Cannot evaluate expression that references update expression parameters. " +
                    $"Expression type: {expression.NodeType}. " +
                    $"Ensure values are computed before the expression or use captured variables.",
                    ex,
                    expression);
            }
        }
        catch (ExpressionTranslationException)
        {
            throw;
        }
        catch (InvalidOperationException ex)
        {
            throw new ExpressionTranslationException(
                $"Failed to evaluate expression for value capture. " +
                $"The expression may contain unsupported patterns or reference unavailable variables. " +
                $"Error: {ex.Message}",
                ex,
                expression);
        }
        catch (Exception ex)
        {
            throw new ExpressionTranslationException(
                $"Failed to evaluate expression for value capture: {ex.Message}. " +
                $"Ensure all variables and methods used in the expression are accessible and properly initialized.",
                ex,
                expression);
        }
    }

    private bool ContainsParameterReference(Expression expression)
    {
        var visitor = new ParameterReferenceVisitor();
        visitor.Visit(expression);
        return visitor.ContainsParameterReference;
    }

    private class ParameterReferenceVisitor : ExpressionVisitor
    {
        public bool ContainsParameterReference { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            ContainsParameterReference = true;
            return base.VisitParameter(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            // For extension methods, the first argument (Object property) is the "this" parameter
            // We should skip checking it for parameter references since it's expected to reference
            // the update expression parameter
            var methodName = node.Method.Name;
            if (methodName == "Add" || methodName == "Remove" || methodName == "Delete" ||
                methodName == "IfNotExists" || methodName == "ListAppend" || methodName == "ListPrepend")
            {
                // Visit only the arguments, not the object
                foreach (var arg in node.Arguments)
                {
                    Visit(arg);
                }
                return node;
            }

            return base.VisitMethodCall(node);
        }
    }

    private object ApplyFormat(object value, string format, string propertyName)
    {
        try
        {
            return value switch
            {
                DateTime dt => dt.ToString(format, CultureInfo.InvariantCulture),
                DateTimeOffset dto => dto.ToString(format, CultureInfo.InvariantCulture),
                decimal d => d.ToString(format, CultureInfo.InvariantCulture),
                double d => d.ToString(format, CultureInfo.InvariantCulture),
                float f => f.ToString(format, CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(format, CultureInfo.InvariantCulture),
                _ => value
            };
        }
        catch (FormatException ex)
        {
            throw new FormatException(
                $"Invalid format string '{format}' for property '{propertyName}' of type '{value.GetType().Name}'. " +
                $"Error: {ex.Message}. " +
                $"Common format strings: 'o' for ISO 8601 dates, 'F2' for 2 decimal places, 'yyyy-MM-dd' for date-only.",
                ex);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Failed to apply format string '{format}' to property '{propertyName}' of type '{value.GetType().Name}'. " +
                $"Error: {ex.Message}",
                ex);
        }
    }

    private object ApplyFormatToListElements(object value, string format, string propertyName)
    {
        // Apply format to each element in a list
        if (value is List<object> list)
        {
            var formattedList = new List<object>();
            foreach (var item in list)
            {
                if (item != null)
                {
                    formattedList.Add(ApplyFormat(item, format, propertyName));
                }
                else
                {
                    formattedList.Add(item!);
                }
            }
            return formattedList;
        }
        
        // If it's not a List<object>, return as-is
        // The format will be applied during AttributeValue conversion if needed
        return value;
    }

    private object ApplyFormatToSetElements(object value, string format, string propertyName)
    {
        // Apply format to each element in a set or array
        // DynamoDB only supports: HashSet<string> (SS), HashSet<numeric> (NS), HashSet<byte[]> (BS)
        // Format strings only make sense for numeric types
        
        // Handle string arrays (params string[])
        if (value is string[] stringArray)
        {
            // Strings don't need formatting, return as-is
            return stringArray;
        }
        
        // Handle numeric arrays with formatting
        if (value is int[] intArray)
        {
            var result = new string[intArray.Length];
            for (int i = 0; i < intArray.Length; i++)
                result[i] = intArray[i].ToString(format, CultureInfo.InvariantCulture);
            return result;
        }
        
        if (value is long[] longArray)
        {
            var result = new string[longArray.Length];
            for (int i = 0; i < longArray.Length; i++)
                result[i] = longArray[i].ToString(format, CultureInfo.InvariantCulture);
            return result;
        }
        
        if (value is decimal[] decimalArray)
        {
            var result = new string[decimalArray.Length];
            for (int i = 0; i < decimalArray.Length; i++)
                result[i] = decimalArray[i].ToString(format, CultureInfo.InvariantCulture);
            return result;
        }
        
        if (value is double[] doubleArray)
        {
            var result = new string[doubleArray.Length];
            for (int i = 0; i < doubleArray.Length; i++)
                result[i] = doubleArray[i].ToString(format, CultureInfo.InvariantCulture);
            return result;
        }
        
        if (value is float[] floatArray)
        {
            var result = new string[floatArray.Length];
            for (int i = 0; i < floatArray.Length; i++)
                result[i] = floatArray[i].ToString(format, CultureInfo.InvariantCulture);
            return result;
        }
        
        // Handle HashSet types - DynamoDB only supports string, numeric, and binary sets
        if (value is HashSet<string> stringSet)
        {
            // Strings don't need formatting, return as-is
            return stringSet;
        }
        
        if (value is HashSet<int> intSet)
        {
            var result = new HashSet<string>();
            foreach (var item in intSet)
                result.Add(item.ToString(format, CultureInfo.InvariantCulture));
            return result;
        }
        
        if (value is HashSet<long> longSet)
        {
            var result = new HashSet<string>();
            foreach (var item in longSet)
                result.Add(item.ToString(format, CultureInfo.InvariantCulture));
            return result;
        }
        
        if (value is HashSet<decimal> decimalSet)
        {
            var result = new HashSet<string>();
            foreach (var item in decimalSet)
                result.Add(item.ToString(format, CultureInfo.InvariantCulture));
            return result;
        }
        
        if (value is HashSet<double> doubleSet)
        {
            var result = new HashSet<string>();
            foreach (var item in doubleSet)
                result.Add(item.ToString(format, CultureInfo.InvariantCulture));
            return result;
        }
        
        if (value is HashSet<float> floatSet)
        {
            var result = new HashSet<string>();
            foreach (var item in floatSet)
                result.Add(item.ToString(format, CultureInfo.InvariantCulture));
            return result;
        }
        
        // If it's not a supported set type, return as-is
        return value;
    }

    /// <summary>
    /// Throws when <paramref name="value"/> is a nested entity (an object that the generator made an <see cref="IReadOnlyEntity"/>,
    /// such as a <c>[DynamoDbEntity]</c> element of a <c>List&lt;T&gt;</c>). The update translator has no conversion for an entity:
    /// it fell back to <c>value.ToString()</c>, which stores the type name (not readable by the entity mapper), or whatever an
    /// override returns, which can be the value of an <c>[Encrypted]</c> member of the element. That value reached the item and the
    /// debug log in clear text (issue #392). Called for the assigned value and for every element while it is converted (the one
    /// enumeration of the value: a one-shot sequence is not read twice), before anything is captured or logged. The message names
    /// the element type only; the exception carries no expression (the lambda can hold the value as a literal), no inner
    /// exception and no data.
    /// </summary>
    private static void RejectNestedEntityValue(object? value)
    {
        if (value is IReadOnlyEntity)
        {
            throw new UnsupportedExpressionException(
                $"A value of type '{DescribeType(value.GetType())}' is a nested entity and cannot be used in an update expression (as a list element, an appended or set item, or an assigned list). " +
                "An update has no conversion for a nested entity, so the element would be stored as text, not as a map. " +
                "If the type has an [Encrypted] member, a Put cannot write it either, and the value would not be encrypted. " +
                "Write the item with Put, or store the elements as plain values.",
                ExpressionType.MemberInit);
        }
    }

    /// <summary>
    /// The <c>DateTimeEnforcement.Strict</c> check of a raw update value (specification 4.5, W9 and W10): the exact <c>Kind</c> of every
    /// <see cref="DateTime"/> must be the declared kind, before any conversion. It does nothing unless the metadata says <c>Strict</c>.
    /// Returns the value to continue with (a sequence that can be enumerated once is copied once).
    /// </summary>
    private static object? CheckDateTimeKind(object? value, PropertyMetadata? propertyMetadata, ExpressionContext context)
    {
        return DateTimeKindChecks.ValidateUpdateValue(value, propertyMetadata, context.EntityMetadata, context.EntityTypeName);
    }

    /// <param name="wholeAssignmentOf">
    /// The name of the property when <paramref name="value"/> is the whole value that an update assigns to it (<c>Prop = value</c>), or null for
    /// any other use of a value (the operand of <c>Append</c>, <c>SetAt</c>, <c>Add</c>, <c>IfNotExists</c>, arithmetic, ...). An empty dictionary
    /// or list that is assigned as a whole value is an empty map (<c>M</c>) or an empty list (<c>L</c>), as a Put writes it (issue #471).
    /// </param>
    private string CaptureValue(object? value, ExpressionContext context, PropertyMetadata? propertyMetadata, string? wholeAssignmentOf = null)
    {
        // Before any conversion, capture or logging: the text of a nested entity can hold an [Encrypted] member (issue #392).
        // The elements of a collection are checked while it is converted (ConvertToAttributeValue), in the one enumeration.
        RejectNestedEntityValue(value);

        // The request builder encrypts a single value: a string (S) or a byte array (B, the raw bytes, like Put does for an
        // [Encrypted] byte[], issue #365). Any other collection has no ciphertext form, and capturing it would send every
        // element in plaintext.
        if (value is System.Collections.IEnumerable and not string and not byte[] &&
            propertyMetadata != null && IsEncryptedProperty(propertyMetadata))
        {
            throw new UnsupportedExpressionException(
                $"Property '{propertyMetadata.PropertyName}' (DynamoDB attribute: '{propertyMetadata.AttributeName}') is marked [Encrypted], " +
                "so a collection (including the set that Add() and Delete() build) cannot be used as its value in an update expression. " +
                "The elements would be sent to DynamoDB unencrypted, because only a single string value or byte array is encrypted. " +
                "Store the sensitive values in separate [Encrypted] string properties, or in one encrypted string such as serialized JSON.");
        }
        // Convert the value to an AttributeValue. An encrypted property is converted to the text the generated
        // mapper encrypts for Put, so the request builder can encrypt it (it only encrypts string values).
        var attributeValue = propertyMetadata != null && IsEncryptedProperty(propertyMetadata)
            ? ConvertToEncryptedAttributeValue(value)
            : value is System.Collections.IDictionary dictionary
                ? ConvertDictionaryToMap(dictionary, propertyMetadata)
                : value is IEnumerable<DateTime> dateTimes && (propertyMetadata?.DateTimeKind != null || !string.IsNullOrEmpty(propertyMetadata?.Format))
                    ? ConvertDateTimesToList(dateTimes, propertyMetadata)
                    : ConvertToAttributeValue(value);

        // An empty collection came out as NULL (the conversion above enumerated it once): a whole-value assignment keeps it as an empty M or L
        // (a [JsonBlob] or [BlobStorage] property is not a native collection and keeps what it had)
        if (wholeAssignmentOf != null && value != null && attributeValue.NULL == true &&
            !(propertyMetadata != null && (IsEncryptedProperty(propertyMetadata) || propertyMetadata.IsBlobStored)))
        {
            attributeValue = ConvertEmptyCollectionAssignment(value, propertyMetadata, wholeAssignmentOf) ?? attributeValue;
        }

        // Generate a unique parameter name
        var parameterName = context.ParameterGenerator.GenerateParameterName();

        // Add to the context
        context.AttributeValues.AttributeValues.Add(parameterName, attributeValue);

        // Check if this parameter requires encryption
        if (propertyMetadata != null && IsEncryptedProperty(propertyMetadata))
        {
            // Mark this parameter for encryption by the request builder
            // Do NOT encrypt inline - encryption is deferred to the request builder layer
            // Note: Even null/empty values are marked for encryption, but the request builder
            // will skip actual encryption for them since there's nothing to encrypt
            context.ParameterMetadata.Add(new ParameterMetadata
            {
                ParameterName = parameterName,
                Value = attributeValue,
                RequiresEncryption = true,
                PropertyName = propertyMetadata.PropertyName,
                AttributeName = propertyMetadata.AttributeName
            });
        }

        // Log parameter capture with sensitive data redaction
        if (_logger != null && _logger.IsEnabled(LogLevel.Debug))
        {
            var attributeName = propertyMetadata?.AttributeName;
            var isSensitive = attributeName != null && _isSensitiveField != null && _isSensitiveField(attributeName);
            
            var valueToLog = isSensitive ? "[REDACTED]" : (value?.ToString() ?? "null");
            
            _logger.LogDebug(
                LogEventIds.ExpressionTranslation,
                "Update expression parameter {ParameterName} = {Value} (Property: {PropertyName}, RequiresEncryption: {RequiresEncryption})",
                parameterName,
                valueToLog,
                propertyMetadata?.PropertyName ?? "unknown",
                propertyMetadata?.IsEncrypted ?? false);
        }

        return parameterName;
    }

    /// <summary>
    /// Converts the value assigned to an <c>[Encrypted]</c> property to the string the request builder encrypts.
    /// The request builder encrypts only string (<c>S</c>) values, so a value whose normal form is a number (<c>N</c>)
    /// or a boolean (<c>BOOL</c>) is converted to the text the generated mapper encrypts on Put: the invariant
    /// number text that <see cref="ConvertToAttributeValue"/> already wrote (a <see cref="TimeSpan"/> is its tick count),
    /// and <c>True</c> or <c>False</c> for a <see cref="bool"/>. The generated read mapper parses this text after
    /// decrypting. Values that are already strings (string, char, Guid, enum and the ISO 8601 <c>"O"</c> forms of
    /// <see cref="DateTime"/>, <see cref="DateTimeOffset"/>, <see cref="DateOnly"/> and <see cref="TimeOnly"/>,
    /// which is the text Put encrypts), null and collections keep their normal attribute form. A <c>byte[]</c> keeps its
    /// binary (<c>B</c>) form: the request builder encrypts the raw bytes, as Put does (issue #365).
    /// </summary>
    private AttributeValue ConvertToEncryptedAttributeValue(object? value)
    {
        var attributeValue = ConvertToAttributeValue(value);
        if (value == null || value is System.Collections.IEnumerable)
            return attributeValue;
        if (attributeValue.N == null && attributeValue.BOOL == null)
            return attributeValue;
        var text = attributeValue.N ?? value.ToString() ?? string.Empty;
        return new AttributeValue { S = text };
    }

    private AttributeValue ConvertToAttributeValue(object? value)
    {
        if (value == null)
            return new AttributeValue { NULL = true };

        // An element of a collection comes through here while the collection is enumerated once: a nested entity has no conversion (issue #392)
        RejectNestedEntityValue(value);

        return value switch
        {
            string s => new AttributeValue { S = s },
            bool b => new AttributeValue { BOOL = b, IsBOOLSet = true },
            byte b => new AttributeValue { N = b.ToString(CultureInfo.InvariantCulture) },
            sbyte sb => new AttributeValue { N = sb.ToString(CultureInfo.InvariantCulture) },
            short s => new AttributeValue { N = s.ToString(CultureInfo.InvariantCulture) },
            ushort us => new AttributeValue { N = us.ToString(CultureInfo.InvariantCulture) },
            int i => new AttributeValue { N = i.ToString(CultureInfo.InvariantCulture) },
            uint ui => new AttributeValue { N = ui.ToString(CultureInfo.InvariantCulture) },
            long l => new AttributeValue { N = l.ToString(CultureInfo.InvariantCulture) },
            ulong ul => new AttributeValue { N = ul.ToString(CultureInfo.InvariantCulture) },
            float f => new AttributeValue { N = f.ToString(CultureInfo.InvariantCulture) },
            double d => new AttributeValue { N = d.ToString(CultureInfo.InvariantCulture) },
            decimal dec => new AttributeValue { N = dec.ToString(CultureInfo.InvariantCulture) },
            DateTime dt => new AttributeValue { S = dt.ToString("o", CultureInfo.InvariantCulture) },
            DateTimeOffset dto => new AttributeValue { S = dto.ToString("o", CultureInfo.InvariantCulture) },
            DateOnly d => new AttributeValue { S = d.ToString("O", CultureInfo.InvariantCulture) },
            TimeOnly t => new AttributeValue { S = t.ToString("O", CultureInfo.InvariantCulture) },
            // char is stored as a one-character string, TimeSpan as its tick count (sortable number)
            char c => new AttributeValue { S = c.ToString() },
            TimeSpan ts => new AttributeValue { N = ts.Ticks.ToString(CultureInfo.InvariantCulture) },
            Guid g => new AttributeValue { S = g.ToString() },
            Enum e => new AttributeValue { S = e.ToString() },
            // A byte array is a Binary (B) value, not a number set or a list (issue #247)
            byte[] bytes => new AttributeValue { B = new MemoryStream(bytes) },
            _ => ConvertComplexType(value)
        };
    }

    private AttributeValue ConvertComplexType(object value)
    {
        // Handle arrays for params arguments
        if (value is Array array)
        {
            // Check if it's a params array from Add/Delete methods
            var elementType = array.GetType().GetElementType();
            
            if (elementType == typeof(string))
            {
                var stringArray = (string[])array;
                if (stringArray.Length == 0)
                    return new AttributeValue { NULL = true };
                return new AttributeValue { SS = stringArray.ToList() };
            }
            
            if (IsNumericType(elementType!))
            {
                var numbers = new List<string>();
                foreach (var item in array)
                {
                    numbers.Add(Convert.ToString(item, CultureInfo.InvariantCulture)!);
                }
                if (numbers.Count == 0)
                    return new AttributeValue { NULL = true };
                return new AttributeValue { NS = numbers };
            }
            
            // For other arrays, convert to list
            var list = new List<AttributeValue>();
            foreach (var item in array)
            {
                list.Add(ConvertToAttributeValue(item));
            }
            if (list.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { L = list };
        }

        // A dictionary is a map (M), as the generated mapper writes it. A value that is assigned to a property takes the
        // declared DateTimeKind and Format of the property (CaptureValue); this is a dictionary inside another value.
        if (value is System.Collections.IDictionary dictionaryValue)
        {
            return ConvertDictionaryToMap(dictionaryValue, null);
        }

        // Handle HashSet - DynamoDB only supports string, numeric, and binary sets
        // Use explicit type checks for AOT compatibility (no dynamic)
        if (value is HashSet<string> stringSet)
        {
            if (stringSet.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { SS = stringSet.ToList() };
        }
        
        if (value is HashSet<int> intSet)
        {
            if (intSet.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { NS = intSet.Select(i => i.ToString(CultureInfo.InvariantCulture)).ToList() };
        }
        
        if (value is HashSet<long> longSet)
        {
            if (longSet.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { NS = longSet.Select(l => l.ToString(CultureInfo.InvariantCulture)).ToList() };
        }
        
        if (value is HashSet<decimal> decimalSet)
        {
            if (decimalSet.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { NS = decimalSet.Select(d => d.ToString(CultureInfo.InvariantCulture)).ToList() };
        }
        
        if (value is HashSet<double> doubleSet)
        {
            if (doubleSet.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { NS = doubleSet.Select(d => d.ToString(CultureInfo.InvariantCulture)).ToList() };
        }
        
        if (value is HashSet<float> floatSet)
        {
            if (floatSet.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { NS = floatSet.Select(f => f.ToString(CultureInfo.InvariantCulture)).ToList() };
        }

        // Handle List - use explicit type checks for common types, fall back for others
        if (value is List<string> stringList)
        {
            if (stringList.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { L = stringList.Select(s => new AttributeValue { S = s }).ToList() };
        }
        
        if (value is List<int> intList)
        {
            if (intList.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { L = intList.Select(i => new AttributeValue { N = i.ToString(CultureInfo.InvariantCulture) }).ToList() };
        }
        
        if (value is List<object> objectList)
        {
            if (objectList.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { L = objectList.Select(ConvertToAttributeValue).ToList() };
        }
        
        // For other IEnumerable types, try to enumerate
        if (value is System.Collections.IEnumerable enumerable)
        {
            var list = new List<AttributeValue>();
            foreach (var item in enumerable)
            {
                list.Add(ConvertToAttributeValue(item));
            }
            if (list.Count == 0)
                return new AttributeValue { NULL = true };
            return new AttributeValue { L = list };
        }

        // Default: convert to string
        return new AttributeValue { S = value.ToString() ?? string.Empty };
    }

    /// <summary>
    /// The attribute value of an empty collection that an update assigns as the whole value of a property (issue #471): an empty
    /// dictionary is an empty map (<c>M</c>, the generated mapper writes the same for a Put) and an empty list, array or other
    /// sequence is an empty list (<c>L</c>). An empty set stays <c>NULL</c> (returns null), because DynamoDB rejects an empty string,
    /// number or binary set. A dictionary is checked for what its entries would be checked for when it is not empty: a key type that is
    /// not <see cref="string"/>, a dictionary whose key and value types are not known, and a value type that the mapper has no
    /// conversion for throw <see cref="UnsupportedExpressionException"/> and name the property, so that an empty dictionary is
    /// accepted for the shapes a non-empty one is accepted for and no other. Returns null for a value that is no collection.
    /// </summary>
    private static AttributeValue? ConvertEmptyCollectionAssignment(object value, PropertyMetadata? propertyMetadata, string propertyName)
    {
        if (value is System.Collections.IDictionary dictionary)
        {
            var (keyType, valueType) = GetDictionaryTypes(dictionary.GetType());
            var name = propertyMetadata?.PropertyName ?? propertyName;
            if (keyType != typeof(string))
            {
                throw new UnsupportedExpressionException(
                    $"A dictionary assigned to property '{name}' in an update expression must have string keys, because it is stored as a DynamoDB map. " +
                    (keyType == null
                        ? $"The key type of '{DescribeType(dictionary.GetType())}' is not known."
                        : $"Found a key of type '{DescribeType(keyType)}'."));
            }
            if (valueType == null || !IsSupportedMapValueType(valueType))
            {
                throw new UnsupportedExpressionException(
                    $"A dictionary with a value of type '{(valueType == null ? DescribeType(dictionary.GetType()) : DescribeType(valueType))}' cannot be assigned to property '{name}' in an update expression. " +
                    "The mapper stores a dictionary of strings, numbers, bool, Guid, enums, dates and times, char, TimeSpan, byte[] and AttributeValue as a map. " +
                    "Write the item with Put, or update the entries of the map with a nested map path.");
            }
            return new AttributeValue { M = new Dictionary<string, AttributeValue>(), IsMSet = true };
        }
        if (value is System.Collections.IEnumerable and not string and not byte[])
        {
            if (IsSetValue(value))
                return null;
            return new AttributeValue { L = new List<AttributeValue>(), IsLSet = true };
        }
        return null;
    }
    /// <summary>
    /// The key and value type of a generic dictionary (<c>Dictionary&lt;K, V&gt;</c>, <c>SortedDictionary&lt;K, V&gt;</c> ...), read from the
    /// type arguments as <see cref="ConvertDictionaryToMap"/> reads them. A dictionary type that is not generic over its key and value has
    /// no known types (null), and the caller rejects it.
    /// </summary>
    private static (Type? KeyType, Type? ValueType) GetDictionaryTypes(Type dictionaryType)
    {
        if (dictionaryType.IsGenericType && dictionaryType.GetGenericArguments().Length == 2)
        {
            var arguments = dictionaryType.GetGenericArguments();
            return (arguments[0], arguments[1]);
        }
        return (null, null);
    }
    /// <summary>The value types of a dictionary that <see cref="ConvertMapValue"/> converts, also as <see cref="Nullable{T}"/>.</summary>
    private static bool IsSupportedMapValueType(Type valueType)
    {
        valueType = Nullable.GetUnderlyingType(valueType) ?? valueType;
        return valueType == typeof(object) || valueType == typeof(AttributeValue) || valueType == typeof(string) || valueType == typeof(bool) ||
               valueType == typeof(byte) || valueType == typeof(sbyte) || valueType == typeof(short) || valueType == typeof(ushort) ||
               valueType == typeof(int) || valueType == typeof(uint) || valueType == typeof(long) || valueType == typeof(ulong) ||
               valueType == typeof(float) || valueType == typeof(double) || valueType == typeof(decimal) ||
               valueType == typeof(DateTime) || valueType == typeof(DateTimeOffset) || valueType == typeof(DateOnly) || valueType == typeof(TimeOnly) ||
               valueType == typeof(char) || valueType == typeof(TimeSpan) || valueType == typeof(Guid) || valueType.IsEnum ||
               valueType == typeof(byte[]) || valueType.FullName == "System.Ulid";
    }
    /// <summary>
    /// Whether a collection is a set: a <c>HashSet&lt;T&gt;</c> or <c>SortedSet&lt;T&gt;</c>, or an <c>ISet&lt;T&gt;</c> or
    /// <c>IReadOnlySet&lt;T&gt;</c> of a string, number or byte array (the element types of a DynamoDB set). Without reflection over the
    /// interfaces of the type, so that the method is trim and AOT safe.
    /// </summary>
    private static bool IsSetValue(object value)
    {
        var type = value.GetType();
        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            if (definition == typeof(HashSet<>) || definition == typeof(SortedSet<>))
                return true;
        }
        return value is ISet<string> or ISet<byte[]> or ISet<byte> or ISet<sbyte> or ISet<short> or ISet<ushort> or ISet<int> or ISet<uint>
                   or ISet<long> or ISet<ulong> or ISet<float> or ISet<double> or ISet<decimal>
               || value is IReadOnlySet<string> or IReadOnlySet<byte[]> or IReadOnlySet<byte> or IReadOnlySet<sbyte> or IReadOnlySet<short>
                   or IReadOnlySet<ushort> or IReadOnlySet<int> or IReadOnlySet<uint> or IReadOnlySet<long> or IReadOnlySet<ulong>
                   or IReadOnlySet<float> or IReadOnlySet<double> or IReadOnlySet<decimal>;
    }
    /// <summary>
    /// Converts a whole <c>Dictionary&lt;string, T&gt;</c> that an update assigns to a property to a map (<c>M</c>): the shape
    /// and the value conversions of the generated mapper (issue #385). The generic enumerable branch turned each entry into
    /// the string <c>[key, value.ToString()]</c> of an <c>L</c>, which the entity mapper never reads back as a dictionary and
    /// whose <see cref="DateTime"/> text depended on the current culture. An empty dictionary is <c>NULL</c> here; the whole-value
    /// assignment of a property turns it into an empty map afterwards (<see cref="ConvertEmptyCollectionAssignment"/>, issue #471).
    /// </summary>
    /// <param name="dictionary">The dictionary to convert.</param>
    /// <param name="propertyMetadata">The property that the dictionary is assigned to, or null (its <c>DateTimeKind</c> and <c>Format</c> apply to a <see cref="DateTime"/> value).</param>
    private AttributeValue ConvertDictionaryToMap(System.Collections.IDictionary dictionary, PropertyMetadata? propertyMetadata)
    {
        if (dictionary.Count == 0)
            return new AttributeValue { NULL = true };

        var dictionaryType = dictionary.GetType();
        var declaredValueType = dictionaryType.IsGenericType && dictionaryType.GetGenericArguments().Length == 2
            ? dictionaryType.GetGenericArguments()[1]
            : null;
        var map = new Dictionary<string, AttributeValue>(dictionary.Count);
        foreach (System.Collections.DictionaryEntry entry in dictionary)
        {
            if (entry.Key is not string key)
            {
                throw new UnsupportedExpressionException(
                    $"A dictionary assigned in an update expression must have string keys, because it is stored as a DynamoDB map. Found a key of type '{DescribeType(entry.Key.GetType())}'.");
            }
            map[key] = ConvertMapValue(entry.Value, declaredValueType, propertyMetadata, key);
        }
        return new AttributeValue { M = map };
    }

    /// <summary>
    /// Converts one value of a dictionary that an update assigns, as the generated mapper converts a value of a
    /// <c>Dictionary&lt;string, T&gt;</c>: a string, a number, a <see cref="bool"/>, a <see cref="Guid"/>, an enum (its name),
    /// a date or time (a <see cref="DateTime"/> with the declared kind and format of the property), a <see cref="char"/>, a
    /// <see cref="TimeSpan"/> (its ticks), a <c>byte[]</c> and an <see cref="AttributeValue"/> (as it is). A value of a
    /// <c>Dictionary&lt;string, object&gt;</c> is its invariant text, as the mapper writes it. Any other type has no map
    /// conversion in the mapper and is rejected.
    /// </summary>
    private AttributeValue ConvertMapValue(object? value, Type? declaredValueType, PropertyMetadata? propertyMetadata, string key)
    {
        if (value == null)
            return new AttributeValue { NULL = true };
        if (value is AttributeValue attributeValue)
            return attributeValue;
        // A Dictionary<string, object> stores the text of a value: for a nested entity, whatever its ToString() returns (issue #392)
        RejectNestedEntityValue(value);
        if (declaredValueType == typeof(object))
            return new AttributeValue { S = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty };
        if (value is DateTime dateTime)
            return new AttributeValue { S = FormatDateTimeForMap(dateTime, propertyMetadata) };
        if (value is string or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
            or DateTimeOffset or DateOnly or TimeOnly or char or TimeSpan or Guid or Enum or byte[])
            return ConvertToAttributeValue(value);
        if (value.GetType().FullName == "System.Ulid")
            return new AttributeValue { S = value.ToString() ?? string.Empty };

        throw new UnsupportedExpressionException(
            $"A dictionary with a value of type '{DescribeType(value.GetType())}' (key '{key}') cannot be assigned in an update expression" +
            (propertyMetadata != null ? $" (property '{propertyMetadata.PropertyName}')" : string.Empty) +
            ". The mapper stores a dictionary of strings, numbers, bool, Guid, enums, dates and times, char, TimeSpan, byte[] and AttributeValue as a map. " +
            "Write the item with Put, or update the entries of the map with a nested map path.");
    }

    /// <summary>
    /// The text of a <see cref="DateTime"/> value of a dictionary: converted to the declared kind first, then formatted with the
    /// declared format, or <c>"O"</c>, in the invariant culture (the generated mapper's text of a <c>DateTime</c> value).
    /// </summary>
    private string FormatDateTimeForMap(DateTime value, PropertyMetadata? propertyMetadata)
    {
        var converted = propertyMetadata?.DateTimeKind switch
        {
            DateTimeKind.Utc => value.ToUniversalTime(),
            DateTimeKind.Local => value.ToLocalTime(),
            _ => value
        };
        return string.IsNullOrEmpty(propertyMetadata?.Format)
            ? converted.ToString("O", CultureInfo.InvariantCulture)
            : (string)ApplyFormat(converted, propertyMetadata!.Format!, propertyMetadata.PropertyName);
    }

    /// <summary>
    /// Converts a whole list of <see cref="DateTime"/> that an update assigns to a property that declares a
    /// <c>DateTimeKind</c> or a <c>Format</c>: each element is converted as the generated mapper converts it (issue #380). An empty
    /// list is <c>NULL</c> here; the whole-value assignment of a property turns it into an empty list afterwards
    /// (<see cref="ConvertEmptyCollectionAssignment"/>, issue #471).
    /// </summary>
    private AttributeValue ConvertDateTimesToList(IEnumerable<DateTime> dateTimes, PropertyMetadata? propertyMetadata)
    {
        var list = dateTimes.Select(dateTime => new AttributeValue { S = FormatDateTimeForMap(dateTime, propertyMetadata) }).ToList();
        return list.Count == 0 ? new AttributeValue { NULL = true } : new AttributeValue { L = list };
    }

    private static string DescribeType(Type type)
    {
        return type.IsGenericType
            ? $"{type.Name.Substring(0, type.Name.IndexOf('`'))}<{string.Join(", ", type.GetGenericArguments().Select(DescribeType))}>"
            : type.Name;
    }

    /// <summary>
    /// Creates a typed array from evaluated elements in an AOT-compatible way.
    /// Handles common types used in DynamoDB update expressions (strings, numbers).
    /// </summary>
    private static Array CreateTypedArray(Type elementType, object?[] elements)
    {
        // Handle common types explicitly for AOT compatibility
        if (elementType == typeof(string))
        {
            var result = new string?[elements.Length];
            for (int i = 0; i < elements.Length; i++)
                result[i] = elements[i] as string;
            return result;
        }
        
        if (elementType == typeof(int))
        {
            var result = new int[elements.Length];
            for (int i = 0; i < elements.Length; i++)
                result[i] = elements[i] is int v ? v : Convert.ToInt32(elements[i], CultureInfo.InvariantCulture);
            return result;
        }
        
        if (elementType == typeof(long))
        {
            var result = new long[elements.Length];
            for (int i = 0; i < elements.Length; i++)
                result[i] = elements[i] is long v ? v : Convert.ToInt64(elements[i], CultureInfo.InvariantCulture);
            return result;
        }
        
        if (elementType == typeof(double))
        {
            var result = new double[elements.Length];
            for (int i = 0; i < elements.Length; i++)
                result[i] = elements[i] is double v ? v : Convert.ToDouble(elements[i], CultureInfo.InvariantCulture);
            return result;
        }
        
        if (elementType == typeof(decimal))
        {
            var result = new decimal[elements.Length];
            for (int i = 0; i < elements.Length; i++)
                result[i] = elements[i] is decimal v ? v : Convert.ToDecimal(elements[i], CultureInfo.InvariantCulture);
            return result;
        }
        
        if (elementType == typeof(float))
        {
            var result = new float[elements.Length];
            for (int i = 0; i < elements.Length; i++)
                result[i] = elements[i] is float v ? v : Convert.ToSingle(elements[i], CultureInfo.InvariantCulture);
            return result;
        }
        
        if (elementType == typeof(bool))
        {
            var result = new bool[elements.Length];
            for (int i = 0; i < elements.Length; i++)
                result[i] = elements[i] is bool v ? v : Convert.ToBoolean(elements[i], CultureInfo.InvariantCulture);
            return result;
        }
        
        if (elementType == typeof(byte))
        {
            var result = new byte[elements.Length];
            for (int i = 0; i < elements.Length; i++)
                result[i] = elements[i] is byte v ? v : Convert.ToByte(elements[i], CultureInfo.InvariantCulture);
            return result;
        }
        
        if (elementType == typeof(short))
        {
            var result = new short[elements.Length];
            for (int i = 0; i < elements.Length; i++)
                result[i] = elements[i] is short v ? v : Convert.ToInt16(elements[i], CultureInfo.InvariantCulture);
            return result;
        }
        
        // For object arrays or unknown types, use object array
        // This is still AOT-compatible as we're not using Array.CreateInstance
        var objectResult = new object?[elements.Length];
        Array.Copy(elements, objectResult, elements.Length);
        return objectResult;
    }
}

enum OperationType
{
    Set,
    Add,
    Remove,
    Delete,
    Skip,
    /// <summary>Several operations of different types, held in <see cref="Operation.Parts"/>.</summary>
    Multiple
}

class Operation
{
    public OperationType Type { get; set; }
    public string Expression { get; set; } = string.Empty;
    /// <summary>The operations of a <see cref="OperationType.Multiple"/> operation.</summary>
    public List<Operation>? Parts { get; set; }

    /// <summary>The operation itself, or the parts of a <see cref="OperationType.Multiple"/> operation.</summary>
    public IEnumerable<Operation> Flatten()
    {
        if (Type != OperationType.Multiple || Parts == null)
        {
            yield return this;
            yield break;
        }
        foreach (var part in Parts)
        {
            foreach (var flat in part.Flatten())
            {
                yield return flat;
            }
        }
    }
}

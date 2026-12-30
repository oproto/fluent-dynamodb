using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Utility;

namespace Oproto.FluentDynamoDb.Expressions;

/// <summary>
/// Translates C# lambda expressions to DynamoDB expression syntax.
/// AOT-safe implementation that analyzes expression trees without dynamic code generation.
/// </summary>
/// <remarks>
/// <para><strong>Overview:</strong></para>
/// <para>
/// The ExpressionTranslator converts C# lambda expressions into DynamoDB expression syntax,
/// enabling type-safe query building with compile-time checking. It supports all DynamoDB
/// operators and functions while maintaining AOT compatibility.
/// </para>
/// 
/// <para><strong>Supported Operators:</strong></para>
/// <list type="table">
/// <listheader><term>C# Operator</term><description>DynamoDB Syntax</description><description>Example</description></listheader>
/// <item><term>==</term><description>=</description><description>x => x.Id == "123"</description></item>
/// <item><term>!=</term><description>&lt;&gt;</description><description>x => x.Status != "DELETED"</description></item>
/// <item><term>&lt;</term><description>&lt;</description><description>x => x.Age &lt; 65</description></item>
/// <item><term>&gt;</term><description>&gt;</description><description>x => x.Score &gt; 100</description></item>
/// <item><term>&lt;=</term><description>&lt;=</description><description>x => x.Age &lt;= 18</description></item>
/// <item><term>&gt;=</term><description>&gt;=</description><description>x => x.Score &gt;= 50</description></item>
/// <item><term>&amp;&amp;</term><description>AND</description><description>x => x.Active &amp;&amp; x.Verified</description></item>
/// <item><term>||</term><description>OR</description><description>x => x.Type == "A" || x.Type == "B"</description></item>
/// <item><term>!</term><description>NOT</description><description>x => !x.Deleted</description></item>
/// </list>
/// 
/// <para><strong>Supported DynamoDB Functions:</strong></para>
/// <list type="table">
/// <listheader><term>C# Method</term><description>DynamoDB Function</description><description>Example</description></listheader>
/// <item><term>string.StartsWith()</term><description>begins_with()</description><description>x => x.Name.StartsWith("John")</description></item>
/// <item><term>string.Contains()</term><description>contains()</description><description>x => x.Email.Contains("@example.com")</description></item>
/// <item><term>Between()</term><description>BETWEEN</description><description>x => x.Age.Between(18, 65)</description></item>
/// <item><term>AttributeExists()</term><description>attribute_exists()</description><description>x => x.OptionalField.AttributeExists()</description></item>
/// <item><term>AttributeNotExists()</term><description>attribute_not_exists()</description><description>x => x.DeletedAt.AttributeNotExists()</description></item>
/// <item><term>HasValue</term><description>attribute_exists(), attribute_not_exists() when negated</description><description>x => x.Age.HasValue, x => !x.Age.HasValue</description></item>
/// <item><term>Size()</term><description>size()</description><description>x => x.Items.Size() &gt; 0</description></item>
/// </list>
/// 
/// <para><strong>Valid Expression Patterns:</strong></para>
/// <list type="bullet">
/// <item><description>Property access: x => x.PropertyName</description></item>
/// <item><description>Constant values: x => x.Id == "USER#123"</description></item>
/// <item><description>Local variables: x => x.Id == userId</description></item>
/// <item><description>Closure captures: x => x.Id == user.Id</description></item>
/// <item><description>Method calls on captured values: x => x.Id == userId.ToString()</description></item>
/// <item><description>Complex conditions: x => (x.Active &amp;&amp; x.Score &gt; 50) || x.Premium</description></item>
/// </list>
/// 
/// <para><strong>Invalid Expression Patterns:</strong></para>
/// <list type="bullet">
/// <item><description>Assignment: x => x.Id = "123" (use == for comparison)</description></item>
/// <item><description>Method calls on entity properties: x => x.Name.ToUpper() == "JOHN"</description></item>
/// <item><description>Methods referencing entity parameter: x => x.Id == MyFunction(x)</description></item>
/// <item><description>LINQ operations on entity properties: x => x.Items.Select(i => i.Name)</description></item>
/// <item><description>Complex transformations: x => x.Items.Where(i => i.Active).Count() &gt; 0</description></item>
/// </list>
/// 
/// <para><strong>Validation Rules:</strong></para>
/// <list type="bullet">
/// <item><description>Query().Where() expressions can only reference partition key and sort key properties</description></item>
/// <item><description>WithFilter() expressions can reference any property</description></item>
/// <item><description>Properties must be mapped to DynamoDB attributes (via metadata or attributes)</description></item>
/// <item><description>Properties marked as non-queryable will be rejected</description></item>
/// </list>
/// 
/// <para><strong>Error Handling:</strong></para>
/// <list type="bullet">
/// <item><description><see cref="UnmappedPropertyException"/>: Property doesn't map to a DynamoDB attribute</description></item>
/// <item><description><see cref="InvalidKeyExpressionException"/>: Non-key property used in Query().Where()</description></item>
/// <item><description><see cref="UnsupportedExpressionException"/>: Unsupported operator, method, or pattern</description></item>
/// <item><description><see cref="ExpressionTranslationException"/>: General translation error</description></item>
/// </list>
/// 
/// <para><strong>Performance:</strong></para>
/// <para>
/// Expression translation is cached using <see cref="ExpressionCache"/> to avoid repeated analysis
/// of the same expression structure. The cache is thread-safe and stores expression templates
/// (not parameter values), so expressions with different values but the same structure benefit
/// from caching.
/// </para>
/// 
/// <para><strong>AOT Compatibility:</strong></para>
/// <para>
/// This implementation is fully AOT-compatible. It analyzes expression trees using static code
/// paths without any runtime code generation. Expression.Compile() is only used for evaluating
/// captured values (constants, variables, closures), not for entity property access.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Simple equality comparison
/// var translator = new ExpressionTranslator();
/// var context = new ExpressionContext(attributeValues, attributeNames, metadata, ExpressionValidationMode.KeysOnly);
/// var result = translator.Translate&lt;User&gt;(x => x.Id == "USER#123", context);
/// // Result: "#attr0 = :p0"
/// 
/// // Complex condition with multiple operators
/// result = translator.Translate&lt;User&gt;(
///     x => x.PartitionKey == userId &amp;&amp; x.SortKey.StartsWith("ORDER#") &amp;&amp; x.Amount &gt; 100,
///     context);
/// // Result: "(#attr0 = :p0) AND (begins_with(#attr1, :p1)) AND (#attr2 > :p2)"
/// 
/// // Using DynamoDB functions
/// result = translator.Translate&lt;User&gt;(
///     x => x.Age.Between(18, 65) &amp;&amp; x.Email.Contains("@example.com"),
///     context);
/// // Result: "(#attr0 BETWEEN :p0 AND :p1) AND (contains(#attr1, :p2))"
/// 
/// // With caching for repeated expressions
/// result = translator.TranslateWithCache&lt;User&gt;(x => x.Id == userId, context);
/// // First call: translates and caches
/// // Subsequent calls: returns cached result
/// </code>
/// </example>
public partial class ExpressionTranslator
{
    private static readonly ExpressionCache _cache = new();
    private readonly IDynamoDbLogger? _logger;
    private readonly Func<string, bool>? _isSensitiveField;
    private readonly FluentDynamoDbOptions? _options;
    
    /// <summary>
    /// Sentinel value indicating "skip due to true in OR pattern".
    /// This is absorbing for OR (true OR x = true) but identity for AND (true AND x = x).
    /// </summary>
    private const string SkipDueToTrueInOr = "\0SKIP_TRUE_OR\0";
    
    /// <summary>
    /// Sentinel value indicating "skip due to false in AND pattern".
    /// This is identity for OR (false OR x = x) but absorbing for AND (false AND x = false).
    /// </summary>
    private const string SkipDueToFalseInAnd = "\0SKIP_FALSE_AND\0";

    /// <summary>
    /// Gets the global expression cache instance.
    /// </summary>
    public static ExpressionCache Cache => _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpressionTranslator"/> class.
    /// </summary>
    public ExpressionTranslator()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpressionTranslator"/> class with logging and security metadata.
    /// </summary>
    /// <param name="logger">Optional logger for expression translation diagnostics.</param>
    /// <param name="isSensitiveField">Optional function to check if a field is sensitive (typically from generated SecurityMetadata).</param>
    public ExpressionTranslator(IDynamoDbLogger? logger, Func<string, bool>? isSensitiveField = null)
    {
        _logger = logger;
        _isSensitiveField = isSensitiveField;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpressionTranslator"/> class with FluentDynamoDbOptions.
    /// </summary>
    /// <param name="options">The FluentDynamoDb configuration options. If null, uses default options.</param>
    /// <param name="isSensitiveField">Optional function to check if a field is sensitive (typically from generated SecurityMetadata).</param>
    public ExpressionTranslator(FluentDynamoDbOptions? options, Func<string, bool>? isSensitiveField = null)
    {
        _options = options;
        _logger = options?.Logger;
        _isSensitiveField = isSensitiveField;
    }

    /// <summary>
    /// Translates a lambda expression to DynamoDB expression syntax.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried</typeparam>
    /// <param name="expression">The lambda expression to translate</param>
    /// <param name="context">The translation context</param>
    /// <returns>The DynamoDB expression string</returns>
    /// <exception cref="ArgumentNullException">Thrown when expression or context is null</exception>
    /// <exception cref="ExpressionTranslationException">Thrown when the expression cannot be translated</exception>
    public string Translate<TEntity>(
        Expression<Func<TEntity, bool>> expression,
        ExpressionContext context)
    {
        if (expression == null)
            throw new ArgumentNullException(nameof(expression));
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        // The context writes into the dictionaries of the request builder. A translation that throws half way (for example
        // plaintext == x.Ssn, where the left value is captured before the encrypted right side is rejected) must not leave
        // the values it already captured behind: a caller that catches the exception and reuses the builder would send them.
        var valueKeys = context.AttributeValues.AttributeValues.Keys.ToHashSet();
        var nameKeys = context.AttributeNames.AttributeNames.Keys.ToHashSet();
        var metadataCount = context.ParameterMetadata.Count;
        var blindIndexCount = context.AttributeValues.BlindIndexPredicates.Count;
        // The DateTimeEnforcement.Strict check of a value names the type that the lambda is written on
        context.EntityTypeName = typeof(TEntity).Name;
        try
        {
            return TranslateCore(expression, context);
        }
        catch
        {
            context.AttributeValues.BlindIndexPredicates.RemoveRange(
                blindIndexCount, context.AttributeValues.BlindIndexPredicates.Count - blindIndexCount);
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

    private string TranslateCore<TEntity>(
        Expression<Func<TEntity, bool>> expression,
        ExpressionContext context)
    {
        // Get the entity parameter (the 'x' in 'x => x.Id == value')
        var entityParameter = expression.Parameters[0];
        // A conversion of x.Prop.Value that can change the number is rejected before anything is translated (issue #443)
        RejectValueChangingConversionOfNullableValue(expression.Body, entityParameter);

        // Check if the body is a bare boolean member expression (e.g., x => x.IsActive)
        var body = expression.Body;
        // Strip potential Convert/ConvertChecked wrapper
        var actualBody = body;
        if (actualBody.NodeType == ExpressionType.Convert || actualBody.NodeType == ExpressionType.ConvertChecked)
        {
            actualBody = ((UnaryExpression)actualBody).Operand;
        }
        
        if (actualBody is MemberExpression
            && actualBody.Type == typeof(bool)
            && IsEntityPropertyAccess(actualBody, entityParameter))
        {
            // x => x.Age.HasValue is attribute_exists(age) (issue #443)
            if (TryGetHasValueOfProperty(actualBody, entityParameter, out var hasValueProperty))
            {
                return TranslateHasValue(hasValueProperty, exists: true, entityParameter, context);
            }
            // Visit the body to get the attribute path, then translate as equality with true
            var attributePath = Visit(body, entityParameter, context);
            return TranslateBooleanMemberAsCondition(attributePath, true, context);
        }

        // Visit the body of the lambda expression
        var result = Visit(expression.Body, entityParameter, context);
        
        // Convert sentinel values to empty string for the final result
        if (result == SkipDueToTrueInOr || result == SkipDueToFalseInAnd)
        {
            return string.Empty;
        }
        
        return result;
    }

    /// <summary>
    /// Translates a lambda expression to DynamoDB expression syntax with caching.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried</typeparam>
    /// <param name="expression">The lambda expression to translate</param>
    /// <param name="context">The translation context</param>
    /// <param name="useCache">Whether to use the expression cache</param>
    /// <returns>The DynamoDB expression string</returns>
    /// <exception cref="ArgumentNullException">Thrown when expression or context is null</exception>
    /// <exception cref="ExpressionTranslationException">Thrown when the expression cannot be translated</exception>
    public string TranslateWithCache<TEntity>(
        Expression<Func<TEntity, bool>> expression,
        ExpressionContext context,
        bool useCache = true)
    {
        if (expression == null)
            throw new ArgumentNullException(nameof(expression));
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        if (!useCache)
        {
            return Translate(expression, context);
        }

        // Use cache to avoid repeated translation of the same expression
        // Note: We cache the expression structure, not the parameter values
        return _cache.GetOrAdd(
            expression.Body,
            context.ValidationMode,
            () => Translate(expression, context));
    }

    /// <summary>
    /// Visits an expression node and dispatches to the appropriate handler.
    /// </summary>
    private string Visit(Expression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        // An [Encrypted] property is stored as ciphertext. Reading it in a key, filter or condition expression can never
        // match and would send the plaintext, so every reference throws unless the caller allowed it (an existence check
        // or a comparison with null, see VisitAllowingEncrypted).
        if (!context.AllowEncryptedPropertyRead)
        {
            RejectIfEncrypted(node, entityParameter, context);
        }

        // Check for dynamic field indexer access: x.DynamicFields["fieldName"]
        if (IsDynamicFieldIndexerAccess(node, entityParameter, out var dynamicFieldName))
        {
            return TranslateDynamicFieldAccess(dynamicFieldName!, context);
        }

        // Check for list indexer access via MethodCallExpression: x.Tags[0] or x.Metadata.Keywords[0]
        if (IsListIndexerMethodCall(node, entityParameter, out var listExpr, out var listIndex))
        {
            return BuildListIndexPath(listExpr!, listIndex!.Value, entityParameter, context);
        }

        return node switch
        {
            BinaryExpression binary => VisitBinary(binary, entityParameter, context),
            MemberExpression member => VisitMember(member, entityParameter, context),
            ConstantExpression constant => VisitConstant(constant, context),
            UnaryExpression unary => VisitUnary(unary, entityParameter, context),
            MethodCallExpression methodCall => VisitMethodCall(methodCall, entityParameter, context),
            IndexExpression index => VisitIndex(index, entityParameter, context),
            ConditionalExpression conditional => VisitConditional(conditional, entityParameter, context),
            _ => throw ThrowForNullableMemberIn(node, entityParameter, $"an expression of the type '{node.NodeType}'")
                ?? new UnsupportedExpressionException(
                $"Expression type '{node.NodeType}' is not supported in DynamoDB expressions. " +
                $"Supported types: Binary, Member, Constant, Unary, MethodCall, Index, Conditional.",
                node)
        };
    }

    /// <summary>
    /// Visits the operand of <c>AttributeExists()</c> or <c>AttributeNotExists()</c>. The operand may be an <c>[Encrypted]</c>
    /// property itself. A path below it (<c>x.Ssn.Length</c>) is rejected: the attribute is stored as ciphertext, so a child
    /// path never exists in DynamoDB and the check would give the same answer whatever the item holds.
    /// </summary>
    private string VisitExistenceOperand(Expression operand, ParameterExpression entityParameter, ExpressionContext context)
    {
        var encryptedProperty = GetEncryptedPropertyPath(operand, entityParameter, context, out var endsAtEncryptedMember);
        if (encryptedProperty != null && !endsAtEncryptedMember)
        {
            throw EncryptedPropertyInExpression(encryptedProperty, operand);
        }

        return VisitAllowingEncrypted(operand, entityParameter, context);
    }

    /// <summary>
    /// Visits a property path that may be an <c>[Encrypted]</c> property. Used where the translation puts no value
    /// of the property in the expression: <c>AttributeExists()</c>, <c>AttributeNotExists()</c> and a comparison with null.
    /// The caller has checked that the path ends at the encrypted member.
    /// </summary>
    private string VisitAllowingEncrypted(Expression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        var previous = context.AllowEncryptedPropertyRead;
        context.AllowEncryptedPropertyRead = true;
        try
        {
            return Visit(node, entityParameter, context);
        }
        finally
        {
            context.AllowEncryptedPropertyRead = previous;
        }
    }

    /// <summary>
    /// Visits a binary expression node (operators like ==, <, >, &&, ||).
    /// </summary>
    private string VisitBinary(BinaryExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        // Handle logical operators (&&, ||)
        if (node.NodeType == ExpressionType.AndAlso || node.NodeType == ExpressionType.OrElse)
        {
            var leftReferencesEntity = ReferencesEntityParameter(node.Left, entityParameter);
            var rightReferencesEntity = ReferencesEntityParameter(node.Right, entityParameter);
            
            // Case 1: Neither side references entity - evaluate entire expression
            if (!leftReferencesEntity && !rightReferencesEntity)
            {
                return EvaluateAndHandleLocalBooleanExpression(node, context);
            }
            
            // Case 2: Only one side references entity - conditional filter pattern
            // But NOT if the non-entity side is a ConditionalExpression (ternary) - those should be visited normally
            // because they may contain entity references in their branches
            if (leftReferencesEntity != rightReferencesEntity)
            {
                var localOperand = leftReferencesEntity ? node.Right : node.Left;
                
                // If the local operand is a ConditionalExpression (ternary), let normal flow handle it
                // The ternary may have entity references in its branches that need to be processed
                if (localOperand is not ConditionalExpression)
                {
                    return HandleConditionalFilterPattern(node, entityParameter, context, 
                        leftReferencesEntity, rightReferencesEntity);
                }
            }
            
            // Case 3: Both sides reference entity (or one side is a ternary that references entity)
            // Only throw for key expressions (KeysOnly mode) - filter expressions support OR between entity conditions
            if (node.NodeType == ExpressionType.OrElse && context.ValidationMode == ExpressionValidationMode.KeysOnly)
            {
                // HasValue or Value of a nullable property under OR in a key condition: the error names the property (issue #443)
                var nullableInOr = FindNullableMemberOfEntity(node, entityParameter);
                if (nullableInOr != null)
                {
                    if (nullableInOr.Name == "HasValue" && nullableInOr.Owner is MemberExpression hasValueOwner)
                    {
                        throw HasValueInKeyCondition(hasValueOwner);
                    }
                    throw NullableMemberNotSupported(nullableInOr, "a key condition combined with OR (DynamoDB key expressions do not support OR)", node);
                }
                // Check if this is actually a valid OR pattern (one side is a ternary that will evaluate to empty)
                // If both sides truly reference entity properties directly, throw
                var leftIsDirectEntityRef = IsDirectEntityPropertyComparison(node.Left, entityParameter);
                var rightIsDirectEntityRef = IsDirectEntityPropertyComparison(node.Right, entityParameter);
                
                if (leftIsDirectEntityRef && rightIsDirectEntityRef)
                {
                    // OR between two entity conditions is not supported in DynamoDB key expressions
                    throw new UnsupportedExpressionException(
                        "OR operator between two entity property conditions is not supported in DynamoDB key expressions. " +
                        "Use separate queries or restructure your data model.",
                        node);
                }
            }
            
            // AND/OR between entity conditions or with ternary expressions - visit both sides
            // Check if either operand is a bare boolean member expression
            // A blind index equality under || cannot be re-checked without dropping valid items (decision 27)
            var underOr = node.NodeType == ExpressionType.OrElse;
            string left;
            string right;
            if (underOr)
            {
                context.BlindIndexUnsafeDepth++;
            }
            try
            {
                left = VisitBinaryOperandWithBooleanCheck(node.Left, entityParameter, context);
                right = VisitBinaryOperandWithBooleanCheck(node.Right, entityParameter, context);
            }
            finally
            {
                if (underOr)
                {
                    context.BlindIndexUnsafeDepth--;
                }
            }
            var op = node.NodeType == ExpressionType.AndAlso ? "AND" : "OR";
            
            // Handle sentinel values from conditional expressions
            // SkipDueToTrueInOr: came from (true || entityFilter) - means "skip this clause"
            // SkipDueToFalseInAnd: came from (false && entityFilter) - means "skip this clause"
            // Both sentinels mean "this clause doesn't contribute to the filter"
            // For AND: skip clause is identity (x AND skip = x)
            // For OR: SkipDueToTrueInOr is absorbing (true OR x = true), SkipDueToFalseInAnd is identity (false OR x = x)
            
            bool leftIsSkip = left == SkipDueToTrueInOr || left == SkipDueToFalseInAnd || string.IsNullOrEmpty(left);
            bool rightIsSkip = right == SkipDueToTrueInOr || right == SkipDueToFalseInAnd || string.IsNullOrEmpty(right);
            
            if (node.NodeType == ExpressionType.AndAlso)
            {
                // For AND: skip is identity (x AND skip = x)
                if (leftIsSkip && rightIsSkip)
                {
                    return string.Empty;
                }
                if (leftIsSkip)
                {
                    return right;
                }
                if (rightIsSkip)
                {
                    return left;
                }
            }
            else // OrElse
            {
                // For OR: 
                // - SkipDueToTrueInOr is absorbing (true OR x = true)
                // - SkipDueToFalseInAnd is identity (false OR x = x)
                // - empty string is treated as identity for backward compatibility
                if (left == SkipDueToTrueInOr || right == SkipDueToTrueInOr)
                {
                    // true OR x = true, return empty to skip the filter
                    return string.Empty;
                }
                // SkipDueToFalseInAnd and empty are identity for OR
                if (left == SkipDueToFalseInAnd || string.IsNullOrEmpty(left))
                {
                    if (right == SkipDueToFalseInAnd || string.IsNullOrEmpty(right))
                    {
                        return string.Empty;
                    }
                    return right;
                }
                if (right == SkipDueToFalseInAnd || string.IsNullOrEmpty(right))
                {
                    return left;
                }
            }
            
            // Use StringBuilder to minimize allocations
            var sb = new StringBuilder(left.Length + right.Length + op.Length + 6);
            sb.Append('(').Append(left).Append(") ").Append(op).Append(" (").Append(right).Append(')');
            return sb.ToString();
        }

        // A comparison of an [Encrypted] property with null sends no data about the value, so it is allowed.
        // Any other reference to an encrypted property in the comparison (a value, another property, a range operator) throws in Visit.
        // The non-entity operand is evaluated once here and replaced by a null constant, so the translation below
        // cannot evaluate it again (a stateful operand could return null first and the plaintext second).
        // x.Age.HasValue == true, != false, == flag: an existence check of the property (issue #443)
        if (TryTranslateHasValueComparison(node, entityParameter, context, out var hasValueComparison))
        {
            return hasValueComparison;
        }

        var previousAllow = context.AllowEncryptedPropertyRead;
        if (TryTranslateBlindIndexSearch(ref node, entityParameter, context, out var searchTranslation, out var nullComparison))
        {
            return searchTranslation;
        }

        if (nullComparison)
        {
            // x.Ssn == null and x.SsnIndex == null test the attribute itself: nothing of a value reaches the expression
            context.AllowEncryptedPropertyRead = true;
        }
        else if (TryFreezeNullComparisonOfEncryptedProperty(node, entityParameter, context, out var frozenNode))
        {
            node = frozenNode;
            context.AllowEncryptedPropertyRead = true;
        }

        try
        {
            return VisitComparison(node, entityParameter, context);
        }
        finally
        {
            context.AllowEncryptedPropertyRead = previousAllow;
        }
    }

    /// <summary>
    /// Visits a comparison (==, !=, <, >, <=, >=), including the GeoLocation and string comparison patterns.
    /// </summary>
    private string VisitComparison(BinaryExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        // Reject before either operand is visited: visiting captures (and may log) the value of the other operand,
        // which for plaintext == x.Ssn would be the plaintext.
        if (!context.AllowEncryptedPropertyRead)
        {
            RejectIfEncrypted(node.Left, entityParameter, context);
            RejectIfEncrypted(node.Right, entityParameter, context);
        }

        // Special handling for GeoLocation comparisons
        // Detects patterns like: x.Location == cell or x.Location.SpatialIndex == cell
        // These use the implicit cast operator or explicit SpatialIndex property access
        if (IsGeoLocationComparison(node, entityParameter, out var geoLocationExpr, out var valueExpr, out var isLeftSide))
        {
            return TranslateGeoLocationComparison(node, geoLocationExpr!, valueExpr!, isLeftSide, entityParameter, context);
        }

        // Special handling for string comparison patterns:
        // 1. string.CompareOrdinal(x.Property, value) >= 0 (static method)
        // 2. x.Property.CompareTo(value) >= 0 (instance method - more intuitive)
        // Both translate to: #attr0 >= :p0
        
        // Pattern 1: string.CompareOrdinal(x.Property, value) >= 0
        if (node.Left is MethodCallExpression methodCall &&
            methodCall.Method.Name == "CompareOrdinal" &&
            methodCall.Method.DeclaringType == typeof(string) &&
            methodCall.Arguments.Count == 2 &&
            IsEntityPropertyAccess(methodCall.Arguments[0], entityParameter))
        {
            // Extract the property and value from CompareOrdinal
            var comparePropertyMetadata = GetPropertyMetadata(methodCall.Arguments[0], entityParameter, context);
            var attributeName = Visit(methodCall.Arguments[0], entityParameter, context);
            var compareValue = VisitWithPropertyMetadata(methodCall.Arguments[1], entityParameter, context, comparePropertyMetadata);
            
            // The right side should be 0 (the comparison result)
            // Map the comparison operator: CompareOrdinal(...) >= 0 means attr >= value
            var compareOperator = node.NodeType switch
            {
                ExpressionType.Equal => "=",           // CompareOrdinal(...) == 0 -> attr = value
                ExpressionType.NotEqual => "<>",       // CompareOrdinal(...) != 0 -> attr <> value
                ExpressionType.LessThan => "<",        // CompareOrdinal(...) < 0 -> attr < value
                ExpressionType.LessThanOrEqual => "<=", // CompareOrdinal(...) <= 0 -> attr <= value
                ExpressionType.GreaterThan => ">",     // CompareOrdinal(...) > 0 -> attr > value
                ExpressionType.GreaterThanOrEqual => ">=", // CompareOrdinal(...) >= 0 -> attr >= value
                _ => throw ThrowForNullableMemberIn(node, entityParameter, $"the operator '{node.NodeType}'")
                    ?? new UnsupportedExpressionException(
                    $"Binary operator '{node.NodeType}' is not supported with string.CompareOrdinal.",
                    node)
            };
            
            // Use StringBuilder to minimize allocations
            var compareBuilder = new StringBuilder(attributeName.Length + compareValue.Length + compareOperator.Length + 2);
            compareBuilder.Append(attributeName).Append(' ').Append(compareOperator).Append(' ').Append(compareValue);
            return compareBuilder.ToString();
        }
        
        // Pattern 2: x.Property.CompareTo(value) >= 0 (instance method)
        // More intuitive syntax: x.SortKey.CompareTo("2024-01-01") >= 0
        if (node.Left is MethodCallExpression compareToCall &&
            compareToCall.Method.Name == "CompareTo" &&
            (compareToCall.Method.DeclaringType == typeof(string) ||
             compareToCall.Method.DeclaringType == typeof(char) ||
             compareToCall.Method.DeclaringType == typeof(TimeSpan)) &&
            compareToCall.Arguments.Count == 1 &&
            compareToCall.Object != null &&
            IsEntityPropertyAccess(compareToCall.Object, entityParameter))
        {
            // Extract the property (x.SortKey) and value ("2024-01-01") from CompareTo
            var comparePropertyMetadata = GetPropertyMetadata(compareToCall.Object, entityParameter, context);
            var attributeName = Visit(compareToCall.Object, entityParameter, context);
            var compareValue = VisitWithPropertyMetadata(compareToCall.Arguments[0], entityParameter, context, comparePropertyMetadata);
            
            // The right side should be 0 (the comparison result)
            // Map the comparison operator: CompareTo(...) >= 0 means attr >= value
            var compareOperator = node.NodeType switch
            {
                ExpressionType.Equal => "=",           // CompareTo(...) == 0 -> attr = value
                ExpressionType.NotEqual => "<>",       // CompareTo(...) != 0 -> attr <> value
                ExpressionType.LessThan => "<",        // CompareTo(...) < 0 -> attr < value
                ExpressionType.LessThanOrEqual => "<=", // CompareTo(...) <= 0 -> attr <= value
                ExpressionType.GreaterThan => ">",     // CompareTo(...) > 0 -> attr > value
                ExpressionType.GreaterThanOrEqual => ">=", // CompareTo(...) >= 0 -> attr >= value
                _ => throw ThrowForNullableMemberIn(node, entityParameter, $"the operator '{node.NodeType}'")
                    ?? new UnsupportedExpressionException(
                    $"Binary operator '{node.NodeType}' is not supported with string.CompareTo.",
                    node)
            };
            
            // Use StringBuilder to minimize allocations
            var compareBuilder = new StringBuilder(attributeName.Length + compareValue.Length + compareOperator.Length + 2);
            compareBuilder.Append(attributeName).Append(' ').Append(compareOperator).Append(' ').Append(compareValue);
            return compareBuilder.ToString();
        }

        // Handle comparison operators (==, !=, <, >, <=, >=)
        // For comparisons, we need to determine which side is the property and which is the value
        // to apply formatting correctly
        PropertyMetadata? propertyMetadata = null;
        
        // Check if left side is entity property access (a property of a value type T compared with a T? value is lifted by
        // the compiler to Convert(x.Prop, T?), so that wrapper is looked through, issues #378 and #394)
        // A short, byte, sbyte or ushort property with a Format that the compiler promoted to int is looked through as well, so its
        // Format is applied to the value (issue #436)
        var leftLifted = UnwrapLiftedProperty(node.Left, node.Right);
        var rightLifted = UnwrapLiftedProperty(node.Right, node.Left);
        // x.Status.Value == Status.Shipped is converted to numbers by the compiler, which the translator cannot tell from a cast (issue #443)
        RejectNullableEnumValueConvertedToANumber(leftLifted, entityParameter);
        RejectNullableEnumValueConvertedToANumber(rightLifted, entityParameter);
        var leftProperty = UnwrapFormattedNumberWidening(leftLifted, entityParameter, context);
        var rightProperty = UnwrapFormattedNumberWidening(rightLifted, entityParameter, context);
        // x.IntD5.Value under a conversion that no unwrapper looked through has no metadata, so the Format would be lost (issue #443)
        RejectConvertedValueOfFormattedNullable(leftProperty, entityParameter, context);
        RejectConvertedValueOfFormattedNullable(rightProperty, entityParameter, context);
        if (IsEntityPropertyAccess(leftProperty, entityParameter) && context.EntityMetadata != null)
        {
            propertyMetadata = GetPropertyMetadata(leftProperty, entityParameter, context);
        }
        // Check if right side is entity property access
        else if (IsEntityPropertyAccess(rightProperty, entityParameter) && context.EntityMetadata != null)
        {
            propertyMetadata = GetPropertyMetadata(rightProperty, entityParameter, context);
        }
        
        // A whole List<DateTime> or Dictionary<string, DateTime> is compared as the list or map that a Put writes, and an empty one
        // as the absent attribute or NULL that a Put and a whole-value update write (issues #378, #380, #385)
        if (TryTranslateWholeDateTimeCollectionComparison(ref node, entityParameter, context, propertyMetadata, out var collectionComparison))
        {
            return collectionComparison;
        }

        // The compiler widens char to int in expression trees (x.C == 'z' is Convert(x.C, int) == 122).
        // A char property is stored as a string, so the value side must be converted back to a char.
        var leftIsCharProperty = IsCharPropertyOperand(node.Left, entityParameter);
        var rightIsCharProperty = IsCharPropertyOperand(node.Right, entityParameter);

        var leftSide = VisitComparisonOperand(node.Left, entityParameter, context, propertyMetadata, rightIsCharProperty && !leftIsCharProperty);
        var rightSide = VisitComparisonOperand(node.Right, entityParameter, context, propertyMetadata, leftIsCharProperty && !rightIsCharProperty);

        var dynamoDbOperator = node.NodeType switch
        {
            ExpressionType.Equal => "=",
            ExpressionType.NotEqual => "<>",
            ExpressionType.LessThan => "<",
            ExpressionType.LessThanOrEqual => "<=",
            ExpressionType.GreaterThan => ">",
            ExpressionType.GreaterThanOrEqual => ">=",
            _ => throw ThrowForNullableMemberIn(node, entityParameter, $"the operator '{node.NodeType}'")
                ?? new UnsupportedExpressionException(
                $"Binary operator '{node.NodeType}' is not supported in DynamoDB expressions. " +
                $"Supported operators: ==, !=, <, >, <=, >=, &&, ||.",
                node)
        };

        // Use StringBuilder to minimize allocations
        var builder = new StringBuilder(leftSide.Length + rightSide.Length + dynamoDbOperator.Length + 2);
        builder.Append(leftSide).Append(' ').Append(dynamoDbOperator).Append(' ').Append(rightSide);
        return builder.ToString();
    }
    
    /// <summary>
    /// Checks if a binary expression is comparing a GeoLocation property to a string value.
    /// Detects both implicit cast (x.Location == cell) and explicit property access (x.Location.SpatialIndex == cell).
    /// Only supports equality and inequality operators, as spatial indices (S2, H3) are not lexicographically ordered.
    /// </summary>
    /// <param name="node">The binary expression to check.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="geoLocationExpr">The GeoLocation property expression if detected.</param>
    /// <param name="valueExpr">The string value expression if detected.</param>
    /// <param name="isLeftSide">True if GeoLocation is on the left side, false if on the right.</param>
    /// <returns>True if this is a GeoLocation comparison, false otherwise.</returns>
    private bool IsGeoLocationComparison(
        BinaryExpression node,
        ParameterExpression entityParameter,
        out Expression? geoLocationExpr,
        out Expression? valueExpr,
        out bool isLeftSide)
    {
        geoLocationExpr = null;
        valueExpr = null;
        isLeftSide = false;

        // Only handle equality and inequality operators
        // Note: S2 and H3 spatial indices are NOT lexicographically ordered,
        // so comparison operators (<, >, <=, >=) don't make semantic sense.
        // GeoHash BETWEEN queries are handled by WithinDistance/WithinBoundingBox methods.
        if (node.NodeType != ExpressionType.Equal &&
            node.NodeType != ExpressionType.NotEqual)
        {
            return false;
        }

        // Check left side for GeoLocation
        if (IsGeoLocationPropertyAccess(node.Left, entityParameter))
        {
            geoLocationExpr = node.Left;
            valueExpr = node.Right;
            isLeftSide = true;
            return true;
        }

        // Check right side for GeoLocation
        if (IsGeoLocationPropertyAccess(node.Right, entityParameter))
        {
            geoLocationExpr = node.Right;
            valueExpr = node.Left;
            isLeftSide = false;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Checks if an expression is accessing a GeoLocation property or its SpatialIndex property.
    /// Detects: x.Location (GeoLocation property) or x.Location.SpatialIndex (explicit property access).
    /// </summary>
    private bool IsGeoLocationPropertyAccess(Expression expr, ParameterExpression entityParameter)
    {
        if (expr is not MemberExpression member)
            return false;

        // Check for x.Location.SpatialIndex pattern
        if (member.Member.Name == "SpatialIndex" &&
            member.Expression is MemberExpression parentMember &&
            parentMember.Expression == entityParameter)
        {
            // Check if the parent property is of type GeoLocation
            // Use MemberExpression.Member directly - it's already captured at compile time (AOT-safe)
            var propertyType = parentMember.Member is System.Reflection.PropertyInfo parentPropInfo 
                ? parentPropInfo.PropertyType 
                : null;
            return IsGeoLocationType(propertyType);
        }

        // Check for x.Location pattern (direct GeoLocation property access)
        if (member.Expression == entityParameter)
        {
            // Use MemberExpression.Member directly - it's already captured at compile time (AOT-safe)
            var propertyType = member.Member is System.Reflection.PropertyInfo propInfo 
                ? propInfo.PropertyType 
                : null;
            return IsGeoLocationType(propertyType);
        }

        return false;
    }

    /// <summary>
    /// Checks if a type is GeoLocation.
    /// </summary>
    private bool IsGeoLocationType(Type? type)
    {
        if (type == null)
            return false;

        // Check for exact type match
        if (type.FullName == "Oproto.FluentDynamoDb.Geospatial.GeoLocation")
            return true;

        // Check for nullable GeoLocation
        if (type.IsGenericType &&
            type.GetGenericTypeDefinition() == typeof(Nullable<>) &&
            type.GetGenericArguments()[0].FullName == "Oproto.FluentDynamoDb.Geospatial.GeoLocation")
            return true;

        return false;
    }

    /// <summary>
    /// Translates a GeoLocation comparison to a DynamoDB expression.
    /// Handles both x.Location == cell and x.Location.SpatialIndex == cell patterns.
    /// Only supports equality (==) and inequality (!=) operators.
    /// </summary>
    private string TranslateGeoLocationComparison(
        BinaryExpression node,
        Expression geoLocationExpr,
        Expression valueExpr,
        bool isLeftSide,
        ParameterExpression entityParameter,
        ExpressionContext context)
    {
        // Extract the base GeoLocation property (x.Location)
        MemberExpression baseProperty;
        if (geoLocationExpr is MemberExpression member && member.Member.Name == "SpatialIndex")
        {
            // x.Location.SpatialIndex - get the parent (x.Location)
            baseProperty = (MemberExpression)member.Expression!;
        }
        else
        {
            // x.Location - already the base property
            baseProperty = (MemberExpression)geoLocationExpr;
        }

        // Get the property metadata for the GeoLocation property
        var propertyMetadata = GetPropertyMetadata(baseProperty, entityParameter, context);

        // Translate the GeoLocation property to its DynamoDB attribute name
        var attributeName = Visit(baseProperty, entityParameter, context);

        // Evaluate and capture the string value
        var value = VisitWithPropertyMetadata(valueExpr, entityParameter, context, propertyMetadata);

        // Map the comparison operator (only == and != are supported)
        var dynamoDbOperator = node.NodeType switch
        {
            ExpressionType.Equal => "=",
            ExpressionType.NotEqual => "<>",
            _ => throw new UnsupportedExpressionException(
                $"Binary operator '{node.NodeType}' is not supported for GeoLocation comparisons. " +
                $"Only equality (==) and inequality (!=) operators are supported because spatial indices " +
                $"(S2, H3) are not lexicographically ordered. Use WithinDistance or WithinBoundingBox methods " +
                $"for range-based spatial queries.",
                node)
        };

        // Build the expression: attribute operator value
        // Note: We always put the attribute on the left side in DynamoDB expressions
        var builder = new StringBuilder(attributeName.Length + value.Length + dynamoDbOperator.Length + 2);
        builder.Append(attributeName).Append(' ').Append(dynamoDbOperator).Append(' ').Append(value);
        return builder.ToString();
    }

    /// <summary>
    /// Visits an expression node with property metadata for format application.
    /// </summary>
    private string VisitWithPropertyMetadata(Expression node, ParameterExpression entityParameter, ExpressionContext context, PropertyMetadata? propertyMetadata)
    {
        // For entity property access, don't pass metadata (it's the attribute name, not a value)
        if (IsEntityPropertyAccess(node, entityParameter))
        {
            return Visit(node, entityParameter, context);
        }
        
        // A value that is compared with a short, byte, sbyte or ushort property that has a Format is evaluated as written, so an explicit cast
        // on the value side ((byte)raw with raw = 257 is 1) keeps its C# meaning before the value is converted to the property type (issue #436)
        if (node is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } valueConversion
            && propertyMetadata?.Format != null
            && FormattedNumberValue.IsSmallIntegerType(propertyMetadata.PropertyType)
            && !ReferencesEntityParameter(valueConversion, entityParameter))
        {
            return CaptureValue(EvaluateExpression(valueConversion), context, propertyMetadata);
        }
        // Handle type conversions (like nullable to non-nullable) by unwrapping and continuing
        if (node is UnaryExpression unary && (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.ConvertChecked))
        {
            return VisitWithPropertyMetadata(unary.Operand, entityParameter, context, propertyMetadata);
        }
        
        // For value expressions, evaluate and capture with format
        if (node is ConstantExpression constant)
        {
            return CaptureValue(constant.Value, context, propertyMetadata);
        }
        
        if (node is MemberExpression member && !IsEntityPropertyAccess(member, entityParameter))
        {
            var value = EvaluateExpression(member);
            return CaptureValue(value, context, propertyMetadata);
        }
        
        if (node is MethodCallExpression methodCall && !ReferencesEntityParameter(methodCall, entityParameter))
        {
            var value = EvaluateExpression(methodCall);
            return CaptureValue(value, context, propertyMetadata);
        }
        
        // A conditional value (flag ? a : b) compared with a short, byte, sbyte or ushort property that has a Format is evaluated and formatted as the property is
        // written, like any other value (issue #436)
        if (node is ConditionalExpression numberConditional
            && propertyMetadata?.Format != null
            && FormattedNumberValue.IsSmallIntegerType(propertyMetadata.PropertyType)
            && !ReferencesEntityParameter(numberConditional, entityParameter))
        {
            return CaptureValue(EvaluateExpression(numberConditional), context, propertyMetadata);
        }
        // DateTimeEnforcement.Strict: a conditional value (flag ? a : b) has the raw Kind of its chosen branch checked. What is written
        // afterwards is what Lenient writes for the same lambda (the branch is visited with no property metadata), see VisitStrictConditionalValue.
        if (node is ConditionalExpression conditional
            && propertyMetadata is { DateTimeEnforcement: DateTimeEnforcement.Strict }
            && !ReferencesEntityParameter(conditional, entityParameter))
        {
            return VisitStrictConditionalValue(conditional, entityParameter, context, propertyMetadata);
        }
        // For other expressions, use standard visit
        return Visit(node, entityParameter, context);
    }

    /// <summary>
    /// Translates a conditional value (<c>flag ? a : b</c>) that is compared with a <c>Strict</c> property: the test is evaluated once, the raw
    /// <c>Kind</c> of the chosen branch is checked, and the branch is then translated as <see cref="VisitConditional"/> translates it in every mode
    /// (captured with no property metadata, so the text and the accepted shapes are those of <c>Lenient</c>).
    /// </summary>
    private string VisitStrictConditionalValue(ConditionalExpression node, ParameterExpression entityParameter, ExpressionContext context, PropertyMetadata propertyMetadata)
    {
        bool testResult;
        try
        {
            var testValue = EvaluateExpression(node.Test);
            testResult = testValue is bool b ? b : Convert.ToBoolean(testValue);
        }
        catch (Exception ex)
        {
            throw new ExpressionTranslationException(
                $"Failed to evaluate conditional test expression: {ex.Message}",
                node);
        }
        var branch = testResult ? node.IfTrue : node.IfFalse;
        // VisitUnary translates a cast as its operand, so the cast is skipped here as well (flag ? Make() : (DateTime?)null)
        while (branch is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } cast)
        {
            branch = cast.Operand;
        }
        switch (branch)
        {
            case ConditionalExpression nested:
                return VisitStrictConditionalValue(nested, entityParameter, context, propertyMetadata);
            case ConstantExpression or MemberExpression or MethodCallExpression:
            {
                // The branch is evaluated exactly once, as Lenient evaluates it (VisitConstant, VisitMember and VisitMethodCall). The value that
                // is checked is the value that is captured: a second evaluation of a method call could return another value or Kind.
                var value = EvaluateExpression(branch);
                value = DateTimeKindChecks.ValidateConditionValue(value, propertyMetadata, context.EntityMetadata, context.EntityTypeName);
                // No metadata for the conversion (the text of Lenient), the compared property for the redaction of the log.
                return CaptureValue(value, context, propertyMetadata: null, redactionMetadata: propertyMetadata);
            }
            default:
                // Any other shape (new, invoke, arithmetic, coalesce) would have to be evaluated once to be checked and translated again to be
                // written. Lenient does not translate these shapes, and the message gives the way out; it names no value.
                throw new UnsupportedExpressionException(
                    $"A conditional value compared with the DateTimeEnforcement.Strict property '{propertyMetadata.PropertyName}' of {context.EntityTypeName ?? "the entity"} " +
                    "must be a constant, a variable or a method call in each branch. Compute the value into a local variable first " +
                    "and use the variable in the conditional.",
                    branch.NodeType);
        }
    }

    /// <summary>
    /// Visits a member expression node (property access like x.PropertyName or x.Address.City).
    /// </summary>
    private string VisitMember(MemberExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        // Check if this is entity property access (x.PropertyName or x.Address.City)
        if (IsEntityPropertyAccess(node, entityParameter))
        {
            // x.Age.Value is the property x.Age, and HasValue is translated where a condition is built (issue #443). Neither is a child attribute of the stored value
            // (for a short, byte, sbyte or ushort property with a Format that was issue #436), and nothing can be read below Value.
            ThrowForMemberBelowNullableValue(node);
            if (IsNullableMember(node, out _))
            {
                return VisitNullableMember(node, entityParameter, context);
            }
            // Check if this is nested property access (x.Address.City)
            if (IsNestedPropertyAccess(node, entityParameter))
            {
                // Nested property access is only valid in filter expressions and condition expressions
                // Not valid in key condition expressions (KeysOnly mode)
                if (context.ValidationMode == ExpressionValidationMode.KeysOnly)
                {
                    throw new InvalidKeyExpressionException(
                        $"Nested property access '{GetNestedPropertyPath(node)}' is not supported in key condition expressions. " +
                        "DynamoDB key conditions only support partition key and sort key attributes. " +
                        "Use nested property access in filter expressions (.WithFilter()) or condition expressions (.Where() on Put/Update/Delete) instead.",
                        node);
                }

                // Build document path for nested access
                return BuildDocumentPathFromMemberChain(node, entityParameter, context);
            }

            // Direct property access (x.PropertyName)
            var propertyName = node.Member.Name;

            // Validate property against entity metadata if available
            if (context.EntityMetadata != null)
            {
                var propertyMetadata = context.EntityMetadata.Properties
                    .FirstOrDefault(p => p.PropertyName == propertyName);

                if (propertyMetadata == null)
                {
                    throw new UnmappedPropertyException(
                        propertyName,
                        entityParameter.Type,
                        node);
                }

                // Check if property is queryable (has supported operations)
                if (propertyMetadata.SupportedOperations != null && 
                    propertyMetadata.SupportedOperations.Length == 0)
                {
                    throw new UnsupportedExpressionException(
                        $"Property '{propertyName}' is marked as non-queryable and cannot be used in expressions. " +
                        $"The property has no supported DynamoDB operations defined.",
                        node);
                }

                // Validate key-only mode for Query().Where()
                // Skip key validation for DynamicEntity - it uses DynamicFields indexer for key access
                // and doesn't have typed key properties to validate against
                if (context.ValidationMode == ExpressionValidationMode.KeysOnly && 
                    context.EntityMetadata?.IsDynamicEntity != true)
                {
                    var isKey = IsKeyProperty(propertyName, propertyMetadata, context);
                    if (!isKey)
                    {
                        throw new InvalidKeyExpressionException(propertyName, node);
                    }
                }

                // Use the DynamoDB attribute name from metadata
                propertyName = propertyMetadata.AttributeName;
            }

            // Generate attribute name placeholder - minimize allocations
            var count = context.AttributeNames.AttributeNames.Count;
            var attributeNamePlaceholder = count < 10 
                ? string.Concat("#attr", count.ToString()) 
                : $"#attr{count}";
            
            context.AttributeNames.WithAttribute(attributeNamePlaceholder, propertyName);
            return attributeNamePlaceholder;
        }

        // This is value capture (accessing a variable or closure)
        // Evaluate the member expression to get its value
        var value = EvaluateExpression(node);
        return CaptureValue(value, context, propertyMetadata: null);
    }

    /// <summary>
    /// Returns true when the node is the <c>Value</c> or <c>HasValue</c> member of a <see cref="Nullable{T}"/> (<c>x.Age.Value</c>, <c>x.Age.HasValue</c>,
    /// <c>x.Items[0].Value</c>). The member of a captured local (<c>maybe.HasValue</c>) is also matched: the callers check that the operand reads the entity.
    /// </summary>
    private static bool IsNullableMember(Expression node, out MemberExpression member)
    {
        if (node is MemberExpression { Member.Name: "Value" or "HasValue", Expression: { } operand } candidate
            && Nullable.GetUnderlyingType(operand.Type) != null)
        {
            member = candidate;
            return true;
        }
        member = null!;
        return false;
    }

    /// <summary>
    /// Returns true when the node is <c>x.Prop.HasValue</c> and <c>Prop</c> is a nullable property of the entity (or of a nested map): the property is returned.
    /// </summary>
    private bool TryGetHasValueOfProperty(Expression node, ParameterExpression entityParameter, out MemberExpression property)
    {
        if (IsNullableMember(node, out var member)
            && member.Member.Name == "HasValue"
            && member.Expression is MemberExpression owner
            && IsEntityPropertyAccess(owner, entityParameter))
        {
            property = owner;
            return true;
        }
        property = null!;
        return false;
    }

    /// <summary>
    /// <c>x.Prop.HasValue</c> is the existence of the attribute: <c>attribute_exists(#prop)</c>, or <c>attribute_not_exists(#prop)</c> when it is negated
    /// (issue #443). The property is visited like the operand of <c>AttributeExists()</c> (an <c>[Encrypted]</c> property is allowed, nothing of its value is sent).
    /// </summary>
    private string TranslateHasValue(MemberExpression property, bool exists, ParameterExpression entityParameter, ExpressionContext context)
    {
        if (context.ValidationMode == ExpressionValidationMode.KeysOnly)
        {
            throw HasValueInKeyCondition(property);
        }
        return TranslateAttributeExistence(property, exists, entityParameter, context);
    }

    /// <summary>
    /// Builds <c>attribute_exists(path)</c> or <c>attribute_not_exists(path)</c> for a property. <c>AttributeExists()</c>, <c>AttributeNotExists()</c> and
    /// <c>HasValue</c> build the same text here.
    /// </summary>
    private string TranslateAttributeExistence(Expression property, bool exists, ParameterExpression entityParameter, ExpressionContext context)
    {
        // An existence check sends no value, so it is allowed on an [Encrypted] property itself,
        // and throws for a path below it (x.Ssn.Length)
        var attributeName = VisitExistenceOperand(property, entityParameter, context);

        // Use StringBuilder to minimize allocations
        var sb = new StringBuilder(attributeName.Length + 23);
        sb.Append(exists ? "attribute_exists(" : "attribute_not_exists(").Append(attributeName).Append(')');
        return sb.ToString();
    }

    /// <summary>
    /// Translates <c>x.Prop.HasValue == true</c>, <c>== false</c>, <c>!= true</c>, <c>!= false</c> and a comparison with a <c>bool</c> variable (either operand order)
    /// into an existence check. Any other comparison of <c>HasValue</c> (with another property or condition of the entity, with a <c>bool?</c> that is null, with
    /// an operator that is not <c>==</c> or <c>!=</c>) throws, because the request that it would build is not the one that the C# expression means (issue #443).
    /// </summary>
    private bool TryTranslateHasValueComparison(BinaryExpression node, ParameterExpression entityParameter, ExpressionContext context, out string translation)
    {
        translation = string.Empty;
        var leftIsHasValue = TryGetHasValueOfProperty(StripConvert(node.Left), entityParameter, out var leftProperty);
        var rightIsHasValue = TryGetHasValueOfProperty(StripConvert(node.Right), entityParameter, out var rightProperty);
        if (!leftIsHasValue && !rightIsHasValue)
        {
            return false;
        }

        var property = leftIsHasValue ? leftProperty : rightProperty;
        var path = GetNestedPropertyPath(property);
        var other = leftIsHasValue ? node.Right : node.Left;
        if (context.ValidationMode == ExpressionValidationMode.KeysOnly)
        {
            throw HasValueInKeyCondition(property);
        }
        if (node.NodeType is not (ExpressionType.Equal or ExpressionType.NotEqual))
        {
            throw HasValueComparisonNotSupported(path, $"the operator '{node.NodeType}' is not supported", node);
        }
        if (leftIsHasValue && rightIsHasValue || ReferencesEntityParameter(other, entityParameter))
        {
            throw HasValueComparisonNotSupported(path, "it is compared with another property or condition of the entity", node);
        }

        var value = EvaluateExpression(other);
        if (value is not bool expected)
        {
            throw HasValueComparisonNotSupported(path, "it is compared with a value that is not true or false", node);
        }

        var exists = node.NodeType == ExpressionType.Equal ? expected : !expected;
        translation = TranslateAttributeExistence(property, exists, entityParameter, context);
        return true;
    }

    private static UnsupportedExpressionException HasValueComparisonNotSupported(string propertyPath, string reason, Expression node) =>
        new(
            $"HasValue of the nullable property '{propertyPath}' can be tested with x.{propertyPath}.HasValue, !x.{propertyPath}.HasValue, or by comparing it with true, false or a bool variable " +
            $"(== or !=), but {reason}. HasValue is translated to attribute_exists, so it cannot be combined with another value in a comparison. " +
            $"Write the conditions separately, for example x.{propertyPath}.HasValue && x.Other == value.",
            node);

    private static InvalidKeyExpressionException HasValueInKeyCondition(MemberExpression property)
    {
        var path = GetNestedPropertyPath(property);
        return new InvalidKeyExpressionException(
            $"HasValue of the nullable property '{path}' is not valid in a key condition: a key condition compares the partition key and the sort key, " +
            $"and DynamoDB has no existence test there. Test the attribute in a filter or a condition instead, " +
            $"for example .WithFilter(x => x.{path}.HasValue) on the query, or Where(x => x.{path}.HasValue) on a Put, Update or Delete.",
            path,
            property);
    }

    /// <summary>
    /// Translates the <c>Value</c> or <c>HasValue</c> member of a nullable that Visit reaches (the shapes that are not handled where a condition is built).
    /// <c>x.Prop.Value</c> is the property <c>x.Prop</c>, with its value conversion, <c>Format</c> and <c>DateTimeKind</c> (issue #443). <c>HasValue</c> here is
    /// a shape that no existence check can express, and a nullable list element or dictionary value has no property to name: both throw.
    /// </summary>
    private string VisitNullableMember(MemberExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        var operand = node.Expression!;
        if (operand is not MemberExpression property || !IsEntityPropertyAccess(property, entityParameter))
        {
            var element = DescribeEntityPath(operand);
            throw new UnsupportedExpressionException(
                $"The {node.Member.Name} member of the nullable element '{element}' cannot be used in an expression: only the {node.Member.Name} member of a nullable property is translated " +
                "(a list element or a dictionary value is not an attribute of the item). Compare the list or dictionary in application code, or use a list function.",
                node);
        }

        if (node.Member.Name == "HasValue")
        {
            if (context.ValidationMode == ExpressionValidationMode.KeysOnly)
            {
                throw HasValueInKeyCondition(property);
            }
            var path = GetNestedPropertyPath(property);
            throw HasValueComparisonNotSupported(path, "it is used here as a value", node);
        }

        return VisitMember(property, entityParameter, context);
    }

    /// <summary>
    /// Rejects a member read below <c>Value</c> of a nullable (<c>x.Created.Value.Year</c>). DynamoDB stores the nullable property as one attribute, so the path
    /// <c>created.Value.Year</c> never exists and the condition would never match (issue #443).
    /// </summary>
    private static void ThrowForMemberBelowNullableValue(MemberExpression node)
    {
        Expression? current = node.Expression;
        while (current != null)
        {
            if (IsNullableMember(current, out var nullableMember))
            {
                var owner = nullableMember.Expression is MemberExpression property ? GetNestedPropertyPath(property) : DescribeEntityPath(nullableMember.Expression!);
                throw new UnsupportedExpressionException(
                    $"'{node.Member.Name}' cannot be read from the {nullableMember.Member.Name} member of the nullable property '{owner}': DynamoDB stores '{owner}' as one attribute, " +
                    $"so the path '{owner}.{nullableMember.Member.Name}.{node.Member.Name}' does not exist. Compare the property itself, for example x.{owner} == value.",
                    node);
            }
            current = current switch
            {
                MemberExpression member => member.Expression,
                MethodCallExpression { Method.Name: "get_Item" } call => call.Object,
                IndexExpression index => index.Object,
                _ => null
            };
        }
    }

    /// <summary>
    /// Rejects the operand <c>Convert(x.Prop.Value, int)</c> where <c>Prop</c> is a nullable enum property. The C# compiler writes the comparison of an enum
    /// as a comparison of its numbers (<c>x.Status.Value == Status.Shipped</c> is <c>Convert(x.Status.Value, int) == 1</c>), which is also the tree of
    /// an explicit <c>(int)x.Status.Value == 1</c>. The enum is stored as its name or number text, so the number would be compared with the wrong text. The comparison
    /// of the property itself (<c>x.Status == Status.Shipped</c>) is translated with the stored text. A comparison with an enum variable that <see cref="UnwrapLiftedProperty"/>
    /// looks through (<c>x.Status.Value == maybeStatus</c>) is not rejected.
    /// </summary>
    private void RejectNullableEnumValueConvertedToANumber(Expression operand, ParameterExpression entityParameter)
    {
        if (operand is not UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion
            || !IsNullableMember(StripConvert(conversion), out var member)
            || member.Member.Name != "Value"
            || member.Expression is not MemberExpression property
            || Nullable.GetUnderlyingType(property.Type) is not { IsEnum: true }
            || !ReferencesEntityParameter(property, entityParameter))
        {
            return;
        }
        var path = GetNestedPropertyPath(property);
        throw new UnsupportedExpressionException(
            $"x.{path}.Value of the nullable enum property '{path}' is compared as a number: the C# compiler converts an enum to its integer type in a comparison, " +
            $"so the stored name (or number text) would be compared with a number. Compare the property itself, for example x.{path} == value.",
            operand);
    }

    /// <summary>
    /// Rejects the operand <c>Convert(x.Prop.Value, T)</c> where <c>Prop</c> is a nullable property that declares a <c>Format</c>. The conversion hides <c>.Value</c> from the
    /// metadata lookup, so the value that it is compared with would be sent without the <c>Format</c> that a Put applies (<c>x.IntD5.Value == 7L</c> would send the
    /// number <c>7</c> where the item stores <c>"00007"</c>) and the condition would match nothing. A conversion that is looked through earlier (the lossless widening of
    /// a <c>short</c>, <c>byte</c>, <c>sbyte</c> or <c>ushort</c> property) never reaches this check.
    /// </summary>
    private void RejectConvertedValueOfFormattedNullable(Expression operand, ParameterExpression entityParameter, ExpressionContext context)
    {
        if (context.EntityMetadata == null
            || operand is not UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked }
            || !IsNullableMember(StripConvert(operand), out var member)
            || member.Member.Name != "Value"
            || member.Expression is not MemberExpression property
            || !IsEntityPropertyAccess(property, entityParameter))
        {
            return;
        }
        var metadata = GetPropertyMetadata(property, entityParameter, context);
        if (metadata?.Format != null)
        {
            var path = GetNestedPropertyPath(property);
            throw new UnsupportedExpressionException(
                $"The Value member of the nullable property '{path}' of {context.EntityTypeName ?? "the entity"} has the Format '{metadata.Format}' and is stored as text, " +
                "but the comparison converts it to another type, so the value cannot be formatted like the stored text. " +
                $"Compare the property with a value of its own type, without a cast, for example x.{path}.Value == value.",
                operand);
        }
    }

    /// <summary>
    /// Rejects a conversion around <c>x.Prop.Value</c> of a nullable property that can change the value: a narrowing or checked cast (<c>(byte)x.IntN.Value</c>),
    /// a conversion to a floating point type that rounds, or a conversion to a type that is not a number. The translator drops conversions, so the condition would compare
    /// the stored number where the C# expression compares the converted one and match other items (issue #443). Only the identity, the lifting to <c>T?</c> and
    /// the lossless widening of a number are looked through. A nullable enum <c>Value</c> that the compiler converts to its number is rejected where the comparison is built.
    /// </summary>
    private static void RejectValueChangingConversionOfNullableValue(Expression body, ParameterExpression entityParameter)
    {
        new ValueConversionChecker(entityParameter).Visit(body);
    }
    private static bool IsValuePreservingConversion(Type from, Type to)
    {
        if (from == to || Nullable.GetUnderlyingType(to) == from)
        {
            return true;
        }
        if (from.IsEnum)
        {
            // Left to the check of the comparison, which says why the number of an enum cannot be compared
            return true;
        }
        var target = Nullable.GetUnderlyingType(to) ?? to;
        if (from == typeof(char))
        {
            return target == typeof(ushort) || target == typeof(int) || target == typeof(uint) || target == typeof(long) || target == typeof(ulong)
                || target == typeof(float) || target == typeof(double) || target == typeof(decimal);
        }
        if (from == typeof(sbyte)) return target == typeof(short) || target == typeof(int) || target == typeof(long) || target == typeof(float) || target == typeof(double) || target == typeof(decimal);
        if (from == typeof(byte)) return target == typeof(short) || target == typeof(ushort) || target == typeof(int) || target == typeof(uint) || target == typeof(long) || target == typeof(ulong) || target == typeof(float) || target == typeof(double) || target == typeof(decimal);
        if (from == typeof(short)) return target == typeof(int) || target == typeof(long) || target == typeof(float) || target == typeof(double) || target == typeof(decimal);
        if (from == typeof(ushort)) return target == typeof(int) || target == typeof(uint) || target == typeof(long) || target == typeof(ulong) || target == typeof(float) || target == typeof(double) || target == typeof(decimal);
        if (from == typeof(int)) return target == typeof(long) || target == typeof(double) || target == typeof(decimal);
        if (from == typeof(uint)) return target == typeof(long) || target == typeof(ulong) || target == typeof(double) || target == typeof(decimal);
        if (from == typeof(long) || from == typeof(ulong)) return target == typeof(decimal);
        if (from == typeof(float)) return target == typeof(double);
        return false;
    }
    private sealed class ValueConversionChecker : ExpressionVisitor
    {
        private readonly ParameterExpression _entityParameter;
        private readonly List<ParameterExpression> _bound = new();
        public ValueConversionChecker(ParameterExpression entityParameter) => _entityParameter = entityParameter;
        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            var count = _bound.Count;
            _bound.AddRange(node.Parameters);
            try
            {
                return base.VisitLambda(node);
            }
            finally
            {
                _bound.RemoveRange(count, _bound.Count - count);
            }
        }
        protected override Expression VisitUnary(UnaryExpression node)
        {
            if (node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
            {
                // A checked conversion throws in C# for a value that does not fit, which a condition cannot do: only the lossless conversions are looked through
                var current = (Expression)node;
                var preserving = true;
                while (current is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion)
                {
                    if (!IsValuePreservingConversion(conversion.Operand.Type, conversion.Type))
                    {
                        preserving = false;
                    }
                    current = conversion.Operand;
                }
                if (!preserving
                    && IsNullableMember(current, out var member)
                    && member.Member.Name == "Value"
                    && member.Expression is MemberExpression property
                    && ReadsEntity(property))
                {
                    var path = GetNestedPropertyPath(property);
                    throw new UnsupportedExpressionException(
                        $"The Value member of the nullable property '{path}' is converted to {node.Type.Name} in this expression, and the conversion can change the number " +
                        $"(a narrowing, checked or rounding cast, or a conversion to another kind of type), so the condition would compare other values than the C# expression does. " +
                        $"Compare the property with a value of its own type, without a cast, for example x.{path}.Value == value.",
                        node);
                }
            }
            return base.VisitUnary(node);
        }
        private bool ReadsEntity(Expression node)
        {
            var reader = new EntityReader(_entityParameter, _bound);
            reader.Visit(node);
            return reader.Reads;
        }
    }
    /// <summary>
    /// For an expression that no translation exists for (an operator, a conditional test or a method call that reads the entity): when it reads the <c>Value</c> or
    /// <c>HasValue</c> member of a nullable property of the entity, returns the exception that names that property (issue #443). Returns null when it does not,
    /// so the caller throws its own message. Nothing is translated here: the shapes stay unsupported, the error says which property made the expression unsupported.
    /// </summary>
    private UnsupportedExpressionException? ThrowForNullableMemberIn(Expression node, ParameterExpression entityParameter, string use)
    {
        var found = FindNullableMemberOfEntity(node, entityParameter);
        if (found == null)
        {
            return null;
        }
        return NullableMemberNotSupported(found, use, node);
    }

    private static UnsupportedExpressionException NullableMemberNotSupported(NullableUse use, string where, Expression node)
    {
        var owner = use.Owner is MemberExpression property ? GetNestedPropertyPath(property) : DescribeEntityPath(use.Owner);
        if (use.Name == "GetValueOrDefault")
        {
            return new UnsupportedExpressionException(
                $"The GetValueOrDefault method of the nullable property '{owner}' cannot be used in {where}: DynamoDB has no default for an attribute that is not there. " +
                $"Test the attribute with x.{owner}.HasValue or x.{owner}.AttributeExists(), or compare the property itself, for example x.{owner} == value.",
                node);
        }
        return new UnsupportedExpressionException(
            $"The {use.Name} member of the nullable property '{owner}' cannot be used in {where}: this shape is not translated to DynamoDB. " +
            $"Test the attribute with x.{owner}.HasValue or x.{owner}.AttributeExists(), or compare the property itself, for example x.{owner} == value " +
            $"(x.{owner}.Value can be compared with ==, !=, <, <=, > and >=, and used with Between).",
            node);
    }
    /// <summary>
    /// A use of a nullable that reads the entity: its <c>Value</c> or <c>HasValue</c> member, or a call of its <c>GetValueOrDefault</c> method (issue #443).
    /// <see cref="Owner"/> is the nullable operand (conversions of the property are looked through for the method).
    /// </summary>
    private sealed record NullableUse(string Name, Expression Owner);
    /// <summary>
    /// Finds the first <c>Value</c> or <c>HasValue</c> member, or <c>GetValueOrDefault</c> call, of a nullable that reads the entity, anywhere in an expression tree
    /// (every node type, nested lambdas included).
    /// With no <paramref name="entityParameter"/>, a use that reads a parameter which no lambda inside the expression declares is found (the entity of an expression
    /// that reached value capture).
    /// </summary>
    private static NullableUse? FindNullableMemberOfEntity(Expression? node, ParameterExpression? entityParameter)
    {
        if (node == null)
        {
            return null;
        }
        var finder = new NullableMemberFinder(entityParameter);
        finder.Visit(node);
        return finder.Found;
    }
    private sealed class NullableMemberFinder : ExpressionVisitor
    {
        private readonly ParameterExpression? _entityParameter;
        private readonly List<ParameterExpression> _bound = new();
        public NullableMemberFinder(ParameterExpression? entityParameter) => _entityParameter = entityParameter;
        public NullableUse? Found { get; private set; }
        public override Expression? Visit(Expression? node) => Found != null ? node : base.Visit(node);
        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            var count = _bound.Count;
            _bound.AddRange(node.Parameters);
            try
            {
                return base.VisitLambda(node);
            }
            finally
            {
                _bound.RemoveRange(count, _bound.Count - count);
            }
        }
        protected override Expression VisitMember(MemberExpression node)
        {
            if (Found == null && IsNullableMember(node, out _) && ReadsEntity(node.Expression))
            {
                Found = new NullableUse(node.Member.Name, node.Expression!);
                return node;
            }
            return base.VisitMember(node);
        }
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (Found == null
                && node.Method.Name == "GetValueOrDefault"
                && node.Object != null
                && Nullable.GetUnderlyingType(node.Object.Type) != null
                && ReadsEntity(node.Object))
            {
                Found = new NullableUse("GetValueOrDefault", StripConvert(node.Object));
                return node;
            }
            return base.VisitMethodCall(node);
        }
        private bool ReadsEntity(Expression? node)
        {
            var reader = new EntityReader(_entityParameter, _bound);
            reader.Visit(node);
            return reader.Reads;
        }
    }
    private sealed class EntityReader : ExpressionVisitor
    {
        private readonly ParameterExpression? _entityParameter;
        private readonly List<ParameterExpression> _bound;

        public EntityReader(ParameterExpression? entityParameter, List<ParameterExpression> bound)
        {
            _entityParameter = entityParameter;
            _bound = bound;
        }

        public bool Reads { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (_entityParameter != null ? node == _entityParameter : !_bound.Contains(node))
            {
                Reads = true;
            }
            return node;
        }
    }

    /// <summary>The path of members below the entity parameter for a message, with <c>[...]</c> for an index (<c>Scores[...]</c>).</summary>
    private static string DescribeEntityPath(Expression node)
    {
        var parts = new List<string>();
        Expression? current = node;
        while (current != null)
        {
            switch (current)
            {
                case MemberExpression member:
                    parts.Insert(0, member.Member.Name);
                    current = member.Expression;
                    break;
                case MethodCallExpression { Method.Name: "get_Item" } call:
                    if (parts.Count > 0)
                    {
                        parts[0] = "[...]" + parts[0];
                    }
                    else
                    {
                        parts.Insert(0, "[...]");
                    }
                    current = call.Object;
                    break;
                case IndexExpression index:
                    parts.Insert(0, "[...]");
                    current = index.Object;
                    break;
                default:
                    current = null;
                    break;
            }
        }
        return string.Join(".", parts).Replace(".[...]", "[...]");
    }

    /// <summary>
    /// Rejects <c>x.Prop.GetValueOrDefault()</c> (with or without a default argument) where <c>Prop</c> is a nullable property (issue #443). A nullable <c>short</c>, <c>byte</c>,
    /// <c>sbyte</c> or <c>ushort</c> property that declares a <c>Format</c> keeps the message of issue #436, which names the property and the <c>Format</c>.
    /// </summary>
    private void ThrowForGetValueOrDefault(MethodCallExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        ThrowForGetValueOrDefaultOfFormattedNumber(node, entityParameter, context);
        // ((long?)x.Age).GetValueOrDefault() is the same call on the property
        if (node.Method.Name == "GetValueOrDefault"
            && node.Object != null
            && StripConvert(node.Object) is MemberExpression nullableProperty
            && Nullable.GetUnderlyingType(nullableProperty.Type) != null
            && IsEntityPropertyAccess(nullableProperty, entityParameter))
        {
            var path = GetNestedPropertyPath(nullableProperty);
            throw new UnsupportedExpressionException(
                $"GetValueOrDefault of the nullable property '{path}' of {context.EntityTypeName ?? "the entity"} cannot be used in an expression: " +
                "DynamoDB has no default for an attribute that is not there. " +
                $"Test the attribute with x.{path}.HasValue or x.{path}.AttributeExists(), or compare the property itself, for example x.{path} == value.",
                node);
        }
    }
    /// <summary>
    /// Rejects <c>x.Prop.GetValueOrDefault()</c> where <c>Prop</c> is a nullable <c>short</c>, <c>byte</c>, <c>sbyte</c> or <c>ushort</c> property
    /// that declares a <c>Format</c> (issue #436), with the property and the <c>Format</c> named.
    /// </summary>
    private void ThrowForGetValueOrDefaultOfFormattedNumber(MethodCallExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        if (context.EntityMetadata == null
            || node.Method.Name != "GetValueOrDefault"
            || node.Object == null
            || StripConvert(node.Object) is not MemberExpression property
            || Nullable.GetUnderlyingType(property.Type) is not { } underlying
            || !FormattedNumberValue.IsSmallIntegerType(underlying)
            || !IsEntityPropertyAccess(property, entityParameter))
        {
            return;
        }
        var metadata = GetPropertyMetadata(property, entityParameter, context);
        if (metadata?.Format != null)
        {
            throw new UnsupportedExpressionException(
                $"Property '{metadata.PropertyName}' of {context.EntityTypeName ?? "the entity"} has the Format '{metadata.Format}' and is stored as text, " +
                "so its GetValueOrDefault method cannot be used in an expression: the stored attribute would be compared without the Format. " +
                $"Use the property itself, for example x.{metadata.PropertyName} == value.",
                node);
        }
    }
    /// <summary>
    /// Gets a human-readable path string for a nested property access (for error messages).
    /// </summary>
    /// <param name="node">The member expression.</param>
    /// <returns>A string like "Address.City".</returns>
    private static string GetNestedPropertyPath(MemberExpression node)
    {
        var parts = new List<string>();
        Expression? current = node;
        while (current is MemberExpression member)
        {
            parts.Add(member.Member.Name);
            current = member.Expression;
        }
        parts.Reverse();
        return string.Join(".", parts);
    }

    /// <summary>
    /// Determines if a property is a key property for the current query context.
    /// When querying a GSI (IndexName is set), checks if the property is the GSI's partition or sort key.
    /// Otherwise, checks if the property is the main table's partition or sort key.
    /// </summary>
    /// <param name="propertyName">The C# property name to check.</param>
    /// <param name="propertyMetadata">The property metadata from entity metadata.</param>
    /// <param name="context">The expression context containing index information.</param>
    /// <returns>True if the property is a key property for the current query context.</returns>
    private bool IsKeyProperty(string propertyName, PropertyMetadata propertyMetadata, ExpressionContext context)
    {
        // If querying a GSI, check if the property is a key in that GSI
        if (!string.IsNullOrEmpty(context.IndexName) && context.EntityMetadata?.Indexes != null)
        {
            var indexMetadata = context.EntityMetadata.Indexes
                .FirstOrDefault(i => string.Equals(i.IndexName, context.IndexName, StringComparison.OrdinalIgnoreCase));
            
            if (indexMetadata != null)
            {
                // Check if this property is the GSI partition key or sort key
                var isGsiKey = string.Equals(indexMetadata.PartitionKeyProperty, propertyName, StringComparison.Ordinal) ||
                               string.Equals(indexMetadata.SortKeyProperty, propertyName, StringComparison.Ordinal);
                return isGsiKey;
            }
        }
        
        // Fall back to main table key validation
        return propertyMetadata.IsPartitionKey || propertyMetadata.IsSortKey;
    }

    /// <summary>
    /// Visits a constant expression node.
    /// </summary>
    private string VisitConstant(ConstantExpression node, ExpressionContext context)
    {
        return CaptureValue(node.Value, context, propertyMetadata: null);
    }

    /// <summary>
    /// Translates a boolean member expression into a valid DynamoDB equality condition.
    /// Converts a bare boolean attribute path (e.g., <c>#attr0</c>) into an equality comparison
    /// against a boolean literal value (e.g., <c>#attr0 = :p0</c>).
    /// </summary>
    /// <param name="attributePath">The already-visited attribute path string (e.g., <c>#attr0</c> or <c>#attr0.#attr1</c>).</param>
    /// <param name="boolValue">The boolean literal value to compare against (true or false).</param>
    /// <param name="context">The expression context for registering attribute values.</param>
    /// <returns>A valid DynamoDB condition string in the form <c>{attributePath} = :pN</c>.</returns>
    private string TranslateBooleanMemberAsCondition(string attributePath, bool boolValue, ExpressionContext context)
    {
        // Register the BOOL attribute value
        var attributeValue = new AttributeValue { BOOL = boolValue, IsBOOLSet = true };
        var parameterName = context.ParameterGenerator.GenerateParameterName();
        context.AttributeValues.AttributeValues.Add(parameterName, attributeValue);

        // Build the equality condition string: "{attributePath} = {parameterName}"
        var sb = new StringBuilder(attributePath.Length + parameterName.Length + 3);
        sb.Append(attributePath).Append(" = ").Append(parameterName);
        return sb.ToString();
    }

    /// <summary>
    /// Visits a binary operand, detecting bare boolean member expressions and translating
    /// them as equality comparisons with <c>true</c> instead of returning just the attribute path.
    /// </summary>
    /// <param name="operand">The operand expression from a binary AND/OR node.</param>
    /// <param name="entityParameter">The entity lambda parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>A translated DynamoDB expression string for the operand.</returns>
    private string VisitBinaryOperandWithBooleanCheck(Expression operand, ParameterExpression entityParameter, ExpressionContext context)
    {
        // Strip potential Convert/ConvertChecked wrapper
        var actualOperand = operand;
        if (actualOperand.NodeType == ExpressionType.Convert || actualOperand.NodeType == ExpressionType.ConvertChecked)
        {
            actualOperand = ((UnaryExpression)actualOperand).Operand;
        }

        // Check if operand is a bare boolean member expression
        if (actualOperand is MemberExpression
            && actualOperand.Type == typeof(bool)
            && IsEntityPropertyAccess(actualOperand, entityParameter))
        {
            // x.Age.HasValue in && and || is attribute_exists(age) (issue #443)
            if (TryGetHasValueOfProperty(actualOperand, entityParameter, out var hasValueProperty))
            {
                return TranslateHasValue(hasValueProperty, exists: true, entityParameter, context);
            }
            var attributePath = Visit(operand, entityParameter, context);
            return TranslateBooleanMemberAsCondition(attributePath, true, context);
        }

        // Also handle negated boolean: !x.BoolProp in AND/OR
        // This is already handled by VisitUnary (task 3.2), so normal Visit will produce the correct result

        return Visit(operand, entityParameter, context);
    }

    /// <summary>
    /// Visits a unary expression node (operators like !).
    /// </summary>
    private string VisitUnary(UnaryExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        if (node.NodeType == ExpressionType.Not)
        {
            // Check if operand is a bare boolean member expression (entity property access)
            // Strip potential Convert/ConvertChecked wrapper to get the actual operand
            var actualOperand = node.Operand;
            if (actualOperand.NodeType == ExpressionType.Convert || actualOperand.NodeType == ExpressionType.ConvertChecked)
            {
                actualOperand = ((UnaryExpression)actualOperand).Operand;
            }

            if (actualOperand is MemberExpression
                && actualOperand.Type == typeof(bool)
                && IsEntityPropertyAccess(actualOperand, entityParameter))
            {
                // !x.Age.HasValue is attribute_not_exists(age) (issue #443)
                if (TryGetHasValueOfProperty(actualOperand, entityParameter, out var hasValueProperty))
                {
                    return TranslateHasValue(hasValueProperty, exists: false, entityParameter, context);
                }
                // Visit the operand to get the attribute path (e.g., "#attr0" or "#attr0.#attr1")
                var attributePath = Visit(node.Operand, entityParameter, context);
                // Translate as equality comparison with false
                return TranslateBooleanMemberAsCondition(attributePath, false, context);
            }

            // Non-boolean operands (comparisons, method calls) get NOT(...) wrapping
            string operand;
            context.BlindIndexUnsafeDepth++;
            try
            {
                operand = Visit(node.Operand, entityParameter, context);
            }
            finally
            {
                context.BlindIndexUnsafeDepth--;
            }
            
            // Use StringBuilder to minimize allocations
            var sb = new StringBuilder(operand.Length + 6);
            sb.Append("NOT (").Append(operand).Append(')');
            return sb.ToString();
        }

        // Handle type conversions (like nullable to non-nullable)
        if (node.NodeType == ExpressionType.Convert || node.NodeType == ExpressionType.ConvertChecked)
        {
            return Visit(node.Operand, entityParameter, context);
        }

        throw ThrowForNullableMemberIn(node, entityParameter, $"the operator '{node.NodeType}'")
            ?? new UnsupportedExpressionException(
            $"Unary operator '{node.NodeType}' is not supported in DynamoDB expressions. " +
            $"Supported operators: ! (NOT).",
            node);
    }

    /// <summary>
    /// Visits a conditional expression node (ternary operator: condition ? trueValue : falseValue).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Conditional expressions allow dynamic filter inclusion based on runtime flags.
    /// The condition is evaluated at translation time (not in DynamoDB), so it must not
    /// reference the entity parameter.
    /// </para>
    /// <para><strong>Supported Patterns:</strong></para>
    /// <list type="bullet">
    /// <item><description>x => flag ? x.Field == value : true - omits filter when flag is false</description></item>
    /// <item><description>x => flag ? x.FieldA == valueA : x.FieldB == valueB - selects branch based on flag</description></item>
    /// </list>
    /// <para><strong>Unsupported Patterns:</strong></para>
    /// <list type="bullet">
    /// <item><description>x => x.SomeProperty ? trueExpr : falseExpr - condition references entity</description></item>
    /// </list>
    /// </remarks>
    /// <param name="node">The conditional expression node.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>The translated DynamoDB expression string, or empty string if the filter should be omitted.</returns>
    /// <exception cref="UnsupportedExpressionException">Thrown when the condition references the entity parameter or evaluates to constant false.</exception>
    private string VisitConditional(ConditionalExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        // The condition must not reference the entity parameter - it must be evaluable at translation time
        if (ReferencesEntityParameter(node.Test, entityParameter))
        {
            throw ThrowForNullableMemberIn(node.Test, entityParameter, "the test of a conditional expression")
                ?? new UnsupportedExpressionException(
                "Conditional test cannot reference entity properties. " +
                "Use captured variables or constants for the condition. " +
                "Example: 'x => someFlag ? x.Field == value : true' is valid, " +
                "but 'x => x.SomeProperty ? trueExpr : falseExpr' is not.",
                node);
        }

        // Evaluate the test condition at translation time
        bool testResult;
        try
        {
            var testValue = EvaluateExpression(node.Test);
            testResult = testValue is bool b ? b : Convert.ToBoolean(testValue);
        }
        catch (Exception ex)
        {
            throw new ExpressionTranslationException(
                $"Failed to evaluate conditional test expression: {ex.Message}",
                node);
        }

        if (testResult)
        {
            // Condition is true - check if true branch is constant true (skip filter)
            if (IsConstantTrue(node.IfTrue))
            {
                // Return empty string to signal that this part of the filter should be omitted
                return string.Empty;
            }
            
            // Check if true branch is constant false (would return no results)
            if (IsConstantFalse(node.IfTrue))
            {
                throw new UnsupportedExpressionException(
                    "Filter expression evaluates to constant false, which would return no results. " +
                    "Remove the filter or fix the condition.",
                    node);
            }
            
            // Process the true branch
            return Visit(node.IfTrue, entityParameter, context);
        }
        else
        {
            // Condition is false - check if false branch is constant true (skip filter)
            if (IsConstantTrue(node.IfFalse))
            {
                // Return empty string to signal that this part of the filter should be omitted
                return string.Empty;
            }
            
            // Check if false branch is constant false (would return no results)
            if (IsConstantFalse(node.IfFalse))
            {
                throw new UnsupportedExpressionException(
                    "Filter expression evaluates to constant false, which would return no results. " +
                    "Remove the filter or fix the condition.",
                    node);
            }

            // Process the false branch
            return Visit(node.IfFalse, entityParameter, context);
        }
    }

    /// <summary>
    /// Checks if an expression is a constant true value.
    /// </summary>
    /// <param name="expression">The expression to check.</param>
    /// <returns>True if the expression is constant true, false otherwise.</returns>
    private bool IsConstantTrue(Expression expression)
    {
        if (expression is ConstantExpression constant && constant.Value is bool b)
        {
            return b;
        }
        return false;
    }

    /// <summary>
    /// Checks if an expression is a constant false value.
    /// </summary>
    /// <param name="expression">The expression to check.</param>
    /// <returns>True if the expression is constant false, false otherwise.</returns>
    private bool IsConstantFalse(Expression expression)
    {
        if (expression is ConstantExpression constant && constant.Value is bool b)
        {
            return !b;
        }
        return false;
    }

    /// <summary>
    /// Handles conditional filter patterns where one operand is a local boolean condition
    /// and the other references entity properties.
    /// </summary>
    /// <remarks>
    /// <para><strong>Supported Patterns:</strong></para>
    /// <list type="bullet">
    /// <item><description>OR with local condition: (localCondition || x.Property == value) - skip filter when local is true</description></item>
    /// <item><description>AND with local condition: (localCondition &amp;&amp; x.Property == value) - include filter only when local is true</description></item>
    /// </list>
    /// </remarks>
    /// <param name="node">The binary expression node.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="leftReferencesEntity">Whether the left operand references the entity parameter.</param>
    /// <param name="rightReferencesEntity">Whether the right operand references the entity parameter.</param>
    /// <returns>The translated DynamoDB expression string, or empty string if the filter should be omitted.</returns>
    /// <exception cref="ExpressionTranslationException">Thrown when the local condition cannot be evaluated.</exception>
    private string HandleConditionalFilterPattern(
        BinaryExpression node,
        ParameterExpression entityParameter,
        ExpressionContext context,
        bool leftReferencesEntity,
        bool rightReferencesEntity)
    {
        var localOperand = leftReferencesEntity ? node.Right : node.Left;
        var entityOperand = leftReferencesEntity ? node.Left : node.Right;

        // Evaluate the local operand
        bool localValue;
        try
        {
            var evaluated = EvaluateExpression(localOperand);
            localValue = evaluated is bool b ? b : Convert.ToBoolean(evaluated);
        }
        catch (Exception ex)
        {
            throw new ExpressionTranslationException(
                $"Failed to evaluate local condition in filter expression: {ex.Message}",
                node);
        }

        if (node.NodeType == ExpressionType.OrElse)
        {
            // OR pattern: (localCondition || entityFilter)
            // If local is true → skip filter (return sentinel for "true in OR")
            // If local is false → apply entity filter
            if (localValue)
            {
                return SkipDueToTrueInOr;
            }
            return Visit(entityOperand, entityParameter, context);
        }
        else // AndAlso
        {
            // AND pattern: (localCondition && entityFilter)
            // If local is true → apply entity filter
            // If local is false → skip filter (return sentinel for "false in AND")
            if (localValue)
            {
                return Visit(entityOperand, entityParameter, context);
            }
            return SkipDueToFalseInAnd;
        }
    }

    /// <summary>
    /// Evaluates and handles a fully local boolean expression where neither operand references the entity.
    /// </summary>
    /// <remarks>
    /// <para>
    /// When both operands of a logical expression don't reference the entity parameter,
    /// the entire expression can be evaluated at translation time.
    /// </para>
    /// <para>
    /// If the expression evaluates to true, a sentinel is returned to indicate the skip reason.
    /// If the expression evaluates to false, an exception is thrown because a constant false
    /// filter would return no results.
    /// </para>
    /// </remarks>
    /// <param name="node">The binary expression node.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>Sentinel value if the expression evaluates to true.</returns>
    /// <exception cref="UnsupportedExpressionException">Thrown when the expression evaluates to constant false.</exception>
    /// <exception cref="ExpressionTranslationException">Thrown when the expression cannot be evaluated.</exception>
    private string EvaluateAndHandleLocalBooleanExpression(
        BinaryExpression node,
        ExpressionContext context)
    {
        bool result;
        try
        {
            var evaluated = EvaluateExpression(node);
            result = evaluated is bool b ? b : Convert.ToBoolean(evaluated);
        }
        catch (Exception ex)
        {
            throw new ExpressionTranslationException(
                $"Failed to evaluate local boolean expression: {ex.Message}",
                node);
        }

        if (result)
        {
            // Expression evaluates to true - return sentinel based on operator
            // For OR: true is absorbing (true OR x = true)
            // For AND: true is identity (true AND x = x)
            return node.NodeType == ExpressionType.OrElse ? SkipDueToTrueInOr : SkipDueToTrueInOr;
        }
        else
        {
            // Expression evaluates to false - this would filter out everything
            throw new UnsupportedExpressionException(
                "Filter expression evaluates to constant false, which would return no results. " +
                "Remove the filter or fix the condition.",
                node);
        }
    }

    /// <summary>
    /// Visits a method call expression node.
    /// </summary>
    private string VisitMethodCall(MethodCallExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        // Check if this is a DynamoDB function call (string.StartsWith, string.Contains, Between, etc.)
        if (IsDynamoDbFunction(node, entityParameter, context, out var dynamoDbFunction))
        {
            return dynamoDbFunction!;
        }

        // A short, byte, sbyte or ushort property with a Format is stored as text: CompareTo on it cannot be translated (issue #436)
        if (node.Method.Name == "CompareTo" && node.Object != null && context.EntityMetadata != null)
        {
            var compared = StripConvert(node.Object);
            if (compared is MemberExpression { Member.Name: "Value", Expression: MemberExpression nullableProperty }
                && Nullable.GetUnderlyingType(nullableProperty.Type) != null)
            {
                compared = nullableProperty;
            }
            if (IsEntityPropertyAccess(compared, entityParameter) && FormattedNumberValue.IsSmallIntegerType(compared.Type))
            {
                var comparedMetadata = GetPropertyMetadata(compared, entityParameter, context);
                if (comparedMetadata?.Format != null)
                {
                    throw new UnsupportedExpressionException(
                        $"Property '{comparedMetadata.PropertyName}' of {context.EntityTypeName ?? "the entity"} has the Format '{comparedMetadata.Format}' and is stored as text, " +
                        "so CompareTo cannot be translated: it would compare the number where the stored text is compared as text. " +
                        "Use ==, !=, <, <=, > or >= with a number, or Between with bounds of the property type.",
                        node);
                }
            }
        }
        // x.Age.GetValueOrDefault() has no DynamoDB counterpart (issues #436 and #443)
        ThrowForGetValueOrDefault(node, entityParameter, context);
        // Reject method calls that reference the entity parameter
        if (ReferencesEntityParameter(node, entityParameter))
        {
            throw ThrowForNullableMemberIn(node, entityParameter, $"a call of the method '{node.Method.Name}'")
                ?? new UnsupportedExpressionException(
                $"Method '{node.Method.Name}' cannot reference the entity parameter or its properties. " +
                $"DynamoDB expressions cannot execute C# methods with entity data. " +
                $"Only constants and captured variables are allowed on the right side of comparisons. " +
                $"Example: 'x => x.Id == userId' is valid, but 'x => x.Id == myFunction(x)' is not.",
                node);
        }

        // If the method doesn't reference the entity parameter, it's a value capture
        // Evaluate the method call and capture its result
        var value = EvaluateExpression(node);
        return CaptureValue(value, context, propertyMetadata: null);
    }

    /// <summary>
    /// Checks if a method call is a geospatial query method from GeoHashQueryExtensions.
    /// </summary>
    /// <param name="node">The method call expression.</param>
    /// <returns>True if this is a geospatial method, false otherwise.</returns>
    private bool IsGeospatialMethod(MethodCallExpression node)
    {
        var declaringType = node.Method.DeclaringType;
        return declaringType?.FullName == "Oproto.FluentDynamoDb.Geospatial.GeoHash.GeoHashQueryExtensions";
    }

    /// <summary>
    /// Checks if a method call is a DynamoDB function and translates it.
    /// </summary>
    /// <param name="node">The method call expression.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="dynamoDbFunction">The translated DynamoDB function string.</param>
    /// <returns>True if this is a DynamoDB function, false otherwise.</returns>
    private bool IsDynamoDbFunction(MethodCallExpression node, ParameterExpression entityParameter, ExpressionContext context, out string? dynamoDbFunction)
    {
        dynamoDbFunction = null;

        // Check if this is a geospatial method
        if (IsGeospatialMethod(node))
        {
            dynamoDbFunction = TranslateGeospatialMethod(node, entityParameter, context);
            return true;
        }

        // Check if this is a dynamic field existence check (Exists/NotExists)
        if (IsDynamicFieldExistenceCheck(node, entityParameter, context, out dynamoDbFunction))
        {
            return true;
        }

        // Check if this is a string function on a dynamic field (StartsWith/Contains)
        if (IsDynamicFieldStringFunction(node, entityParameter, context, out dynamoDbFunction))
        {
            return true;
        }

        // string.StartsWith(value) -> begins_with(attr, value)
        if (node.Method.Name == "StartsWith" && 
            node.Method.DeclaringType == typeof(string) &&
            node.Arguments.Count == 1)
        {
            // The object is the string property (x.Name)
            // The argument is the value to check
            if (node.Object != null && IsEntityPropertyAccess(node.Object, entityParameter))
            {
                var propertyMetadata = GetPropertyMetadata(node.Object, entityParameter, context);
                var attributeName = Visit(node.Object, entityParameter, context);
                var value = VisitWithPropertyMetadata(node.Arguments[0], entityParameter, context, propertyMetadata);
                
                // Use StringBuilder to minimize allocations
                var sb = new StringBuilder(attributeName.Length + value.Length + 16);
                sb.Append("begins_with(").Append(attributeName).Append(", ").Append(value).Append(')');
                dynamoDbFunction = sb.ToString();
                return true;
            }
        }

        // string.Contains(value) -> contains(attr, value)
        if (node.Method.Name == "Contains" && 
            node.Method.DeclaringType == typeof(string) &&
            node.Arguments.Count == 1)
        {
            // The object is the string property (x.Tags)
            // The argument is the value to check
            if (node.Object != null && IsEntityPropertyAccess(node.Object, entityParameter))
            {
                var propertyMetadata = GetPropertyMetadata(node.Object, entityParameter, context);
                var attributeName = Visit(node.Object, entityParameter, context);
                var value = VisitWithPropertyMetadata(node.Arguments[0], entityParameter, context, propertyMetadata);
                
                // Use StringBuilder to minimize allocations
                var sb = new StringBuilder(attributeName.Length + value.Length + 13);
                sb.Append("contains(").Append(attributeName).Append(", ").Append(value).Append(')');
                dynamoDbFunction = sb.ToString();
                return true;
            }
        }

        // string.CompareOrdinal(str1, str2) and string.CompareTo(str) - used for string comparisons
        // These are NOT DynamoDB functions - they're handled specially in VisitBinary
        // to translate patterns like x.SortKey.CompareTo("value") >= 0 to: #attr >= :p0

        // Between(low, high) -> attr BETWEEN low AND high
        if (node.Method.Name == "Between" && 
            node.Method.DeclaringType == typeof(DynamoDbExpressionExtensions) &&
            node.Arguments.Count == 3)
        {
            // First argument is the value (x.Age)
            // Second and third arguments are low and high bounds
            // A short, byte, sbyte or ushort property with a Format that Between promoted to int (x.Short.Between(1, 9)) is looked through,
            // so both bounds are converted to the property type and formatted (issue #436)
            var betweenValue = UnwrapFormattedNumberWidening(node.Arguments[0], entityParameter, context);
            if (IsEntityPropertyAccess(betweenValue, entityParameter))
            {
                var propertyMetadata = GetPropertyMetadata(betweenValue, entityParameter, context);
                var attributeName = Visit(betweenValue, entityParameter, context);
                var low = VisitWithPropertyMetadata(node.Arguments[1], entityParameter, context, propertyMetadata);
                var high = VisitWithPropertyMetadata(node.Arguments[2], entityParameter, context, propertyMetadata);
                
                // Use StringBuilder to minimize allocations
                var sb = new StringBuilder(attributeName.Length + low.Length + high.Length + 17);
                sb.Append(attributeName).Append(" BETWEEN ").Append(low).Append(" AND ").Append(high);
                dynamoDbFunction = sb.ToString();
                return true;
            }
        }

        // AttributeExists() -> attribute_exists(attr)
        if (node.Method.Name == "AttributeExists" && 
            node.Method.DeclaringType == typeof(DynamoDbExpressionExtensions) &&
            node.Arguments.Count == 1)
        {
            // The argument is the property (x.OptionalField)
            if (IsEntityPropertyAccess(node.Arguments[0], entityParameter))
            {
                // An existence check sends no value, so it is allowed on an [Encrypted] property itself,
                // and throws for a path below it (x.Ssn.Length)
                dynamoDbFunction = TranslateAttributeExistence(node.Arguments[0], exists: true, entityParameter, context);
                return true;
            }
        }

        // AttributeNotExists() -> attribute_not_exists(attr)
        if (node.Method.Name == "AttributeNotExists" && 
            node.Method.DeclaringType == typeof(DynamoDbExpressionExtensions) &&
            node.Arguments.Count == 1)
        {
            // The argument is the property (x.OptionalField)
            if (IsEntityPropertyAccess(node.Arguments[0], entityParameter))
            {
                dynamoDbFunction = TranslateAttributeExistence(node.Arguments[0], exists: false, entityParameter, context);
                return true;
            }
        }

        // Size() -> size(attr)
        if (node.Method.Name == "Size" && 
            node.Method.DeclaringType == typeof(DynamoDbExpressionExtensions) &&
            node.Arguments.Count == 1)
        {
            // The argument is the collection property (x.Items)
            if (IsEntityPropertyAccess(node.Arguments[0], entityParameter))
            {
                var attributeName = Visit(node.Arguments[0], entityParameter, context);
                
                // Use StringBuilder to minimize allocations
                var sb = new StringBuilder(attributeName.Length + 7);
                sb.Append("size(").Append(attributeName).Append(')');
                dynamoDbFunction = sb.ToString();
                return true;
            }
        }

        return false;
    }
    
    /// <summary>
    /// Returns the path (for example <c>Ssn</c> or <c>Profile.TaxId</c>) of the <c>[Encrypted]</c> property that an
    /// expression reads, or null when the expression is not an entity property or the property is not encrypted.
    /// A top-level property is encrypted when its entity metadata says so (so a projection follows its source entity).
    /// A member of a nested map is encrypted when it carries <see cref="EncryptedAttribute"/>.
    /// </summary>
    private string? GetEncryptedPropertyPath(Expression node, ParameterExpression entityParameter, ExpressionContext context) =>
        GetEncryptedPropertyPath(node, entityParameter, context, out _);

    /// <summary>
    /// Same as above. <paramref name="endsAtEncryptedMember"/> is true when the operand IS the first encrypted member
    /// (<c>x.Ssn</c>, <c>x.Profile.TaxId</c>, possibly under a Convert) and false when something sits below it
    /// (<c>x.Ssn.Length</c>, <c>x.Where.SpatialIndex</c>, <c>x.Tags[0]</c>, <c>x.Ssn.Trim()</c>). The stored attribute
    /// is one binary ciphertext, so a path below it addresses nothing that DynamoDB can see.
    /// </summary>
    private string? GetEncryptedPropertyPath(
        Expression node,
        ParameterExpression entityParameter,
        ExpressionContext context,
        out bool endsAtEncryptedMember)
    {
        endsAtEncryptedMember = false;
        // A property path: x.Prop, x.Map.Member, x.List[0], x.Prop.Length
        var inner = StripConvert(node);
        if (inner is not (MemberExpression or IndexExpression) &&
            inner is not MethodCallExpression { Method.Name: "get_Item" })
        {
            return null;
        }

        var members = new List<MemberExpression>();
        Expression? current = inner;
        while (current != null && current != entityParameter)
        {
            if (current is MemberExpression member)
            {
                members.Add(member);
                current = member.Expression;
            }
            else if (current is MethodCallExpression { Method.Name: "get_Item" } indexerCall)
            {
                current = indexerCall.Object;
            }
            else if (current is IndexExpression indexExpression)
            {
                current = indexExpression.Object;
            }
            else
            {
                break;
            }
        }

        // The path must start at the entity parameter: a captured variable or a call is a value, not a property
        if (current != entityParameter)
        {
            return null;
        }

        // The members are collected from the leaf to the root. The path ends at the first encrypted member
        // (x.Profile.TaxId, and Ssn for x.Ssn.Length), so the message names the property that is encrypted.
        var names = new List<string>(members.Count);
        for (var i = members.Count - 1; i >= 0; i--)
        {
            var member = members[i];
            names.Add(member.Member.Name);
            bool encrypted;
            if (member.Expression == entityParameter)
            {
                var propertyMetadata = context.EntityMetadata?.Properties
                    .FirstOrDefault(p => p.PropertyName == member.Member.Name);
                encrypted = propertyMetadata != null
                    ? propertyMetadata.IsEncrypted
                    : member.Member.IsDefined(typeof(EncryptedAttribute), inherit: true);
            }
            else
            {
                encrypted = member.Member.IsDefined(typeof(EncryptedAttribute), inherit: true);
            }

            if (encrypted)
            {
                // members[0] is the leaf: the operand ends at this member only when it is the leaf itself
                // (an indexer, a call or a Convert above it is not a MemberExpression, so it is not the leaf).
                endsAtEncryptedMember = i == 0 && ReferenceEquals(inner, member);
                return string.Join(".", names);
            }
        }

        return null;
    }

    /// <summary>
    /// Throws when the expression reads an <c>[Encrypted]</c> property (see <see cref="GetEncryptedPropertyPath"/>).
    /// </summary>
    private void RejectIfEncrypted(Expression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        if (!context.RejectBlindIndexedProperties)
        {
            // A blind index and its source can only be compared for equality (the search path translates that before it gets here)
            var searched = GetBlindIndexedRootProperty(node, entityParameter, context);
            if (searched != null)
            {
                throw BlindIndexEqualityOnly(searched, node);
            }
        }

        if (context.RejectBlindIndexedProperties)
        {
            var blindIndexed = GetBlindIndexedRootProperty(node, entityParameter, context);
            if (blindIndexed != null)
            {
                throw new UnsupportedExpressionException(
                    $"Property '{blindIndexed}' has a blind index (or is one). Conditions on a blind-indexed property are not supported in a " +
                    "write (Put, Update, Delete or ConditionCheck), because the condition would compare the stored index text or the encrypted " +
                    "source. AttributeExists() and AttributeNotExists() are supported on the property itself.");
            }
        }

        var encryptedProperty = GetEncryptedPropertyPath(node, entityParameter, context);
        if (encryptedProperty != null)
        {
            throw EncryptedPropertyInExpression(encryptedProperty, node);
        }
    }

    /// <summary>
    /// The name of the entity property that an operand reads (the first member below the entity parameter) when that property is
    /// a blind index or the source of one, otherwise null.
    /// </summary>
    private static string? GetBlindIndexedRootProperty(Expression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        if (context.EntityMetadata == null)
        {
            return null;
        }

        var current = StripConvert(node);
        string? root = null;
        while (current != null && current != entityParameter)
        {
            if (current is MemberExpression member)
            {
                root = member.Member.Name;
                current = member.Expression;
            }
            else if (current is MethodCallExpression { Method.Name: "get_Item" } indexerCall)
            {
                current = indexerCall.Object;
            }
            else if (current is IndexExpression indexExpression)
            {
                current = indexExpression.Object;
            }
            else
            {
                return null;
            }
        }

        if (current != entityParameter || root == null)
        {
            return null;
        }

        var property = context.EntityMetadata.Properties.FirstOrDefault(p => p.PropertyName == root);
        return property is { BlindIndex: not null } or { BoundBlindIndexes.Count: > 0 } ? root : null;
    }

    /// <summary>
    /// For <c>x.Secret == null</c> and <c>x.Secret != null</c> (either operand order, the null can be a captured variable)
    /// returns true and a copy of the comparison whose non-entity operand is the null constant that was evaluated once.
    /// The translation sends no data about the property, so an <c>[Encrypted]</c> property is allowed there.
    /// </summary>
    private bool TryFreezeNullComparisonOfEncryptedProperty(
        BinaryExpression node,
        ParameterExpression entityParameter,
        ExpressionContext context,
        out BinaryExpression frozenNode)
    {
        frozenNode = node;
        if (node.NodeType != ExpressionType.Equal && node.NodeType != ExpressionType.NotEqual)
        {
            return false;
        }
        // Only the encrypted property itself is allowed. A path below it (x.Ssn.Length == null) is left to
        // VisitComparison, which rejects it.
        if (GetEncryptedPropertyPath(node.Left, entityParameter, context, out var leftIsTheProperty) != null)
        {
            if (!leftIsTheProperty || ReferencesEntityParameter(node.Right, entityParameter) || EvaluateExpression(node.Right) != null)
            {
                return false;
            }
            frozenNode = node.Update(node.Left, node.Conversion, Expression.Constant(null, node.Right.Type));
            return true;
        }
        if (GetEncryptedPropertyPath(node.Right, entityParameter, context, out var rightIsTheProperty) != null)
        {
            if (!rightIsTheProperty || ReferencesEntityParameter(node.Left, entityParameter) || EvaluateExpression(node.Left) != null)
            {
                return false;
            }
            frozenNode = node.Update(Expression.Constant(null, node.Left.Type), node.Conversion, node.Right);
            return true;
        }
        return false;
    }
    /// <summary>
    /// Builds the exception for an <c>[Encrypted]</c> property used in a comparison. The message names the property and never contains the value.
    /// </summary>
    private static UnsupportedExpressionException EncryptedPropertyInExpression(string propertyPath, Expression? expression)
    {
        return new UnsupportedExpressionException(
            $"Property '{propertyPath}' is marked [Encrypted] and cannot be compared in a key, filter or condition expression. " +
            "The stored attribute is ciphertext that is different on every write, so the comparison can never match, " +
            "and the plaintext value would be sent to DynamoDB. Encrypted attributes cannot be searched or measured on the server " +
            "(Size() would see the ciphertext length). Read the items and compare the decrypted values in application code, " +
            "or filter on a separate attribute that is not encrypted. AttributeExists(), AttributeNotExists() and a comparison with null " +
            "are supported on the encrypted property itself, not on a member or element of it.",
            expression);
    }

    /// <summary>
    /// Gets property metadata for an entity property access expression.
    /// </summary>
    private PropertyMetadata? GetPropertyMetadata(Expression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        // x.Age.Value has the metadata of x.Age (issue #443)
        if (IsNullableMember(node, out var valueMember) && valueMember.Member.Name == "Value" && valueMember.Expression is MemberExpression valueOwner)
        {
            node = valueOwner;
        }
        if (!IsEntityPropertyAccess(node, entityParameter) || context.EntityMetadata == null)
        {
            return null;
        }
        
        var member = (MemberExpression)node;
        if (member.Expression == entityParameter)
        {
            return context.EntityMetadata.Properties
                .FirstOrDefault(p => p.PropertyName == member.Member.Name);
        }

        // A property of a nested map (x.Inner.AtUtc): the generated nested metadata describes it (issue #382). A path that
        // goes through a list index, or a nested type without generated metadata, has none.
        var path = new List<string>();
        Expression? current = member;
        while (current is MemberExpression segment)
        {
            path.Insert(0, segment.Member.Name);
            current = segment.Expression;
        }

        return current == entityParameter ? NestedPropertyMetadata.Resolve(context.EntityMetadata, path) : null;
    }

    /// <summary>
    /// Checks if an expression references the entity parameter.
    /// </summary>
    private bool ReferencesEntityParameter(Expression node, ParameterExpression entityParameter)
    {
        // Check if this node is the entity parameter itself
        if (node == entityParameter)
            return true;

        // Recursively check child nodes
        return node switch
        {
            MemberExpression member => ReferencesEntityParameter(member.Expression!, entityParameter),
            MethodCallExpression method => 
                (method.Object != null && ReferencesEntityParameter(method.Object, entityParameter)) ||
                method.Arguments.Any(arg => ReferencesEntityParameter(arg, entityParameter)),
            UnaryExpression unary => ReferencesEntityParameter(unary.Operand, entityParameter),
            BinaryExpression binary => 
                ReferencesEntityParameter(binary.Left, entityParameter) ||
                ReferencesEntityParameter(binary.Right, entityParameter),
            // Handle indexer expressions like x.DynamicFields["fieldName"]
            IndexExpression index => ReferencesEntityParameter(index.Object!, entityParameter),
            _ => false
        };
    }

    /// <summary>
    /// Checks if a member expression is accessing an entity property (direct or nested).
    /// Also handles property access after list index (e.g., x.LineItems[0].ProductId).
    /// </summary>
    private bool IsEntityPropertyAccess(Expression node, ParameterExpression entityParameter)
    {
        if (node is not MemberExpression member)
            return false;

        // Check if the member is directly on the entity parameter (x.PropertyName)
        if (member.Expression == entityParameter)
            return true;

        // Check for nested property access (x.Address.City)
        // Also handles property access after list index (x.LineItems[0].ProductId)
        return IsNestedPropertyAccess(member, entityParameter);
    }

    /// <summary>
    /// Checks if a member expression is a nested property access (e.g., x.Address.City).
    /// Also handles property access after list index (e.g., x.LineItems[0].ProductId).
    /// </summary>
    /// <param name="node">The member expression to check.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <returns>True if this is a nested property access, false otherwise.</returns>
    private bool IsNestedPropertyAccess(MemberExpression node, ParameterExpression entityParameter)
    {
        // Walk up the expression tree to find if we eventually reach the entity parameter
        Expression? current = node.Expression;
        while (current != null)
        {
            if (current == entityParameter)
            {
                // We reached the entity parameter through a chain of member accesses
                // This is nested if we had at least one intermediate member
                return node.Expression != entityParameter;
            }

            if (current is MemberExpression member)
            {
                current = member.Expression;
            }
            else if (current is MethodCallExpression methodCall && methodCall.Method.Name == "get_Item")
            {
                // Handle list indexer access (x.LineItems[0].ProductId)
                // The list indexer appears as a MethodCallExpression with method name "get_Item"
                current = methodCall.Object;
            }
            else if (current is IndexExpression indexExpr)
            {
                // Handle IndexExpression (alternative representation of list indexer)
                current = indexExpr.Object;
            }
            else
            {
                // Not a member expression chain leading to entity parameter
                return false;
            }
        }
        return false;
    }

    /// <summary>
    /// Builds a DynamoDB document path from a chained member expression (e.g., x.Address.City -> #address.#city).
    /// Also handles property access after list index (e.g., x.LineItems[0].ProductId -> #lineItems[0].#productId).
    /// Supports dynamic indices (variables, method calls, property access) as long as they
    /// don't reference the entity parameter.
    /// </summary>
    /// <param name="node">The member expression representing the nested property access.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>The DynamoDB document path string.</returns>
    private string BuildDocumentPathFromMemberChain(MemberExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        var pathBuilder = new DocumentPathBuilder(context.AttributeNames);
        
        // Use a list to collect segments that can include both properties and indices
        var segments = new List<object>(); // Either (string PropertyName, string AttributeName) or int index

        // Collect all segments from leaf to root
        Expression? current = node;
        while (current != null && current != entityParameter)
        {
            if (current is MemberExpression member)
            {
                var propertyName = member.Member.Name;
                var attributeName = GetDynamoDbAttributeName(member, entityParameter, context);
                segments.Add((propertyName, attributeName));
                current = member.Expression;
            }
            else if (current is MethodCallExpression methodCall && methodCall.Method.Name == "get_Item")
            {
                // Handle list indexer access (x.LineItems[0].ProductId)
                // Extract the index value - supports dynamic indices
                if (methodCall.Arguments.Count == 1)
                {
                    var indexValue = EvaluateIndexExpression(methodCall.Arguments[0], entityParameter, methodCall);
                    ValidateListIndex(indexValue, methodCall.Arguments[0]);
                    segments.Add(indexValue);
                }
                current = methodCall.Object;
            }
            else if (current is IndexExpression indexExpr)
            {
                // Handle IndexExpression (alternative representation of list indexer)
                // Supports dynamic indices
                if (indexExpr.Arguments.Count == 1)
                {
                    var indexValue = EvaluateIndexExpression(indexExpr.Arguments[0], entityParameter, indexExpr);
                    ValidateListIndex(indexValue, indexExpr.Arguments[0]);
                    segments.Add(indexValue);
                }
                current = indexExpr.Object;
            }
            else
            {
                break;
            }
        }

        // Reverse to build path from root to leaf
        segments.Reverse();

        // Build path
        foreach (var segment in segments)
        {
            if (segment is ValueTuple<string, string> propSegment)
            {
                pathBuilder.AddProperty(propSegment.Item1, propSegment.Item2);
            }
            else if (segment is int indexSegment)
            {
                pathBuilder.AddIndex(indexSegment);
            }
        }

        return pathBuilder.Build();
    }

    /// <summary>
    /// Gets the DynamoDB attribute name for a member expression.
    /// </summary>
    /// <param name="member">The member expression.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>The DynamoDB attribute name.</returns>
    private string GetDynamoDbAttributeName(MemberExpression member, ParameterExpression entityParameter, ExpressionContext context)
    {
        var propertyName = member.Member.Name;

        // If we have entity metadata and this is a direct property on the entity, use the metadata
        if (context.EntityMetadata != null && member.Expression == entityParameter)
        {
            var propertyMetadata = context.EntityMetadata.Properties
                .FirstOrDefault(p => p.PropertyName == propertyName);
            if (propertyMetadata != null)
            {
                return propertyMetadata.AttributeName;
            }
        }

        // For nested properties or when no metadata is available, check for DynamoDbAttribute
        // Use reflection to get the attribute (AOT-safe since we're reading compile-time metadata)
        if (member.Member is System.Reflection.PropertyInfo propInfo)
        {
            var dynamoDbAttr = propInfo.GetCustomAttributes(typeof(DynamoDbAttributeAttribute), true)
                .FirstOrDefault() as DynamoDbAttributeAttribute;
            if (dynamoDbAttr != null)
            {
                return dynamoDbAttr.AttributeName;
            }
        }

        // Default to property name
        return propertyName;
    }

    /// <summary>
    /// Checks if an expression is a direct entity property comparison (e.g., x.Property == value).
    /// This excludes conditional expressions (ternary) and other complex patterns.
    /// </summary>
    /// <param name="node">The expression to check.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <returns>True if this is a direct entity property comparison, false otherwise.</returns>
    private bool IsDirectEntityPropertyComparison(Expression node, ParameterExpression entityParameter)
    {
        // Conditional expressions (ternary) are not direct comparisons
        if (node is ConditionalExpression)
            return false;

        // Binary comparisons (==, !=, <, >, etc.) with entity property access
        if (node is BinaryExpression binary)
        {
            // Check if this is a comparison operator (not AND/OR)
            if (binary.NodeType != ExpressionType.AndAlso && binary.NodeType != ExpressionType.OrElse)
            {
                return IsEntityPropertyAccess(binary.Left, entityParameter) ||
                       IsEntityPropertyAccess(binary.Right, entityParameter);
            }
            
            // For AND/OR, recursively check both sides
            return IsDirectEntityPropertyComparison(binary.Left, entityParameter) ||
                   IsDirectEntityPropertyComparison(binary.Right, entityParameter);
        }

        // Method calls on entity properties (e.g., x.Name.StartsWith("value"))
        if (node is MethodCallExpression methodCall)
        {
            if (methodCall.Object != null && IsEntityPropertyAccess(methodCall.Object, entityParameter))
                return true;
            
            // Extension methods like Between, AttributeExists
            if (methodCall.Arguments.Count > 0 && IsEntityPropertyAccess(methodCall.Arguments[0], entityParameter))
                return true;
        }

        // Unary expressions (e.g., !x.IsActive)
        if (node is UnaryExpression unary)
        {
            return IsDirectEntityPropertyComparison(unary.Operand, entityParameter);
        }

        // Direct entity property access (e.g., x.IsActive as boolean)
        if (IsEntityPropertyAccess(node, entityParameter))
            return true;

        return false;
    }

    /// <summary>
    /// Evaluates an expression to get its runtime value.
    /// This is used for value capture (constants, variables, closures).
    /// </summary>
    private object? EvaluateExpression(Expression expression)
    {
        try
        {
            // For constant expressions, just return the value
            if (expression is ConstantExpression constant)
                return constant.Value;

            // For other expressions, we need to compile and execute them
            // This is safe for AOT because we're only compiling value expressions,
            // not entity property access expressions
            var lambda = Expression.Lambda<Func<object?>>(
                Expression.Convert(expression, typeof(object)));
            var compiled = lambda.Compile();
            return compiled();
        }
        catch (Exception ex)
        {
            // A value that reads the Value or HasValue of a nullable property of the entity (new[] { x.Age.Value }.Contains(1)) cannot be evaluated: say which property (issue #443)
            var nullableMember = FindNullableMemberOfEntity(expression, entityParameter: null);
            if (nullableMember != null)
            {
                throw NullableMemberNotSupported(nullableMember, "a value that is evaluated in the application", expression);
            }
            throw new ExpressionTranslationException(
                $"Failed to evaluate expression for value capture: {ex.Message}",
                expression);
        }
    }

    /// <summary>
    /// Captures a value and generates a parameter placeholder.
    /// </summary>
    /// <param name="value">The value to capture.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="propertyMetadata">Optional property metadata for format application.</param>
    /// <param name="redactionMetadata">The property whose sensitivity redacts the debug log when <paramref name="propertyMetadata"/> is
    /// <see langword="null"/> (a value that is converted with no metadata but is compared with a property). It never changes the conversion.</param>
    private string CaptureValue(object? value, ExpressionContext context, PropertyMetadata? propertyMetadata, PropertyMetadata? redactionMetadata = null)
    {
        // DateTimeEnforcement.Strict: the Kind of the raw value must be the declared kind. This is the first statement, because
        // the conversion of the declared kind below would turn a Local value into a Utc one and a check after it would pass every caller.
        value = DateTimeKindChecks.ValidateConditionValue(value, propertyMetadata, context.EntityMetadata, context.EntityTypeName);

        // The [TimeToLive] property is the Unix seconds of the UTC instant in an N, whatever Format and DateTimeKind it declares:
        // the mapper writes that, and a condition has to compare with the stored number (issue #391)
        if (TimeToLiveValue.TryConvert(value, propertyMetadata, context.EntityMetadata, out var ttlSeconds))
        {
            return AddCapturedValue(new AttributeValue { N = ttlSeconds.ToString(CultureInfo.InvariantCulture) }, value, context, propertyMetadata ?? redactionMetadata);
        }
        // The declared DateTimeKind first, then the format: the order of a Put (issue #378)
        value = DeclaredDateTimeKind.Apply(value, propertyMetadata);

        // A short, byte, sbyte or ushort with a Format is formatted as a value of the property type: the compiler promotes the operands of a
        // comparison to int and the value can be of another number type (issue #436). A value that does not fit the property type throws.
        value = FormattedNumberValue.ToPropertyType(value, propertyMetadata, context.EntityTypeName);
        // Apply format if specified
        if (propertyMetadata?.Format != null && value != null)
        {
            value = ApplyFormat(value, propertyMetadata.Format, propertyMetadata.PropertyName);
        }

        // Convert the value to an AttributeValue
        var attributeValue = ConvertToAttributeValue(value);

        return AddCapturedValue(attributeValue, value, context, propertyMetadata ?? redactionMetadata);
    }

    /// <summary>
    /// Adds a converted value to the context under a new parameter name and logs it (the value of a sensitive property is redacted).
    /// </summary>
    /// <param name="attributeValue">The converted value.</param>
    /// <param name="value">The value as it is logged.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="propertyMetadata">Optional property metadata for the redaction of sensitive values.</param>
    private string AddCapturedValue(AttributeValue attributeValue, object? value, ExpressionContext context, PropertyMetadata? propertyMetadata)
    {
        // Generate a unique parameter name
        var parameterName = context.ParameterGenerator.GenerateParameterName();

        // Add to the context
        context.AttributeValues.AttributeValues.Add(parameterName, attributeValue);

        // Log parameter capture with sensitive data redaction
        if (_logger != null && _logger.IsEnabled(LogLevel.Debug))
        {
            // Check if property is sensitive using PropertyMetadata.IsSensitive or the fallback function
            var isSensitive = propertyMetadata?.IsSensitive == true;
            if (!isSensitive && _isSensitiveField != null && propertyMetadata?.AttributeName != null)
            {
                isSensitive = _isSensitiveField(propertyMetadata.AttributeName);
            }

            var valueToLog = isSensitive ? "[REDACTED]" : (value?.ToString() ?? "null");
            _logger.LogDebug(
                LogEventIds.ExpressionTranslation,
                "Expression parameter {ParameterName} = {Value} (Property: {PropertyName})",
                parameterName,
                valueToLog,
                propertyMetadata?.PropertyName ?? "unknown");
        }

        return parameterName;
    }

    /// <summary>
    /// Translates <c>x.Slots == whole</c> and <c>x.Slots != whole</c> (either operand order) when <c>Slots</c> is a native
    /// <c>List&lt;DateTime&gt;</c> or <c>Dictionary&lt;string, DateTime&gt;</c> property and <c>whole</c> is such a value, to the
    /// attribute that the generated mapper writes for the same value (issues #378, #380, #385):
    /// <list type="bullet">
    /// <item><description>A collection with elements is the list (<c>L</c>) or map (<c>M</c>) of the elements, each converted to the declared
    /// <c>DateTimeKind</c> of the property and then formatted with its <c>Format</c> or <c>"O"</c>, in the invariant culture:
    /// <c>attr = :p</c> or <c>attr &lt;&gt; :p</c>.</description></item>
    /// <item><description>An empty collection has three stored forms: an empty list (<c>L</c>) or map (<c>M</c>), which a Put and a whole-value
    /// update write since issue #471, an absent attribute (a null collection, and an item that an earlier version wrote) and <c>NULL</c> (an
    /// update that assigns <c>null</c>, and an earlier whole-value update). <c>== empty</c> is
    /// <c>(attribute_not_exists(attr) OR attr = :null OR attr = :empty)</c> and <c>!= empty</c> is
    /// <c>(attribute_exists(attr) AND attr &lt;&gt; :null AND attr &lt;&gt; :empty)</c>, so every stored form of "no elements" equals an
    /// empty collection and none equals a stored list or map with elements.</description></item>
    /// </list>
    /// Not handled here (the comparison keeps its translation from before): an <c>[Encrypted]</c> property, a property whose stored shape
    /// is not a native list or map (<c>[JsonBlob]</c> is one JSON string, <c>[BlobStorage]</c> a reference), a scalar property, any other
    /// value (null, one element) and any other operator. The non-property operand is evaluated once; when the comparison is not
    /// handled here, <paramref name="node"/> carries that value as a constant, so the generic translation does not evaluate it again.
    /// </summary>
    private bool TryTranslateWholeDateTimeCollectionComparison(
        ref BinaryExpression node,
        ParameterExpression entityParameter,
        ExpressionContext context,
        PropertyMetadata? propertyMetadata,
        out string translated)
    {
        translated = string.Empty;
        if (propertyMetadata == null
            || propertyMetadata.IsEncrypted
            || (node.NodeType != ExpressionType.Equal && node.NodeType != ExpressionType.NotEqual)
            || !IsDateTimeCollectionType(propertyMetadata.PropertyType))
        {
            return false;
        }

        var left = StripConvert(node.Left);
        var right = StripConvert(node.Right);
        bool propertyOnLeft;
        if (IsEntityPropertyAccess(left, entityParameter) && !ReferencesEntityParameter(node.Right, entityParameter))
        {
            propertyOnLeft = true;
        }
        else if (IsEntityPropertyAccess(right, entityParameter) && !ReferencesEntityParameter(node.Left, entityParameter))
        {
            propertyOnLeft = false;
        }
        else
        {
            return false;
        }

        var propertyOperand = (MemberExpression)(propertyOnLeft ? left : right);
        if (!StoresNativeCollection(propertyOperand, entityParameter, propertyMetadata, context))
        {
            return false;
        }

        // Evaluate the value once and keep it in the node as a constant for the generic translation
        var valueOperand = propertyOnLeft ? node.Right : node.Left;
        var value = EvaluateExpression(valueOperand);
        // DateTimeEnforcement.Strict: each element or value is checked before the conversion; a one-shot sequence is read once
        // A [Sensitive] or [Encrypted] parent of a nested map hides the keys of the dictionary from the message
        var parentHidesKeys = false;
        if (propertyOperand.Expression != entityParameter)
        {
            var path = new List<string>();
            Expression? segment = propertyOperand;
            while (segment is MemberExpression segmentMember)
            {
                path.Insert(0, segmentMember.Member.Name);
                segment = segmentMember.Expression;
            }
            parentHidesKeys = NestedPropertyMetadata.ParentHidesValues(context.EntityMetadata, path);
        }
        value = DateTimeKindChecks.ValidateConditionValue(value, propertyMetadata, context.EntityMetadata, context.EntityTypeName, parentHidesKeys);
        var frozen = Expression.Constant(value, valueOperand.Type);
        node = propertyOnLeft
            ? node.Update(node.Left, node.Conversion, frozen)
            : node.Update(frozen, node.Conversion, node.Right);

        AttributeValue? whole;
        if (value is IDictionary<string, DateTime> dictionary)
        {
            whole = dictionary.Count == 0
                ? null
                : new AttributeValue { M = dictionary.ToDictionary(entry => entry.Key, entry => new AttributeValue { S = FormatDateTimeElement(entry.Value, propertyMetadata) }) };
        }
        else if (value is IEnumerable<DateTime> dateTimes)
        {
            var list = dateTimes.Select(dateTime => new AttributeValue { S = FormatDateTimeElement(dateTime, propertyMetadata) }).ToList();
            whole = list.Count == 0 ? null : new AttributeValue { L = list };
        }
        else
        {
            return false;
        }

        var attributeName = Visit(propertyOperand, entityParameter, context);
        var isEqual = node.NodeType == ExpressionType.Equal;
        if (whole != null)
        {
            var parameter = AddCapturedValue(whole, value, context, propertyMetadata);
            translated = attributeName + (isEqual ? " = " : " <> ") + parameter;
            return true;
        }

        var nullParameter = AddCapturedValue(new AttributeValue { NULL = true }, value, context, propertyMetadata);
        var emptyParameter = AddCapturedValue(
            value is IDictionary<string, DateTime>
                ? new AttributeValue { M = new Dictionary<string, AttributeValue>(), IsMSet = true }
                : new AttributeValue { L = new List<AttributeValue>(), IsLSet = true },
            value, context, propertyMetadata);
        translated = isEqual
            ? "(attribute_not_exists(" + attributeName + ") OR " + attributeName + " = " + nullParameter + " OR " + attributeName + " = " + emptyParameter + ")"
            : "(attribute_exists(" + attributeName + ") AND " + attributeName + " <> " + nullParameter + " AND " + attributeName + " <> " + emptyParameter + ")";
        return true;
    }

    /// <summary>
    /// Checks whether a property type is a list of <see cref="DateTime"/> (<c>List&lt;DateTime&gt;</c>, <c>IList&lt;DateTime&gt;</c>,
    /// <c>IEnumerable&lt;DateTime&gt;</c> ...) or a <c>Dictionary&lt;string, DateTime&gt;</c>. A scalar <see cref="DateTime"/> and a set (stored as <c>SS</c>, rejected by the generator) are not.
    /// </summary>
    private static bool IsDateTimeCollectionType(Type propertyType) =>
        propertyType != typeof(string)
        && !typeof(ISet<DateTime>).IsAssignableFrom(propertyType)
        && !typeof(IReadOnlySet<DateTime>).IsAssignableFrom(propertyType)
        && (typeof(IEnumerable<DateTime>).IsAssignableFrom(propertyType)
            || typeof(IDictionary<string, DateTime>).IsAssignableFrom(propertyType));

    /// <summary>
    /// A collection property is stored as a native list or map unless an attribute changes its stored shape: <c>[JsonBlob]</c> stores one
    /// JSON string, <c>[BlobStorage]</c> a reference and <c>[TimeToLive]</c> a number. (The generator rejects <c>[BlobStorage]</c> and
    /// <c>[TimeToLive]</c> on a collection, so those two are a guard. <c>[DynamoDbMap]</c> on a dictionary is the native map.)
    /// A builder typed on a projection compares the property of the projection class, which carries none of these attributes (the source
    /// property decides, PROJ008). So the stored shape is read from the metadata, which the generator emits from the source property:
    /// <see cref="PropertyMetadata.IsBlobStored"/> for <c>[JsonBlob]</c> and <c>[BlobStorage]</c>, and <see cref="EntityMetadata.TtlAttributeName"/>
    /// for <c>[TimeToLive]</c>. The attributes on the member of the lambda are still checked, for metadata that is built by hand.
    /// </summary>
    private static bool StoresNativeCollection(MemberExpression propertyOperand, ParameterExpression entityParameter, PropertyMetadata propertyMetadata, ExpressionContext context)
    {
        // The TTL attribute is a top-level attribute of the entity; a nested property may have the same attribute name
        var isTopLevel = propertyOperand.Expression == entityParameter;
        var member = propertyOperand.Member;
        return !propertyMetadata.IsBlobStored
            && !(isTopLevel && context.EntityMetadata?.TtlAttributeName is { } ttlAttributeName && ttlAttributeName == propertyMetadata.AttributeName)
            && !member.IsDefined(typeof(JsonBlobAttribute), inherit: true)
            && !member.IsDefined(typeof(BlobStorageAttribute), inherit: true)
            && !member.IsDefined(typeof(TimeToLiveAttribute), inherit: true);
    }
    private string FormatDateTimeElement(DateTime value, PropertyMetadata propertyMetadata)
    {
        var dateTime = propertyMetadata.DateTimeKind switch
        {
            DateTimeKind.Utc => value.ToUniversalTime(),
            DateTimeKind.Local => value.ToLocalTime(),
            _ => value
        };
        return string.IsNullOrEmpty(propertyMetadata.Format)
            ? dateTime.ToString("O", CultureInfo.InvariantCulture)
            : (string)ApplyFormat(dateTime, propertyMetadata.Format, propertyMetadata.PropertyName);
    }

    /// <summary>
    /// Applies a format string to a value.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <param name="format">The format string to apply.</param>
    /// <param name="propertyName">The property name for error messages.</param>
    /// <returns>The formatted value.</returns>
    /// <exception cref="FormatException">Thrown when the format string is invalid for the value type.</exception>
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
                $"Invalid format string '{format}' for property '{propertyName}' of type {value.GetType().Name}. " +
                $"Error: {ex.Message}",
                ex);
        }
    }

    /// <summary>
    /// Converts a .NET value to a DynamoDB AttributeValue.
    /// </summary>
    private AttributeValue ConvertToAttributeValue(object? value)
    {
        if (value == null)
            return new AttributeValue { NULL = true };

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
            // A byte array is a Binary (B) value, not the text "System.Byte[]" (issue #247)
            byte[] bytes => new AttributeValue { B = new MemoryStream(bytes) },
            _ => new AttributeValue { S = value.ToString() ?? string.Empty }
        };
    }

    /// <summary>
    /// Removes Convert/ConvertChecked wrappers from an expression.
    /// </summary>
    private static Expression StripConvert(Expression node)
    {
        while (node is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
        {
            node = unary.Operand;
        }

        return node;
    }

    /// <summary>
    /// Returns the property access under the Convert node that the compiler adds when a property of a value type <c>T</c> is compared
    /// with a <c>T?</c> value (a lifted comparison: <c>Convert(x.Prop, T?)</c>, issues #378 and #394). The conversion is a lifting one when
    /// its type is the <see cref="Nullable{T}"/> of the type of its operand. An enum is the one other shape: the compiler lifts a comparison
    /// of an enum <c>E</c> or <c>E?</c> with an <c>E</c> or <c>E?</c> value to <c>Convert(x.Prop, U?)</c> against <c>Convert(value, U?)</c>
    /// with <c>U</c> the underlying type of <c>E</c>, so the conversion is looked through when the other operand is the same conversion of a
    /// value of the same enum. Any other operand is returned as it is: the promotion to <c>int</c> of a <c>short</c>, <c>byte</c>,
    /// <c>sbyte</c> or <c>ushort</c> property that declares a <c>Format</c> is looked through by <see cref="UnwrapFormattedNumberWidening"/>
    /// (issue #436), and the widening conversions (int to long, char to int, an enum compared with an integer or with an enum value that is
    /// not nullable) and the conversions of reference types keep their existing handling.
    /// </summary>
    /// <param name="node">The operand of the comparison.</param>
    /// <param name="other">The other operand of the comparison.</param>
    private static Expression UnwrapLiftedProperty(Expression node, Expression other)
    {
        if (node is not UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Operand: MemberExpression member } unary)
        {
            return node;
        }

        var memberType = member.Type;
        var underlyingOfConversion = Nullable.GetUnderlyingType(unary.Type);
        if (underlyingOfConversion == null)
        {
            return node;
        }

        // T to T?
        if (memberType.IsValueType && Nullable.GetUnderlyingType(memberType) == null && underlyingOfConversion == memberType)
        {
            return member;
        }

        // E or E? to U?, against the same conversion of an E or E? value
        var enumType = Nullable.GetUnderlyingType(memberType) ?? memberType;
        if (enumType.IsEnum
            && underlyingOfConversion == Enum.GetUnderlyingType(enumType)
            && other is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } otherUnary
            && otherUnary.Type == unary.Type
            && (Nullable.GetUnderlyingType(otherUnary.Operand.Type) ?? otherUnary.Operand.Type) == enumType)
        {
            return member;
        }

        return node;
    }

    /// <summary>
    /// Returns the property access under the number conversions that the compiler adds to a comparison of a <c>short</c>, <c>byte</c>,
    /// <c>sbyte</c> or <c>ushort</c> property with a value of another type (<c>Convert(x.Short, int)</c>, <c>Convert(Convert(x.Short, int), int?)</c>
    /// for <c>short == short?</c>), when the property declares a <c>Format</c>. The property then has its metadata, and the value is
    /// converted to the property type and formatted as a Put writes it (issue #436). A property without a <c>Format</c>, a property of any other
    /// type (<c>int</c>, <c>uint</c>, <c>long</c>, <c>ulong</c>, <c>float</c>, <c>double</c>, <c>decimal</c>) and any other operand are returned as they are,
    /// so their requests do not change.
    /// </summary>
    /// <exception cref="UnsupportedExpressionException">The operand is a number property with a <c>Format</c> under a conversion that is not
    /// the lossless widening that the compiler adds (an explicit narrowing, a conversion to another type). The comparison would send the number where the property is stored as text, or compare
    /// other values than the C# expression does.</exception>
    private Expression UnwrapFormattedNumberWidening(Expression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        if (node is not UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } || context.EntityMetadata == null)
        {
            return node;
        }

        var current = node;
        var onlyLosslessWidenings = true;
        while (current is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion)
        {
            if (!FormattedNumberValue.IsLosslessNumberConversion(conversion.Operand.Type, conversion.Type))
            {
                onlyLosslessWidenings = false;
            }
            current = conversion.Operand;
        }
        if (!IsEntityPropertyAccess(current, entityParameter) || !FormattedNumberValue.IsSmallIntegerType(current.Type))
        {
            return node;
        }
        var metadata = GetPropertyMetadata(current, entityParameter, context);
        if (metadata?.Format == null)
        {
            return node;
        }
        if (!onlyLosslessWidenings)
        {
            throw new UnsupportedExpressionException(
                $"Property '{metadata.PropertyName}' of {context.EntityTypeName ?? "the entity"} has the Format '{metadata.Format}' and is stored as text, " +
                "but the comparison converts it with a conversion that is not a lossless widening of a number (a narrowing or lossy cast, a conversion to a type " +
                "that is not a number, or a nullable value cast to its value type), so the value cannot be formatted like the stored text. " +
                "Compare the property with a value of a number type, without a cast on the property.",
                node);
        }
        return current;
    }

    /// <summary>
    /// Checks whether an operand of a comparison is an entity property of type char or char?.
    /// The C# compiler widens char to int in expression trees, so the property side arrives
    /// wrapped in a Convert node.
    /// </summary>
    private bool IsCharPropertyOperand(Expression node, ParameterExpression entityParameter)
    {
        var inner = StripConvert(node);
        return IsEntityPropertyAccess(inner, entityParameter)
            && (Nullable.GetUnderlyingType(inner.Type) ?? inner.Type) == typeof(char);
    }

    /// <summary>
    /// Visits one operand of a comparison. When the other operand is a char property, a value operand
    /// that the compiler widened to an integer (for example the constant 122 for 'z') is turned back into a char
    /// so that it is compared against the stored one-character string.
    /// </summary>
    private string VisitComparisonOperand(
        Expression node,
        ParameterExpression entityParameter,
        ExpressionContext context,
        PropertyMetadata? propertyMetadata,
        bool otherSideIsCharProperty)
    {
        if (otherSideIsCharProperty)
        {
            var inner = StripConvert(node);
            if (!ReferencesEntityParameter(inner, entityParameter))
            {
                var value = inner is ConstantExpression constant ? constant.Value : EvaluateExpression(inner);
                return CaptureValue(WidenedIntegerToChar(value), context, propertyMetadata);
            }
        }

        return VisitWithPropertyMetadata(node, entityParameter, context, propertyMetadata);
    }

    private static object? WidenedIntegerToChar(object? value)
    {
        return value switch
        {
            int i when i >= char.MinValue && i <= char.MaxValue => (char)i,
            ushort us => (char)us,
            short s when s >= 0 => (char)s,
            byte b => (char)b,
            uint ui when ui <= char.MaxValue => (char)ui,
            long l when l >= char.MinValue && l <= char.MaxValue => (char)l,
            _ => value
        };
    }

    /// <summary>
    /// Evaluates a constant expression in an AOT-safe manner.
    /// This method handles constant expressions, member access on constants, and simple expressions
    /// that can be compiled without dynamic code generation.
    /// </summary>
    /// <typeparam name="T">The expected type of the result.</typeparam>
    /// <param name="expression">The expression to evaluate.</param>
    /// <returns>The evaluated value.</returns>
    /// <exception cref="ExpressionTranslationException">Thrown when the expression cannot be evaluated.</exception>
    private T EvaluateConstantExpression<T>(Expression expression)
    {
        try
        {
            // Handle constant expressions directly
            if (expression is ConstantExpression constant)
            {
                return (T)constant.Value!;
            }

            // Handle member access on constants (e.g., variable references)
            // Use MemberExpression.Member directly - it's already captured at compile time (AOT-safe)
            if (expression is MemberExpression member && member.Expression is ConstantExpression memberConstant)
            {
                // member.Member is already the FieldInfo/PropertyInfo from the expression tree
                if (member.Member is System.Reflection.FieldInfo field)
                {
                    return (T)field.GetValue(memberConstant.Value)!;
                }

                if (member.Member is System.Reflection.PropertyInfo property)
                {
                    return (T)property.GetValue(memberConstant.Value)!;
                }
            }

            // For other cases, compile and invoke (AOT-safe for simple expressions)
            var lambda = Expression.Lambda<Func<T>>(expression);
            var compiled = lambda.Compile();
            return compiled();
        }
        catch (Exception ex)
        {
            throw new ExpressionTranslationException(
                $"Failed to evaluate constant expression of type {typeof(T).Name}: {ex.Message}",
                expression);
        }
    }

    /// <summary>
    /// Gets the GeoHash precision for a property from its metadata.
    /// </summary>
    /// <param name="propertyExpression">The property expression.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>The precision value, or 6 if not specified.</returns>
    private int GetPrecisionForProperty(Expression propertyExpression, ParameterExpression entityParameter, ExpressionContext context)
    {
        var propertyMetadata = GetPropertyMetadata(propertyExpression, entityParameter, context);
        return propertyMetadata?.GeoHashPrecision ?? 6;
    }

    /// <summary>
    /// Translates a geospatial method call to a DynamoDB BETWEEN expression.
    /// </summary>
    /// <param name="node">The method call expression.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>The translated DynamoDB expression string.</returns>
    /// <exception cref="UnsupportedExpressionException">Thrown when the geospatial method is not supported.</exception>
    private string TranslateGeospatialMethod(MethodCallExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        var methodName = node.Method.Name;

        return methodName switch
        {
            "WithinDistanceMeters" => TranslateWithinDistance(node, entityParameter, context, distanceUnit: "meters"),
            "WithinDistanceKilometers" => TranslateWithinDistance(node, entityParameter, context, distanceUnit: "kilometers"),
            "WithinDistanceMiles" => TranslateWithinDistance(node, entityParameter, context, distanceUnit: "miles"),
            "WithinBoundingBox" => TranslateWithinBoundingBox(node, entityParameter, context),
            _ => throw new UnsupportedExpressionException(
                $"Geospatial method '{methodName}' is not supported. " +
                $"Supported methods: WithinDistanceMeters, WithinDistanceKilometers, WithinDistanceMiles, WithinBoundingBox.",
                methodName,
                node)
        };
    }

    /// <summary>
    /// Translates a WithinDistance method call to a DynamoDB BETWEEN expression.
    /// </summary>
    private string TranslateWithinDistance(MethodCallExpression node, ParameterExpression entityParameter, ExpressionContext context, string distanceUnit)
    {
        // WithinDistance methods have 3 arguments:
        // 0: this GeoLocation (the property being queried)
        // 1: GeoLocation center
        // 2: double distance
        if (node.Arguments.Count != 3)
        {
            throw new UnsupportedExpressionException(
                $"WithinDistance method expects 3 arguments but got {node.Arguments.Count}.",
                node.Method.Name,
                node);
        }

        var locationExpr = node.Arguments[0];
        var centerExpr = node.Arguments[1];
        var distanceExpr = node.Arguments[2];

        // Ensure the first argument is an entity property access
        if (!IsEntityPropertyAccess(locationExpr, entityParameter))
        {
            throw new UnsupportedExpressionException(
                "WithinDistance method must be called on an entity property (e.g., x.Location.WithinDistance(...)).",
                node.Method.Name,
                node);
        }

        RejectIfEncrypted(locationExpr, entityParameter, context);

        // Ensure geospatial provider is configured
        var geospatialProvider = _options?.GeospatialProvider;
        if (geospatialProvider == null)
        {
            throw new InvalidOperationException(
                "Geospatial features require configuration. " +
                "Add the Oproto.FluentDynamoDb.Geospatial package and call " +
                "options.AddGeospatial() when creating your ExpressionTranslator. " +
                "Example: new ExpressionTranslator(new FluentDynamoDbOptions().AddGeospatial())");
        }

        // Evaluate center and distance - these must be constants or simple expressions
        var center = EvaluateConstantExpression<object>(centerExpr);
        var distance = EvaluateConstantExpression<double>(distanceExpr);

        // Convert distance to meters based on unit
        var distanceMeters = distanceUnit switch
        {
            "meters" => distance,
            "kilometers" => distance * 1000.0,
            "miles" => distance * 1609.344,
            _ => throw new ArgumentException($"Unknown distance unit: {distanceUnit}")
        };

        // Get the precision for this property
        var precision = GetPrecisionForProperty(locationExpr, entityParameter, context);

        // Extract latitude and longitude from the center GeoLocation
        var (centerLatitude, centerLongitude) = ExtractGeoLocationCoordinates(center, node);

        // Create bounding box using the provider (no reflection)
        var bbox = geospatialProvider.CreateBoundingBox(centerLatitude, centerLongitude, distanceMeters);

        // Get GeoHash range from bounding box using the provider (no reflection)
        var (minHash, maxHash) = geospatialProvider.GetGeoHashRange(bbox, precision);

        // Translate location property to attribute name
        var locationField = Visit(locationExpr, entityParameter, context);

        // Generate parameter names
        var minParam = context.ParameterGenerator.GenerateParameterName();
        var maxParam = context.ParameterGenerator.GenerateParameterName();

        // Add to parameter dictionary
        context.AttributeValues.AttributeValues[minParam] = new AttributeValue { S = minHash };
        context.AttributeValues.AttributeValues[maxParam] = new AttributeValue { S = maxHash };

        // Return BETWEEN expression
        var sb = new StringBuilder(locationField.Length + minParam.Length + maxParam.Length + 17);
        sb.Append(locationField).Append(" BETWEEN ").Append(minParam).Append(" AND ").Append(maxParam);
        return sb.ToString();
    }

    /// <summary>
    /// Extracts latitude and longitude from a GeoLocation object using the configured geospatial provider.
    /// This method is AOT-safe as it delegates to the provider instead of using reflection.
    /// </summary>
    /// <param name="geoLocation">The GeoLocation object.</param>
    /// <param name="node">The expression node for error reporting.</param>
    /// <returns>A tuple containing latitude and longitude.</returns>
    private (double Latitude, double Longitude) ExtractGeoLocationCoordinates(object geoLocation, Expression node)
    {
        // Use the geospatial provider for AOT-safe coordinate extraction
        var geospatialProvider = _options?.GeospatialProvider;
        if (geospatialProvider != null)
        {
            try
            {
                return geospatialProvider.ExtractGeoLocationCoordinates(geoLocation);
            }
            catch (ArgumentException ex)
            {
                throw new ExpressionTranslationException(
                    $"Unable to extract coordinates from GeoLocation object: {ex.Message}",
                    node);
            }
        }
        
        throw new ExpressionTranslationException(
            $"Unable to extract coordinates from GeoLocation object of type {geoLocation.GetType().FullName}. " +
            "Geospatial provider is not configured. Add the Oproto.FluentDynamoDb.Geospatial package and call " +
            "options.AddGeospatial() when creating your ExpressionTranslator.",
            node);
    }

    /// <summary>
    /// Translates a WithinBoundingBox method call to a DynamoDB BETWEEN expression.
    /// </summary>
    private string TranslateWithinBoundingBox(MethodCallExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        // WithinBoundingBox has two overloads:
        // 1. WithinBoundingBox(GeoBoundingBox boundingBox) - 2 arguments
        // 2. WithinBoundingBox(GeoLocation southwest, GeoLocation northeast) - 3 arguments
        if (node.Arguments.Count != 2 && node.Arguments.Count != 3)
        {
            throw new UnsupportedExpressionException(
                $"WithinBoundingBox method expects 2 or 3 arguments but got {node.Arguments.Count}.",
                node.Method.Name,
                node);
        }

        var locationExpr = node.Arguments[0];

        // Ensure the first argument is an entity property access
        if (!IsEntityPropertyAccess(locationExpr, entityParameter))
        {
            throw new UnsupportedExpressionException(
                "WithinBoundingBox method must be called on an entity property (e.g., x.Location.WithinBoundingBox(...)).",
                node.Method.Name,
                node);
        }

        RejectIfEncrypted(locationExpr, entityParameter, context);

        // Ensure geospatial provider is configured
        var geospatialProvider = _options?.GeospatialProvider;
        if (geospatialProvider == null)
        {
            throw new InvalidOperationException(
                "Geospatial features require configuration. " +
                "Add the Oproto.FluentDynamoDb.Geospatial package and call " +
                "options.AddGeospatial() when creating your ExpressionTranslator. " +
                "Example: new ExpressionTranslator(new FluentDynamoDbOptions().AddGeospatial())");
        }

        GeoBoundingBoxResult bbox;

        if (node.Arguments.Count == 2)
        {
            // Single GeoBoundingBox parameter
            var bboxExpr = node.Arguments[1];
            var bboxObj = EvaluateConstantExpression<object>(bboxExpr);
            
            // Extract coordinates from the bounding box object
            var (swLat, swLon, neLat, neLon) = ExtractBoundingBoxCoordinates(bboxObj, node);
            bbox = geospatialProvider.CreateBoundingBox(swLat, swLon, neLat, neLon);
        }
        else
        {
            // Two GeoLocation parameters (southwest, northeast)
            var southwestExpr = node.Arguments[1];
            var northeastExpr = node.Arguments[2];

            var southwest = EvaluateConstantExpression<object>(southwestExpr);
            var northeast = EvaluateConstantExpression<object>(northeastExpr);

            // Extract coordinates from GeoLocation objects
            var (swLat, swLon) = ExtractGeoLocationCoordinates(southwest, node);
            var (neLat, neLon) = ExtractGeoLocationCoordinates(northeast, node);

            // Create bounding box using the provider (no reflection)
            bbox = geospatialProvider.CreateBoundingBox(swLat, swLon, neLat, neLon);
        }

        // Get the precision for this property
        var precision = GetPrecisionForProperty(locationExpr, entityParameter, context);

        // Get GeoHash range from bounding box using the provider (no reflection)
        var (minHash, maxHash) = geospatialProvider.GetGeoHashRange(bbox, precision);

        // Translate location property to attribute name
        var locationField = Visit(locationExpr, entityParameter, context);

        // Generate parameter names
        var minParam = context.ParameterGenerator.GenerateParameterName();
        var maxParam = context.ParameterGenerator.GenerateParameterName();

        // Add to parameter dictionary
        context.AttributeValues.AttributeValues[minParam] = new AttributeValue { S = minHash };
        context.AttributeValues.AttributeValues[maxParam] = new AttributeValue { S = maxHash };

        // Return BETWEEN expression
        var sb = new StringBuilder(locationField.Length + minParam.Length + maxParam.Length + 17);
        sb.Append(locationField).Append(" BETWEEN ").Append(minParam).Append(" AND ").Append(maxParam);
        return sb.ToString();
    }

    /// <summary>
    /// Extracts coordinates from a GeoBoundingBox object using the configured geospatial provider.
    /// This method is AOT-safe as it delegates to the provider instead of using reflection.
    /// </summary>
    /// <param name="boundingBox">The bounding box object.</param>
    /// <param name="node">The expression node for error reporting.</param>
    /// <returns>A tuple containing southwest and northeast coordinates.</returns>
    private (double SwLatitude, double SwLongitude, double NeLatitude, double NeLongitude) ExtractBoundingBoxCoordinates(object boundingBox, Expression node)
    {
        // Use the geospatial provider for AOT-safe coordinate extraction
        var geospatialProvider = _options?.GeospatialProvider;
        if (geospatialProvider != null)
        {
            try
            {
                return geospatialProvider.ExtractBoundingBoxCoordinates(boundingBox);
            }
            catch (ArgumentException ex)
            {
                throw new ExpressionTranslationException(
                    $"Unable to extract coordinates from bounding box object: {ex.Message}",
                    node);
            }
        }
        
        throw new ExpressionTranslationException(
            $"Unable to extract coordinates from bounding box object of type {boundingBox.GetType().FullName}. " +
            "Geospatial provider is not configured. Add the Oproto.FluentDynamoDb.Geospatial package and call " +
            "options.AddGeospatial() when creating your ExpressionTranslator.",
            node);
    }

    #region Dynamic Field Support

    /// <summary>
    /// Visits an index expression node (indexer access like x.DynamicFields["fieldName"] or x.Tags[0]).
    /// </summary>
    private string VisitIndex(IndexExpression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        // Check if this is a dynamic field indexer access
        if (IsDynamicFieldIndexExpression(node, entityParameter, out var fieldName))
        {
            return TranslateDynamicFieldAccess(fieldName!, context);
        }

        // Check if this is a list index access (x.Tags[0] or x.Metadata.Keywords[0])
        if (IsListIndexAccess(node, entityParameter, out var listIndex))
        {
            return BuildListIndexPath(node.Object!, listIndex!.Value, entityParameter, context);
        }

        throw ThrowForNullableMemberIn(node, entityParameter, "an index expression")
            ?? new UnsupportedExpressionException(
            $"Index expression is not supported in DynamoDB expressions. " +
            $"Supported patterns: DynamicFields indexer (x.DynamicFields[\"fieldName\"]) and list index access (x.Tags[0]).",
            node);
    }

    /// <summary>
    /// Checks if an IndexExpression is a list index access pattern (e.g., x.Tags[0]).
    /// Supports dynamic indices (variables, method calls, property access) as long as they
    /// don't reference the entity parameter.
    /// </summary>
    /// <param name="node">The index expression to check.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="index">The list index if this is a list index access.</param>
    /// <returns>True if this is a list index access, false otherwise.</returns>
    private bool IsListIndexAccess(IndexExpression node, ParameterExpression entityParameter, out int? index)
    {
        index = null;

        // The object must be an entity property access (direct or nested)
        if (node.Object == null || !IsEntityPropertyAccess(node.Object, entityParameter))
            return false;

        // Must have exactly one argument (the index)
        if (node.Arguments.Count != 1)
            return false;

        // Evaluate the index expression (supports constants, variables, method calls, property access)
        var indexValue = EvaluateIndexExpression(node.Arguments[0], entityParameter, node);
        ValidateListIndex(indexValue, node.Arguments[0]);
        index = indexValue;
        return true;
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
        if (ParameterReferenceVisitor.ContainsReference(indexExpr, entityParameter))
        {
            throw ThrowForNullableMemberIn(indexExpr, entityParameter, "a list index")
                ?? new UnsupportedExpressionException(
                "List index cannot reference the entity parameter. " +
                "Use a local variable, property, or method call that doesn't depend on the entity. " +
                "Example: int idx = GetIndex(); .WithFilter(x => x.Tags[idx] == \"value\")",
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
    /// Builds a document path for list index access (e.g., x.Tags[0] -> #tags[0], x.Metadata.Keywords[0] -> #metadata.#keywords[0]).
    /// </summary>
    /// <param name="listExpression">The expression representing the list (e.g., x.Tags or x.Metadata.Keywords).</param>
    /// <param name="index">The list index.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>The DynamoDB document path string.</returns>
    private string BuildListIndexPath(Expression listExpression, int index, ParameterExpression entityParameter, ExpressionContext context)
    {
        // List index access is only valid in filter expressions and condition expressions
        // Not valid in key condition expressions (KeysOnly mode)
        if (context.ValidationMode == ExpressionValidationMode.KeysOnly)
        {
            throw new InvalidKeyExpressionException(
                $"List index access is not supported in key condition expressions. " +
                "DynamoDB key conditions only support partition key and sort key attributes. " +
                "Use list index access in filter expressions (.WithFilter()) or condition expressions (.Where() on Put/Update/Delete) instead.",
                listExpression);
        }

        var pathBuilder = new DocumentPathBuilder(context.AttributeNames);

        // Build the path for the list property (may be nested like x.Metadata.Keywords)
        if (listExpression is MemberExpression memberExpr)
        {
            BuildMemberPathSegments(memberExpr, entityParameter, context, pathBuilder);
        }

        // Add the index segment
        pathBuilder.AddIndex(index);

        return pathBuilder.Build();
    }

    /// <summary>
    /// Builds path segments for a member expression chain into a DocumentPathBuilder.
    /// </summary>
    /// <param name="memberExpr">The member expression.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="pathBuilder">The path builder to add segments to.</param>
    private void BuildMemberPathSegments(MemberExpression memberExpr, ParameterExpression entityParameter, ExpressionContext context, DocumentPathBuilder pathBuilder)
    {
        var segments = new Stack<(string PropertyName, string AttributeName)>();

        // Collect all segments from leaf to root
        Expression? current = memberExpr;
        while (current is MemberExpression member)
        {
            var propertyName = member.Member.Name;
            var attributeName = GetDynamoDbAttributeName(member, entityParameter, context);
            segments.Push((propertyName, attributeName));
            current = member.Expression;
        }

        // Build path from root to leaf
        while (segments.Count > 0)
        {
            var (propName, attrName) = segments.Pop();
            pathBuilder.AddProperty(propName, attrName);
        }
    }

    /// <summary>
    /// Checks if a MethodCallExpression is a list indexer access pattern (e.g., x.Tags[0] via get_Item).
    /// In C# expression trees, list[index] is represented as a MethodCallExpression with method name "get_Item".
    /// Supports dynamic indices (variables, method calls, property access) as long as they
    /// don't reference the entity parameter.
    /// </summary>
    /// <param name="node">The expression to check.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="listExpression">The expression representing the list if this is a list indexer access.</param>
    /// <param name="index">The list index if this is a list indexer access.</param>
    /// <returns>True if this is a list indexer access, false otherwise.</returns>
    private bool IsListIndexerMethodCall(Expression node, ParameterExpression entityParameter, out Expression? listExpression, out int? index)
    {
        listExpression = null;
        index = null;

        // List indexer access appears as a MethodCallExpression with method name "get_Item"
        if (node is not MethodCallExpression methodCall)
            return false;

        // Check if this is an indexer call (get_Item)
        if (methodCall.Method.Name != "get_Item")
            return false;

        // The object must be an entity property access (direct or nested)
        if (methodCall.Object == null || !IsEntityPropertyAccess(methodCall.Object, entityParameter))
            return false;

        // Exclude DynamicFields indexer - that's handled separately
        if (methodCall.Object is MemberExpression memberExpr && memberExpr.Member.Name == "DynamicFields")
            return false;

        // Must have exactly one argument (the index)
        if (methodCall.Arguments.Count != 1)
            return false;

        // Check if the declaring type is a list/collection type (List<T>, IList<T>, etc.)
        var declaringType = methodCall.Method.DeclaringType;
        if (declaringType == null)
            return false;

        // Accept List<T>, IList<T>, IReadOnlyList<T>, and array types
        var isListType = declaringType.IsGenericType && (
            declaringType.GetGenericTypeDefinition() == typeof(List<>) ||
            declaringType.GetGenericTypeDefinition() == typeof(IList<>) ||
            declaringType.GetGenericTypeDefinition() == typeof(IReadOnlyList<>));
        var isArrayType = declaringType.IsArray;

        if (!isListType && !isArrayType)
            return false;

        // Evaluate the index expression (supports constants, variables, method calls, property access)
        var indexValue = EvaluateIndexExpression(methodCall.Arguments[0], entityParameter, node);
        ValidateListIndex(indexValue, methodCall.Arguments[0]);
        listExpression = methodCall.Object;
        index = indexValue;
        return true;
    }

    /// <summary>
    /// Checks if an IndexExpression is a dynamic field indexer access pattern.
    /// </summary>
    private bool IsDynamicFieldIndexExpression(IndexExpression node, ParameterExpression entityParameter, out string? fieldName)
    {
        fieldName = null;

        // Check if the object is a DynamicFields property access
        if (node.Object is not MemberExpression memberExpr)
            return false;

        // Check if the member is "DynamicFields" on the entity parameter
        if (memberExpr.Member.Name != "DynamicFields")
            return false;

        // Check if the DynamicFields property is on the entity parameter
        if (memberExpr.Expression != entityParameter)
            return false;

        // Extract the field name from the indexer argument
        if (node.Arguments.Count != 1)
            return false;

        // Evaluate the field name argument
        try
        {
            fieldName = EvaluateConstantExpression<string>(node.Arguments[0]);
            return fieldName != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Checks if an expression is a dynamic field indexer access pattern: x.DynamicFields["fieldName"]
    /// </summary>
    /// <param name="node">The expression to check.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="fieldName">The dynamic field name if this is a dynamic field access.</param>
    /// <returns>True if this is a dynamic field indexer access, false otherwise.</returns>
    private bool IsDynamicFieldIndexerAccess(Expression node, ParameterExpression entityParameter, out string? fieldName)
    {
        fieldName = null;

        // Handle IndexExpression (from Expression.MakeIndex)
        if (node is IndexExpression indexExpr)
        {
            return IsDynamicFieldIndexExpression(indexExpr, entityParameter, out fieldName);
        }

        // Pattern: x.DynamicFields["fieldName"] or x.DynamicFields[variable]
        // This appears as a MethodCallExpression for the indexer (get_Item)
        if (node is not MethodCallExpression methodCall)
            return false;

        // Check if this is an indexer call (get_Item)
        if (methodCall.Method.Name != "get_Item")
            return false;

        // Check if the object is a DynamicFields property access
        if (methodCall.Object is not MemberExpression memberExpr)
            return false;

        // Check if the member is "DynamicFields" on the entity parameter
        if (memberExpr.Member.Name != "DynamicFields")
            return false;

        // Check if the DynamicFields property is on the entity parameter
        if (memberExpr.Expression != entityParameter)
            return false;

        // Check if the declaring type is DynamicFieldCollection or DynamicFieldAccessor
        var declaringType = methodCall.Method.DeclaringType;
        if (declaringType?.Name != "DynamicFieldCollection" && declaringType?.Name != "DynamicFieldAccessor")
            return false;

        // Extract the field name from the indexer argument
        if (methodCall.Arguments.Count != 1)
            return false;

        // Evaluate the field name argument
        try
        {
            fieldName = EvaluateConstantExpression<string>(methodCall.Arguments[0]);
            return fieldName != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Checks if an expression is a DynamicFields property access: x.DynamicFields
    /// </summary>
    /// <param name="node">The expression to check.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <returns>True if this is a DynamicFields property access, false otherwise.</returns>
    private bool IsDynamicFieldsPropertyAccess(Expression node, ParameterExpression entityParameter)
    {
        if (node is not MemberExpression memberExpr)
            return false;

        return memberExpr.Member.Name == "DynamicFields" && memberExpr.Expression == entityParameter;
    }

    /// <summary>
    /// Translates a dynamic field access to a DynamoDB attribute name placeholder.
    /// </summary>
    /// <param name="fieldName">The dynamic field name.</param>
    /// <param name="context">The expression context.</param>
    /// <returns>The attribute name placeholder.</returns>
    private string TranslateDynamicFieldAccess(string fieldName, ExpressionContext context)
    {
        // Generate attribute name placeholder for the dynamic field
        var count = context.AttributeNames.AttributeNames.Count;
        var attributeNamePlaceholder = count < 10 
            ? string.Concat("#dynField", count.ToString()) 
            : $"#dynField{count}";
        
        context.AttributeNames.WithAttribute(attributeNamePlaceholder, fieldName);
        return attributeNamePlaceholder;
    }

    /// <summary>
    /// Checks if a method call is a DynamicFields.Exists or DynamicFields.NotExists call.
    /// </summary>
    /// <param name="node">The method call expression.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="dynamoDbFunction">The translated DynamoDB function string.</param>
    /// <returns>True if this is a dynamic field existence check, false otherwise.</returns>
    private bool IsDynamicFieldExistenceCheck(MethodCallExpression node, ParameterExpression entityParameter, ExpressionContext context, out string? dynamoDbFunction)
    {
        dynamoDbFunction = null;

        // Check if this is Exists or NotExists method
        if (node.Method.Name != "Exists" && node.Method.Name != "NotExists")
            return false;

        // Check if the object is a DynamicFields property access
        if (node.Object is not MemberExpression memberExpr)
            return false;

        if (!IsDynamicFieldsPropertyAccess(memberExpr, entityParameter))
            return false;

        // Check if the declaring type is DynamicFieldCollection or DynamicFieldAccessor
        var declaringType = node.Method.DeclaringType;
        if (declaringType?.Name != "DynamicFieldCollection" && declaringType?.Name != "DynamicFieldAccessor")
            return false;

        // Extract the field name from the argument
        if (node.Arguments.Count != 1)
            return false;

        string? fieldName;
        try
        {
            fieldName = EvaluateConstantExpression<string>(node.Arguments[0]);
            if (fieldName == null)
                return false;
        }
        catch
        {
            return false;
        }

        // Translate to attribute name placeholder
        var attributeName = TranslateDynamicFieldAccess(fieldName, context);

        // Generate the appropriate DynamoDB function
        var functionName = node.Method.Name == "Exists" ? "attribute_exists" : "attribute_not_exists";
        var sb = new StringBuilder(functionName.Length + attributeName.Length + 3);
        sb.Append(functionName).Append('(').Append(attributeName).Append(')');
        dynamoDbFunction = sb.ToString();
        return true;
    }

    /// <summary>
    /// Checks if a method call is a string function on a dynamic field (StartsWith, Contains).
    /// </summary>
    /// <param name="node">The method call expression.</param>
    /// <param name="entityParameter">The entity parameter.</param>
    /// <param name="context">The expression context.</param>
    /// <param name="dynamoDbFunction">The translated DynamoDB function string.</param>
    /// <returns>True if this is a string function on a dynamic field, false otherwise.</returns>
    private bool IsDynamicFieldStringFunction(MethodCallExpression node, ParameterExpression entityParameter, ExpressionContext context, out string? dynamoDbFunction)
    {
        dynamoDbFunction = null;

        // Check if this is StartsWith or Contains method on string
        if (node.Method.Name != "StartsWith" && node.Method.Name != "Contains")
            return false;

        if (node.Method.DeclaringType != typeof(string))
            return false;

        if (node.Arguments.Count != 1)
            return false;

        // Check if the object is a dynamic field indexer access
        if (node.Object == null)
            return false;

        if (!IsDynamicFieldIndexerAccess(node.Object, entityParameter, out var fieldName))
            return false;

        // Translate the dynamic field to attribute name
        var attributeName = TranslateDynamicFieldAccess(fieldName!, context);

        // Evaluate the argument value
        var value = EvaluateExpression(node.Arguments[0]);
        var valueParam = CaptureValue(value, context, propertyMetadata: null);

        // Generate the appropriate DynamoDB function
        var functionName = node.Method.Name == "StartsWith" ? "begins_with" : "contains";
        var sb = new StringBuilder(functionName.Length + attributeName.Length + valueParam.Length + 5);
        sb.Append(functionName).Append('(').Append(attributeName).Append(", ").Append(valueParam).Append(')');
        dynamoDbFunction = sb.ToString();
        return true;
    }

    #endregion
}

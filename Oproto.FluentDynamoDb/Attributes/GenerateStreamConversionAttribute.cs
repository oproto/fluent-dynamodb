namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// Marks a DynamoDB entity class to generate stream conversion methods for processing DynamoDB Streams events.
/// </summary>
/// <remarks>
/// <para>
/// This attribute is an opt-in mechanism for generating <c>FromDynamoDbStream</c> methods that deserialize
/// DynamoDB Stream records (using <c>Amazon.Lambda.DynamoDBEvents.AttributeValue</c>) into strongly-typed entities.
/// </para>
/// <para>
/// <strong>Requirements:</strong>
/// </para>
/// <list type="bullet">
/// <item><description>The <c>Oproto.FluentDynamoDb.Streams</c> package must be referenced</description></item>
/// <item><description>The <c>Amazon.Lambda.DynamoDBEvents</c> package must be referenced (version 3.1.1+)</description></item>
/// <item><description>The entity class must also have <c>[DynamoDbTable]</c> or <c>[DynamoDbEntity]</c> attribute</description></item>
/// </list>
/// <para>
/// <strong>Generated Methods:</strong>
/// </para>
/// <list type="bullet">
/// <item><description><c>FromDynamoDbStream(Dictionary&lt;string, Lambda.AttributeValue&gt;)</c> - Deserializes a stream image dictionary</description></item>
/// <item><description><c>FromStreamImage(StreamRecord, bool)</c> - Helper to extract NewImage or OldImage from a stream record</description></item>
/// <item><description>For an entity with an <c>[Encrypted]</c> property, <c>FromDynamoDbStreamAsync(item, fieldEncryptor, cancellationToken)</c> and
/// <c>FromStreamImageAsync(streamRecord, useNewImage, fieldEncryptor, cancellationToken)</c> decrypt the property. The synchronous methods of such an entity throw
/// <see cref="NotSupportedException"/>. The <c>Process&lt;T&gt;()</c> pipeline of the Streams package uses the asynchronous methods and decrypts with the encryptor
/// that <c>WithFieldEncryptor</c> sets.</description></item>
/// </list>
/// <para>
/// The stream mapper reads each property from the attribute member that the entity mapper writes it to, with the same
/// invariant text conversions:
/// </para>
/// <list type="bullet">
/// <item><description>Strings, numbers, <c>bool</c>, <c>byte[]</c>, date and time types, <c>TimeSpan</c>, <c>char</c>, <c>Guid</c>, <c>Ulid</c>, enums and their nullable forms</description></item>
/// <item><description><c>Format</c> strings, <c>[TimeToLive]</c>, <c>[Computed]</c> and <c>[Extracted]</c> keys, lists, sets and <c>Dictionary&lt;string, string&gt;</c></description></item>
/// <item><description>Field-level encryption (using the <c>[Encrypted]</c> attribute, with the asynchronous methods)</description></item>
/// <item><description>Discriminator validation (using <c>DiscriminatorProperty</c> and <c>DiscriminatorValue</c>)</description></item>
/// <item><description>AOT-compatible code generation</description></item>
/// </list>
/// <para>
/// Nested entities, lists of nested entities, <c>Dictionary&lt;string, T&gt;</c>, <c>[JsonBlob]</c>, <c>GeoLocation</c> and the
/// dynamic fields are read with the code of the entity mapper. An entity with such a property (except dynamic fields) has
/// mapper overloads that take the <c>FluentDynamoDbOptions</c> of the table (the JSON serializer of a JSON blob).
/// A property that needs a blob provider (<c>[BlobStorage]</c>) is not read, and the generator reports it with the warning
/// <c>DYNDB131</c>.
/// </para>
/// </remarks>
/// <example>
/// <para><strong>Basic usage:</strong></para>
/// <code>
/// [DynamoDbTable("Users")]
/// [GenerateStreamConversion]
/// public partial class User
/// {
///     [PartitionKey] public string UserId { get; set; }
///     public string Name { get; set; }
///     public string Email { get; set; }
/// }
/// 
/// // In Lambda handler:
/// public async Task FunctionHandler(DynamoDBEvent dynamoEvent)
/// {
///     foreach (var record in dynamoEvent.Records)
///     {
///         await record.Process&lt;User&gt;()
///             .OnInsert(async (_, newUser) =&gt; 
///             {
///                 await _emailService.SendWelcomeEmail(newUser.Email);
///             })
///             .ProcessAsync();
///     }
/// }
/// </code>
/// <para><strong>With encryption:</strong></para>
/// <code>
/// [DynamoDbTable("Users")]
/// [GenerateStreamConversion]
/// public partial class User
/// {
///     [PartitionKey] public string UserId { get; set; }
///     public string Name { get; set; }
///     
///     [Encrypted]
///     public string SocialSecurityNumber { get; set; }
/// }
/// 
/// // Encrypted fields are decrypted by the asynchronous methods:
/// var user = await User.FromStreamImageAsync(record.Dynamodb, useNewImage: true, fieldEncryptor);
/// </code>
/// <para><strong>With discriminators:</strong></para>
/// <code>
/// [DynamoDbTable("MyTable", 
///     DiscriminatorProperty = "EntityType",
///     DiscriminatorValue = "User")]
/// [GenerateStreamConversion]
/// public partial class UserEntity
/// {
///     [PartitionKey] public string PK { get; set; }
///     [SortKey] public string SK { get; set; }
///     public string Name { get; set; }
/// }
/// 
/// // Discriminator validation is automatically performed during deserialization
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class GenerateStreamConversionAttribute : Attribute
{
}

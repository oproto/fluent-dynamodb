using System;
namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// Marks a class as a DynamoDB entity that should have mapping code generated.
/// Unlike [DynamoDbTable], this attribute is used for nested types that don't represent
/// a full table entity but need ToDynamoDb/FromDynamoDb methods for AOT-compatible mapping.
/// </summary>
/// <remarks>
/// Use this attribute on:
/// - Nested types used with [DynamoDbMap] attribute
/// - Custom types that need DynamoDB mapping but aren't top-level table entities
/// 
/// This ensures AOT compatibility by generating compile-time mapping methods
/// instead of relying on runtime reflection.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class DynamoDbEntityAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the default <see cref="Attributes.DateTimeEnforcement"/> of the <see cref="DateTime"/> properties of this nested
    /// type. A property overrides it with <see cref="DynamoDbAttributeAttribute.DateTimeEnforcement"/>.
    /// </summary>
    /// <remarks>
    /// A nested type can be shared by several entities, so it uses its own setting and never the setting of the entity that
    /// contains it. Without the argument the type uses <see cref="Attributes.DateTimeEnforcement.Lenient"/>. A value that is not a
    /// member of the enum is the build error DYNDB156. <see cref="Attributes.DateTimeEnforcement.Lenient"/> and
    /// <see cref="Attributes.DateTimeEnforcement.Declared"/> generate the same code and store the same text;
    /// <see cref="Attributes.DateTimeEnforcement.Strict"/> also checks the <see cref="DateTime.Kind"/> of the values that the mapper
    /// writes for the type. An assignment into a nested map in an update is not checked; see
    /// <see cref="Attributes.DateTimeEnforcement"/> for the paths that are checked.
    /// </remarks>
    public DateTimeEnforcement DateTimeEnforcement { get; set; }
}

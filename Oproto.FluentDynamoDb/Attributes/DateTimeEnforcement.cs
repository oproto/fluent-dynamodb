namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// How strictly the generated code treats the <see cref="DateTimeKind"/> of a <see cref="DateTime"/> property.
/// </summary>
/// <remarks>
/// <para>
/// The setting is written with the named property <c>DateTimeEnforcement</c> of <see cref="DynamoDbAttributeAttribute"/> (one
/// property), <see cref="DynamoDbTableAttribute"/> (the default of an entity), <see cref="DynamoDbEntityAttribute"/> (the default
/// of a nested map type) and <see cref="ExtractedAttribute"/> (a key component). The source generator reads it at compile time.
/// The mode of a property is the first match of: the argument on the property, the argument on its entity, then
/// <see cref="Lenient"/>. A nested <c>[DynamoDbEntity]</c> type uses its own setting; the setting of the parent entity does not
/// reach into it.
/// </para>
/// <para>
/// <strong>This version accepts and validates the setting and does not act on it.</strong> No mode changes the generated code,
/// the stored text or any build message other than the errors DYNDB156 (a value that is not a member of this enum) and DYNDB157
/// (an argument on a property where it has no effect). Entities that set <see cref="Declared"/> or <see cref="Strict"/> behave
/// exactly like <see cref="Lenient"/> entities until a later release gives the modes their effect.
/// </para>
/// <para>
/// The numeric values never change, and <see cref="Lenient"/> is the value of <c>default</c>.
/// </para>
/// </remarks>
public enum DateTimeEnforcement
{
    /// <summary>
    /// Today's behavior. This is the default.
    /// </summary>
    Lenient = 0,

    /// <summary>
    /// Reserved for a mode that reports a <see cref="DateTime"/> without a declared <see cref="DateTimeKind"/> at build time.
    /// It has no effect yet.
    /// </summary>
    Declared = 1,

    /// <summary>
    /// Reserved for a mode that makes those findings build errors and checks the <see cref="DateTimeKind"/> of a value when it is
    /// written. It has no effect yet.
    /// </summary>
    Strict = 2
}

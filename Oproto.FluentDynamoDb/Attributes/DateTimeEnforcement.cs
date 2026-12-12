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
/// <strong>This version validates the setting, and <see cref="Declared"/> reports at build time. No mode changes the generated
/// code, the stored text or the run-time behavior.</strong> <see cref="Declared"/> adds the warnings DYNDB148, DYNDB150, DYNDB152,
/// DYNDB154 and DYNDB155; <see cref="Strict"/> reports only DYNDB154 and DYNDB155 in this version. The errors DYNDB156 (a value
/// that is not a member of this enum) and DYNDB157 (an argument on a property where it has no effect) are reported in every mode.
/// An entity that sets <see cref="Declared"/> or <see cref="Strict"/> generates the same code and stores the same text as a
/// <see cref="Lenient"/> entity until a later release gives <see cref="Strict"/> its effect.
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
    /// Reports at build time a <see cref="DateTime"/> that has no declared <see cref="DateTimeKind"/> (DYNDB148), a key component
    /// whose kind the key text cannot carry (DYNDB150), a <c>Format</c> or key specifier that writes a zone the value does not have
    /// (DYNDB152) or drops the zone of a <c>Local</c> value (DYNDB154), and a <see cref="DateTimeKind"/> on a type that has no kind
    /// (DYNDB155). It emits nothing: the generated code and the run-time behavior are those of <see cref="Lenient"/>.
    /// </summary>
    Declared = 1,

    /// <summary>
    /// Reserved for a mode that makes the findings of <see cref="Declared"/> build errors and checks the
    /// <see cref="DateTimeKind"/> of a value when it is written. In this version it reports only the warnings DYNDB154 and
    /// DYNDB155 and has no other effect.
    /// </summary>
    Strict = 2
}

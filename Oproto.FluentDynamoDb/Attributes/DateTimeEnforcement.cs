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
/// <strong><see cref="Lenient"/> and <see cref="Declared"/> do not change the generated code, the stored text or the run-time
/// behavior.</strong> <see cref="Declared"/> adds the warnings DYNDB148, DYNDB150, DYNDB152, DYNDB154 and DYNDB155.
/// <see cref="Strict"/> turns DYNDB148, DYNDB150 and DYNDB152 into the errors DYNDB149, DYNDB151 and DYNDB153, keeps the warnings
/// DYNDB154 and DYNDB155, warns about a nested type with a weaker mode (DYNDB158), and checks at run time that the
/// <see cref="DateTime.Kind"/> of every <see cref="DateTime"/> that an entity writes is the declared <see cref="DateTimeKind"/>.
/// The check covers the attribute values that the mapper writes, the typed bare-key parameters, the <see cref="DateTime"/>
/// components of a computed key (the key builders, the typed lookups and the key that a put builds), and the values of lambda
/// conditions, filters, key conditions and updates; it does not cover an assignment into a nested map in an update. The errors
/// DYNDB156 (a value that is not a member of this enum) and DYNDB157 (an argument on a property where it has no effect) are reported
/// in every mode.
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
    /// Turns the findings DYNDB148, DYNDB150 and DYNDB152 of <see cref="Declared"/> into the build errors DYNDB149, DYNDB151 and
    /// DYNDB153, and checks when an attribute value is written that the <see cref="DateTime.Kind"/> of the value is the declared kind:
    /// a value with another kind throws <c>DynamoDbMappingException</c> before any request exists. A value that passes is written with
    /// the text of <see cref="Lenient"/>. The same check applies to the values of lambda conditions, filters, key conditions and
    /// top-level update values, and to the <see cref="DateTime"/> components of a computed key: the key builders and the typed
    /// lookups throw <see cref="ArgumentException"/> with the parameter name, and a put throws <c>DynamoDbMappingException</c>. It does
    /// not check an assignment into a nested map in an update.
    /// </summary>
    Strict = 2
}

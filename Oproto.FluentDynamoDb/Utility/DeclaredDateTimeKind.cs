using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.Utility;

/// <summary>
/// The conversion that a lambda condition, filter, key condition or update value applies to a <see cref="DateTime"/>
/// before its <c>Format</c> and its <c>AttributeValue</c> conversion (issue #378). It is the conversion the generated
/// mapper applies when it writes the same property: <c>Utc</c> uses <see cref="DateTime.ToUniversalTime"/>, <c>Local</c>
/// uses <see cref="DateTime.ToLocalTime"/>, a declared <c>Unspecified</c> converts nothing, and a property without a
/// declared kind converts nothing. The declared kind comes from <see cref="PropertyMetadata.DateTimeKind"/>, which the
/// generator fills from <c>[DynamoDbAttribute(DateTimeKind = ...)]</c>, so the mapper and the translators read one declaration.
/// </summary>
internal static class DeclaredDateTimeKind
{
    /// <summary>
    /// Converts <paramref name="value"/> to the declared kind of <paramref name="metadata"/> when the value is a
    /// <see cref="DateTime"/> that is written to a <see cref="DateTime"/> or <see cref="Nullable{T}"/> of
    /// <see cref="DateTime"/> property. Any other value is returned as it is: a null, a <see cref="DateTimeOffset"/>,
    /// a whole list or dictionary (a condition converts it in <c>ExpressionTranslator.TryTranslateWholeDateTimeCollectionComparison</c>, an update in <c>UpdateExpressionTranslator</c>, as the mapper converts the elements), one element of a list or set property, the value of an <c>[Encrypted]</c> property
    /// (the mapper encrypts the unconverted <c>O</c> text), and a property without a declared kind.
    /// </summary>
    /// <param name="value">The evaluated value, before any <c>Format</c>.</param>
    /// <param name="metadata">The metadata of the property that the value is compared with or assigned to, or null.</param>
    /// <returns>The converted <see cref="DateTime"/>, or <paramref name="value"/>.</returns>
    internal static object? Apply(object? value, PropertyMetadata? metadata)
    {
        if (value is not DateTime dateTime || metadata?.DateTimeKind is not { } kind || metadata.IsEncrypted)
        {
            return value;
        }

        var propertyType = Nullable.GetUnderlyingType(metadata.PropertyType) ?? metadata.PropertyType;
        if (propertyType != typeof(DateTime))
        {
            return value;
        }

        return kind switch
        {
            DateTimeKind.Utc => dateTime.ToUniversalTime(),
            DateTimeKind.Local => dateTime.ToLocalTime(),
            _ => dateTime
        };
    }
}

using System.ComponentModel;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.Utility;

/// <summary>
/// The run-time check of <c>DateTimeEnforcement.Strict</c> for the values of lambda expressions: conditions, filters, key
/// conditions and update values (GitHub issue #330). The expression translators call these methods with the <b>raw</b> evaluated
/// value, before the conversion of the declared <see cref="DateTimeKind"/>, before the <c>Format</c> and before the
/// <c>AttributeValue</c> conversion, so that the check sees the <see cref="DateTime.Kind"/> that the caller passed. A check after the
/// conversion would see a value that already has the declared kind and would pass every caller.
/// </summary>
/// <remarks>
/// <para>The methods do nothing unless <see cref="PropertyMetadata.DateTimeEnforcement"/> is <see cref="DateTimeEnforcement.Strict"/>,
/// which the source generator emits for a <c>Strict</c> property only. A mismatch throws <see cref="ExpressionTranslationException"/>
/// from the call of <c>Where</c>, <c>WithFilter</c> or <c>Set</c>, before any request exists. The message names the entity, the
/// property, the declared kind, the actual kind and how to convert, and never contains the value (the property can be
/// <c>[Sensitive]</c> or <c>[Encrypted]</c>); the exception carries no expression, because the lambda can hold the value as a literal.
/// For an element of a list the message names its position, and for a value of a map it names the key, unless the property is
/// <c>[Sensitive]</c> or <c>[Encrypted]</c>.</para>
/// <para>The check compares the label, not the truth: <c>DateTime.SpecifyKind(local, DateTimeKind.Utc)</c> passes. A path that is
/// not described by the metadata of a top-level property is not checked: the assignment into a nested map in an update, a format
/// string expression and <c>WithValue</c>. The methods use no reflection and are safe for Native AOT and trimming. The class is
/// public only because the expression translators and the library's tests call it; it is not meant for application code.</para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class DateTimeKindChecks
{
    /// <summary>
    /// Checks the raw value that a lambda condition, filter or key condition compares with a property.
    /// </summary>
    /// <param name="rawValue">The evaluated value, before any conversion. A <see cref="DateTime"/>, a sequence of
    /// <see cref="DateTime"/> or a <c>Dictionary&lt;string, DateTime&gt;</c> is checked, a null and any other value is not.</param>
    /// <param name="metadata">The metadata of the property that the value is compared with, or null.</param>
    /// <param name="entityMetadata">The metadata of the entity, used to recognize the <c>[TimeToLive]</c> property, or null.</param>
    /// <param name="entityName">The name of the entity type for the message, or null.</param>
    /// <param name="hideMapKeys">True when a <c>[Sensitive]</c> or <c>[Encrypted]</c> parent of a nested property holds the value: the
    /// message then says "a value" and leaves out the key of a map. The property's own metadata is always honored as well.</param>
    /// <returns>The value that the caller continues with: <paramref name="rawValue"/>, or a copy of a sequence that can be enumerated once.</returns>
    /// <exception cref="ExpressionTranslationException">The <c>Kind</c> of a value is not the declared kind.</exception>
    public static object? ValidateConditionValue(
        object? rawValue,
        PropertyMetadata? metadata,
        EntityMetadata? entityMetadata = null,
        string? entityName = null,
        bool hideMapKeys = false) =>
        Validate(rawValue, metadata, entityMetadata, entityName, hideMapKeys);

    /// <summary>
    /// Checks the raw value that a lambda update assigns to a property, appends to it or sets at an index of it.
    /// </summary>
    /// <param name="rawValue">The evaluated value, before <c>Format</c>, <c>WrapInList</c> and <c>ConvertToList</c>. A
    /// <see cref="DateTime"/>, a nullable one (a null is skipped), a list or array of <see cref="DateTime"/> and a
    /// <c>Dictionary&lt;string, DateTime&gt;</c> (a whole-map assignment) are checked, each value once.</param>
    /// <param name="metadata">The metadata of the top-level property, or null.</param>
    /// <param name="entityMetadata">The metadata of the entity, used to recognize the <c>[TimeToLive]</c> property, or null.</param>
    /// <param name="entityName">The name of the entity type for the message, or null.</param>
    /// <param name="hideMapKeys">True when a <c>[Sensitive]</c> or <c>[Encrypted]</c> parent of a nested property holds the value: the
    /// message then says "a value" and leaves out the key of a map. The property's own metadata is always honored as well.</param>
    /// <returns>The value that the caller continues with: <paramref name="rawValue"/> itself for a scalar, an array, a collection and a
    /// dictionary, and a <c>List&lt;DateTime&gt;</c> copy for any other sequence of <see cref="DateTime"/>, so that a one-shot sequence is read once.</returns>
    /// <exception cref="ExpressionTranslationException">The <c>Kind</c> of a value is not the declared kind.</exception>
    public static object? ValidateUpdateValue(
        object? rawValue,
        PropertyMetadata? metadata,
        EntityMetadata? entityMetadata = null,
        string? entityName = null,
        bool hideMapKeys = false) =>
        Validate(rawValue, metadata, entityMetadata, entityName, hideMapKeys);

    private static object? Validate(object? rawValue, PropertyMetadata? metadata, EntityMetadata? entityMetadata, string? entityName, bool hideMapKeys)
    {
        if (rawValue == null || metadata is not { DateTimeEnforcement: DateTimeEnforcement.Strict })
        {
            return rawValue;
        }

        var isTimeToLive = TimeToLiveValue.IsTimeToLive(metadata, entityMetadata);
        // Nothing to compare with: a Strict property without a declared kind is a build error, so only hand-written metadata gets here
        if (metadata.DateTimeKind == null && !isTimeToLive)
        {
            return rawValue;
        }

        if (rawValue is DateTime scalar)
        {
            Require(scalar, metadata, isTimeToLive, entityName, where: null);
            return rawValue;
        }

        // The dictionary branch comes before the generic sequence: its items are key-value pairs and hold no DateTime
        if (rawValue is IDictionary<string, DateTime> dictionary)
        {
            foreach (var pair in dictionary)
            {
                Require(pair.Value, metadata, isTimeToLive, entityName, (hideMapKeys || HidesKeys(metadata)) ? "a value" : $"the value for key '{pair.Key}'");
            }
            return rawValue;
        }
        if (rawValue is IReadOnlyDictionary<string, DateTime> readOnlyDictionary)
        {
            foreach (var pair in readOnlyDictionary)
            {
                Require(pair.Value, metadata, isTimeToLive, entityName, (hideMapKeys || HidesKeys(metadata)) ? "a value" : $"the value for key '{pair.Key}'");
            }
            return rawValue;
        }

        if (rawValue is IEnumerable<DateTime> sequence)
        {
            // An array and a collection can be enumerated again by the caller; any other sequence may be one-shot, so it is copied once
            var items = sequence is ICollection<DateTime> ? sequence : new List<DateTime>(sequence);
            var index = 0;
            foreach (var item in items)
            {
                Require(item, metadata, isTimeToLive, entityName, $"element {index}");
                index++;
            }
            return ReferenceEquals(items, sequence) ? rawValue : items;
        }

        return rawValue;
    }

    private static void Require(DateTime value, PropertyMetadata metadata, bool isTimeToLive, string? entityName, string? where)
    {
        if (isTimeToLive)
        {
            // A time-to-live value is an instant: Utc and Local convert exactly, Unspecified would be taken as local time (decision D11)
            if (value.Kind == DateTimeKind.Unspecified)
            {
                throw new ExpressionTranslationException(
                    $"Property '{metadata.PropertyName}'{Of(entityName)} is a time-to-live value and {where ?? "the value"} has Kind Unspecified, " +
                    "which would be taken as local time. Pass a value with Kind Utc or Local: convert it first, " +
                    "with value.ToUniversalTime(), or with DateTime.SpecifyKind(value, DateTimeKind.Utc) only if it already holds a UTC clock time.");
            }
            return;
        }

        var declared = metadata.DateTimeKind!.Value;
        if (value.Kind != declared)
        {
            throw new ExpressionTranslationException(
                $"Property '{metadata.PropertyName}'{Of(entityName)} is declared DateTimeKind.{declared} " +
                $"but {where ?? "the value"} has Kind {value.Kind}. {DateTimeKindGuard.ConvertHint(declared)}");
        }
    }

    private static string Of(string? entityName) => string.IsNullOrEmpty(entityName) ? string.Empty : " of " + entityName;

    private static bool HidesKeys(PropertyMetadata metadata) => metadata.IsSensitive || metadata.IsEncrypted;
}

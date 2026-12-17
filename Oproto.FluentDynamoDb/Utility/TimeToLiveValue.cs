using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.Utility;

/// <summary>
/// The conversion that a lambda condition, filter or update value applies to a <see cref="DateTime"/> or <see cref="DateTimeOffset"/>
/// that is compared with or assigned to the <c>[TimeToLive]</c> property of an entity (issue #391). It is the conversion the generated
/// mapper applies when it writes the same property: the Unix epoch seconds of the UTC instant, stored in an <c>N</c> attribute.
/// A <see cref="DateTime"/> is converted with <see cref="DateTime.ToUniversalTime"/> (an <c>Unspecified</c> value is treated as local
/// time) and then truncated to whole seconds with integer ticks; a <see cref="DateTimeOffset"/> uses
/// <see cref="DateTimeOffset.ToUnixTimeSeconds"/>. The mapper writes a TTL property as seconds whatever <c>Format</c> and
/// <c>DateTimeKind</c> the property declares, so the translators apply neither of them to it. The mapper rejects a value before 1970
/// when it writes an item, for both types, and has no upper bound (issue #446); a condition and an update value are converted without
/// the lower bound check.
/// </summary>
internal static class TimeToLiveValue
{
    private static readonly DateTime Epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Checks whether <paramref name="metadata"/> describes the <c>[TimeToLive]</c> property of <paramref name="entity"/>: a top-level
    /// property of the entity whose attribute is the <see cref="EntityMetadata.TtlAttributeName"/>. The metadata of a property of a nested
    /// map is not (a nested property may have the same attribute name). The generator emits the TTL attribute name for an entity and for
    /// every projection of it, so a builder typed on a projection is covered as well.
    /// </summary>
    /// <param name="metadata">The metadata of the property that a value is compared with or assigned to, or null.</param>
    /// <param name="entity">The metadata of the entity or projection that the expression is translated for, or null.</param>
    internal static bool IsTimeToLive(PropertyMetadata? metadata, EntityMetadata? entity)
    {
        if (metadata == null || entity == null || string.IsNullOrEmpty(entity.TtlAttributeName) || entity.TtlAttributeName != metadata.AttributeName)
        {
            return false;
        }

        var properties = entity.Properties;
        if (properties == null)
        {
            return false;
        }

        foreach (var property in properties)
        {
            if (ReferenceEquals(property, metadata))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Converts a <see cref="DateTime"/> or <see cref="DateTimeOffset"/> (a nullable one arrives boxed as its underlying type) that is
    /// compared with or assigned to the <c>[TimeToLive]</c> property to its Unix epoch seconds. Any other value, a null and a value for any
    /// other property are not converted.
    /// </summary>
    /// <param name="value">The evaluated value, before any <c>Format</c> and <c>DateTimeKind</c> conversion.</param>
    /// <param name="metadata">The metadata of the property that the value is compared with or assigned to, or null.</param>
    /// <param name="entity">The metadata of the entity or projection that the expression is translated for, or null.</param>
    /// <param name="seconds">The Unix epoch seconds, when the method returns true.</param>
    /// <returns>True when the value is converted.</returns>
    internal static bool TryConvert(object? value, PropertyMetadata? metadata, EntityMetadata? entity, out long seconds)
    {
        seconds = 0;
        if (value is not (DateTime or DateTimeOffset) || !IsTimeToLive(metadata, entity))
        {
            return false;
        }

        seconds = value switch
        {
            DateTime dateTime => (dateTime.ToUniversalTime() - Epoch).Ticks / TimeSpan.TicksPerSecond,
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToUnixTimeSeconds(),
            _ => 0
        };
        return true;
    }
}

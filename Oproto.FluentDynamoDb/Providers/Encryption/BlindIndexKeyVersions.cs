using System.Collections.Immutable;

namespace Oproto.FluentDynamoDb.Providers.Encryption;

/// <summary>
/// The rules for a set of key versions (specification, 7.8): not empty, no duplicates, each from 1 to <see cref="int.MaxValue"/>.
/// Used by <see cref="LocalBlindIndexHasher"/> and by <see cref="FluentDynamoDbOptions"/>, which keeps a copy of the set of every
/// hasher that it registers.
/// </summary>
internal static class BlindIndexKeyVersions
{
    /// <summary>Checks the versions and returns an immutable copy in the given order.</summary>
    /// <exception cref="ArgumentNullException">The list is null.</exception>
    /// <exception cref="ArgumentException">The list is empty or has a duplicate.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A version is below 1.</exception>
    internal static IReadOnlyList<int> Snapshot(IReadOnlyList<int>? versions, string paramName)
    {
        if (versions is null)
        {
            throw new ArgumentNullException(paramName, "The key versions must not be null.");
        }

        if (versions.Count == 0)
        {
            throw new ArgumentException("At least one key version is required.", paramName);
        }

        var copy = ImmutableArray.CreateBuilder<int>(versions.Count);
        var seen = new HashSet<int>();
        foreach (var version in versions)
        {
            RequireInRange(version, paramName);
            if (!seen.Add(version))
            {
                throw new ArgumentException("The key versions must be distinct.", paramName);
            }

            copy.Add(version);
        }

        // boxed once: every read of the property returns the same immutable list
        return copy.MoveToImmutable();
    }

    internal static void RequireInRange(int version, string paramName)
    {
        if (version < 1)
        {
            throw new ArgumentOutOfRangeException(paramName, "A key version must be from 1 to 2147483647.");
        }
    }
}

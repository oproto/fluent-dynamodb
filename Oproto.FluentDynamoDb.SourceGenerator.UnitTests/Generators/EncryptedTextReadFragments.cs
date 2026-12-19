using Oproto.FluentDynamoDb.SourceGenerator.Generators;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// The lines of the encrypted read (<see cref="ScalarConversionEmitter.EncryptedTextReadLines"/>) that the golden
/// probe extracts: the ones that name the probe property and parse. The <c>throw</c> line is not one of them, its
/// message is pinned by <see cref="ScalarConversionEmitterEncryptedReadTests"/>.
/// </summary>
internal static class EncryptedTextReadFragments
{
    public static IReadOnlyList<string> For(string emittedType, DateTimeKind? kind, bool isEnum = false, string? format = null)
    {
        return ScalarConversionEmitter
            .EncryptedTextReadLines(emittedType, kind, "GoldenPropString", "GoldenProp", "entity.GoldenProp", "GoldenPropParsed", isEnum, format: format)
            .Where(l => l.Contains("GoldenProp") && !l.TrimStart().StartsWith("throw", StringComparison.Ordinal))
            .Select(l => l.Trim())
            .ToList();
    }
}

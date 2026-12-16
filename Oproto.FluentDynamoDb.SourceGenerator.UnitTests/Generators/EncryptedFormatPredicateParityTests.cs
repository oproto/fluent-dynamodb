using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #425. Which types apply the <c>Format</c> of an <c>[Encrypted]</c> property is decided twice: by the generator
/// (<c>ScalarConversionEmitter.EncryptedFormatApplies</c>, for the Put and the read) and by the update translator at run time
/// (<c>UpdateExpressionTranslator.AppliesFormat</c>, a private copy, because the runtime library cannot reference the generator). The two
/// must agree for every type and format, or an update and a Put would encrypt different text.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Test reads private and internal members by reflection")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Test reads private and internal members by reflection")]
public class EncryptedFormatPredicateParityTests
{
    private enum Shade { Red, Green }
    private static readonly (Type Type, string BaseType, bool IsEnum)[] Types =
    {
        (typeof(byte), "byte", false), (typeof(sbyte), "sbyte", false), (typeof(short), "short", false), (typeof(ushort), "ushort", false),
        (typeof(int), "int", false), (typeof(uint), "uint", false), (typeof(long), "long", false), (typeof(ulong), "ulong", false),
        (typeof(float), "float", false), (typeof(double), "double", false), (typeof(decimal), "decimal", false),
        (typeof(int?), "int", false), (typeof(decimal?), "decimal", false),
        (typeof(DateTime), "DateTime", false), (typeof(DateTime?), "DateTime", false), (typeof(DateTimeOffset), "DateTimeOffset", false),
        (typeof(DateOnly), "DateOnly", false), (typeof(TimeOnly), "TimeOnly", false), (typeof(TimeOnly?), "TimeOnly", false),
        (typeof(Shade), "Shade", true), (typeof(Shade?), "Shade", true),
        (typeof(string), "string", false), (typeof(Guid), "Guid", false), (typeof(Guid?), "Guid", false), (typeof(bool), "bool", false),
        (typeof(char), "char", false), (typeof(TimeSpan), "TimeSpan", false), (typeof(byte[]), "byte[]", false),
    };
    private static readonly string?[] Formats = { null, string.Empty, "G", "g", "D", "d", "F", "f", "X", "x", "N", "N2", "D5", "F2", "o", "O", "c", "yyyy-MM-dd", " D ", "E3", "HH:mm" };
    public static IEnumerable<object?[]> Combinations() =>
        Types.SelectMany(t => Formats.Select(f => new object?[] { t.Type.Name + (t.Type.IsGenericType ? "?" : string.Empty), f }));
    // Proves: the generator and the translator agree on whether the Format of an encrypted property of this type is applied.
    [Theory]
    [MemberData(nameof(Combinations))]
    public void TheGeneratorAndTheTranslator_AgreeOnWhichFormatsApply(string typeName, string? format)
    {
        var (type, baseType, isEnum) = Types.Single(t => t.Type.Name + (t.Type.IsGenericType ? "?" : string.Empty) == typeName);
        var generator = typeof(ScalarConversionEmitter)
            .GetMethod("EncryptedFormatApplies", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        generator.Should().NotBeNull("the generator decides which types apply the Format of an encrypted property in one place");
        var translator = typeof(UpdateExpressionTranslator)
            .GetMethod("AppliesFormat", BindingFlags.Static | BindingFlags.NonPublic);
        translator.Should().NotBeNull();
        var generatorApplies = (bool)generator!.Invoke(null, new object?[] { baseType, isEnum, format })!;
        var translatorApplies = (bool)translator!.Invoke(null, new object?[]
        {
            new PropertyMetadata { PropertyName = "P", PropertyType = type, Format = format, IsEncrypted = true },
        })!;
        translatorApplies.Should().Be(generatorApplies, $"{typeName} with Format '{format}'");
    }
    // Proves: the table of which types apply a Format (the decision recorded for issue #425).
    [Theory]
    [InlineData("int", false, "N0", true)]
    [InlineData("long", false, "X", true)]
    [InlineData("decimal", false, "F2", true)]
    [InlineData("DateTime", false, "yyyy-MM-dd", true)]
    [InlineData("DateTimeOffset", false, "o", true)]
    [InlineData("DateOnly", false, "yyyyMMdd", true)]
    [InlineData("TimeOnly", false, "HH:mm", true)]
    [InlineData("Shade", true, "D", true)]
    [InlineData("Shade", true, "g", true)]
    [InlineData("Shade", true, "F", true)]
    [InlineData("Shade", true, "X", false)]
    [InlineData("Shade", true, " D ", false)]
    [InlineData("string", false, "X", false)]
    [InlineData("Guid", false, "N", false)]
    [InlineData("bool", false, "X", false)]
    [InlineData("char", false, "X", false)]
    [InlineData("TimeSpan", false, "c", false)]
    [InlineData("byte[]", false, "X", false)]
    [InlineData("int", false, "", false)]
    [InlineData("int", false, null, false)]
    public void TheGeneratorAppliesTheFormatToTheTypesOfAPlainProperty(string baseType, bool isEnum, string? format, bool expected)
    {
        var generator = typeof(ScalarConversionEmitter)
            .GetMethod("EncryptedFormatApplies", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        generator.Should().NotBeNull();
        ((bool)generator!.Invoke(null, new object?[] { baseType, isEnum, format })!).Should().Be(expected);
    }
}

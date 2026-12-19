namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// One row of the scalar-conversion golden table: an entity with a single probe property of the given type in
/// the given form, and the exact conversion lines that the generator emits for it.
/// </summary>
/// <param name="Form">The generated code that is read.</param>
/// <param name="TypeName">The C# type of the probe property as written in the entity (<c>int?</c>, <c>List&lt;Guid&gt;</c>, <c>Color</c>).</param>
/// <param name="Kind">The <c>DateTimeKind</c> argument of <c>[DynamoDbAttribute]</c>, or null when not set.</param>
/// <param name="Format">The <c>Format</c> argument of <c>[DynamoDbAttribute]</c> (or the format specifier of a computed key placeholder), or null when not set.</param>
/// <param name="Expected">The conversion lines of the probe property, one per line, each prefixed with the generated file it comes from.</param>
/// <param name="Strict">Whether the probe property sets <c>DateTimeEnforcement = DateTimeEnforcement.Strict</c> (issue #330). The generated code of a row without it is the code of <c>Lenient</c>.</param>
internal sealed record ScalarConversionGoldenCase(
    ScalarConversionForm Form,
    string TypeName,
    string? Kind,
    string? Format,
    string Expected,
    bool Strict = false)
{
    /// <summary>A stable, readable name for test output: form, type, kind and format.</summary>
    public string Id => Form + "/" + TypeName
        + (Kind != null ? "/kind=" + Kind : string.Empty)
        + (Format != null ? "/format=" + Format : string.Empty)
        + (Strict ? "/strict" : string.Empty);

    public override string ToString() => Id;
}

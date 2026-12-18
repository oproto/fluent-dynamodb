namespace Oproto.FluentDynamoDb.SourceGenerator.Models;

/// <summary>
/// Represents extracted key information for a property.
/// </summary>
internal class ExtractedKeyModel
{
    /// <summary>
    /// Gets or sets the name of the source property containing the composite key.
    /// </summary>
    public string SourceProperty { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the zero-based index of the component to extract from the composite key.
    /// </summary>
    public int Index { get; set; }

    /// <summary>
    /// Gets or sets the separator used to split the composite key.
    /// </summary>
    public string Separator { get; set; } = "#";

    /// <summary>
    /// Gets or sets the <c>DateTimeKind</c> argument of <c>[Extracted]</c>, or <c>null</c> when it is not written.
    /// An assertion about the component, never a conversion. Nothing reads it yet.
    /// </summary>
    public DateTimeKind? DateTimeKind { get; set; }
    /// <summary>
    /// Gets or sets the <c>DateTimeKind</c> argument of <c>[Extracted]</c> as written, or <c>null</c> when it is not written.
    /// </summary>
    public Microsoft.CodeAnalysis.CSharp.Syntax.AttributeArgumentSyntax? DateTimeKindArgument { get; set; }
    /// <summary>
    /// Gets or sets the <c>[Extracted]</c> attribute, the location of the diagnostics about the component.
    /// </summary>
    public Microsoft.CodeAnalysis.CSharp.Syntax.AttributeSyntax? Attribute { get; set; }

    /// <summary>
    /// Gets or sets the <c>DateTimeEnforcement</c> argument of <c>[Extracted]</c>, or <c>null</c> when it is not written.
    /// </summary>
    public DateTimeEnforcement? DateTimeEnforcement { get; set; }
}

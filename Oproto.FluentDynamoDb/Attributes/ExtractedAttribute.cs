using System;

namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// Specifies that a property value should be extracted from a composite key property after mapping from DynamoDB.
/// Used for extracting component values from composite keys.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class ExtractedAttribute : Attribute
{
    /// <summary>
    /// Gets the name of the source property containing the composite key.
    /// </summary>
    public string SourceProperty { get; }

    /// <summary>
    /// Gets the zero-based index of the component to extract from the composite key.
    /// </summary>
    public int Index { get; }

    /// <summary>
    /// Gets or sets the separator used to split the composite key.
    /// Default is "#".
    /// </summary>
    public string Separator { get; set; } = "#";

    /// <summary>
    /// Gets or sets the <see cref="DateTimeKind"/> that the <see cref="DateTime"/> key component holds. It is an assertion about the
    /// value and never a conversion: the key text is built from the value as it is.
    /// </summary>
    /// <remarks>
    /// An <c>[Extracted]</c> property cannot also carry <c>[DynamoDbAttribute]</c>, so this is where a key component declares its
    /// kind. Writing the argument declares the kind, including <see cref="System.DateTimeKind.Unspecified"/>. The key text of a
    /// component without a format specifier ends in a literal <c>Z</c>, so only <see cref="System.DateTimeKind.Utc"/> is sound for
    /// it: <see cref="Attributes.DateTimeEnforcement.Declared"/> warns (DYNDB150) and <see cref="Attributes.DateTimeEnforcement.Strict"/>
    /// fails the build (DYNDB151) for another kind. Under <see cref="Attributes.DateTimeEnforcement.Strict"/> the key builders and the
    /// mapper check that the <see cref="DateTime.Kind"/> of the value is this kind, and the declaration is required (DYNDB149).
    /// </remarks>
    public DateTimeKind DateTimeKind { get; set; } = DateTimeKind.Unspecified;

    /// <summary>
    /// Gets or sets the <see cref="Attributes.DateTimeEnforcement"/> of this key component. It overrides the default of the entity.
    /// </summary>
    /// <remarks>
    /// Valid on a non-nullable <see cref="DateTime"/> only. On any other type it is the build error DYNDB157, and a value that is
    /// not a member of the enum is DYNDB156. <see cref="Attributes.DateTimeEnforcement.Declared"/> reports a component without a
    /// declared kind (DYNDB148); <see cref="Attributes.DateTimeEnforcement.Strict"/> makes it an error (DYNDB149) and checks the
    /// <see cref="DateTime.Kind"/> of every value that goes into the key text.
    /// </remarks>
    public DateTimeEnforcement DateTimeEnforcement { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExtractedAttribute"/> class.
    /// </summary>
    /// <param name="sourceProperty">The name of the source property containing the composite key.</param>
    /// <param name="index">The zero-based index of the component to extract.</param>
    /// <exception cref="ArgumentException">Thrown when source property is null or empty, or index is negative.</exception>
    public ExtractedAttribute(string sourceProperty, int index)
    {
        if (string.IsNullOrEmpty(sourceProperty))
            throw new ArgumentException("Source property name cannot be null or empty.", nameof(sourceProperty));

        if (index < 0)
            throw new ArgumentException("Index must be non-negative.", nameof(index));

        SourceProperty = sourceProperty;
        Index = index;
    }
}

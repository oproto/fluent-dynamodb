namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// Specifies the visibility modifier for generated code elements.
/// </summary>
/// <remarks>
/// <see cref="GenerateEntityPropertyAttribute.Modifier"/> accepts every value.
/// <see cref="GenerateAccessorsAttribute.Modifier"/> accepts only <see cref="Public"/> and
/// <see cref="Internal"/>; <see cref="Protected"/> and <see cref="Private"/> are reported as error FDDB007.
/// </remarks>
public enum AccessModifier
{
    /// <summary>
    /// Public visibility - accessible from any code.
    /// </summary>
    Public,

    /// <summary>
    /// Internal visibility - accessible only within the same assembly.
    /// </summary>
    Internal,

    /// <summary>
    /// Protected visibility - accessible only within the containing class and derived classes.
    /// </summary>
    Protected,

    /// <summary>
    /// Private visibility - accessible only within the containing class.
    /// </summary>
    Private
}

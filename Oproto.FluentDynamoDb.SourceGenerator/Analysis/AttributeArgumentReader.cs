using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;

namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;

/// <summary>
/// Reads the arguments of the generator's attributes as compile-time constants from the semantic model, so that a
/// literal, a const field, <c>nameof</c>, a concatenation of constants, a static import and a cast of a constant
/// all give the same value (GitHub issue #369). An argument that cannot be read is reported with DYNDB159 and
/// the read returns <c>null</c>, which callers treat as "not set". A constant <c>null</c> (<c>Prefix = null</c>) is
/// the default of the attribute and is not reported.
/// </summary>
internal sealed class AttributeArgumentReader
{
    private readonly SemanticModel _semanticModel;
    private readonly List<Diagnostic> _diagnostics;

    public AttributeArgumentReader(SemanticModel semanticModel, List<Diagnostic> diagnostics)
    {
        _semanticModel = semanticModel;
        _diagnostics = diagnostics;
    }

    /// <summary>Reads a <c>string</c> argument. Returns <c>null</c> for a constant <c>null</c> or an unreadable argument.</summary>
    public string? ReadString(AttributeArgumentSyntax argument, string attribute, string? parameterName = null)
    {
        var constant = _semanticModel.GetConstantValue(argument.Expression);
        if (constant.HasValue && constant.Value is null)
        {
            return null;
        }

        if (constant.HasValue && constant.Value is string text)
        {
            return text;
        }

        Report(argument, attribute, parameterName, "string");
        return null;
    }

    /// <summary>Reads a <c>bool</c> argument. Returns <c>null</c> for an unreadable argument.</summary>
    public bool? ReadBool(AttributeArgumentSyntax argument, string attribute, string? parameterName = null)
    {
        var constant = _semanticModel.GetConstantValue(argument.Expression);
        if (constant.HasValue && constant.Value is bool value)
        {
            return value;
        }

        Report(argument, attribute, parameterName, "bool");
        return null;
    }

    /// <summary>Reads an <c>int</c> argument (any integral constant that fits). Returns <c>null</c> for an unreadable argument.</summary>
    public int? ReadInt(AttributeArgumentSyntax argument, string attribute, string? parameterName = null)
    {
        var constant = _semanticModel.GetConstantValue(argument.Expression);
        if (constant.HasValue)
        {
            switch (constant.Value)
            {
                case int intValue:
                    return intValue;
                case sbyte or byte or short or ushort or uint or long or ulong:
                    try
                    {
                        return Convert.ToInt32(constant.Value, System.Globalization.CultureInfo.InvariantCulture);
                    }
                    catch (OverflowException)
                    {
                        break;
                    }
            }
        }

        Report(argument, attribute, parameterName, "int");
        return null;
    }

    /// <summary>
    /// Reads the name of an enum member from an enum-valued argument (<c>Type.Member</c>, a static import, a const of the
    /// enum type, a cast of a number). Returns <c>null</c> when the value is not a constant of an enum type or the enum
    /// has no member with that value.
    /// </summary>
    public string? ReadEnumName(AttributeArgumentSyntax argument, string attribute, string enumTypeName, string? parameterName = null)
    {
        var constant = _semanticModel.GetConstantValue(argument.Expression);
        if (constant.HasValue && constant.Value is not null
            && _semanticModel.GetTypeInfo(argument.Expression).ConvertedType is { TypeKind: TypeKind.Enum } enumType)
        {
            foreach (var member in enumType.GetMembers().OfType<IFieldSymbol>())
            {
                if (member.HasConstantValue && Equals(member.ConstantValue, constant.Value))
                {
                    return member.Name;
                }
            }
        }

        Report(argument, attribute, parameterName, enumTypeName);
        return null;
    }

    /// <summary>
    /// Reads an enum-valued argument as a member of the generator's own copy of the enum. Returns <c>null</c> when the
    /// value cannot be read.
    /// </summary>
    public TEnum? ReadEnum<TEnum>(AttributeArgumentSyntax argument, string attribute, string? parameterName = null)
        where TEnum : struct
    {
        var name = ReadEnumName(argument, attribute, typeof(TEnum).Name, parameterName);
        return name != null && Enum.TryParse<TEnum>(name, out var value) ? value : null;
    }

    /// <summary>Reports DYNDB159 for an argument that the generator cannot read.</summary>
    public void Report(AttributeArgumentSyntax argument, string attribute, string? parameterName, string expectedType)
    {
        var label = argument.NameEquals?.Name.Identifier.ValueText ?? parameterName ?? "argument";
        _diagnostics.Add(Diagnostic.Create(
            DiagnosticDescriptors.AttributeArgumentNotConstant,
            argument.GetLocation(),
            label,
            attribute,
            expectedType));
    }
}

using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.Expressions;

/// <summary>
/// The value of a lambda condition that is compared with a number property that declares a <c>Format</c> (GitHub issue #436).
/// </summary>
/// <remarks>
/// A <c>short</c>, <c>byte</c>, <c>sbyte</c> or <c>ushort</c> property with a <c>Format</c> is stored as the formatted text in <c>S</c>. The C#
/// compiler promotes such a property to <c>int</c> in a comparison, and the value can have another type than the property (an <c>int</c>
/// variable against a <c>byte</c> property). The value is converted to the type of the property before the <c>Format</c> is applied, so the text
/// is the text that a Put writes for the same number. A value that has no representation in the property type is rejected: wrapping it
/// (70000 as a <c>short</c> is 4464) would find another item. Every other property type is left as it is.
/// </remarks>
internal static class FormattedNumberValue
{
    /// <summary>
    /// Returns <see langword="true"/> for the eleven number types (<c>sbyte</c>, <c>byte</c>, <c>short</c>, <c>ushort</c>, <c>int</c>, <c>uint</c>,
    /// <c>long</c>, <c>ulong</c>, <c>float</c>, <c>double</c>, <c>decimal</c>) and their nullable forms. An enum and <c>char</c> are not numbers here.
    /// </summary>
    internal static bool IsNumberType(Type? type)
    {
        if (type == null)
        {
            return false;
        }

        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(sbyte)
            || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort) || type == typeof(byte)
            || type == typeof(float) || type == typeof(double) || type == typeof(decimal);
    }

    /// <summary>
    /// Returns <see langword="true"/> for <c>short</c>, <c>byte</c>, <c>sbyte</c> and <c>ushort</c> and their nullable forms: the number types
    /// that C# promotes to <c>int</c> in a comparison (issue #436).
    /// </summary>
    internal static bool IsSmallIntegerType(Type? type)
    {
        if (type == null)
        {
            return false;
        }
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(short) || type == typeof(sbyte) || type == typeof(ushort) || type == typeof(byte);
    }
    /// <summary>
    /// Returns <see langword="true"/> when a conversion from <paramref name="from"/> to <paramref name="to"/> is one that the compiler adds
    /// to a comparison and that loses nothing: the lifting of <c>T</c> to <c>T?</c>, or an implicit widening between number types that every
    /// value of the source type survives (<c>short</c> to <c>int</c>, <c>int</c> to <c>long</c>). An explicit
    /// narrowing (<c>short</c> to <c>byte</c>), a nullable value cast to its value type and a conversion to or from a type that is not a number are not.
    /// </summary>
    internal static bool IsLosslessNumberConversion(Type from, Type to)
    {
        var fromUnderlying = Nullable.GetUnderlyingType(from);
        var toUnderlying = Nullable.GetUnderlyingType(to);
        if (fromUnderlying != null && toUnderlying == null)
        {
            return false;
        }
        var source = fromUnderlying ?? from;
        var target = toUnderlying ?? to;
        if (!IsNumberType(source) || !IsNumberType(target))
        {
            return false;
        }
        if (source == target)
        {
            return true;
        }
        if (source == typeof(sbyte)) return target == typeof(short) || target == typeof(int) || target == typeof(long) || target == typeof(float) || target == typeof(double) || target == typeof(decimal);
        if (source == typeof(byte)) return target == typeof(short) || target == typeof(ushort) || target == typeof(int) || target == typeof(uint) || target == typeof(long) || target == typeof(ulong) || target == typeof(float) || target == typeof(double) || target == typeof(decimal);
        if (source == typeof(short)) return target == typeof(int) || target == typeof(long) || target == typeof(float) || target == typeof(double) || target == typeof(decimal);
        if (source == typeof(ushort)) return target == typeof(int) || target == typeof(uint) || target == typeof(long) || target == typeof(ulong) || target == typeof(float) || target == typeof(double) || target == typeof(decimal);
        if (source == typeof(int)) return target == typeof(long) || target == typeof(double) || target == typeof(decimal);
        return false;
    }
    /// <summary>
    /// Converts the value of a comparison to the type of the compared property when the property is a number with a <c>Format</c>.
    /// Any other value, property or <see langword="null"/> is returned as it is.
    /// </summary>
    /// <param name="value">The value of the comparison.</param>
    /// <param name="metadata">The metadata of the compared property, or <see langword="null"/>.</param>
    /// <param name="entityTypeName">The entity name for the message, or <see langword="null"/>.</param>
    /// <exception cref="ExpressionTranslationException">The value has no representation in the type of the property. The message names the
    /// property, the entity, the <c>Format</c> and the two types, and never the value.</exception>
    internal static object? ToPropertyType(object? value, PropertyMetadata? metadata, string? entityTypeName)
    {
        if (value == null || metadata?.Format == null)
        {
            return value;
        }

        var target = Nullable.GetUnderlyingType(metadata.PropertyType) ?? metadata.PropertyType;
        // only the four types that C# promotes to int are converted: every other property keeps the text of the value that is compared
        if (!IsSmallIntegerType(target))
        {
            return value;
        }

        var source = value.GetType();
        if (source == target || !IsNumberType(source))
        {
            return value;
        }

        var converted = ToIntegral(value, target);
        if (converted == null)
        {
            throw new ExpressionTranslationException(
                $"Property '{metadata.PropertyName}'{(string.IsNullOrEmpty(entityTypeName) ? string.Empty : " of " + entityTypeName)} " +
                $"is a {Alias(target)} with the Format '{metadata.Format}', stored as formatted text, and the value of the comparison is a {Alias(source)} " +
                $"that has no representation as a {Alias(target)} (it is out of range or has a fraction). " +
                $"Compare it with a value that fits a {Alias(target)}.");
        }

        return converted;
    }

    private static string Alias(Type type) =>
        type == typeof(sbyte) ? "sbyte"
        : type == typeof(byte) ? "byte"
        : type == typeof(short) ? "short"
        : type == typeof(ushort) ? "ushort"
        : type == typeof(int) ? "int"
        : type == typeof(uint) ? "uint"
        : type == typeof(long) ? "long"
        : type == typeof(ulong) ? "ulong"
        : type == typeof(float) ? "float"
        : type == typeof(double) ? "double"
        : type == typeof(decimal) ? "decimal"
        : type.Name;

    private static object? ToIntegral(object value, Type target)
    {
        Int128 number;
        switch (value)
        {
            case sbyte v: number = v; break;
            case byte v: number = v; break;
            case short v: number = v; break;
            case ushort v: number = v; break;
            case int v: number = v; break;
            case uint v: number = v; break;
            case long v: number = v; break;
            case ulong v: number = v; break;
            case float v:
                if (!TryIntegral(v, out number)) return null;
                break;
            case double v:
                if (!TryIntegral(v, out number)) return null;
                break;
            case decimal m:
                if (decimal.Truncate(m) != m) return null;
                number = (Int128)m;
                break;
            default:
                return null;
        }

        if (target == typeof(sbyte)) return number >= sbyte.MinValue && number <= sbyte.MaxValue ? (sbyte)number : null;
        if (target == typeof(byte)) return number >= byte.MinValue && number <= byte.MaxValue ? (byte)number : null;
        if (target == typeof(short)) return number >= short.MinValue && number <= short.MaxValue ? (short)number : null;
        if (target == typeof(ushort)) return number >= ushort.MinValue && number <= ushort.MaxValue ? (ushort)number : null;
        return null;
    }

    /// <summary>A floating-point value with no fraction that is inside the range of <c>Int128</c> (the target range is checked afterwards).</summary>
    private static bool TryIntegral(double value, out Int128 number)
    {
        number = default;
        if (double.IsNaN(value) || double.IsInfinity(value) || Math.Truncate(value) != value || Math.Abs(value) >= 1e30)
        {
            return false;
        }

        number = (Int128)value;
        return true;
    }
}

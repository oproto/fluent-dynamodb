using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.Expressions;

/// <summary>
/// The value of a lambda condition that is compared with a number property that declares a <c>Format</c> (GitHub issue #436).
/// </summary>
/// <remarks>
/// A number property with a <c>Format</c> is stored as the formatted text in <c>S</c>. The C# compiler widens the operands of a comparison
/// (<c>short</c>, <c>byte</c>, <c>sbyte</c> and <c>ushort</c> to <c>int</c>, an <c>int</c> or <c>uint</c> property to <c>long</c> when the value is
/// a <c>long</c>, a <c>float</c> property to <c>double</c>) and the value can have another type than the property in any case (an <c>int</c>
/// variable against a <c>byte</c> property). The value is converted to the type of the property before the <c>Format</c> is applied, so the text
/// is the text that a Put writes for the same number. A value that has no representation in the property type is rejected: wrapping it
/// (70000 as a <c>short</c> is 4464) would find another item.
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
        // double and decimal are never the narrower side of a widening: their text is the text of the value that is compared
        if (!IsNumberType(target) || target == typeof(double) || target == typeof(decimal))
        {
            return value;
        }

        var source = value.GetType();
        if (source == target || !IsNumberType(source))
        {
            return value;
        }

        var converted = target == typeof(float) ? ToFloat(value) : ToIntegral(value, target);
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

    private static object? ToFloat(object value) => value switch
    {
        double d => ToSingle(d),
        decimal m => (float)m,
        sbyte v => (float)v,
        byte v => (float)v,
        short v => (float)v,
        ushort v => (float)v,
        int v => (float)v,
        uint v => (float)v,
        long v => (float)v,
        ulong v => (float)v,
        _ => null
    };

    private static object? ToSingle(double value)
    {
        var narrowed = (float)value;
        return float.IsInfinity(narrowed) && !double.IsInfinity(value) ? null : narrowed;
    }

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
        if (target == typeof(int)) return number >= int.MinValue && number <= int.MaxValue ? (int)number : null;
        if (target == typeof(uint)) return number >= uint.MinValue && number <= uint.MaxValue ? (uint)number : null;
        if (target == typeof(long)) return number >= long.MinValue && number <= long.MaxValue ? (long)number : null;
        if (target == typeof(ulong)) return number >= ulong.MinValue && number <= ulong.MaxValue ? (ulong)number : null;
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

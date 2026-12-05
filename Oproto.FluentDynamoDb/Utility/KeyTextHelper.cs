using System.Globalization;

namespace Oproto.FluentDynamoDb.Utility;

/// <summary>
/// The text of one component of a computed key at run time. It gives the same text as the generated mapper and the
/// generated <c>Keys.Pk</c>/<c>Keys.Sk</c> methods write for a component without a format specifier, so that an
/// update that recomputes a computed key writes the key text a <c>Put</c> writes (issues #295 and #304).
/// </summary>
internal static class KeyTextHelper
{
    private const string DateTimeKeyTextFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

    /// <summary>
    /// Returns the key text of a component. <see cref="DateTimeOffset"/> is its UTC instant, <see cref="DateTime"/> is
    /// its clock time with a literal <c>Z</c> (no conversion), <see cref="DateOnly"/> and <see cref="TimeOnly"/>
    /// use the invariant <c>O</c> form, <see cref="TimeSpan"/> is its tick count, every number uses the invariant
    /// culture, and any other value uses <c>ToString()</c>. A <c>null</c> value is an empty string.
    /// </summary>
    /// <param name="value">The component value.</param>
    /// <returns>The text that the mapper writes for the component.</returns>
    internal static string ToKeyText(object? value)
    {
        return value switch
        {
            null => string.Empty,
            DateTimeOffset dto => dto.ToUniversalTime().ToString(DateTimeKeyTextFormat, CultureInfo.InvariantCulture),
            DateTime dt => dt.ToString(DateTimeKeyTextFormat, CultureInfo.InvariantCulture),
            DateOnly d => d.ToString("O", CultureInfo.InvariantCulture),
            TimeOnly t => t.ToString("O", CultureInfo.InvariantCulture),
            TimeSpan ts => ts.Ticks.ToString(CultureInfo.InvariantCulture),
            int i => i.ToString(CultureInfo.InvariantCulture),
            long l => l.ToString(CultureInfo.InvariantCulture),
            decimal m => m.ToString(CultureInfo.InvariantCulture),
            double dbl => dbl.ToString(CultureInfo.InvariantCulture),
            float f => f.ToString(CultureInfo.InvariantCulture),
            short s => s.ToString(CultureInfo.InvariantCulture),
            ushort us => us.ToString(CultureInfo.InvariantCulture),
            uint ui => ui.ToString(CultureInfo.InvariantCulture),
            ulong ul => ul.ToString(CultureInfo.InvariantCulture),
            byte b => b.ToString(CultureInfo.InvariantCulture),
            sbyte sb => sb.ToString(CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }
}

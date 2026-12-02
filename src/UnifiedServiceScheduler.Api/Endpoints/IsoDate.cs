using System.Globalization;

namespace UnifiedServiceScheduler.Api.Endpoints;

/// <summary>
/// A date in a query string, accepted only as yyyy-MM-dd. The default parser is lenient and would read
/// "4 January" as 1 January 2004, showing the wrong day instead of an error.
/// </summary>
internal readonly record struct IsoDate(DateOnly Value)
{
    public static bool TryParse(string? value, IFormatProvider? provider, out IsoDate date)
    {
        var parsed = DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result);
        date = new IsoDate(result);
        return parsed;
    }

    public override string ToString() => Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

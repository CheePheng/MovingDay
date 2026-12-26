using System.Globalization;
using System.Text.RegularExpressions;

namespace MovingDay.Moving;

/// <summary>
/// Reads what people typed into text fields before the forms had fields for amounts and dates. The answer is null when a text could mean
/// two things, or nothing. Then a person decides.
/// </summary>
public static partial class OldWords
{
    static readonly string[] DateFormats = ["d.M.yyyy", "d MMMM yyyy", "d MMM yyyy"];

    /// <summary>“RM 1,250.00” or “RM 300/-”. A comma only separates thousands.</summary>
    public static decimal? Money(string text) =>
        Amount().Match(text) is { Success: true } match
            ? decimal.Parse(Gaps().Replace(match.Groups["amount"].Value, ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)
            : null;

    /// <summary>The office always wrote the day first. A year with two digits is between 1998, when the records begin, and 2026.</summary>
    public static DateOnly? Date(string text)
    {
        var plain = text.Trim().Replace('/', '.').Replace('-', '.');
        if (ShortYear().Match(plain) is { Success: true } match)
        {
            var year = int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture);
            if (year is > 26 and < 98) return null;
            plain = string.Create(CultureInfo.InvariantCulture, $"{match.Groups["day"].Value}{(year < 98 ? 2000 : 1900) + year}");
        }

        return DateOnly.TryParseExact(plain, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    public static bool? YesNo(string text) => text.Trim().ToUpperInvariant() switch
    {
        "1" or "Y" or "YES" => true,
        "0" or "N" or "NO" => false,
        _ => null,
    };

    [GeneratedRegex(@"^\s*(RM\s*)?(?<amount>(\d+|\d{1,3}([, ]\d{3})+)(\.\d{1,2})?)(/-)?\s*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Amount();

    [GeneratedRegex("[, ]")]
    private static partial Regex Gaps();

    [GeneratedRegex(@"^(?<day>\d{1,2}\.\d{1,2}\.)(?<year>\d{2})\z")]
    private static partial Regex ShortYear();
}

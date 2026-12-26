using System.Globalization;
using System.Text.RegularExpressions;

namespace MovingDay.Notes;

/// <summary>
/// A date, a time, or both, as Notes writes them: <c>20010522T103636,81-04</c>. The digits after the comma are hundredths of a second.
/// The zone is the one that was in force at that moment, so nothing has to be added for daylight saving time (<c>dst="true"</c>).
/// </summary>
public readonly partial record struct NotesTime(DateOnly? Date, TimeOnly? Time = null, TimeSpan? Zone = null)
{
    /// <summary>The moment, or null when a part of it is missing.</summary>
    public DateTimeOffset? Instant =>
        Date is { } date && Time is { } time && Zone is { } zone ? new DateTimeOffset(date, time, zone) : null;

    public static NotesTime Of(DateTimeOffset moment) =>
        new(DateOnly.FromDateTime(moment.DateTime), TimeOnly.FromDateTime(moment.DateTime), moment.Offset);

    public static NotesTime Parse(string text)
    {
        var match = Pattern().Match(text);
        if (!match.Success || text.Length == 0) throw new FormatException($"“{text}” is no date or time of Notes");

        DateOnly? date = null;
        if (match.Groups["date"] is { Success: true } digits)
        {
            if (!DateOnly.TryParseExact(digits.Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var found))
                throw new FormatException($"There is no day {digits.Value}");
            date = found;
        }

        TimeOnly? time = null;
        if (match.Groups["time"] is { Success: true } clock)
        {
            if (!TimeOnly.TryParseExact(clock.Value, "HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var found))
                throw new FormatException($"There is no time {clock.Value}");
            var hundredths = match.Groups["hundredths"] is { Success: true } rest ? int.Parse(rest.Value, CultureInfo.InvariantCulture) : 0;
            time = found.Add(TimeSpan.FromMilliseconds(hundredths * 10));
        }

        TimeSpan? zone = null;
        if (match.Groups["sign"].Success)
        {
            var minutes = match.Groups["minutes"] is { Success: true } half ? int.Parse(half.Value, CultureInfo.InvariantCulture) : 0;
            var offset = new TimeSpan(int.Parse(match.Groups["hours"].Value, CultureInfo.InvariantCulture), minutes, 0);
            zone = match.Groups["sign"].Value == "-" ? -offset : offset;
        }

        return new NotesTime(date, time, zone);
    }

    public override string ToString()
    {
        var text = Date?.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? "";
        if (Time is { } time) text += string.Create(CultureInfo.InvariantCulture, $"T{time:HHmmss},{time.Millisecond / 10:00}");
        if (Zone is { } zone)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"{(zone < TimeSpan.Zero ? '-' : '+')}{Math.Abs(zone.Hours):00}");
            if (zone.Minutes != 0) text += Math.Abs(zone.Minutes).ToString("00", CultureInfo.InvariantCulture);
        }

        return text;
    }

    [GeneratedRegex(@"^(?<date>\d{8})?(T(?<time>\d{6})(,(?<hundredths>\d{2}))?((?<sign>[+-])(?<hours>\d{2})(?<minutes>\d{2})?)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

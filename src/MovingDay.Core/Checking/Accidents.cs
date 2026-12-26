using System.Text.RegularExpressions;
using MovingDay.Homes;
using MovingDay.Records;

namespace MovingDay.Checking;

/// <param name="Fact">What is wrong now, by the name that the checker gives it. “Missing” and “Extra” are about whole records.</param>
/// <param name="DoAsync">Does it.</param>
public sealed record Damage(string Fact, Func<INewHome, IVandal, CancellationToken, Task> DoAsync);

/// <param name="WhatIf">The end of the question “What happens if …”.</param>
/// <param name="Story">Where this comes from in real life.</param>
/// <param name="On">What the accident would do to a record. Null when there is nothing in it that could be damaged this way.</param>
public sealed record Accident(string Name, string WhatIf, string Story, Func<StoredRecord, Damage?> On);

/// <summary>What typically goes wrong when an old office moves. All of it looks fine at first sight, and that is the trouble with it.</summary>
public static partial class Accidents
{
    public static IReadOnlyList<Accident> All { get; } =
    [
        new("comma", "a comma is read as a point?", "RM 1,250.00 becomes RM 1.25 when the server expects numbers written the German way.",
            record => Change<decimal>(record, amount => amount >= 1000 ? decimal.Round(amount / 1000, 2) : amount)),
        new("swapped", "day and month are swapped?", "The 3rd of April becomes the 4th of March when the old server wrote its dates the American way.",
            record => Change<DateOnly>(record, day => day.Day <= 12 ? new DateOnly(day.Year, day.Day, day.Month) : day)),
        new("day", "a date slips by a day?", "Midnight in Malaysia is still yesterday in London, and the program thinks that a date is a moment.",
            record => Change<DateOnly>(record, day => day.AddDays(-1))),
        new("zone", "the time zone is forgotten?", "Quarter past nine in the harbour becomes quarter past nine in London, eight hours later.",
            record => Change<DateTimeOffset>(record, moment => new DateTimeOffset(moment.DateTime, TimeSpan.Zero))),
        new("cut", "the end of a text is cut off?", "The new column was too short, and the program shortened the text to make it fit.",
            record => Html(record, body => body.LastIndexOf("<p>", StringComparison.Ordinal) is > 0 and var last && body.EndsWith("</p>", StringComparison.Ordinal) ? body[..last] : body)),
        new("letters", "letters get lost?", "Nguyễn becomes Nguy?n in a column that only knows Western European letters.",
            record => Change<string>(record, text => string.Concat(text.EnumerateRunes().Select(letter => letter.Value < 256 ? letter.ToString() : "?")))),
        new("first-only", "only the first of several names is kept?", "In Notes any field can hold a list. In a table, nobody had thought of that.",
            record => Change<IReadOnlyList<string>>(record, list => list.Count > 1 ? [list[0]] : list)),
        new("file-lost", "a file gets lost?", "The upload had failed, but the record was saved anyway.",
            record => record.Files is [var file, ..] ? new Damage("File 1", (_, vandal, stop) => vandal.ChangeFileAsync(file.Sha256, null, stop)) : null),
        new("file-half", "a file breaks off in the middle?", "The connection was lost during the upload. The name is there, and half of the content.",
            record => record.Files is [{ Size: > 1 } file, ..]
                ? new Damage("File 1", async (home, vandal, stop) => await vandal.ChangeFileAsync(file.Sha256, (await home.FileAsync(file.Sha256, stop).ConfigureAwait(false))?[..(file.Size / 2)].ToArray(), stop).ConfigureAwait(false))
                : null),
        new("same-name", "two files have the same name?", "Both are called PHOTO.BMP, and the second one was written over the first one.",
            record => SameName(record) is var (first, second)
                ? Put($"File {first + 1}", record with { Files = [.. record.Files.Select((file, i) => i == first ? record.Files[second] : file)] })
                : null),
        new("public", "a private record can be read by everybody?", "The permissions were in a field of the record, and nobody had told the program.",
            record => record.Readers.Count > 0 ? Put("Readers", record with { Readers = [] }) : null),
        new("orphan", "an answer loses its letter?", "The answer had moved before the letter, and the table didn't accept the reference.",
            record => record.Columns["AnswerTo"] is null ? null : Put(record, "AnswerTo", null)),
        new("link", "a link leads nowhere?", "Links in Notes point to a server that will be switched off at the end of the year.",
            record => record.Links.Count > 0 ? Put("Links", record with { Links = [], Columns = With(record, "Body", RecordLink().Replace(Body(record), "$1")) }) : null),
        new("crossed-out", "crossed-out text looks valid again?", "Only the plain text was copied, so the old price stands beside the new one.",
            record => Html(record, body => body.Replace("<s>", "", StringComparison.Ordinal).Replace("</s>", "", StringComparison.Ordinal))),
        new("ampersand", "“&” becomes “&amp;”?", "The text was made safe for the web twice.",
            record => Change<string>(record, text => text.Replace("&", "&amp;", StringComparison.Ordinal))),
        new("phone", "a phone number is taken for a number?", "07-555 0142 becomes 75550142, and nobody can call it any more.",
            record => record.Columns.GetValueOrDefault("Phone") is string phone && string.Concat(phone.Where(char.IsAsciiDigit)).TrimStart('0') is { Length: > 0 } digits && digits != phone ? Put(record, "Phone", digits) : null),
        new("author", "nobody knows any more who wrote it?", "The new system writes down who saved a record, and that was the program that moved it.",
            record => Put("CreatedBy", record with { Columns = With(With(record, "CreatedBy", "migration"), "ChangedBy", "migration") })),
        new("zero", "an empty field becomes a zero?", "No fee and a fee of RM 0.00 are not the same: one of them is still to be decided.",
            record => record.Columns.FirstOrDefault(column => column.Key is "Fee" or "Cost" or "LengthInMetres" && column.Value is null).Key is { } empty ? Put(record, empty, 0m) : null),
        new("field", "a field is left out because nobody knew it?", "Somebody had added it to a few old documents, years ago. It is in no description.",
            record => record.OtherFields.Count > 0 ? Put("OtherFields", record with { OtherFields = [] }) : null),
        new("guess", "the program decides by itself?", "The 31st of February becomes the 3rd of March, and nobody is asked or told.",
            record => record.Decisions.Where(decision => decision.Field is not ("Record" or "Body")).Select(decision => Column(decision.Field)).FirstOrDefault() is { } field ? Put(field, record with { Decisions = [] }) : null),
        new("lost", "a record gets lost?", "It was in the middle of being saved when the power went out.",
            record => new Damage("Missing", (_, vandal, stop) => vandal.RemoveAsync(record.Id, stop))),
        new("twice", "a record is moved twice?", "The answer of the database got lost, so the program sent the record again.",
            record => new Damage("Extra", (_, vandal, stop) => vandal.ChangeAsync(record with { Id = Another(record.Id) }, stop))),
    ];

    public static Accident Named(string name) => All.Single(accident => accident.Name == name);

    /// <summary>Changes every column with a value of this type in which the accident makes a difference.</summary>
    static Damage? Change<T>(StoredRecord record, Func<T, T> accident)
        where T : notnull
    {
        var columns = record.Columns.Where(column => column.Key != "Body" && column.Value is T value && !accident(value).Equals(value)).Select(column => column.Key).ToList();
        if (columns.Count == 0) return null;
        return Put(columns[0], record with { Columns = columns.Aggregate(record.Columns, (all, column) => With(all, column, accident((T)all[column]!))) });
    }

    static Damage? Html(StoredRecord record, Func<string, string> accident) => accident(Body(record)) is var body && body != Body(record) ? Put(record, "Body", body) : null;

    static string Body(StoredRecord record) => (string)record.Columns["Body"]!;

    static Damage Put(StoredRecord record, string column, object? value) => Put(column, record with { Columns = With(record, column, value) });

    static Damage Put(string fact, StoredRecord damaged) => new(fact, (_, vandal, stop) => vandal.ChangeAsync(damaged, stop));

    static Dictionary<string, object?> With(StoredRecord record, string column, object? value) => With(record.Columns, column, value);

    static Dictionary<string, object?> With(IReadOnlyDictionary<string, object?> columns, string column, object? value) => new Dictionary<string, object?>(columns) { [column] = value };

    /// <summary>Two files of a record that share a name, but not their content.</summary>
    static (int First, int Second)? SameName(StoredRecord record)
    {
        for (var second = 1; second < record.Files.Count; second++)
            for (var first = 0; first < second; first++)
                if (record.Files[first].Name == record.Files[second].Name && record.Files[first].Sha256 != record.Files[second].Sha256) return (first, second);
        return null;
    }

    /// <summary>The column that shows what was decided about a field of the old document.</summary>
    static string Column(string field) => field switch
    {
        "DateFrom" => "StartsOn",
        "DateTo" => "EndsOn",
        "DateDue" => "DueOn",
        "DateDone" => "DoneAt",
        "DateSent" => "SentOn",
        "BoatLength" => "LengthInMetres",
        "Urgent" => "IsUrgent",
        "ComplaintFrom" => "From",
        "SendTo" => "Recipient",
        "DocNo" => "Number",
        "Subject" => "Title",
        "DocAuthor" => "CreatedBy",
        "Version" => "ReplacedBy",
        "Form" => "Kind",
        _ => field,
    };

    static Guid Another(Guid id)
    {
        var bytes = id.ToByteArray();
        bytes[^1] ^= 0xFF;
        return new Guid(bytes);
    }

    [GeneratedRegex("""<a href="record:[^"]*">(.*?)</a>""")]
    private static partial Regex RecordLink();
}

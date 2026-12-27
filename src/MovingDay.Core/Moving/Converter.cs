using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using MovingDay.Notes;
using MovingDay.Records;

namespace MovingDay.Moving;

/// <param name="Record">Null as long as a question is open.</param>
/// <param name="Questions">What a person has to decide before the record can move.</param>
/// <param name="Contents">What is in the files of the record, by hash.</param>
public sealed record Conversion(OfficeRecord? Record, IReadOnlyList<Question> Questions, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Contents);

/// <summary>
/// Turns a document of Notes into a record of the new database. It never guesses and never leaves something out without a word: what it
/// can't place becomes a question, or is kept as it was (<see cref="OfficeRecord.OtherFields"/>).
/// </summary>
/// <param name="otherVersions">Documents that are another version of a record, each with the ID of that record.</param>
public sealed class Converter(IEnumerable<Answer>? answers = null, IReadOnlyDictionary<Guid, Guid>? otherVersions = null)
{
    static readonly HashSet<string> Forms = ["Berth Permit", "Permit", "Repair Order", "Complaint", "Incident Report", "Letter", "Reply"];

    readonly ILookup<(Guid, string, string), Answer> answers = (answers ?? []).ToLookup(answer => (answer.Record, answer.Field, answer.OldText));
    readonly IReadOnlyDictionary<Guid, Guid> otherVersions = otherVersions ?? new Dictionary<Guid, Guid>();
    readonly HashSet<Guid> haveOtherVersions = [.. otherVersions?.Values ?? []];

    public Conversion Convert(NotesDocument document)
    {
        var old = new Fields(document, answers);
        var replacedBy = ReplacedBy(document, old);
        if (document.IsTruncated) old.Agreed(document.Id, "Record", "", Why.CutInTheOldDatabase);

        var form = Forms.Contains(document.Form) ? document.Form : old.Asked(document.Id, "Form", document.Form, Why.UnknownForm, Forms.Contains);
        OfficeRecord record = form switch
        {
            "Berth Permit" or "Permit" => new BerthPermit // the form had a shorter name until 2004
            {
                Boat = old.Text("Boat"),
                Owner = old.Text("Owner"),
                Berth = old.Text("Berth"),
                LengthInMetres = old.Amount("BoatLength"),
                StartsOn = old.Date("DateFrom"),
                EndsOn = old.Date("DateTo"),
                Fee = old.Amount("Fee"),
                Status = old.Text("Status"),
                ApprovedBy = old.Person("ApprovedBy"),
            },
            "Repair Order" => new RepairOrder
            {
                Place = old.Text("Place"),
                Supplier = old.Text("Supplier"),
                Cost = old.Amount("Cost"),
                IsUrgent = old.YesNo("Urgent"),
                DueOn = old.Date("DateDue"),
                DoneAt = old.Moment("DateDone"),
                Crew = old.People("Crew"),
            },
            "Complaint" => new Complaint { From = old.Text("ComplaintFrom"), Phone = old.Text("Phone"), Topics = old.Texts("Topics") },
            "Incident Report" => new Incident
            {
                HappenedAt = old.Moment("HappenedAt"),
                Place = old.Text("Place"),
                Injured = old.Number("Injured"),
                Witnesses = old.Texts("Witnesses"),
            },
            "Letter" => new Letter { Recipient = old.Text("SendTo"), SentOn = old.Date("DateSent") },
            _ => new Reply(),
        };

        record.Id = document.Id;
        record.Version = document.Version;
        record.Number = old.Text("DocNo");
        record.Title = old.Text("Subject");
        record.CreatedAt = document.Created.Instant ?? default;
        record.CreatedBy = old.Person("DocAuthor") ?? Name(document.ChangedBy.FirstOrDefault()) ?? "";
        record.ChangedAt = document.Changed.Instant ?? default;
        record.ChangedBy = Name(document.ChangedBy.LastOrDefault()) ?? "";
        record.AnswerTo = document.IsConflict ? null : document.Parent;
        record.ReplacedBy = replacedBy;
        record.Readers = [.. document.Readers.Select(reader => PersonName.Of(reader).Full)];

        var contents = new Dictionary<string, ReadOnlyMemory<byte>>();
        foreach (var file in document.Files.Where(file => !file.IsReadable)) old.Agreed(document.Id, $"File {file.StoredAs}", file.Name, Why.UnreadableFile);
        foreach (var file in document.Files.Where(file => file.IsReadable))
        {
            var hash = System.Convert.ToHexStringLower(SHA256.HashData(file.Bytes.Span));
            contents[hash] = file.Bytes;
            record.Files.Add(new RecordFile(file.Name, file.Bytes.Length, hash));
        }

        if (old.RichText("Body") is { } body)
        {
            var text = RichText.Convert(body, document.Files);
            foreach (var unknown in text.Unknown) old.Agreed(document.Id, "Body", unknown, Why.UnknownContent);
            record.Body = text.Html;
            record.Links = [.. text.Links];
        }

        record.OtherFields = old.Rest();

        // There is a column for the first one who saved the record, and one for the last. If there were others, all of them are kept.
        if (document.ChangedBy.Any(person => Name(person) != record.CreatedBy && Name(person) != record.ChangedBy)) record.OtherFields.Add(new OtherField("$UpdatedBy", string.Join("; ", document.ChangedBy)));
        record.Decisions = old.Decisions;
        return new Conversion(old.Questions.Count == 0 ? record : null, old.Questions, contents);
    }

    /// <summary>Two people saved the same record at the same time. Both versions move, but somebody has to say which one counts.</summary>
    Guid? ReplacedBy(NotesDocument document, Fields old)
    {
        var record = otherVersions.TryGetValue(document.Id, out var original) ? original : document.Id;
        if (record == document.Id && !haveOtherVersions.Contains(document.Id)) return null;
        return old.Asked(record, "Version", "", Why.TwoVersions, text => Guid.TryParse(text, out var one) && (one == record || otherVersions.GetValueOrDefault(one) == record)) is { } counts && Guid.Parse(counts) != document.Id
            ? Guid.Parse(counts)
            : null;
    }

    [return: NotNullIfNotNull(nameof(text))]
    static string? Name(string? text) => text is null ? null : PersonName.Of(text).Full;

    /// <summary>Reads the fields of a document, whatever type they had in the year it was written, and remembers which ones were used.</summary>
    sealed class Fields(NotesDocument document, ILookup<(Guid, string, string), Answer> answers)
    {
        readonly HashSet<NotesItem> used = new(ReferenceEqualityComparer.Instance);

        public List<Question> Questions { get; } = [];

        public List<Decision> Decisions { get; } = [];

        public string? Text(string name) => Single(name, Why.MoreThanOneValue, item => item.Shown, text => text);

        public string? Person(string name) => Name(Text(name));

        public decimal? Amount(string name) => Single(name, Why.UnclearAmount, item => item.Numbers is [var number] ? number : Words(item, OldWords.Money), OldWords.Money);

        public int? Number(string name) => (int?)Single(name, Why.UnclearAmount, item => Whole(item.Numbers is [var number] ? number : Words(item, OldWords.Money)), text => Whole(OldWords.Money(text)));

        public DateOnly? Date(string name) => Single(name, Why.UnclearDate, item => item.Times is [var time] ? time.Date : Words(item, OldWords.Date), OldWords.Date);

        public DateTimeOffset? Moment(string name) => Single(name, Why.UnclearDate, item => item.Times is [var time] ? time.Instant : null, Instant);

        public bool YesNo(string name) => Single(name, Why.UnclearYesNo, item => Words(item, OldWords.YesNo), OldWords.YesNo) ?? false;

        public List<string> Texts(string name) => [.. (Take(name)?.Texts ?? []).Where(text => text.Length > 0)];

        public List<string> People(string name) => [.. Texts(name).Select(person => Name(person))];

        public System.Xml.Linq.XElement? RichText(string name) => document.Item(name) is { RichText: { } text } item && used.Add(item) ? text : null;

        /// <summary>
        /// The fields that nobody has used, also a second one with the same name. Those with a $ belong to Notes itself, except for the ones
        /// that say who may read the document.
        /// </summary>
        public List<OtherField> Rest()
        {
            var rest = document.Items.Where(item => !used.Contains(item) && (item.IsReaders ? !IsPlain(item) : !item.Name.StartsWith('$'))).ToList();
            foreach (var item in rest.Where(item => !IsPlain(item))) Agreed(document.Id, item.Name, item.RichText?.Value.Trim() ?? item.Unknown!, Why.UnknownContent);
            return [.. rest.Where(item => IsPlain(item) && item.Shown.Length > 0).Select(item => new OtherField(item.Name, item.Shown))];
        }

        /// <summary>
        /// The last answer to a question, or null as long as there is none that makes sense. If the office has changed the words by now, it
        /// has to be asked again.
        /// </summary>
        public string? Asked(Guid record, string field, string oldText, Why why, Func<string, bool> makesSense)
        {
            if (answers[(record, field, oldText)].LastOrDefault() is { } answer && makesSense(answer.Text))
            {
                Decisions.Add(new Decision(field, oldText, answer.Text, Name(answer.By), answer.At));
                return answer.Text;
            }

            Questions.Add(new Question(record, field, oldText, why));
            return null;
        }

        /// <summary>Somebody has to agree, with whatever words.</summary>
        public void Agreed(Guid record, string field, string oldText, Why why) => Asked(record, field, oldText, why, _ => true);

        /// <summary>The one value of a field. If it can't be read, or if there are more of them, a person is asked.</summary>
        T? Single<T>(string name, Why why, Func<NotesItem, T?> value, Func<string, T?> words)
        {
            if (Take(name) is not { Count: > 0 } item) return default;
            if (item.Count == 1 && value(item) is { } found) return found;
            var answer = Asked(document.Id, name, item.Shown, item.Count > 1 ? Why.MoreThanOneValue : why, text => text.Length == 0 || words(text) is not null);
            return answer is { Length: > 0 } ? words(answer) : default;
        }

        NotesItem? Take(string name) => document.Item(name) is { } item && IsPlain(item) && used.Add(item) ? item : null;

        /// <summary>The field holds texts, numbers or dates, and nothing else.</summary>
        static bool IsPlain(NotesItem item) => item.RichText is null && item.Unknown is null;

        static T? Words<T>(NotesItem item, Func<string, T?> words) => item.Texts is [var text] ? words(text) : default;

        static decimal? Whole(decimal? number) => number is { } value && decimal.IsInteger(value) ? value : null;

        static DateTimeOffset? Instant(string text)
        {
            try
            {
                return NotesTime.Parse(text).Instant;
            }
            catch (FormatException)
            {
                return DateTimeOffset.TryParseExact(text, "yyyy-MM-ddTHH:mmzzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment) ? moment : null;
            }
        }
    }
}

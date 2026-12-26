using System.Security.Cryptography;
using MovingDay.Notes;
using MovingDay.Records;

namespace MovingDay.Moving;

/// <param name="Record">Null as long as a question is open.</param>
/// <param name="Questions">What a person has to decide before the record can move.</param>
/// <param name="Contents">What is in the files of the record, by hash.</param>
public sealed record Conversion(OfficeRecord? Record, IReadOnlyList<Question> Questions, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Contents);

/// <summary>Something in an old document that can't be moved without guessing.</summary>
public sealed record Question(string Field, string OldText);

/// <summary>Turns a document of Notes into a record of the new database.</summary>
public sealed class Converter
{
    public Conversion Convert(NotesDocument document)
    {
        var old = new Fields(document);
        OfficeRecord record = document.Form switch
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
                Injured = (int?)old.Amount("Injured"),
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
        record.AnswerTo = document.Parent;
        record.Readers = [.. document.Readers.Select(reader => PersonName.Of(reader).Full)];

        var contents = new Dictionary<string, ReadOnlyMemory<byte>>();
        foreach (var file in document.Files)
        {
            var hash = System.Convert.ToHexStringLower(SHA256.HashData(file.Bytes.Span));
            contents[hash] = file.Bytes;
            record.Files.Add(new RecordFile(file.Name, file.Bytes.Length, hash));
        }

        if (document.RichText("Body") is { } body)
        {
            var text = RichText.Convert(body, document.Files);
            record.Body = text.Html;
            record.Links = [.. text.Links];
        }

        return new Conversion(record, [], contents);
    }

    static string? Name(string? text) => text is null ? null : PersonName.Of(text).Full;

    /// <summary>Reads the fields of a document, whatever type they had in the year it was written.</summary>
    sealed class Fields(NotesDocument document)
    {
        public string? Text(string name) => document.Text(name);

        public List<string> Texts(string name) => [.. document.Texts(name).Where(text => text.Length > 0)];

        public decimal? Amount(string name) =>
            document.Numbers(name) is [var number, ..] ? number : document.Text(name) is { } text ? OldWords.Money(text) : null;

        public DateOnly? Date(string name) =>
            document.Times(name) is [var time, ..] ? time.Date : document.Text(name) is { } text ? OldWords.Date(text) : null;

        public DateTimeOffset? Moment(string name) => document.Times(name) is [var time, ..] ? time.Instant : null;

        public bool YesNo(string name) => document.Text(name) is { } text && OldWords.YesNo(text) == true;

        public string? Person(string name) => Name(document.Text(name));

        public List<string> People(string name) => [.. Texts(name).Select(person => PersonName.Of(person).Full)];
    }
}

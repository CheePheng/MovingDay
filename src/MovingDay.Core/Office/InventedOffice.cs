using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Notes;

namespace MovingDay.Office;

/// <param name="Meaning">What the office had meant, by column of the new home. The mover and the checker never get to see it.</param>
/// <param name="VersionOf">The record that this one is another version of.</param>
public sealed record InventedRecord(NotesDocument Document, IReadOnlyDictionary<string, object?> Meaning, Guid? VersionOf = null);

/// <summary>
/// The harbour office of Port Otter, a small harbour that doesn't exist, in Malaysia. It has kept its records in Notes since 1998, and the
/// old server will be switched off at the end of the year. Everybody and everything in it is invented.
/// </summary>
public sealed class InventedOffice
{
    readonly ulong seed;

    internal InventedOffice(ulong seed, IReadOnlyList<InventedRecord> records, IReadOnlyList<Answer> answers, IReadOnlyList<Guid> stars) =>
        (this.seed, Records, Answers, Stars) = (seed, records, answers, stars);

    /// <summary>In the order in which they were written.</summary>
    public IReadOnlyList<InventedRecord> Records { get; }

    /// <summary>What Rosa Lindqvist, the harbour master, says to every question that the move will raise.</summary>
    public IReadOnlyList<Answer> Answers { get; }

    /// <summary>Records that are worth a look, the best one first.</summary>
    public IReadOnlyList<Guid> Stars { get; }

    /// <summary>The office that visitors move in the browser: 312 records, and four questions for them.</summary>
    public static InventedOffice Small() => OfficeMaker.Make(312, seed: 1998, trouble: false);

    /// <summary>As many records as you like, with trouble in about one of a hundred.</summary>
    public static InventedOffice Big(int records, int seed) => OfficeMaker.Make(records, (ulong)seed, trouble: true);

    /// <summary>What the old server hands over: its own list of all documents, and the documents in boxes.</summary>
    public OldOffice Export(int recordsInABox = 2000) => new(
        [.. Records.Select(record => new ListedRecord(record.Document.Id, record.Document.Version, record.Document.Form, record.Document.Files.Count, record.VersionOf))],
        [.. Records.Chunk(recordsInABox).Select((records, i) => new Box($"records-{i + 1:00}.dxl", () => Pack(records)))]);

    /// <summary>The same, after Rosa has decided everything.</summary>
    public OldOffice Answered(int recordsInABox = 2000) => Export(recordsInABox) with { Answers = Answers };

    /// <summary>The same office a few days later. It kept working while the first records moved.</summary>
    public InventedOffice Later(int changed, int added) => OfficeMaker.Later(this, seed, changed, added);

    static MemoryStream Pack(InventedRecord[] records)
    {
        var box = new MemoryStream();
        DxlWriter.Write(records.Select(record => record.Document), box);
        box.Position = 0;
        return box;
    }
}

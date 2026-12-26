using System.Runtime.CompilerServices;
using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Homes;

/// <summary>A new home that lives in memory: for the browser, where there is no SQL Server, and for tests.</summary>
public sealed class MemoryHome : INewHome
{
    readonly Lock door = new();
    readonly Dictionary<Guid, PackingLine> packing = [];
    readonly Dictionary<Guid, StoredRecord> records = [];
    readonly Dictionary<string, byte[]> files = [];

    public Task ListAsync(IReadOnlyCollection<ListedRecord> records, CancellationToken stop)
    {
        lock (door)
        {
            foreach (var listed in records)
                if (!packing.TryGetValue(listed.Id, out var line) || line.Version < listed.Version)
                    packing[listed.Id] = new PackingLine(listed.Id, listed.Version, listed.Form, listed.Files, PackingState.Waiting, []);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<Guid, PackingLine>> PackingListAsync(CancellationToken stop)
    {
        lock (door) return Task.FromResult<IReadOnlyDictionary<Guid, PackingLine>>(new Dictionary<Guid, PackingLine>(packing));
    }

    public Task StoreAsync(string sha256, ReadOnlyMemory<byte> content, CancellationToken stop)
    {
        lock (door) files.TryAdd(sha256, content.ToArray());
        return Task.CompletedTask;
    }

    public Task<bool> SaveAsync(OfficeRecord record, CancellationToken stop)
    {
        lock (door)
        {
            if (!packing.TryGetValue(record.Id, out var line) || line.State == PackingState.Moved || record.Version < line.Version) return Task.FromResult(false);
            records[record.Id] = Stored(record);
            packing[record.Id] = line with { Version = record.Version, State = PackingState.Moved, Questions = [] };
            return Task.FromResult(true);
        }
    }

    public Task HoldAsync(Guid record, int version, IReadOnlyList<Question> questions, CancellationToken stop)
    {
        lock (door)
        {
            if (packing.TryGetValue(record, out var line) && line.State != PackingState.Moved && version >= line.Version)
                packing[record] = line with { State = PackingState.Held, Questions = [.. questions] };
        }

        return Task.CompletedTask;
    }

    public Task MoveAgainAsync(IReadOnlyCollection<Guid> records, CancellationToken stop)
    {
        lock (door)
        {
            foreach (var id in records)
                if (packing.TryGetValue(id, out var line)) packing[id] = line with { State = PackingState.Waiting };
        }

        return Task.CompletedTask;
    }

    public Task<StoredRecord?> FindAsync(Guid record, CancellationToken stop)
    {
        lock (door) return Task.FromResult(records.GetValueOrDefault(record));
    }

    public async IAsyncEnumerable<StoredRecord> AllAsync([EnumeratorCancellation] CancellationToken stop)
    {
        StoredRecord[] all;
        lock (door) all = [.. records.Values];
        foreach (var record in all) yield return record;
        await Task.CompletedTask;
    }

    public Task<ReadOnlyMemory<byte>?> FileAsync(string sha256, CancellationToken stop)
    {
        // Without the type on both sides, null becomes an empty array, and a missing file looks like an empty one.
        lock (door) return Task.FromResult(files.TryGetValue(sha256, out var content) ? new ReadOnlyMemory<byte>(content) : (ReadOnlyMemory<byte>?)null);
    }

    /// <summary>Changes a record behind the back of the mover, as somebody with access to the database could.</summary>
    public void Overwrite(StoredRecord record)
    {
        lock (door) records[record.Id] = record;
    }

    /// <summary>Removes a record behind the back of the mover.</summary>
    public void Remove(Guid record)
    {
        lock (door) records.Remove(record);
    }

    /// <summary>Changes what is in a file behind the back of the mover, or loses it.</summary>
    public void OverwriteFile(string sha256, byte[]? content)
    {
        lock (door)
        {
            if (content is null) files.Remove(sha256);
            else files[sha256] = content;
        }
    }

    static StoredRecord Stored(OfficeRecord record)
    {
        var columns = new Dictionary<string, object?>
        {
            ["Version"] = record.Version,
            ["Number"] = record.Number,
            ["Title"] = record.Title,
            ["Body"] = record.Body,
            ["CreatedAt"] = record.CreatedAt,
            ["CreatedBy"] = record.CreatedBy,
            ["ChangedAt"] = record.ChangedAt,
            ["ChangedBy"] = record.ChangedBy,
            ["AnswerTo"] = record.AnswerTo,
            ["ReplacedBy"] = record.ReplacedBy,
        };

        foreach (var (name, value) in Own(record)) columns[name] = value;
        return new StoredRecord(record.Id, record.GetType().Name, columns, [.. record.Files], [.. record.Readers], [.. record.Links], [.. record.Decisions], [.. record.OtherFields]);
    }

    /// <summary>The columns that only this kind of record has.</summary>
    static (string, object?)[] Own(OfficeRecord record) => record switch
    {
        BerthPermit permit =>
        [
            ("Boat", permit.Boat), ("Owner", permit.Owner), ("Berth", permit.Berth), ("LengthInMetres", permit.LengthInMetres), ("StartsOn", permit.StartsOn),
            ("EndsOn", permit.EndsOn), ("Fee", permit.Fee), ("Status", permit.Status), ("ApprovedBy", permit.ApprovedBy),
        ],
        RepairOrder repair =>
        [
            ("Place", repair.Place), ("Supplier", repair.Supplier), ("Cost", repair.Cost), ("IsUrgent", repair.IsUrgent), ("DueOn", repair.DueOn),
            ("DoneAt", repair.DoneAt), ("Crew", repair.Crew.ToArray()),
        ],
        Complaint complaint => [("From", complaint.From), ("Phone", complaint.Phone), ("Topics", complaint.Topics.ToArray())],
        Incident incident => [("HappenedAt", incident.HappenedAt), ("Place", incident.Place), ("Injured", incident.Injured), ("Witnesses", incident.Witnesses.ToArray())],
        Letter letter => [("Recipient", letter.Recipient), ("SentOn", letter.SentOn)],
        _ => [],
    };
}

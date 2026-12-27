using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Homes;

/// <summary>
/// The new home of the records: a database, a store for files, and the packing list. Every call can be made again without harm, because
/// nobody knows whether a call that got no answer did its work.
/// </summary>
/// <exception cref="NotReachableException">Every method throws it when the new home doesn't answer.</exception>
public interface INewHome
{
    /// <summary>Puts records on the packing list. One that has moved already waits again if the old office has a newer version by now.</summary>
    Task ListAsync(IReadOnlyCollection<ListedRecord> records, CancellationToken stop);

    Task<IReadOnlyDictionary<Guid, PackingLine>> PackingListAsync(CancellationToken stop);

    /// <summary>How many records there are in each state. A home that can count without handing out its whole list does it in its own way.</summary>
    async Task<IReadOnlyDictionary<PackingState, int>> CountAsync(CancellationToken stop) =>
        (await PackingListAsync(stop).ConfigureAwait(false)).Values.CountBy(line => line.State).ToDictionary();

    /// <summary>Stores what is in a file, under its hash. It is written even if it is there already, so storing it again also repairs it.</summary>
    Task StoreAsync(string sha256, ReadOnlyMemory<byte> content, CancellationToken stop);

    /// <summary>Saves a record with everything that belongs to it and ticks it off on the packing list: all of it, or nothing.</summary>
    /// <returns>False when this version has moved already, or a newer one is expected.</returns>
    /// <exception cref="RefusedException">This record doesn't fit into the tables.</exception>
    Task<bool> SaveAsync(OfficeRecord record, CancellationToken stop);

    /// <summary>Puts a record aside until somebody has answered its questions.</summary>
    Task HoldAsync(Guid record, int version, IReadOnlyList<Question> questions, CancellationToken stop);

    /// <summary>Lets records that have moved wait again, because their copies are damaged.</summary>
    Task MoveAgainAsync(IReadOnlyCollection<Guid> records, CancellationToken stop);

    /// <summary>The record as it stands in the tables, or null.</summary>
    Task<StoredRecord?> FindAsync(Guid record, CancellationToken stop);

    /// <summary>All records as they stand in the tables, in any order.</summary>
    IAsyncEnumerable<StoredRecord> AllAsync(CancellationToken stop);

    /// <summary>What is in a file, or null when it isn't there.</summary>
    Task<ReadOnlyMemory<byte>?> FileAsync(string sha256, CancellationToken stop);
}

/// <summary>The new home doesn't answer. Whether it did what it was asked, nobody knows.</summary>
public sealed class NotReachableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The new home doesn't take this one record, however often it is asked. The others have nothing to do with it.</summary>
/// <param name="error">Only the number of the error, because the server's own words may quote the record.</param>
public sealed class RefusedException(int error) : Exception($"error {error}");

/// <summary>A line of the old server's own list of all its documents.</summary>
/// <param name="Files">How many files the document has.</param>
/// <param name="VersionOf">The record that this one is another version of, because two people saved it at the same time.</param>
public sealed record ListedRecord(Guid Id, int Version, string Form, int Files, Guid? VersionOf = null);

public enum PackingState
{
    Waiting,
    Moved,
    Held,
}

/// <summary>A line of the packing list. There is one for every record, from before the first one moves until after the last one has.</summary>
public sealed record PackingLine(Guid Id, int Version, string Form, int Files, PackingState State, IReadOnlyList<Question> Questions);

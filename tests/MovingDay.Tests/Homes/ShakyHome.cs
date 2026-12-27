using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Tests.Homes;

/// <summary>The program was killed. Nothing in the mover may catch this, just as nothing runs after a real power cut.</summary>
sealed class PowerCutException : Exception;

/// <summary>A new home for tests. Before and after every call that changes something, the test may let something go wrong.</summary>
/// <param name="listed">Hears which lines are sent for the packing list.</param>
/// <param name="refused">A record that it doesn't take, because one of its texts is too long for the table.</param>
sealed class ShakyHome(INewHome home, Func<string, Task> around, Action<IReadOnlyCollection<ListedRecord>>? listed = null, Guid? refused = null) : INewHome
{
    public Task ListAsync(IReadOnlyCollection<ListedRecord> records, CancellationToken stop) => Around("list", async () =>
    {
        listed?.Invoke(records);
        await home.ListAsync(records, stop);
        return true;
    });

    public Task StoreAsync(string sha256, ReadOnlyMemory<byte> content, CancellationToken stop) => Around("store", async () => { await home.StoreAsync(sha256, content, stop); return true; });

    public Task<bool> SaveAsync(OfficeRecord record, CancellationToken stop) => Around("save", () => record.Id == refused ? throw new RefusedException(2628) : home.SaveAsync(record, stop));

    public Task HoldAsync(Guid record, int version, IReadOnlyList<Question> questions, CancellationToken stop) => Around("hold", async () => { await home.HoldAsync(record, version, questions, stop); return true; });

    public Task MoveAgainAsync(IReadOnlyCollection<Guid> records, CancellationToken stop) => home.MoveAgainAsync(records, stop);

    public Task<IReadOnlyDictionary<Guid, PackingLine>> PackingListAsync(CancellationToken stop) => Around("read", () => home.PackingListAsync(stop));

    public Task<IReadOnlyDictionary<PackingState, int>> CountAsync(CancellationToken stop) => Around("count", () => home.CountAsync(stop));

    public Task<StoredRecord?> FindAsync(Guid record, CancellationToken stop) => home.FindAsync(record, stop);

    public IAsyncEnumerable<StoredRecord> AllAsync(CancellationToken stop) => home.AllAsync(stop);

    public Task<ReadOnlyMemory<byte>?> FileAsync(string sha256, CancellationToken stop) => home.FileAsync(sha256, stop);

    async Task<T> Around<T>(string call, Func<Task<T>> work)
    {
        await around($"before {call}");
        var result = await work();
        await around($"after {call}");
        return result;
    }
}

using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Page.Story;

/// <summary>A new home with a little pause before everything that changes it, so that people can watch. The plug can be pulled during each of them.</summary>
sealed class SlowHome(INewHome home, Func<CancellationToken, Task> pause) : INewHome
{
    public async Task StoreAsync(string sha256, ReadOnlyMemory<byte> content, CancellationToken stop)
    {
        await pause(stop);
        await home.StoreAsync(sha256, content, stop);
    }

    public async Task<bool> SaveAsync(OfficeRecord record, CancellationToken stop)
    {
        await pause(stop);
        return await home.SaveAsync(record, stop);
    }

    public async Task HoldAsync(Guid record, int version, IReadOnlyList<Question> questions, CancellationToken stop)
    {
        await pause(stop);
        await home.HoldAsync(record, version, questions, stop);
    }

    public Task ListAsync(IReadOnlyCollection<ListedRecord> records, CancellationToken stop) => home.ListAsync(records, stop);
    public Task<IReadOnlyDictionary<Guid, PackingLine>> PackingListAsync(CancellationToken stop) => home.PackingListAsync(stop);
    public Task MoveAgainAsync(IReadOnlyCollection<Guid> records, CancellationToken stop) => home.MoveAgainAsync(records, stop);
    public Task<StoredRecord?> FindAsync(Guid record, CancellationToken stop) => home.FindAsync(record, stop);
    public IAsyncEnumerable<StoredRecord> AllAsync(CancellationToken stop) => home.AllAsync(stop);
    public Task<ReadOnlyMemory<byte>?> FileAsync(string sha256, CancellationToken stop) => home.FileAsync(sha256, stop);
}

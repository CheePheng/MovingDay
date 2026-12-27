using System.Diagnostics;
using Microsoft.Extensions.Logging;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Runner;

/// <summary>Stands between the mover and the new home, and writes down how long every call took and which ones got no answer.</summary>
sealed partial class WatchedHome(INewHome home, RunnerMetrics metrics, ILogger log) : INewHome
{
    public Task ListAsync(IReadOnlyCollection<ListedRecord> records, CancellationToken stop) => WatchAsync("list", async () => { await home.ListAsync(records, stop).ConfigureAwait(false); return true; });

    public async Task<IReadOnlyDictionary<Guid, PackingLine>> PackingListAsync(CancellationToken stop)
    {
        var packing = await WatchAsync("packing list", () => home.PackingListAsync(stop)).ConfigureAwait(false);
        metrics.PackingList(packing.Values.CountBy(line => line.State).ToDictionary());
        return packing;
    }

    public Task<IReadOnlyDictionary<PackingState, int>> CountAsync(CancellationToken stop) => home.CountAsync(stop);

    public Task StoreAsync(string sha256, ReadOnlyMemory<byte> content, CancellationToken stop) => WatchAsync("store", async () => { await home.StoreAsync(sha256, content, stop).ConfigureAwait(false); return true; });

    public Task<bool> SaveAsync(OfficeRecord record, CancellationToken stop) => WatchAsync("save", () => home.SaveAsync(record, stop));

    public Task HoldAsync(Guid record, int version, IReadOnlyList<Question> questions, CancellationToken stop) => WatchAsync("hold", async () => { await home.HoldAsync(record, version, questions, stop).ConfigureAwait(false); return true; });

    public Task MoveAgainAsync(IReadOnlyCollection<Guid> records, CancellationToken stop) => home.MoveAgainAsync(records, stop);

    public Task<StoredRecord?> FindAsync(Guid record, CancellationToken stop) => home.FindAsync(record, stop);

    public IAsyncEnumerable<StoredRecord> AllAsync(CancellationToken stop) => home.AllAsync(stop);

    public Task<ReadOnlyMemory<byte>?> FileAsync(string sha256, CancellationToken stop) => home.FileAsync(sha256, stop);

    async Task<T> WatchAsync<T>(string call, Func<Task<T>> work)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            var answer = await work().ConfigureAwait(false);
            metrics.Call(call, answered: true, Stopwatch.GetElapsedTime(start));
            return answer;
        }
        catch (NotReachableException error)
        {
            metrics.Call(call, answered: false, Stopwatch.GetElapsedTime(start));
            NoAnswer(call, error.Message);
            throw;
        }
    }

    [LoggerMessage(LogLevel.Warning, "No answer to “{Call}”: {Reason}")]
    partial void NoAnswer(string call, string reason);
}

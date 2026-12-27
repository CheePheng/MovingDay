using MovingDay.Homes;
using MovingDay.Moving;
using Prometheus;

namespace MovingDay.Runner;

/// <summary>The numbers that Prometheus comes to fetch.</summary>
public sealed class RunnerMetrics
{
    /// <summary>Prometheus gives up after five seconds, and would then get no numbers at all.</summary>
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    readonly CollectorRegistry registry = Metrics.NewCustomRegistry();
    readonly Counter records;
    readonly Counter files;
    readonly Gauge packingList;
    readonly Histogram calls;

    /// <summary>How many records are on the list that this mover has brought, until all of them are on the packing list. Then it is 0.</summary>
    volatile int expected;

    /// <summary>Whether this mover has seen the packing list, so that it knows how much of its list has moved already.</summary>
    volatile bool hasSeen;

    /// <param name="home">Its packing list is counted anew each time somebody fetches the numbers.</param>
    public RunnerMetrics(INewHome home)
    {
        DotNetStats.Register(registry);
        var make = Metrics.WithCustomRegistry(registry);
        records = make.CreateCounter("movingday_records_total", "Records that this mover has dealt with.", "result");
        files = make.CreateCounter("movingday_files_total", "Files that this mover has stored.");
        packingList = make.CreateGauge("movingday_packing_list", "Records on the packing list. The mover asks the new home each time, and if it gets no answer, it tells what it has seen last.", "state");
        calls = make.CreateHistogram("movingday_call_seconds", "How long the new home took to answer.", ["call", "outcome"], new HistogramConfiguration { Buckets = Histogram.ExponentialBuckets(0.001, 2, 15) });

        // A number that is only there after the first time can't be seen to rise.
        foreach (var step in new[] { MoverStep.Moved, MoverStep.AlreadyThere, MoverStep.Held }) records.WithLabels(Name(step));

        // What a mover has counted itself dies with it. The packing list doesn't, so this is the number that the alarm trusts.
        registry.AddBeforeCollectCallback(stop => LookAtAsync(home, stop));
    }

    public static string Name(MoverStep step) => step switch
    {
        MoverStep.FileStored => "file stored",
        MoverStep.Moved => "moved",
        MoverStep.AlreadyThere => "already there",
        MoverStep.Held => "held",
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, null),
    };

    public void Count(MoverStep step)
    {
        if (step == MoverStep.FileStored) files.Inc();
        else records.WithLabels(Name(step)).Inc();
    }

    /// <summary>Says what this mover is about to do. If it never gets an answer, all of that still waits, as far as anybody knows.</summary>
    public void Expect(int count) => (expected, hasSeen) = (count, false);

    public void Call(string call, bool answered, TimeSpan time)
    {
        calls.WithLabels(call, answered ? "answer" : "no answer").Observe(time.TotalSeconds);
        if (!answered && !hasSeen) Set(PackingState.Waiting, expected);
    }

    /// <summary>What somebody has seen on the packing list just now. What this mover has brought and what isn't on it yet waits, too.</summary>
    public void PackingList(IReadOnlyDictionary<PackingState, int> count)
    {
        var notListed = Math.Max(0, expected - count.Values.Sum());
        if (notListed == 0) expected = 0;
        hasSeen = true;
        foreach (var state in Enum.GetValues<PackingState>()) Set(state, count.GetValueOrDefault(state) + (state == PackingState.Waiting ? notListed : 0));
    }

    async Task LookAtAsync(INewHome home, CancellationToken stop)
    {
        using var soon = CancellationTokenSource.CreateLinkedTokenSource(stop);
        soon.CancelAfter(Patience);
        try
        {
            PackingList(await Task.Run(() => home.CountAsync(soon.Token), soon.Token).WaitAsync(soon.Token).ConfigureAwait(false));
        }
        catch (Exception error) when (error is NotReachableException or OperationCanceledException)
        {
            // The last known numbers stay. They don't change any more, and that is what the alarm looks for.
        }
    }

    void Set(PackingState state, int count) => packingList.WithLabels($"{state}".ToLowerInvariant()).Set(count);

    /// <summary>Lets Prometheus in, at /metrics.</summary>
    public IDisposable Serve(int port) => new KestrelMetricServer(port, registry: registry).Start();

    public async Task<string> TextAsync(CancellationToken stop)
    {
        using var text = new MemoryStream();
        await registry.CollectAndExportAsTextAsync(text, stop).ConfigureAwait(false);
        return System.Text.Encoding.UTF8.GetString(text.ToArray());
    }
}

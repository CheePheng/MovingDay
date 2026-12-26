using MovingDay.Homes;
using MovingDay.Moving;
using Prometheus;

namespace MovingDay.Runner;

/// <summary>The numbers that Prometheus comes to fetch.</summary>
public sealed class RunnerMetrics
{
    readonly CollectorRegistry registry = Metrics.NewCustomRegistry();
    readonly Counter records;
    readonly Counter files;
    readonly Gauge packingList;
    readonly Histogram calls;

    public RunnerMetrics()
    {
        DotNetStats.Register(registry);
        var make = Metrics.WithCustomRegistry(registry);
        records = make.CreateCounter("movingday_records_total", "Records that this mover has dealt with.", "result");
        files = make.CreateCounter("movingday_files_total", "Files that this mover has stored.");
        packingList = make.CreateGauge("movingday_packing_list", "Records on the packing list, when this mover last looked.", "state");
        calls = make.CreateHistogram("movingday_call_seconds", "How long the new home took to answer.", ["call", "outcome"], new HistogramConfiguration { Buckets = Histogram.ExponentialBuckets(0.001, 2, 15) });

        // A number that is only there after the first time can't be seen to rise.
        foreach (var step in new[] { MoverStep.Moved, MoverStep.AlreadyThere, MoverStep.Held }) records.WithLabels(Name(step));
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

    public void Call(string call, bool answered, TimeSpan time) => calls.WithLabels(call, answered ? "answer" : "no answer").Observe(time.TotalSeconds);

    public void PackingList(IEnumerable<PackingLine> lines)
    {
        var states = lines.CountBy(line => line.State).ToDictionary();
        foreach (var state in Enum.GetValues<PackingState>()) packingList.WithLabels($"{state}".ToLowerInvariant()).Set(states.GetValueOrDefault(state));
    }

    /// <summary>Lets Prometheus in, at /metrics.</summary>
    public IDisposable Serve(int port) => new KestrelMetricServer(port, registry: registry).Start();

    public async Task<string> TextAsync(CancellationToken stop)
    {
        using var text = new MemoryStream();
        await registry.CollectAndExportAsTextAsync(text, stop).ConfigureAwait(false);
        return System.Text.Encoding.UTF8.GetString(text.ToArray());
    }
}

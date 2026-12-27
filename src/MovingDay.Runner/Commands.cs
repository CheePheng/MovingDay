using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Moving;

namespace MovingDay.Runner;

/// <summary>What the program can do. A command ends with 0 when all is well, and with 1 when somebody has to look at it.</summary>
/// <remarks>The log goes to another server, where more people can read it. So it names records, but never tells what is in them.</remarks>
public sealed partial class Commands(INewHome home, RunnerMetrics metrics, ILogger log, Random? random = null)
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// Runs a command. If something goes wrong that nobody has thought of, the log gets the kind of the error and its place, but not its
    /// words, because they might quote a record.
    /// </summary>
    public async Task<int> RunAsync(Func<Commands, Task<int>> command)
    {
        try
        {
            return await command(this).ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Stopped(error.GetType().Name, error.StackTrace);
            return 3;
        }
    }

    /// <summary>
    /// Moves what hasn't moved yet. Records with a question are no error: they wait for an answer from the office. But one that doesn't fit
    /// into the tables is.
    /// </summary>
    public async Task<int> MoveAsync(OldOffice old, int workers, CancellationToken stop)
    {
        Starts(old.List.Count, old.Boxes.Count, old.Answers.Count);
        metrics.Expect(old.List.DistinctBy(line => line.Id).Count());

        // Every mover begins with another box, so that two of them rarely do the same work.
        var boxes = old.Boxes.Select(box => box with { Open = () => { Opens(box.Name); return box.Open(); } }).ToArray();
        (random ?? Random.Shared).Shuffle(boxes);

        var result = await new Mover(new WatchedHome(home, metrics, log), new Patience(), Tell).MoveAsync(old with { Boxes = boxes }, workers, stop).ConfigureAwait(false);
        foreach (var box in result.DamagedBoxes) Damaged(box);
        foreach (var line in result.Missing) Missing(line.Id);
        var refused = result.Held.SelectMany(line => line.Questions).Where(question => question.Why == Why.Refused).ToList();
        foreach (var question in refused) Refused(question.Record, question.OldText);
        Finished(result.Moved, result.Held.Count);
        return result.DamagedBoxes.Count == 0 && result.Missing.Count == 0 && refused.Count == 0 ? 0 : 1;
    }

    /// <summary>Compares everything, and writes down what it has counted. 0 means that the old server can be switched off.</summary>
    public async Task<int> CheckAsync(OldOffice old, string report, CancellationToken stop)
    {
        var start = Stopwatch.GetTimestamp();
        var result = await Checker.CheckAsync(old, home, stop).ConfigureAwait(false);
        foreach (var record in result.Different) Different(record.Id, string.Join(", ", record.Differences.Select(fact => fact.Name)));
        foreach (var record in result.Missing) Missing(record);
        foreach (var record in result.Extra) Extra(record);

        var counted = new
        {
            Complete = result.IsComplete,
            result.Records,
            result.Files,
            result.Facts,
            Different = result.Different.Count,
            Missing = result.Missing.Count,
            Extra = result.Extra.Count,
            Held = result.Held.Count,
            NotCompared = result.NotCompared.Count,
            Seconds = Math.Round(Stopwatch.GetElapsedTime(start).TotalSeconds, 1),
        };
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(counted, Json) + "\n", stop).ConfigureAwait(false);
        Checked(result.Records, result.Files, result.Facts, result.IsComplete ? "nothing is missing or different" : "the old server can't be switched off yet");
        return result.IsComplete ? 0 : 1;
    }

    void Tell(MoverNews news)
    {
        if (news.Step == MoverStep.NoAnswer) return; // WatchedHome has written that down, with the reason
        metrics.Count(news.Step);
        Step(news.Record, RunnerMetrics.Name(news.Step));
    }

    [LoggerMessage(LogLevel.Information, "Starts: {Records} records in {Boxes} boxes, {Answers} answers")]
    partial void Starts(int records, int boxes, int answers);

    [LoggerMessage(LogLevel.Information, "Opens {Box}")]
    partial void Opens(string box);

    [LoggerMessage(LogLevel.Information, "{Record} {Step}")]
    partial void Step(Guid? record, string step);

    [LoggerMessage(LogLevel.Information, "Finished: this mover has moved {Moved} records, {Held} wait for an answer")]
    partial void Finished(int moved, int held);

    [LoggerMessage(LogLevel.Information, "Checked: {Records} records, {Files} files, {Facts} facts, {Verdict}")]
    partial void Checked(int records, int files, int facts, string verdict);

    [LoggerMessage(LogLevel.Critical, "Stopped by a {Error}\n{Place}")]
    partial void Stopped(string error, string? place);

    [LoggerMessage(LogLevel.Error, "Damaged: {Box}")]
    partial void Damaged(string box);

    [LoggerMessage(LogLevel.Error, "Missing: {Record}")]
    partial void Missing(Guid record);

    [LoggerMessage(LogLevel.Error, "Refused: {Record}, {Error}")]
    partial void Refused(Guid record, string error);

    [LoggerMessage(LogLevel.Error, "Different: {Record} in {Facts}")]
    partial void Different(Guid record, string facts);

    [LoggerMessage(LogLevel.Error, "Extra: {Record}")]
    partial void Extra(Guid record);
}

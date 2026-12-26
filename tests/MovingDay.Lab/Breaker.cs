using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Lab;

/// <param name="Records">How many records there are, damaged or not.</param>
/// <param name="Kinds">Kinds of accidents.</param>
/// <param name="Found">Accidents that the checker has found, in the right field.</param>
/// <param name="FalseAlarms">Records that it complains about although nobody has touched them.</param>
/// <param name="Missed">Accidents that it hasn't found.</param>
public sealed record BreakReport(int Records, int Kinds, int Broken, int Found, int FalseAlarms, IReadOnlyList<string> Missed);

/// <summary>Who checks the checker? This one hides accidents of every kind among all the records, and looks at what the checker says.</summary>
public static class Breaker
{
    /// <summary>What the checker finds goes back on the packing list, so that the next move repairs it.</summary>
    public static async Task<BreakReport> BreakAsync(OldOffice old, INewHome home, IVandal vandal, int each, Random random, CancellationToken stop)
    {
        var records = new List<StoredRecord>();
        await foreach (var record in home.AllAsync(stop).ConfigureAwait(false)) records.Add(record);

        // Every record has one accident at most. And if two records share a file, it is left alone, or both would be broken.
        var shared = records.SelectMany(record => record.Files.Select(file => file.Sha256).Distinct()).CountBy(file => file).Where(file => file.Value > 1).Select(file => file.Key).ToHashSet();
        var victims = records.Where(record => !record.Files.Any(file => shared.Contains(file.Sha256))).ToArray();
        random.Shuffle(victims);
        var free = new LinkedList<StoredRecord>(victims);

        var broken = new List<(string Accident, Guid Record, string Fact)>();
        foreach (var accident in Accidents.All)
        {
            var times = 0;
            for (var next = free.First; next is not null && times < each;)
            {
                var (victim, node) = (next.Value, next);
                next = next.Next;
                if (accident.On(victim) is not { } damage) continue;
                await damage.DoAsync(home, vandal, stop).ConfigureAwait(false);
                broken.Add((accident.Name, victim.Id, damage.Fact));
                free.Remove(node);
                times++;
            }

            if (times < each) throw new InvalidOperationException($"“{accident.Name}” can happen to only {times} records.");
        }

        var check = await Checker.CheckAsync(old, home, stop).ConfigureAwait(false);
        var different = check.Different.ToDictionary(record => record.Id, record => record.Differences.Select(fact => fact.Name).ToHashSet());
        var missing = check.Missing.ToHashSet();
        var extra = check.Extra.Count;
        var missed = broken.Where(it => it.Fact switch
        {
            "Missing" => !missing.Contains(it.Record),
            "Extra" => --extra < 0,
            _ => !(different.TryGetValue(it.Record, out var facts) && facts.Contains(it.Fact)),
        }).Select(it => $"{it.Accident}: {it.Record}").ToList();
        var falseAlarms = different.Keys.Concat(missing).Except(broken.Select(it => it.Record)).Count() + Math.Max(0, extra);

        foreach (var record in check.Extra) await vandal.RemoveAsync(record, stop).ConfigureAwait(false);
        await home.MoveAgainAsync([.. check.Missing, .. check.Different.Select(record => record.Id)], stop).ConfigureAwait(false);
        return new BreakReport(old.List.Count, Accidents.All.Count, broken.Count, broken.Count - missed.Count, falseAlarms, missed);
    }
}

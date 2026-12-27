namespace MovingDay.History;

public sealed record Commit(string Id, DateTimeOffset At, string Subject);

/// <summary>Behaviours are the "Code: …" commits, and the "Fix: …" commits with a test. Each one is proven by the last "Test: …" commit before it.</summary>
public sealed record ReplayReport(int Behaviours, int Proven, IReadOnlyList<string> NotProven);

/// <summary>
/// Every behaviour has a test that notices when it isn't there. To prove it, GitHub goes back to each of these commits and runs the tests
/// as they were: "red" at the commit of the test, "green" at the commit of the code. A test that doesn't compile without the code is red, too.
/// </summary>
public static class Replay
{
    const string Test = "Test: ";
    const string Code = "Code: ";
    const string Fix = "Fix: ";

    /// <summary>A commit never changes, so one try is enough.</summary>
    public static IReadOnlyList<Commit> Todo(IReadOnlyList<Commit> commits, IReadOnlyDictionary<string, string> results) =>
        [.. Pairs(commits).SelectMany(pair => new[] { pair.Test, pair.Code }).OfType<Commit>().Where(commit => !results.ContainsKey(commit.Id))];

    /// <param name="commits">The oldest one first.</param>
    /// <param name="results">"red" or "green" for the id of a commit.</param>
    public static ReplayReport Judge(IReadOnlyList<Commit> commits, IReadOnlyDictionary<string, string> results)
    {
        var pairs = Pairs(commits).ToList();
        var notProven = pairs.Where(pair => pair.Test is null || results.GetValueOrDefault(pair.Test.Id) != "red" || results.GetValueOrDefault(pair.Code.Id) != "green")
            .Select(pair => pair.Code.Subject[(pair.Code.Subject.IndexOf(": ", StringComparison.Ordinal) + 2)..]).ToList();
        return new(pairs.Count, pairs.Count - notProven.Count, notProven);
    }

    /// <summary>The code, and the last test before it. An earlier one proves nothing: it may have been changed since.</summary>
    static IEnumerable<(Commit? Test, Commit Code)> Pairs(IReadOnlyList<Commit> commits)
    {
        Commit? test = null;
        foreach (var commit in commits)
        {
            if (Is(commit, Test)) test = commit;
            if (!Is(commit, Code) && !(Is(commit, Fix) && test is not null)) continue;
            yield return (test, commit);
            test = null;
        }
    }

    static bool Is(Commit commit, string kind) => commit.Subject.StartsWith(kind, StringComparison.Ordinal);
}

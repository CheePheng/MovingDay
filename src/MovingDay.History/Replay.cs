namespace MovingDay.History;

public sealed record Commit(string Id, DateTimeOffset At, string Subject);

/// <summary>Behaviours are the "Code: …" commits. Each one is proven by the "Test: …" commit before it.</summary>
public sealed record ReplayReport(int Behaviours, int Proven, IReadOnlyList<string> NotProven);

/// <summary>
/// Every test was written before its code. To prove it, GitHub goes back to each of these commits and
/// runs the tests as they were: "red" at the commit of the test, "green" at the commit of the code.
/// </summary>
public static class Replay
{
    const string Test = "Test: ";
    const string Code = "Code: ";

    /// <summary>A commit never changes, so one try is enough.</summary>
    public static IReadOnlyList<Commit> Todo(IEnumerable<Commit> commits, IReadOnlyDictionary<string, string> results) =>
        [.. commits.Where(commit => (Is(commit, Test) || Is(commit, Code)) && !results.ContainsKey(commit.Id))];

    /// <param name="commits">The oldest one first.</param>
    /// <param name="results">"red" or "green" for the id of a commit.</param>
    public static ReplayReport Judge(IReadOnlyList<Commit> commits, IReadOnlyDictionary<string, string> results)
    {
        var red = new List<string>();
        var notProven = new List<string>();
        var behaviours = 0;
        foreach (var commit in commits)
        {
            var result = results.GetValueOrDefault(commit.Id);
            if (Is(commit, Test) && result == "red") red.Add(commit.Subject[Test.Length..]);
            if (!Is(commit, Code)) continue;

            behaviours++;
            // The code may say a little more than its test: "a file arrives, and nothing else does".
            var behaviour = commit.Subject[Code.Length..];
            if (result != "green" || !red.Exists(test => behaviour.StartsWith(test, StringComparison.Ordinal))) notProven.Add(behaviour);
        }
        return new(behaviours, behaviours - notProven.Count, notProven);
    }

    static bool Is(Commit commit, string kind) => commit.Subject.StartsWith(kind, StringComparison.Ordinal);
}

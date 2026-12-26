using System.Globalization;
using System.Text.Json;

namespace MovingDay.History;

/// <summary>
/// The history lives in git's log and in two text files on the branch "proof". GitHub only ever adds lines to them:
/// "commit red" or "commit green" after a replay, "time commit works" or "time commit broken" after a deployment.
/// </summary>
public static class Diary
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <param name="log">What <c>git log --reverse --format=%H%x09%cI%x09%s</c> says.</param>
    public static IReadOnlyList<Commit> Commits(TextReader log) =>
        [.. Lines(log, '\t', 3).Select(line => new Commit(line[0], Time(line[1]), line[2]))];

    public static IReadOnlyDictionary<string, string> Results(TextReader replay) =>
        Lines(replay, ' ', 2).ToDictionary(line => line[0], line => line[1]);

    public static IReadOnlyList<Deployment> Deployments(TextReader deployments) =>
        [.. Lines(deployments, ' ', 3).Select(line => new Deployment(line[1], Time(line[0]), line[2] == "works"))];

    /// <summary>One line of commits per job. Neighbours differ little, so a job that gets them has little to build.</summary>
    public static string Plan(IReadOnlyList<Commit> todo, int jobs) =>
        JsonSerializer.Serialize(todo.Chunk(Math.Max(1, (todo.Count + jobs - 1) / jobs)).Select(part => string.Join(' ', part.Select(commit => commit.Id))));

    public static string Report(IReadOnlyList<Commit> commits, IReadOnlyDictionary<string, string> results, IReadOnlyList<Deployment> deployments) =>
        JsonSerializer.Serialize(
            new
            {
                Replay = Replay.Judge(commits, results),
                Dora = Dora.Of(commits, deployments),
                Since = deployments.Count == 0 ? (DateTime?)null : deployments[0].At.UtcDateTime,
                Until = deployments.Count == 0 ? (DateTime?)null : deployments[^1].At.UtcDateTime,
            },
            Json);

    static DateTimeOffset Time(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    static IEnumerable<string[]> Lines(TextReader text, char separator, int fields)
    {
        while (text.ReadLine() is { } line)
        {
            if (line.Length > 0) yield return line.Split(separator, fields);
        }
    }
}

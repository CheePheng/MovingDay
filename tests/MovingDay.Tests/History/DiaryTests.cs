using System.Text.Json.Nodes;
using MovingDay.History;

namespace MovingDay.Tests.History;

/// <summary>The history lives in git's log and in two text files that GitHub adds a line to.</summary>
public class DiaryTests
{
    const string Log = "1\t2026-12-27T12:00:00+08:00\tTest: a comma is a comma\n2\t2026-12-27T12:10:00+08:00\tCode: a comma is a comma\n3\t2026-12-27T12:20:00+08:00\tPage: another colour\n";

    [Fact]
    public void The_log_is_a_line_per_commit()
    {
        var commits = Diary.Commits(new StringReader(Log));

        Assert.Equal(new Commit("2", new(2026, 12, 27, 12, 10, 0, TimeSpan.FromHours(8)), "Code: a comma is a comma"), commits[1]);
        Assert.Equal(3, commits.Count);
    }

    [Theory]
    [InlineData(5, 2, "1 2 3|4 5")]
    [InlineData(4, 4, "1|2|3|4")]
    [InlineData(2, 4, "1|2")]
    [InlineData(0, 4, "")]
    public void Neighbours_are_replayed_together(int commits, int jobs, string expected)
    {
        var todo = Enumerable.Range(1, commits).Select(number => new Commit($"{number}", default, "Test: something")).ToArray();

        var plan = JsonNode.Parse(Diary.Plan(todo, jobs))!.AsArray().Select(job => (string)job!);

        Assert.Equal(expected, string.Join('|', plan));
    }

    [Fact]
    public void The_report_puts_everything_together_for_the_page()
    {
        var report = JsonNode.Parse(Diary.Report(
            Diary.Commits(new StringReader(Log)),
            Diary.Results(new StringReader("1 red\n2 green\n")),
            Diary.Deployments(new StringReader("2026-12-27T04:12:00Z 2 works\n2026-12-27T04:25:30Z 3 broken\n"))))!;

        Assert.Equal(1, (int)report["replay"]!["behaviours"]!);
        Assert.Equal(1, (int)report["replay"]!["proven"]!);
        Assert.Empty(report["replay"]!["notProven"]!.AsArray());
        Assert.Equal(2, (int)report["dora"]!["deployments"]!);
        Assert.Equal(0.5, (double)report["dora"]!["changeFailRate"]!);
        Assert.Equal(13.5, (double)report["dora"]!["minutesBetweenDeployments"]!);
        Assert.Null(report["dora"]!["leadTimeMinutes"]);
        Assert.Equal("2026-12-27T04:12:00Z", (string)report["since"]!);
        Assert.Equal("2026-12-27T04:25:30Z", (string)report["until"]!);
    }

    [Fact]
    public void A_project_that_was_never_online_has_a_report_too()
    {
        var report = JsonNode.Parse(Diary.Report(Diary.Commits(new StringReader(Log)), Diary.Results(new StringReader("")), Diary.Deployments(new StringReader(""))))!;

        Assert.Equal(0, (int)report["dora"]!["deployments"]!);
        Assert.Equal(["a comma is a comma"], report["replay"]!["notProven"]!.AsArray().Select(line => (string)line!));
        Assert.Null(report["since"]);
    }
}

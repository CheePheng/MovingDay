using MovingDay.History;

namespace MovingDay.Tests.History;

public class ReplayTests
{
    static readonly Commit[] Commits =
    [
        new("1", default, "Test: a comma is a comma"),
        new("2", default, "Test: a helper didn't compile"),
        new("3", default, "Code: a comma is a comma"),
        new("4", default, "Page: another colour"),
        new("5", default, "Test: a file arrives"),
        new("6", default, "Code: a file arrives, and nothing else does"),
        new("7", default, "Fix: the button is blue again"),
    ];

    [Fact]
    public void Only_tests_and_code_that_nobody_has_tried_yet_are_replayed()
    {
        Assert.Equal(["2", "3", "5", "6"], Replay.Todo(Commits, new Dictionary<string, string>()).Select(commit => commit.Id));
        Assert.Equal(["5", "6"], Replay.Todo(Commits, new Dictionary<string, string> { ["2"] = "red", ["3"] = "green" }).Select(commit => commit.Id));
    }

    [Fact]
    public void Code_is_proven_when_its_test_was_red_before_and_is_green_now()
    {
        var report = Replay.Judge(Commits, new Dictionary<string, string> { ["2"] = "red", ["3"] = "green", ["5"] = "red", ["6"] = "green" });

        Assert.Equal((2, 2), (report.Behaviours, report.Proven));
        Assert.Empty(report.NotProven);
    }

    [Theory]
    [InlineData("green", "green")] // the test had nothing to say
    [InlineData("red", "red")] // the code doesn't do it
    [InlineData("red", null)] // nobody has tried it
    [InlineData(null, "green")]
    public void Otherwise_it_is_not(string? test, string? code)
    {
        var results = new Dictionary<string, string> { ["5"] = "red", ["6"] = "green" };
        if (test is not null) results["2"] = test;
        if (code is not null) results["3"] = code;

        var report = Replay.Judge(Commits, results);

        Assert.Equal((2, 1), (report.Behaviours, report.Proven));
        Assert.Equal(["a comma is a comma"], report.NotProven);
    }

    [Fact]
    public void Only_the_last_test_before_the_code_counts()
    {
        // Between the first test and the code, somebody has changed the test so that it passes without the code.
        Commit[] commits = [new("1", default, "Test: a comma is a comma"), new("2", default, "Test: a comma is a comma"), new("3", default, "Code: a comma is a comma")];

        Assert.Equal(["a comma is a comma"], Replay.Judge(commits, new Dictionary<string, string> { ["1"] = "red", ["2"] = "green", ["3"] = "green" }).NotProven);
    }

    [Fact]
    public void A_repair_of_something_that_visitors_have_seen_can_have_a_test_too()
    {
        Commit[] commits = [new("1", default, "Test: 116 files have arrived"), new("2", default, "Fix: 116 files have arrived"), new("3", default, "Fix: the button is blue again")];

        Assert.Equal(["1", "2"], Replay.Todo(commits, new Dictionary<string, string>()).Select(commit => commit.Id));
        var report = Replay.Judge(commits, new Dictionary<string, string> { ["1"] = "red", ["2"] = "green" });
        Assert.Equal((1, 1), (report.Behaviours, report.Proven));
    }

    [Fact]
    public void Code_without_a_test_before_it_is_not_proven()
    {
        Commit[] commits = [new("1", default, "Code: a comma is a comma"), new("2", default, "Test: a comma is a comma")];

        Assert.Equal(["a comma is a comma"], Replay.Judge(commits, new Dictionary<string, string> { ["1"] = "green", ["2"] = "red" }).NotProven);
    }
}

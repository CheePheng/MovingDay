using System.Net;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MovingDay.Page.Views;

namespace MovingDay.Page.Tests;

/// <summary>The numbers here are made up. The page gets the real ones from the newest run on GitHub.</summary>
public class TestResultsTests : BunitContext
{
    internal const string Sample = """
        {
          "at": "2026-12-28T06:05:00.000Z",
          "commit": "0123456789abcdef",
          "run": "https://github.com/CheePheng/MovingDay/actions/runs/1",
          "saturday": { "kills": 7, "seconds": 61.5, "check": { "complete": false, "records": 1290, "files": 400, "facts": 25000, "different": 0, "missing": 0, "extra": 0, "held": 10, "notCompared": 0, "seconds": 2.5 } },
          "interrupted": {
            "records": 2,
            "example": {
              "record": "00112233445566778899aabbccddeeff",
              "steps": [
                { "at": 1000000000120, "who": "mover-2", "what": "stores its file" },
                { "at": 1000000000431, "who": "mover-2", "what": "is killed" },
                { "at": 1000000005022, "who": "mover-1", "what": "stores the file again" },
                { "at": 1000000005047, "who": "mover-1", "what": "saves the record and ticks it off" }
              ]
            }
          },
          "sunday": {
            "alarmAfter": 21.6,
            "offFor": 31.7,
            "movesAgainAfter": 1.4,
            "timeline": [
              { "at": 1000000100000, "what": "Three movers start" },
              { "at": 1000000107200, "what": "The database loses its power" },
              { "at": 1000000128800, "what": "The alarm rings", "says": "The move stands still", "cause": "No answer to save" },
              { "at": 1000000170000, "what": "Everything has moved" }
            ],
            "check": { "complete": true, "records": 1300, "files": 410, "facts": 25431, "different": 0, "missing": 0, "extra": 0, "held": 0, "notCompared": 0, "seconds": 2.6 }
          },
          "accidents": { "records": 1300, "kinds": 22, "broken": 44, "found": 44, "falseAlarms": 0, "missed": [] },
          "repaired": { "complete": true, "records": 1300, "files": 410, "facts": 25431, "different": 0, "missing": 0, "extra": 0, "held": 0, "notCompared": 0, "seconds": 2.6 },
          "tests": 345,
          "history": {
            "replay": { "behaviours": 3, "proven": 2, "notProven": ["a comma is a comma"] },
            "dora": { "deployments": 4, "changes": 9, "leadTimeMinutes": 14.2, "minutesBetweenDeployments": 185, "recoveryMinutes": null, "failed": 0, "changeFailRate": 0, "reworkRate": 0.25 },
            "since": "2026-12-28T01:00:00Z",
            "until": "2026-12-29T06:00:00Z"
          }
        }
        """;

    [Fact]
    public void It_says_what_has_arrived_and_what_was_done_to_stop_it()
    {
        var page = Show(Sample);

        Assert.Contains("1,300 of 1,300", page);
        Assert.Contains("25,431", page);
        Assert.Contains("28 December 2026", page);
        Assert.Contains("7 times", page);
        Assert.Contains("32 seconds", page);
        Assert.Contains("22 seconds", page);
        Assert.Contains("all 44", page);
        Assert.Contains("https://github.com/CheePheng/MovingDay/actions/runs/1", page);
    }

    [Fact]
    public void The_story_of_the_outage_has_a_clock()
    {
        var page = Show(Sample);

        Assert.Contains("0:00 Three movers start", page);
        Assert.Contains("0:07 The database loses its power", page);
        Assert.Contains("0:29 The alarm rings", page);
        Assert.Contains("1:10 Everything has moved", page);
        Assert.Contains("4.902 s mover-1 stores the file again", page);
    }

    [Fact]
    public void It_shows_how_the_project_was_built_and_what_is_not_proven()
    {
        var page = Show(Sample);

        Assert.Contains("2 of 3", page);
        Assert.Contains("a comma is a comma", page);
        Assert.Contains("345 tests", page);
        Assert.Contains("14 minutes", page);
        Assert.Contains("3 hours", page);
        Assert.Contains("0 of 4", page);
        Assert.Contains("1 of 4", page);
        Assert.Contains("none so far", page);
        Assert.Contains("the 4 releases before this one, with 9 changes, from 28 December 2026 to 29 December 2026", page);
    }

    [Fact]
    public void A_copy_that_is_not_complete_is_not_called_complete()
    {
        var page = Show(Sample.Replace("\"complete\": true", "\"complete\": false", StringComparison.Ordinal).Replace("\"missing\": 0", "\"missing\": 3", StringComparison.Ordinal));

        Assert.Contains("1,300 of 1,303", page);
        Assert.DoesNotContain("Everything is there", page);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Before_the_second_release_there_is_nothing_to_measure(int releases)
    {
        var page = Show(Sample.Replace("\"deployments\": 4", $"\"deployments\": {releases}", StringComparison.Ordinal));

        Assert.Contains("nothing to measure yet", page);
        Assert.DoesNotContain("From one release to the next", page);
        Assert.DoesNotContain("14 minutes", page);
    }

    [Fact]
    public void Without_results_it_says_where_they_are()
    {
        var page = Show(null);

        Assert.Contains("This copy of the page has no results", page);
        Assert.Contains("https://github.com/CheePheng/MovingDay/actions", page);
    }

    /// <summary>The whole tab as one line of text, with the addresses of its links.</summary>
    string Show(string? json)
    {
        Services.AddSingleton(new HttpClient(new Server(json)) { BaseAddress = new Uri("http://localhost/") });
        var tab = Render<TestResults>();
        tab.WaitForAssertion(() => Assert.DoesNotContain("One moment", tab.Markup));
        var words = string.Join(' ', tab.Nodes.Select(Text)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return $"{string.Join(' ', words)} {string.Join(' ', tab.FindAll("a").Select(link => link.GetAttribute("href")))}";
    }

    /// <summary>Neighbouring elements are separate words, even when no space stands between them.</summary>
    static string Text(AngleSharp.Dom.INode node) => node.HasChildNodes ? string.Join(' ', node.ChildNodes.Select(Text)) : node is AngleSharp.Dom.IText text ? text.Data : "";

    internal sealed class Server(string? json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(json is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
    }
}

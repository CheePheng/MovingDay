using Bunit;
using MovingDay.Checking;
using MovingDay.Page.Story;
using MovingDay.Page.Views;

namespace MovingDay.Page.Tests;

public class ViewTests : BunitContext
{
    readonly MoveStory story = new((_, _) => Task.CompletedTask);

    [Fact]
    public void The_page_says_the_same_before_and_after_it_has_loaded()
    {
        var html = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html"));
        var before = html[html.IndexOf("<header", StringComparison.Ordinal)..(html.IndexOf("</header>", StringComparison.Ordinal) + 9)];

        var after = Render<Hero>(hero => hero.Add(it => it.Story, story)).Find("header");

        Assert.Equal(Words(Parse(before)), Words(after.OuterHtml));

        // Only the button differs: it can't do anything yet.
        string Parse(string markup) => markup.Replace("Unpacking the tools", "Start the move", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_page_always_says_what_comes_next()
    {
        Assert.Equal(["Start the move"], Buttons());

        await story.StartAsync();
        Assert.Contains("5 records wait for you", Head());
        Assert.Empty(Buttons());

        foreach (var question in story.Questions) story.Answer(question, story.ChoicesFor(question)[0]);
        Assert.Equal(["Move the last 5"], Buttons());

        await story.StartAsync();
        Assert.Contains("Everything is there", Head());
        Assert.Equal(["Damage ten records"], Buttons());

        await story.BreakManyAsync(10, new Random(1));
        Assert.Contains("Found 10 of 10", Head());
        Assert.Equal(["Move them again"], Buttons());
    }

    [Fact]
    public async Task After_a_power_cut_it_says_what_was_safe()
    {
        var cut = await CutAsync();

        var head = Render<StageHead>(view => view.Add(it => it.Story, cut));

        Assert.Contains($"{cut.Moved} records are safe", head.Markup);
        Assert.Equal(["Carry on"], head.FindAll("button").Select(button => button.TextContent.Trim()));
    }

    [Fact]
    public async Task At_the_end_it_says_only_what_has_really_happened()
    {
        var cut = await CutAsync();
        var before = cut.Moved;
        await MoveAllAsync(cut);

        // The list names 117 files. One of them couldn't be opened on the old server any more.
        Assert.Equal((117, 116), (cut.Files, cut.FilesStored));
        Assert.Contains("312 records, 116 files", Head(cut));
        Assert.Contains("One more file was broken there already.", Head(cut));
        Assert.Contains($"The first {before} didn’t move again.", Head(cut));

        await cut.BreakManyAsync(10, new Random(1));
        await cut.MoveAgainAsync();
        Assert.Contains("Everything is there", Head(cut));
        Assert.DoesNotContain("move again", Head(cut));
    }

    [Fact]
    public void There_is_one_square_for_every_record()
    {
        var squares = Render<PackingList>(view => view.Add(it => it.Story, story)).FindAll(".crates .crate");

        Assert.Equal(312, squares.Count);
        Assert.All(squares, square => Assert.Contains("waiting", square.ClassList));
    }

    [Fact]
    public void The_old_side_shows_what_somebody_had_typed()
    {
        story.Open(story.Stars[5]);

        var old = Render<OldRecord>(view => view.Add(it => it.Document, story.Opened!.Old)).Markup;

        foreach (var text in (string[])["Berth A-2 for the Old Promise", "12.3.99", "RM 300/-", "Rosa Lindqvist/Harbour/PortOtter", "Ibrahim pays in fish"]) Assert.Contains(text, old);
    }

    [Fact]
    public async Task The_new_side_shows_the_same_with_pictures_and_links()
    {
        await story.StartAsync();
        story.Open(story.Stars[0]);

        var view = Render<NewRecord>(view => view.Add(it => it.Story, story));

        Assert.Contains("11 March 2012, 23:45", view.Markup);
        Assert.Equal(2, view.FindAll("img[src^='data:image/bmp']").Count);
        Assert.Equal($"#/record/{story.Stars[2]:N}", view.Find(".body a").GetAttribute("href"));
        Assert.Contains("Safety", view.Find(".private").TextContent);
    }

    [Fact]
    public async Task A_difference_is_marked_on_the_new_side_and_in_the_tally()
    {
        await MoveAllAsync();
        story.Open(story.Stars[1]);
        Assert.Empty(Render<Tally>(view => view.Add(it => it.Story, story)).FindAll(".different"));

        await story.BreakAsync(Accidents.Named("comma"));

        var row = Assert.Single(Render<Tally>(view => view.Add(it => it.Story, story)).FindAll(".different"));
        Assert.Contains("Fee", row.TextContent);
        Assert.Contains("1250", row.TextContent);
        Assert.Contains("1.25", row.TextContent);
        Assert.Contains("RM 1.25", Render<NewRecord>(view => view.Add(it => it.Story, story)).Find(".different").TextContent);
    }

    [Fact]
    public async Task The_damage_shows_at_once_but_the_verdict_only_after_the_checker_has_looked()
    {
        await MoveAllAsync();
        story.Open(story.Stars[1]);
        var seen = new List<(string New, string Tally)>();
        story.Changed += () =>
        {
            if (story.Stage == Stage.Checking) seen.Add((Render<NewRecord>(view => view.Add(it => it.Story, story)).Markup, Render<Tally>(view => view.Add(it => it.Story, story)).Markup));
        };

        await story.BreakAsync(Accidents.Named("comma"));

        Assert.All(seen, page => Assert.Contains("RM 1.25", page.New));
        Assert.All(seen, page => Assert.DoesNotContain("different", page.New + page.Tally));
        Assert.Contains("different", Render<Tally>(view => view.Add(it => it.Story, story)).Markup);
    }

    [Fact]
    public async Task A_damaged_record_can_be_moved_again_right_there()
    {
        await MoveAllAsync();
        story.Open(story.Stars[1]);
        await story.BreakAsync(Accidents.Named("lost"));
        var tally = Render<Tally>(view => view.Add(it => it.Story, story));
        Assert.Contains("isn’t in the new home", tally.Markup);

        await tally.Find("button").ClickAsync(new());

        Assert.Equal((Stage.Checked, true), (story.Stage, story.Check!.IsComplete));
        Assert.NotNull(story.Opened!.New);
    }

    [Fact]
    public async Task Every_question_has_buttons_and_the_chosen_one_is_marked()
    {
        await story.StartAsync();
        var view = Render<Decisions>(view => view.Add(it => it.Story, story));
        Assert.Equal(4, view.FindAll("fieldset").Count);

        await view.Find("fieldset button").ClickAsync(new());

        Assert.Equal("true", view.Find("fieldset button").GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task Only_what_can_happen_to_a_record_is_offered()
    {
        await MoveAllAsync();
        story.Open(story.Stars[3]);

        var offers = Render<WhatIf>(view => view.Add(it => it.Story, story)).FindAll("button").Select(button => button.TextContent).ToList();

        Assert.Contains(offers, offer => offer.Contains("a phone number is taken for a number?", StringComparison.Ordinal));
        Assert.DoesNotContain(offers, offer => offer.Contains("a comma is read as a point?", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_open_record_appears_on_the_new_side_as_soon_as_it_has_moved()
    {
        story.Open(story.Stars[0]);
        await story.StartAsync();

        Assert.NotNull(story.Opened!.New);
    }

    string Head(MoveStory? of = null) => Render<StageHead>(view => view.Add(it => it.Story, of ?? story)).Markup;

    string[] Buttons() => [.. Render<StageHead>(view => view.Add(it => it.Story, story)).FindAll("button").Select(button => button.TextContent.Trim())];

    async Task MoveAllAsync(MoveStory? of = null)
    {
        var all = of ?? story;
        await all.StartAsync();
        foreach (var question in all.Questions) all.Answer(question, all.ChoicesFor(question)[0]);
        await all.StartAsync();
    }

    /// <summary>Somebody has pulled the plug after a while.</summary>
    static async Task<MoveStory> CutAsync()
    {
        var steps = 0;
        MoveStory? cut = null;
        cut = new MoveStory((_, stop) =>
        {
            if (++steps == 100) cut!.PullThePlug();
            stop.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        });
        await cut.StartAsync();
        return cut;
    }

    /// <summary>The words of a piece of HTML, without tags and extra spaces.</summary>
    static string Words(string html) => string.Join(' ', System.Text.RegularExpressions.Regex.Replace(html, "<!--.*?-->|<[^>]*>", " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

using MovingDay.Checking;
using MovingDay.Moving;
using MovingDay.Page.Story;

namespace MovingDay.Page.Tests;

public class MoveStoryTests
{
    [Fact]
    public void At_first_everything_waits()
    {
        var story = new MoveStory(NoPause);

        Assert.Equal((Stage.Packed, 312, 0), (story.Stage, story.Crates.Count, story.Moved));
        Assert.All(story.Crates, crate => Assert.Equal(CrateState.Waiting, crate.State));
        Assert.InRange(story.Files, 60, 160);
    }

    [Fact]
    public async Task The_move_stops_at_four_questions()
    {
        var story = new MoveStory(NoPause);

        await story.StartAsync();

        Assert.Equal((Stage.Questions, 307, 4), (story.Stage, story.Moved, story.Questions.Count));
        Assert.Equal(5, story.Crates.Count(crate => crate.State == CrateState.Held));
        Assert.True(story.FilesStored > 0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    [InlineData(251)]
    public async Task After_a_power_cut_it_carries_on_where_it_was(int steps)
    {
        MoveStory? story = null;
        var left = steps;
        story = new MoveStory((_, stop) =>
        {
            if (--left == 0) story!.PullThePlug();
            stop.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        });

        await story.StartAsync();
        var movedBefore = story.Moved;
        Assert.Equal(Stage.PowerCut, story.Stage);
        Assert.InRange(movedBefore, 0, 306);

        await story.StartAsync();
        Assert.Equal((Stage.Questions, 307, movedBefore), (story.Stage, story.Moved, story.MovedBeforeTheCut));
        Assert.Equal(0, story.MovedTwice);
    }

    [Fact]
    public async Task With_every_answer_the_rest_moves_and_the_checker_finds_nothing()
    {
        var story = await MovedAsync();

        Assert.Equal((Stage.Checked, 312, 0), (story.Stage, story.Moved, story.Questions.Count));
        Assert.All(story.Crates, crate => Assert.Equal(CrateState.Checked, crate.State));
        Assert.True(story.Check!.IsComplete);
        Assert.InRange(story.Check.Facts, 5000, 8000);
    }

    [Fact]
    public async Task Every_answer_that_the_page_offers_makes_sense()
    {
        var first = new MoveStory(NoPause);
        await first.StartAsync();
        for (var i = 0; i < first.Questions.Count; i++)
        {
            var choices = first.ChoicesFor(first.Questions[i]);
            Assert.InRange(choices.Count, 2, 3);
            for (var choice = 0; choice < choices.Count; choice++)
            {
                var story = new MoveStory(NoPause);
                await story.StartAsync();
                foreach (var question in story.Questions.ToList()) story.Answer(question, story.ChoicesFor(question)[question == story.Questions[i] ? choice : 0]);
                await story.StartAsync();
                Assert.Equal((Stage.Checked, true), (story.Stage, story.Check!.IsComplete));
            }
        }
    }

    [Fact]
    public async Task Nothing_moves_on_until_every_question_has_an_answer()
    {
        var story = new MoveStory(NoPause);
        await story.StartAsync();

        story.Answer(story.Questions[0], story.ChoicesFor(story.Questions[0])[0]);

        Assert.False(story.IsAnswered);
        Assert.True(story.HasAnswer(story.Questions[0]));
        Assert.Equal(Stage.Questions, story.Stage);
    }

    [Fact]
    public async Task What_somebody_breaks_the_checker_finds_and_moving_it_again_repairs_it()
    {
        var story = await MovedAsync();
        foreach (var accident in Accidents.All)
        {
            var victim = story.Crates.First(crate => { story.Open(crate.Id); return story.Possible.Contains(accident); });

            await story.BreakAsync(accident);

            Assert.Equal(Stage.Broken, story.Stage);
            Assert.Equal((1, 1), (story.Broken, story.Found));
            Assert.Equal(victim.Id, story.Opened!.Id);
            Assert.Equal(CrateState.Damaged, story.Crates.Single(crate => crate.Id == victim.Id).State);
            Assert.NotNull(story.Verdict);

            await story.MoveAgainAsync();
            Assert.Equal((Stage.Checked, true), (story.Stage, story.Check!.IsComplete));
            Assert.All(story.Crates, crate => Assert.Equal(CrateState.Checked, crate.State));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Of_ten_accidents_at_random_it_finds_ten(int seed)
    {
        var story = await MovedAsync();

        await story.BreakManyAsync(10, new Random(seed));

        Assert.Equal((Stage.Broken, 10, 10), (story.Stage, story.Broken, story.Found));
        await story.MoveAgainAsync();
        Assert.True(story.Check!.IsComplete);
    }

    [Fact]
    public async Task An_open_record_shows_both_sides_and_every_fact()
    {
        var story = await MovedAsync();

        story.Open(story.Stars[1]);

        Assert.Equal("Berth B-14 for the Zoë", story.Opened!.Old.Text("Subject"));
        Assert.Equal("Berth B-14 for the Zoë", story.Opened.New!.Columns["Title"]);
        Assert.All(story.Opened.Facts, fact => Assert.True(fact.IsSame));
        Assert.InRange(story.Opened.Facts.Count, 20, 40);
        Assert.InRange(story.Possible.Count, 8, 22);
    }

    [Fact]
    public async Task Before_it_has_moved_an_open_record_has_only_an_old_side()
    {
        var story = new MoveStory(NoPause);
        story.Open(story.Stars[0]);
        Assert.Null(story.Opened!.New);
        Assert.Empty(story.Opened.Facts);

        await story.StartAsync();
        story.Open(story.Stars[0]);
        Assert.NotNull(story.Opened.New);
    }

    [Fact]
    public async Task It_tells_the_page_about_every_change()
    {
        var story = new MoveStory(NoPause);
        var news = 0;
        story.Changed += () => news++;

        await story.StartAsync();

        Assert.True(news > 300);
    }

    static Task NoPause(Pace pace, CancellationToken stop) => Task.CompletedTask;

    static async Task<MoveStory> MovedAsync()
    {
        var story = new MoveStory(NoPause);
        await story.StartAsync();
        foreach (var question in story.Questions.ToList()) story.Answer(question, story.ChoicesFor(question)[0]);
        Assert.True(story.IsAnswered);
        await story.StartAsync();
        return story;
    }
}

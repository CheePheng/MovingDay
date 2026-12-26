using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Lab;
using MovingDay.Moving;
using MovingDay.Office;
using MovingDay.Records;

namespace MovingDay.Runner.Tests;

public class BreakerTests
{
    static readonly InventedOffice Office = InventedOffice.Big(3000, seed: 5);

    static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accidents_hidden_in_a_whole_office_are_found_and_nothing_else_is()
    {
        var home = await MovedAsync();

        var report = await Breaker.BreakAsync(Office.Export(), home, home, each: 3, new Random(1), Stop);

        Assert.Equal((3000, 22, 66), (report.Records, report.Kinds, report.Broken));
        Assert.Equal((66, 0), (report.Found, report.FalseAlarms));
        Assert.Empty(report.Missed);

        // What the checker has found is on the packing list again.
        Assert.False((await Checker.CheckAsync(Office.Export(), home, Stop)).IsComplete);
        var repair = await new Mover(home, new Patience(), Office.Answers).MoveAsync(Office.Export(), workers: 1, Stop);
        Assert.Equal(63, repair.Moved); // the other 3 were records that stood there twice
        Assert.True((await Checker.CheckAsync(Office.Export(), home, Stop)).IsComplete);
    }

    [Fact]
    public async Task An_accident_that_the_checker_misses_is_in_the_report()
    {
        var home = await MovedAsync();

        // Nothing is broken, so there is nothing to find. The report must not claim that it was found.
        var report = await Breaker.BreakAsync(Office.Export(), home, new HarmlessVandal(), each: 2, new Random(1), Stop);

        Assert.Equal((44, 0, 0), (report.Broken, report.Found, report.FalseAlarms));
        Assert.Equal(44, report.Missed.Count);
        Assert.StartsWith("comma: ", report.Missed[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_complaint_about_a_record_that_is_fine_is_a_false_alarm()
    {
        var home = await MovedAsync();
        await home.RemoveAsync(Office.Records[^1].Document.Id, Stop); // nobody has told the breaker

        var report = await Breaker.BreakAsync(Office.Export(), home, home, each: 1, new Random(1), Stop);

        Assert.Equal((22, 1), (report.Found, report.FalseAlarms));
    }

    static async Task<MemoryHome> MovedAsync()
    {
        var home = new MemoryHome();
        Assert.True((await new Mover(home, new Patience(), Office.Answers).MoveAsync(Office.Export(), workers: 1, Stop)).IsComplete);
        return home;
    }

    sealed class HarmlessVandal : IVandal
    {
        public Task ChangeAsync(StoredRecord record, CancellationToken stop) => Task.CompletedTask;

        public Task RemoveAsync(Guid record, CancellationToken stop) => Task.CompletedTask;

        public Task ChangeFileAsync(string sha256, byte[]? content, CancellationToken stop) => Task.CompletedTask;
    }
}

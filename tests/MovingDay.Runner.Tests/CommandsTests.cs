using System.Text;
using System.Text.Json;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Office;
using MovingDay.Tests.Homes;

namespace MovingDay.Runner.Tests;

public sealed class CommandsTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("movingday-").FullName;
    readonly InventedOffice office = InventedOffice.Small(); // 312 records with 117 files, and 5 records that need an answer
    readonly MemoryHome home = new();
    readonly RunnerMetrics metrics;
    readonly Notebook log = new();
    readonly OldOffice old;

    public CommandsTests()
    {
        old = office.Export(recordsInABox: 40);
        metrics = new(home);
    }

    static CancellationToken Stop => TestContext.Current.CancellationToken;

    OldOffice Answered => old with { Answers = office.Answers };

    string Report => Path.Combine(folder, "report.json");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task What_can_move_moves_and_the_numbers_say_so()
    {
        Assert.Equal(0, await Commands().MoveAsync(old, workers: 4, Stop));

        var numbers = await metrics.TextAsync(Stop);
        Assert.Contains("movingday_records_total{result=\"moved\"} 307\n", numbers);
        Assert.Contains("movingday_records_total{result=\"held\"} 5\n", numbers);
        Assert.Contains("movingday_records_total{result=\"already there\"} 0\n", numbers);
        Assert.Contains("movingday_packing_list{state=\"moved\"} 307\n", numbers);
        Assert.Contains("movingday_packing_list{state=\"held\"} 5\n", numbers);
        Assert.Contains("movingday_packing_list{state=\"waiting\"} 0\n", numbers);
        Assert.Contains("movingday_call_seconds_count{call=\"save\",outcome=\"answer\"} 307\n", numbers);
    }

    [Fact]
    public async Task With_the_answers_the_rest_moves_too()
    {
        await Commands().MoveAsync(old, workers: 4, Stop);

        Assert.Equal(0, await Commands().MoveAsync(Answered, workers: 4, Stop));

        Assert.Contains("movingday_packing_list{state=\"moved\"} 312\n", await metrics.TextAsync(Stop));
    }

    [Fact]
    public async Task Whoever_fetches_the_numbers_gets_the_packing_list_as_it_is_at_that_moment()
    {
        await home.ListAsync(old.List, Stop);
        Assert.Contains("movingday_packing_list{state=\"waiting\"} 312\n", await metrics.TextAsync(Stop));

        // Another mover empties a box and is gone. This one hasn't moved anything, but it knows.
        await new Mover(home, new Patience()).MoveAsync(old with { Boxes = [old.Boxes[0]] }, workers: 1, Stop);

        var numbers = await metrics.TextAsync(Stop);
        Assert.Contains("movingday_packing_list{state=\"waiting\"} 272\n", numbers);
        Assert.Contains("movingday_records_total{result=\"moved\"} 0\n", numbers);
    }

    [Theory]
    [InlineData("refuses")]
    [InlineData("says nothing")]
    public async Task When_the_new_home_is_off_the_numbers_still_come_with_the_last_known_list(string server)
    {
        Func<Task> answer = () => Task.CompletedTask;
        var numbers = new RunnerMetrics(new ShakyHome(home, _ => answer()));
        await home.ListAsync(old.List, Stop);
        await numbers.TextAsync(Stop);

        answer = server == "refuses" ? () => throw new NotReachableException("The server is switched off.") : () => Task.Delay(Timeout.Infinite, Stop);

        // Prometheus waits for five seconds. After that it would get no numbers at all.
        Assert.Contains("movingday_packing_list{state=\"waiting\"} 312\n", await numbers.TextAsync(Stop).WaitAsync(TimeSpan.FromSeconds(4), Stop));
    }

    [Fact]
    public async Task When_the_new_home_goes_off_a_mover_still_tells_what_it_has_seen_itself()
    {
        var off = new TaskCompletionSource();
        var shaky = new ShakyHome(home, call =>
        {
            if (call == "before save") off.TrySetResult();
            return off.Task.IsCompleted ? throw new NotReachableException("The server is switched off.") : Task.CompletedTask;
        });
        var numbers = new RunnerMetrics(shaky);

        // Prometheus was here just before the list came. When it comes again, nobody answers any more.
        Assert.Contains("movingday_packing_list{state=\"waiting\"} 0\n", await numbers.TextAsync(Stop));
        await WhileItMovesAsync(shaky, numbers, async () =>
        {
            await off.Task.WaitAsync(Stop);
            Assert.Contains("movingday_packing_list{state=\"waiting\"} 312\n", await numbers.TextAsync(Stop));
        });
    }

    [Fact]
    public async Task A_mover_that_has_never_got_an_answer_says_that_everything_waits()
    {
        var calls = 0;
        var askedAgain = new TaskCompletionSource();
        var shaky = new ShakyHome(home, _ =>
        {
            if (++calls == 2) askedAgain.TrySetResult();
            throw new NotReachableException("The server is switched off.");
        });
        var numbers = new RunnerMetrics(shaky);

        await WhileItMovesAsync(shaky, numbers, async () =>
        {
            await askedAgain.Task.WaitAsync(Stop);
            Assert.Contains("movingday_packing_list{state=\"waiting\"} 312\n", await numbers.TextAsync(Stop));
        });
    }

    [Theory]
    [InlineData(true)] // the new home goes off at that moment
    [InlineData(false)] // it is there, but the list takes too long each time
    public async Task As_long_as_the_list_has_not_arrived_all_of_its_records_wait(bool goesOff)
    {
        Assert.Contains("movingday_packing_list{state=\"waiting\"} 312\n", await NumbersWithoutTheListAsync(old, goesOff));
    }

    [Fact]
    public async Task While_a_new_list_is_on_its_way_only_what_is_new_waits()
    {
        await Commands().MoveAsync(old, workers: 4, Stop);
        ListedRecord late = new(Guid.NewGuid(), 1, "Letter", 0);

        Assert.Contains("movingday_packing_list{state=\"waiting\"} 1\n", await NumbersWithoutTheListAsync(old with { List = [.. old.List, late] }, goesOff: true));
    }

    [Fact]
    public async Task When_the_list_names_a_record_twice_nothing_waits_for_ever()
    {
        await Commands().MoveAsync(old with { List = [.. old.List, old.List.First()] }, workers: 4, Stop);

        Assert.Contains("movingday_packing_list{state=\"waiting\"} 0\n", await metrics.TextAsync(Stop));
    }

    [Fact]
    public async Task Every_mover_begins_with_another_box()
    {
        var first = new HashSet<string>();
        for (var seed = 0; seed < 8; seed++)
        {
            log.Lines.Clear();
            await new Commands(new MemoryHome(), new RunnerMetrics(new MemoryHome()), log, new Random(seed)).MoveAsync(old, workers: 1, Stop);
            var opened = log.Lines.Where(line => line.StartsWith("Opens ", StringComparison.Ordinal)).ToList();
            Assert.Equal(8, opened.Distinct().Count());
            first.Add(opened[0]);
        }

        Assert.InRange(first.Count, 3, 8);
    }

    [Fact]
    public async Task A_new_home_that_does_not_answer_is_in_the_log_and_in_the_numbers()
    {
        var failures = 0;
        var shaky = new ShakyHome(home, call => call == "before save" && failures++ == 0 ? throw new NotReachableException("The server is switched off.") : Task.CompletedTask);

        Assert.Equal(0, await Commands(shaky).MoveAsync(old, workers: 1, Stop));

        Assert.Equal("No answer to “save”: The server is switched off.", Assert.Single(log.Lines, line => line.StartsWith("No answer", StringComparison.Ordinal)));
        var numbers = await metrics.TextAsync(Stop);
        Assert.Contains("movingday_call_seconds_count{call=\"save\",outcome=\"no answer\"} 1\n", numbers);
        Assert.Contains("movingday_records_total{result=\"moved\"} 307\n", numbers);
    }

    [Fact]
    public async Task The_log_tells_what_happened_to_a_record_but_never_what_is_in_it()
    {
        // The log goes to another server, and other people may read it.
        await Commands().MoveAsync(old, workers: 4, Stop);
        await home.RemoveAsync(office.Records[0].Document.Id, Stop);
        await Commands().CheckAsync(old, Report, Stop);

        var lines = string.Join('\n', log.Lines);
        Assert.All(office.Records, record => Assert.Contains($"{record.Document.Id}", lines));
        Assert.All(office.Records.Select(record => (string)record.Meaning["Title"]!).Where(title => title.Length > 8), title => Assert.DoesNotContain(title, lines));
        var questions = (await home.PackingListAsync(Stop)).Values.SelectMany(line => line.Questions).Where(question => question.OldText.Length > 8).ToList();
        Assert.NotEmpty(questions);
        Assert.All(questions, question => Assert.DoesNotContain(question.OldText, lines));
    }

    [Theory]
    [InlineData("</document>", "<item name='Day'><datetime>Mrs Abernathy owes RM 900</datetime></item></document>")] // no date
    [InlineData("</document>", "<item name='Fee'><number>Mrs Abernathy owes RM 900</number></item></document>")] // no number
    [InlineData("<richtext>", "<richtext><par><doclink document='Mrs Abernathy owes RM 900'/></par>")] // no link, and nobody has thought of that
    public async Task Not_even_an_error_quotes_a_record(string there, string instead)
    {
        using var export = new StreamReader(office.Export().Boxes[0].Open());
        var strange = (await export.ReadToEndAsync(Stop)).Replace(there, instead, StringComparison.Ordinal);
        Box box = new("records-01.dxl", () => new MemoryStream(Encoding.UTF8.GetBytes(strange)));

        Assert.NotEqual(0, await Commands().RunAsync(it => it.MoveAsync(old with { Boxes = [box] }, workers: 1, Stop)));

        Assert.Contains(log.Lines, line => line.StartsWith("Damaged: records-01.dxl: Document 1 ", StringComparison.Ordinal) || line.StartsWith("Stopped by a FormatException", StringComparison.Ordinal));
        Assert.DoesNotContain("Abernathy", string.Join('\n', log.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_damaged_box_ends_with_an_error()
    {
        using var whole = new MemoryStream();
        await old.Boxes[1].Open().CopyToAsync(whole, Stop);
        Box cut = new("records-02.dxl", () => new MemoryStream(whole.ToArray()[..^500]));

        Assert.Equal(1, await Commands().MoveAsync(old with { Boxes = [old.Boxes[0], cut, .. old.Boxes.Skip(2)] }, workers: 4, Stop));

        Assert.Single(log.Lines, line => line.StartsWith("Damaged: records-02.dxl", StringComparison.Ordinal));
        Assert.Single(log.Lines, line => line.StartsWith("Missing: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_record_that_the_new_home_refuses_ends_with_an_error_after_the_others_have_moved()
    {
        var refused = office.Records[7].Document.Id;

        Assert.Equal(1, await Commands(new ShakyHome(home, _ => Task.CompletedTask, refused: refused)).MoveAsync(Answered, workers: 4, Stop));

        Assert.Equal($"Refused: {refused}, error 2628", Assert.Single(log.Lines, line => line.StartsWith("Refused", StringComparison.Ordinal)));
        Assert.Contains("movingday_packing_list{state=\"moved\"} 311\n", await metrics.TextAsync(Stop));
    }

    [Fact]
    public async Task The_check_counts_everything_and_says_whether_the_old_server_can_go()
    {
        await Commands().MoveAsync(Answered, workers: 4, Stop);

        Assert.Equal(0, await Commands().CheckAsync(Answered, Report, Stop));

        var report = await ReportAsync();
        Assert.True(report.GetProperty("complete").GetBoolean());
        Assert.Equal((312, 116), (report.GetProperty("records").GetInt32(), report.GetProperty("files").GetInt32()));
        Assert.InRange(report.GetProperty("facts").GetInt32(), 5000, 8000);
        Assert.All(["different", "missing", "extra", "held", "notCompared"], name => Assert.Equal(0, report.GetProperty(name).GetInt32()));
    }

    [Fact]
    public async Task The_check_fails_when_a_single_record_is_not_right()
    {
        await Commands().MoveAsync(Answered, workers: 4, Stop);
        var record = (await home.FindAsync(office.Records[7].Document.Id, Stop))!;
        await home.ChangeAsync(record with { Columns = new Dictionary<string, object?>(record.Columns) { ["Title"] = "Something else" } }, Stop);
        await home.RemoveAsync(office.Records[8].Document.Id, Stop);

        Assert.Equal(1, await Commands().CheckAsync(Answered, Report, Stop));

        var report = await ReportAsync();
        Assert.False(report.GetProperty("complete").GetBoolean());
        Assert.Equal((1, 1), (report.GetProperty("different").GetInt32(), report.GetProperty("missing").GetInt32()));
        Assert.Contains($"Different: {record.Id} in Title", log.Lines);
        Assert.Contains($"Missing: {office.Records[8].Document.Id}", log.Lines);
    }

    Commands Commands(INewHome? to = null) => new(to ?? home, metrics, log);

    /// <summary>What a mover tells when its list has got no answer twice.</summary>
    async Task<string> NumbersWithoutTheListAsync(OldOffice from, bool goesOff)
    {
        var tries = 0;
        var triedAgain = new TaskCompletionSource();
        var shaky = new ShakyHome(home, call =>
        {
            if (call == "before list" && ++tries == 2) triedAgain.TrySetResult();
            return call == "before list" || (goesOff && tries > 0) ? throw new NotReachableException("No answer in time.") : Task.CompletedTask;
        });
        var (numbers, text) = (new RunnerMetrics(shaky), "");
        await WhileItMovesAsync(shaky, numbers, async () =>
        {
            await triedAgain.Task.WaitAsync(Stop);
            text = await numbers.TextAsync(Stop);
        }, from);
        return text;
    }

    /// <summary>Looks at a mover that never comes to an end by itself, and then stops it.</summary>
    async Task WhileItMovesAsync(INewHome to, RunnerMetrics numbers, Func<Task> look, OldOffice? from = null)
    {
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(Stop);
        var move = new Commands(to, numbers, log).MoveAsync(from ?? old, workers: 1, enough.Token);
        await look();
        await enough.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => move);
    }

    async Task<JsonElement> ReportAsync() => JsonDocument.Parse(await File.ReadAllTextAsync(Report, Stop)).RootElement;
}

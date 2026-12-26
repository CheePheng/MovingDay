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
    readonly RunnerMetrics metrics = new();
    readonly Notebook log = new();

    public CommandsTests() => OldFolder.Write(folder, office.Export(recordsInABox: 40));

    static CancellationToken Stop => TestContext.Current.CancellationToken;

    string Report => Path.Combine(folder, "report.json");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task What_can_move_moves_and_the_numbers_say_so()
    {
        Assert.Equal(0, await Commands().MoveAsync(folder, workers: 4, Stop));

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
        await Commands().MoveAsync(folder, workers: 4, Stop);
        OldFolder.WriteAnswers(folder, office.Answers);

        Assert.Equal(0, await Commands().MoveAsync(folder, workers: 4, Stop));

        Assert.Contains("movingday_packing_list{state=\"moved\"} 312\n", await metrics.TextAsync(Stop));
    }

    [Fact]
    public async Task Every_mover_begins_with_another_box()
    {
        var first = new HashSet<string>();
        for (var seed = 0; seed < 8; seed++)
        {
            log.Lines.Clear();
            await new Commands(new MemoryHome(), new RunnerMetrics(), log, new Random(seed)).MoveAsync(folder, workers: 1, Stop);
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

        Assert.Equal(0, await Commands(shaky).MoveAsync(folder, workers: 1, Stop));

        Assert.Equal("No answer to “save”: The server is switched off.", Assert.Single(log.Lines, line => line.StartsWith("No answer", StringComparison.Ordinal)));
        var numbers = await metrics.TextAsync(Stop);
        Assert.Contains("movingday_call_seconds_count{call=\"save\",outcome=\"no answer\"} 1\n", numbers);
        Assert.Contains("movingday_records_total{result=\"moved\"} 307\n", numbers);
    }

    [Fact]
    public async Task The_log_tells_what_happened_to_a_record_but_never_what_is_in_it()
    {
        // The log goes to another server, and other people may read it.
        await Commands().MoveAsync(folder, workers: 4, Stop);
        await home.RemoveAsync(office.Records[0].Document.Id, Stop);
        await Commands().CheckAsync(folder, Report, Stop);

        var lines = string.Join('\n', log.Lines);
        Assert.All(office.Records, record => Assert.Contains($"{record.Document.Id}", lines));
        Assert.All(office.Records.Select(record => (string)record.Meaning["Title"]!).Where(title => title.Length > 8), title => Assert.DoesNotContain(title, lines));
        var questions = (await home.PackingListAsync(Stop)).Values.SelectMany(line => line.Questions).Where(question => question.OldText.Length > 8).ToList();
        Assert.NotEmpty(questions);
        Assert.All(questions, question => Assert.DoesNotContain(question.OldText, lines));
    }

    [Fact]
    public async Task A_damaged_box_ends_with_an_error()
    {
        var box = Path.Combine(folder, "records-02.dxl");
        await File.WriteAllBytesAsync(box, (await File.ReadAllBytesAsync(box, Stop))[..^500], Stop);

        Assert.Equal(1, await Commands().MoveAsync(folder, workers: 4, Stop));

        Assert.Single(log.Lines, line => line.StartsWith("Damaged: records-02.dxl", StringComparison.Ordinal));
        Assert.Single(log.Lines, line => line.StartsWith("Missing: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_check_counts_everything_and_says_whether_the_old_server_can_go()
    {
        OldFolder.WriteAnswers(folder, office.Answers);
        await Commands().MoveAsync(folder, workers: 4, Stop);

        Assert.Equal(0, await Commands().CheckAsync(folder, Report, Stop));

        var report = await ReportAsync();
        Assert.True(report.GetProperty("complete").GetBoolean());
        Assert.Equal((312, 117), (report.GetProperty("records").GetInt32(), report.GetProperty("files").GetInt32()));
        Assert.InRange(report.GetProperty("facts").GetInt32(), 5000, 8000);
        Assert.All(["different", "missing", "extra", "held", "notCompared"], name => Assert.Equal(0, report.GetProperty(name).GetInt32()));
    }

    [Fact]
    public async Task The_check_fails_when_a_single_record_is_not_right()
    {
        OldFolder.WriteAnswers(folder, office.Answers);
        await Commands().MoveAsync(folder, workers: 4, Stop);
        var record = (await home.FindAsync(office.Records[7].Document.Id, Stop))!;
        await home.ChangeAsync(record with { Columns = new Dictionary<string, object?>(record.Columns) { ["Title"] = "Something else" } }, Stop);
        await home.RemoveAsync(office.Records[8].Document.Id, Stop);

        Assert.Equal(1, await Commands().CheckAsync(folder, Report, Stop));

        var report = await ReportAsync();
        Assert.False(report.GetProperty("complete").GetBoolean());
        Assert.Equal((1, 1), (report.GetProperty("different").GetInt32(), report.GetProperty("missing").GetInt32()));
        Assert.Contains($"Different: {record.Id} in Title", log.Lines);
        Assert.Contains($"Missing: {office.Records[8].Document.Id}", log.Lines);
    }

    Commands Commands(INewHome? to = null) => new(to ?? home, metrics, log);

    async Task<JsonElement> ReportAsync() => JsonDocument.Parse(await File.ReadAllTextAsync(Report, Stop)).RootElement;
}

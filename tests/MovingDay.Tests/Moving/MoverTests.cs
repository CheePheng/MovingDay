using System.Text;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Notes;
using MovingDay.Records;
using MovingDay.Tests.Homes;
using static MovingDay.Notes.NotesItem;

namespace MovingDay.Tests.Moving;

public class MoverTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_record_and_every_file_arrives()
    {
        var home = new MemoryHome();

        var result = await MoveAsync(home, Office());

        Assert.Equal((4, true), (result.Moved, result.IsComplete));
        await AssertAllThereAsync(home);
    }

    [Fact]
    public async Task The_packing_list_is_complete_before_the_first_record_moves()
    {
        var home = new MemoryHome();
        var linesAtFirstSave = 0;
        var watched = new ShakyHome(home, async call =>
        {
            if (call == "before save" && linesAtFirstSave == 0) linesAtFirstSave = (await home.PackingListAsync(Stop)).Count;
        });

        await MoveAsync(watched, Office());

        Assert.Equal(4, linesAtFirstSave);
    }

    [Fact]
    public async Task The_power_may_go_off_at_any_moment()
    {
        var moments = 0;
        await MoveAsync(new ShakyHome(new MemoryHome(), _ => { moments++; return Task.CompletedTask; }), Office());
        Assert.InRange(moments, 15, 100);

        for (var cut = 1; cut <= moments; cut++)
        {
            var home = new MemoryHome();
            var moment = 0;
            var shaky = new ShakyHome(home, _ => ++moment == cut ? throw new PowerCutException() : Task.CompletedTask);
            await Assert.ThrowsAsync<PowerCutException>(() => MoveAsync(shaky, Office()));

            var result = await MoveAsync(home, Office()); // somebody switches it on again

            Assert.True(result.IsComplete, $"cut at moment {cut}");
            await AssertAllThereAsync(home);
        }
    }

    [Fact]
    public async Task When_the_new_home_does_not_answer_it_asks_again_with_longer_and_longer_pauses()
    {
        var home = new MemoryHome();
        var pauses = new List<double>();
        var failures = 8;
        var shaky = new ShakyHome(home, call => call == "after save" && failures-- > 0 ? throw new NotReachableException("no answer") : Task.CompletedTask);
        var patience = new Patience((pause, _) => { pauses.Add(pause.TotalSeconds); return Task.CompletedTask; });

        var result = await new Mover(shaky, patience).MoveAsync(Office(), workers: 1, Stop);

        Assert.Equal([0.5, 1, 2, 4, 8, 15, 15, 15], pauses);
        Assert.True(result.IsComplete);
        await AssertAllThereAsync(home);
    }

    [Fact]
    public async Task Any_other_error_is_not_tried_again()
    {
        var tries = 0;
        var shaky = new ShakyHome(new MemoryHome(), call => call == "before save" ? throw new InvalidOperationException($"wrong password {++tries}") : Task.CompletedTask);

        await Assert.ThrowsAsync<InvalidOperationException>(() => MoveAsync(shaky, Office()));

        Assert.Equal(1, tries);
    }

    [Fact]
    public async Task A_second_run_finds_nothing_to_do()
    {
        var home = new MemoryHome();
        await MoveAsync(home, Office());
        var calls = new List<string>();

        var result = await MoveAsync(new ShakyHome(home, call => { calls.Add(call); return Task.CompletedTask; }), Office());

        Assert.Equal((0, true), (result.Moved, result.IsComplete));
        Assert.DoesNotContain(calls, call => call is "before save" or "before store");
    }

    [Fact]
    public async Task It_looks_at_the_packing_list_again_after_every_box_in_which_it_had_work()
    {
        // Several movers work at the same time, and none knows of the others. While this one unpacks its first box, another one does the second.
        var home = new MemoryHome();
        var office = Office();
        var calls = new List<string>();
        var shared = new ShakyHome(home, async call =>
        {
            calls.Add(call);
            if (call == "after save" && calls.Count(it => it == call) == 1) await MoveAsync(home, office with { Boxes = [office.Boxes[1]] });
        });

        var result = await MoveAsync(shared, office);

        Assert.Equal((2, true), (result.Moved, result.IsComplete));
        Assert.Equal(2, calls.Count(call => call == "before save"));
    }

    [Fact]
    public async Task A_mover_that_starts_again_soon_gets_to_what_still_waits()
    {
        // Somebody may kill it every few seconds. If it lost a second with every box in which there is nothing left to do, it would never
        // get to the last one, and the move would stand still.
        var home = new MemoryHome();
        var office = OfficeOf([.. Enumerable.Range(1, 9).Select(number => Letter(number)), Permit(10, "31.02.2001"), Letter(11)]);
        await MoveAsync(home, office with { Boxes = [.. office.Boxes.Take(5)] });
        var calls = new List<string>();

        var result = await MoveAsync(new ShakyHome(home, call => { calls.Add(call); return Task.CompletedTask; }), office);

        Assert.Equal((1, Id(10)), (result.Moved, Assert.Single(result.Held).Id));
        Assert.Equal(["before read", "after read", "before hold", "after hold", "before save"], calls.Take(5));
    }

    [Fact]
    public async Task What_has_moved_is_not_unpacked_again()
    {
        var home = new MemoryHome();
        await MoveAsync(home, Office());
        var unreadable = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Bytes([Letter(1), Letter(2)])).Replace("<datetime>", "<datetime>soon", StringComparison.Ordinal));

        var office = Office();
        var result = await MoveAsync(home, office with { Boxes = [new Box("box 1", () => new MemoryStream(unreadable)), office.Boxes[1]] });

        Assert.Empty(result.DamagedBoxes);
    }

    [Fact]
    public async Task A_mover_that_starts_again_sends_only_what_is_new_on_the_list()
    {
        // The list is long, and whoever writes it makes the other movers wait.
        var home = new MemoryHome();
        var sent = new List<ListedRecord>();
        var watched = new ShakyHome(home, _ => Task.CompletedTask, sent.AddRange);
        await MoveAsync(home, Office());

        await MoveAsync(watched, Office());
        Assert.Empty(sent);

        await MoveAsync(watched, OfficeOf([Letter(1, "New title") with { Version = 2 }, Letter(2), Letter(5)]));
        Assert.Equal([Id(1), Id(5)], sent.Select(line => line.Id));
    }

    [Fact]
    public async Task A_record_with_a_question_waits_and_the_others_move()
    {
        var home = new MemoryHome();
        var office = Office(Permit(9, "31.02.2001"));

        var first = await MoveAsync(home, office);

        Assert.Equal((4, false), (first.Moved, first.IsComplete));
        Assert.Equal([new Question(Id(9), "DateFrom", "31.02.2001", Why.UnclearDate)], Assert.Single(first.Held).Questions);
        Assert.Null(await home.FindAsync(Id(9), Stop));

        var second = await MoveAsync(home, office, new Answer(Id(9), "DateFrom", "31.02.2001", "28.02.2001", "Rosa", DateTimeOffset.UnixEpoch));

        Assert.Equal((1, true), (second.Moved, second.IsComplete));
        Assert.Equal(new DateOnly(2001, 2, 28), (await home.FindAsync(Id(9), Stop))!.Columns["StartsOn"]);
    }

    [Fact]
    public async Task A_record_that_the_new_home_refuses_waits_and_the_others_move()
    {
        var home = new MemoryHome();

        var first = await MoveAsync(new ShakyHome(home, _ => Task.CompletedTask, refused: Id(2)), Office());

        Assert.Equal((3, false), (first.Moved, first.IsComplete));
        Assert.Equal([new Question(Id(2), "Record", "error 2628", Why.Refused)], Assert.Single(first.Held).Questions);

        // Somebody has made the column wider.
        var second = await MoveAsync(home, Office());
        Assert.Equal((1, true), (second.Moved, second.IsComplete));
    }

    [Fact]
    public async Task Two_versions_of_a_record_wait_together()
    {
        var home = new MemoryHome();
        var office = Office(Letter(9), Letter(10) with { Parent = Id(9), IsConflict = true });

        Assert.Equal([Id(9), Id(10)], (await MoveAsync(home, office)).Held.Select(line => line.Id).Order());

        var result = await MoveAsync(home, office, new Answer(Id(9), "Version", "", Id(10).ToString("N"), "Rosa", DateTimeOffset.UnixEpoch));
        Assert.Equal((2, true), (result.Moved, result.IsComplete));
        Assert.Equal(Id(10), (await home.FindAsync(Id(9), Stop))!.Columns["ReplacedBy"]);
    }

    [Fact]
    public async Task A_record_that_the_export_left_out_is_noticed()
    {
        var office = Office();

        var result = await MoveAsync(new MemoryHome(), office with { List = [.. office.List, new ListedRecord(Id(9), 1, "Letter", 0)] });

        Assert.False(result.IsComplete);
        Assert.Equal([Id(9)], result.Missing.Select(line => line.Id));
    }

    [Fact]
    public async Task A_record_that_is_only_in_the_export_moves_too()
    {
        // Somebody wrote it after the list was made.
        var home = new MemoryHome();
        var office = Office(Letter(9));

        var result = await MoveAsync(home, office with { List = [.. office.List.Where(line => line.Id != Id(9))] });

        Assert.Equal((5, true), (result.Moved, result.IsComplete));
        Assert.NotNull(await home.FindAsync(Id(9), Stop));
    }

    [Fact]
    public async Task A_box_that_ends_in_the_middle_is_reported_and_the_other_boxes_move()
    {
        var office = Office();
        var cut = Bytes([Letter(8), Letter(9)])[..^200];
        var broken = office with
        {
            List = [.. office.List, new ListedRecord(Id(8), 1, "Letter", 0), new ListedRecord(Id(9), 1, "Letter", 0)],
            Boxes = [new Box("box 0", () => new MemoryStream(cut)), .. office.Boxes],
        };

        var result = await MoveAsync(new MemoryHome(), broken);

        Assert.Equal((5, false), (result.Moved, result.IsComplete));
        Assert.StartsWith("box 0: The export is damaged or ends in the middle, after 1 documents", Assert.Single(result.DamagedBoxes), StringComparison.Ordinal);
        Assert.Equal([Id(9)], result.Missing.Select(line => line.Id));
    }

    [Fact]
    public async Task What_changed_in_the_old_office_in_the_meantime_moves_again()
    {
        var home = new MemoryHome();
        await MoveAsync(home, Office());

        var changed = Letter(1, "New title") with { Version = 2 };
        var result = await MoveAsync(home, OfficeOf([changed, Letter(5)]));

        Assert.Equal((2, true), (result.Moved, result.IsComplete));
        Assert.Equal("New title", (await home.FindAsync(Id(1), Stop))!.Columns["Title"]);
    }

    [Fact]
    public async Task It_tells_what_it_does()
    {
        var told = new List<(MoverStep, Guid?)>();

        await new Mover(new MemoryHome(), new Patience(), tell: step => told.Add((step.Step, step.Record))).MoveAsync(OfficeOf([Letter(3), Permit(9, "31.02.2001")]), workers: 1, Stop);

        Assert.Equal([(MoverStep.FileStored, Id(3)), (MoverStep.Moved, Id(3)), (MoverStep.Held, Id(9))], told);
    }

    static Task<MoveResult> MoveAsync(INewHome home, OldOffice office, params Answer[] answers) =>
        new Mover(home, new Patience((_, _) => Task.CompletedTask)).MoveAsync(office with { Answers = answers }, workers: 1, Stop);

    static async Task AssertAllThereAsync(MemoryHome home)
    {
        Assert.All((await home.PackingListAsync(Stop)).Values, line => Assert.Equal(PackingState.Moved, line.State));
        var records = new List<StoredRecord>();
        await foreach (var record in home.AllAsync(Stop)) records.Add(record);
        Assert.Equal([Id(1), Id(2), Id(3), Id(4)], records.Select(record => record.Id).Order());
        foreach (var file in records.SelectMany(record => record.Files)) Assert.Equal(file.Size, (await home.FileAsync(file.Sha256, Stop))!.Value.Length);
        Assert.Equal(2, records.Sum(record => record.Files.Count));
    }

    /// <summary>Four records in two boxes. Two of them have a file.</summary>
    static OldOffice Office(params NotesDocument[] more) => OfficeOf([Letter(1), Letter(2), Letter(3), Permit(4, "01.03.2001"), .. more]);

    static OldOffice OfficeOf(IReadOnlyList<NotesDocument> documents) => new(
        [.. documents.Select(ListedRecord (document) => new(document.Id, document.Version, document.Form, document.Files.Count, document.IsConflict ? document.Parent : null))],
        [.. documents.Chunk(2).Select((box, number) => new Box($"box {number + 1}", () => new MemoryStream(Bytes(box))))]);

    static byte[] Bytes(IEnumerable<NotesDocument> documents)
    {
        var export = new MemoryStream();
        DxlWriter.Write(documents, export);
        return export.ToArray();
    }

    static NotesDocument Letter(int number, string title = "Moorings") => Old.Document("Letter", Of("Subject", title)) with
    {
        Id = Id(number),
        Version = 1,
        Files = number is 1 or 3 ? [new NotesFile("a.txt", "a.txt", new byte[] { (byte)number })] : [],
    };

    static NotesDocument Permit(int number, string from) => Old.Document("Permit", Of("DateFrom", from)) with { Id = Id(number), Version = 1 };

    static Guid Id(int number) => new(number, 0, 0, new byte[8]);
}

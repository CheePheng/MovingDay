using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Notes;
using MovingDay.Records;
using static MovingDay.Notes.NotesItem;
using static MovingDay.Tests.SmallOffice;

namespace MovingDay.Tests.Checking;

public class CheckerTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_right_copy_has_no_differences()
    {
        var (home, office) = await MovedAsync(Documents);

        var result = await Checker.CheckAsync(office, home, Stop);

        Assert.Equal([], result.Different.SelectMany(record => record.Differences).Select(fact => $"{fact.Name}: {fact.Old} / {fact.New}"));
        Assert.True(result.IsComplete);
        Assert.Equal((Documents.Length, 3), (result.Records, result.Files));
        Assert.InRange(result.Facts, 100, 200);
    }

    [Fact]
    public async Task It_finds_a_change_in_every_column_of_every_kind_of_record()
    {
        var (home, office) = await MovedAsync(Documents);
        var changes = 0;
        foreach (var document in Documents)
        {
            var right = (await home.FindAsync(document.Id, Stop))!;
            foreach (var column in right.Columns.Keys)
            {
                await home.ChangeAsync(right with { Columns = new Dictionary<string, object?>(right.Columns) { [column] = Other(right.Columns[column]) } }, Stop);

                var result = await Checker.CheckAsync(office, home, Stop);

                Assert.Equal((document.Id, column), (Assert.Single(result.Different).Id, Assert.Single(result.Different[0].Differences).Name));
                changes++;
            }

            await home.ChangeAsync(right, Stop);
        }

        Assert.InRange(changes, 80, 120);
    }

    [Fact]
    public async Task It_finds_a_column_that_nobody_told_it_about()
    {
        var (home, office) = await MovedAsync(Documents);
        var right = (await home.FindAsync(Documents[0].Id, Stop))!;
        await home.ChangeAsync(right with { Columns = new Dictionary<string, object?>(right.Columns) { ["Colour"] = "red" } }, Stop);

        Assert.Equal(["Colour"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    public static TheoryData<string, Func<StoredRecord, StoredRecord>> Accidents => new()
    {
        { "Readers", stored => stored with { Readers = [] } },
        { "Readers", stored => stored with { Readers = [.. stored.Readers, "CN=Ben Achterberg/OU=Harbour/O=PortOtter"] } },
        { "Links", stored => stored with { Links = [] } },
        { "File 1", stored => stored with { Files = [stored.Files[0] with { Name = "ATT7Q2KD.BMP" }, stored.Files[1]] } },
        { "File 2", stored => stored with { Files = [stored.Files[0]] } },
        { "File 3", stored => stored with { Files = [.. stored.Files, stored.Files[0]] } },
        { "OtherFields", stored => stored with { OtherFields = [] } },
        { "Kind", stored => stored with { Kind = "Letter" } },
        { "Decisions", stored => stored with { Decisions = [new Decision("Place", "Pier 4", "Slipway", "Rosa", default)] } },
    };

    [Theory]
    [MemberData(nameof(Accidents))]
    public async Task It_finds_what_is_wrong_beside_the_columns(string fact, Func<StoredRecord, StoredRecord> accident)
    {
        var (home, office) = await MovedAsync(Documents);
        await home.ChangeAsync(accident((await home.FindAsync(Id(4), Stop))!), Stop);

        Assert.Contains(fact, Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2 })]
    [InlineData(null)]
    public async Task It_opens_every_file_and_looks_inside(byte[]? content)
    {
        var (home, office) = await MovedAsync(Documents);
        await home.ChangeFileAsync((await home.FindAsync(Id(4), Stop))!.Files[1].Sha256, content, Stop);

        Assert.Equal(["File 2"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Fact]
    public async Task It_finds_records_that_are_missing_and_records_that_should_not_be_there()
    {
        var (home, office) = await MovedAsync(Documents);
        await home.ChangeAsync((await home.FindAsync(Id(1), Stop))! with { Id = Id(77) }, Stop);
        await home.RemoveAsync(Id(2), Stop);

        var result = await Checker.CheckAsync(office, home, Stop);

        Assert.False(result.IsComplete);
        Assert.Equal([Id(2)], result.Missing);
        Assert.Equal([Id(77)], result.Extra);
    }

    [Fact]
    public async Task A_record_that_waits_for_a_person_is_not_missing_but_it_is_not_there_either()
    {
        var (home, office) = await MovedAsync([.. Documents, Old.Document("Permit", Of("Fee", "free of charge")) with { Id = Id(9) }]);

        var result = await Checker.CheckAsync(office, home, Stop);

        Assert.Equal((0, false), (result.Missing.Count, result.IsComplete));
        Assert.Equal([Id(9)], result.Held);
    }

    [Fact]
    public async Task A_record_that_is_on_the_list_but_not_in_the_export_is_missing()
    {
        var (home, office) = await MovedAsync(Documents);

        var result = await Checker.CheckAsync(office with { List = [.. office.List, new ListedRecord(Id(9), 1, "Letter", 0)] }, home, Stop);

        Assert.Equal([Id(9)], result.Missing);
    }

    [Fact]
    public async Task A_record_that_is_only_in_the_export_has_to_arrive_too()
    {
        // The old server made its list. Then somebody wrote a permit, and then came the export.
        NotesDocument late = Old.Document("Permit", Of("Fee", "free of charge")) with { Id = Id(9) };
        var (home, office) = await MovedAsync([.. Documents, late], new Answer(Id(9), "Fee", "free of charge", "0.00", "Rosa", default));
        var shorter = office with { List = [.. office.List.Where(line => line.Id != late.Id)] };
        Assert.True((await Checker.CheckAsync(shorter, home, Stop)).IsComplete);

        var (asking, _) = await MovedAsync([.. Documents, late]);
        Assert.Equal([late.Id], (await Checker.CheckAsync(shorter, asking, Stop)).Held);

        var (without, _) = await MovedAsync(Documents);
        Assert.Equal([late.Id], (await Checker.CheckAsync(shorter, without, Stop)).Missing);
    }

    [Fact]
    public async Task The_list_may_name_a_record_twice()
    {
        // In Notes, a view shows a document under each of its categories.
        var (home, office) = await MovedAsync(Documents);

        Assert.True((await Checker.CheckAsync(office with { List = [.. office.List, office.List.First()] }, home, Stop)).IsComplete);
    }

    [Fact]
    public async Task When_a_record_is_in_two_boxes_the_version_on_the_list_counts()
    {
        var newer = Documents[0] with { Version = 4, Items = [.. Documents[0].Items.Where(item => item.Name != "Fee"), Of("Fee", 1300m)] };
        var (home, office) = await MovedAsync([.. Documents[1..], newer]);
        var (_, before) = await MovedAsync(Documents);

        Assert.True((await Checker.CheckAsync(office with { Boxes = [.. before.Boxes, .. office.Boxes] }, home, Stop)).IsComplete);
    }

    [Fact]
    public async Task A_record_that_it_can_not_compare_is_not_right()
    {
        var (home, office) = await MovedAsync(Documents);

        var result = await Checker.CheckAsync(office with { Boxes = [] }, home, Stop);

        Assert.Equal((0, Documents.Length, false), (result.Records, result.NotCompared.Count, result.IsComplete));
    }

    [Theory]
    [InlineData("DateFrom", "31.02.2001", "28.02.2001")]
    [InlineData("DateFrom", "31.02.2001", "")]
    [InlineData("Fee", "free of charge", "0.00")]
    [InlineData("Boat", "Zoë; Zoë II", "Zoë II")]
    public async Task What_a_person_decided_is_right_when_it_is_kept_beside_the_old_words(string field, string oldText, string answer)
    {
        var item = field == "Boat" ? Of("Boat", "Zoë", "Zoë II") : Of(field, oldText);
        var (home, office) = await MovedAsync([Old.Document("Permit", item)], new Answer(Old.Id, field, oldText, answer, "Rosa Lindqvist/Harbour/PortOtter", DateTimeOffset.UnixEpoch));
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        var stored = (await home.FindAsync(Old.Id, Stop))!;
        await home.ChangeAsync(stored with { Decisions = [] }, Stop);
        Assert.False((await Checker.CheckAsync(office, home, Stop)).IsComplete);
        await home.ChangeAsync(stored with { Decisions = [stored.Decisions[0] with { OldText = "something else" }] }, Stop);
        Assert.False((await Checker.CheckAsync(office, home, Stop)).IsComplete);
    }

    public static TheoryData<Func<Answer, Answer>> Mistakes => new()
    {
        right => right with { Text = "12.50" },
        right => right with { By = "Ben Achterberg/Harbour/PortOtter" },
        right => right with { At = right.At.AddDays(1) },
    };

    [Theory]
    [MemberData(nameof(Mistakes))]
    public async Task What_the_mover_says_about_a_decision_is_not_simply_believed(Func<Answer, Answer> mistake)
    {
        Answer rosas = new(Old.Id, "Fee", "as agreed", "1250.00", "Rosa Lindqvist/Harbour/PortOtter", DateTimeOffset.UnixEpoch);
        var (home, office) = await MovedAsync([Old.Document("Permit", Of("Fee", "as agreed"))], mistake(rosas));

        Assert.Contains("Decisions", Names(await Checker.CheckAsync(office with { Answers = [rosas] }, home, Stop)));
        Assert.Equal(["Decisions"], Names(await Checker.CheckAsync(office with { Answers = [] }, home, Stop))); // nobody has said anything
    }

    [Fact]
    public async Task Whoever_names_neither_of_two_versions_has_not_chosen_one()
    {
        NotesDocument[] documents = [Old.Document("Letter"), Old.Document("Letter") with { Id = Old.OtherId, Parent = Old.Id, IsConflict = true }];
        var (home, office) = await MovedAsync(documents, new Answer(Old.Id, "Version", "", $"{Old.OtherId:N}", "Rosa", default));

        // A mover that takes a mistyped answer as it is lets both of them disappear.
        var mistyped = Id(1);
        foreach (var id in new[] { Old.Id, Old.OtherId })
        {
            var stored = (await home.FindAsync(id, Stop))!;
            await home.ChangeAsync(stored with { Decisions = [stored.Decisions[0] with { NewText = $"{mistyped:N}" }], Columns = new Dictionary<string, object?>(stored.Columns) { ["ReplacedBy"] = mistyped } }, Stop);
        }

        Assert.Equal(["ReplacedBy", "ReplacedBy"], Names(await Checker.CheckAsync(office with { Answers = [office.Answers[0] with { Text = $"{mistyped:N}" }] }, home, Stop)));
    }

    [Fact]
    public async Task Of_two_versions_the_one_that_counts_is_the_one_that_somebody_chose()
    {
        NotesDocument[] documents = [Old.Document("Letter"), Old.Document("Letter") with { Id = Old.OtherId, Parent = Old.Id, IsConflict = true }];
        var (home, office) = await MovedAsync(documents, new Answer(Old.Id, "Version", "", Old.OtherId.ToString("N"), "Rosa", DateTimeOffset.UnixEpoch));
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        var stored = (await home.FindAsync(Old.Id, Stop))!;
        await home.ChangeAsync(stored with { Columns = new Dictionary<string, object?>(stored.Columns) { ["ReplacedBy"] = null } }, Stop);
        Assert.Equal(["ReplacedBy"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Fact]
    public async Task Of_two_versions_somebody_must_have_chosen_one()
    {
        // Neither document says that there is another version. Only the old server's list does.
        NotesDocument[] documents = [Old.Document("Letter"), Old.Document("Letter") with { Id = Old.OtherId, Parent = Old.Id, IsConflict = true }];
        var (home, office) = await MovedAsync(documents, new Answer(Old.Id, "Version", "", Old.OtherId.ToString("N"), "Rosa", DateTimeOffset.UnixEpoch));

        foreach (var id in new[] { Old.Id, Old.OtherId })
        {
            var stored = (await home.FindAsync(id, Stop))!;
            await home.ChangeAsync(stored with { Decisions = [], Columns = new Dictionary<string, object?>(stored.Columns) { ["ReplacedBy"] = null } }, Stop);
            Assert.Equal(["ReplacedBy"], Names(await Checker.CheckAsync(office, home, Stop)));
            await home.ChangeAsync(stored, Stop);
        }
    }

    [Fact]
    public async Task A_record_without_another_version_is_not_replaced_by_anything()
    {
        var (home, office) = await MovedAsync([Old.Document("Letter")]);
        var stored = (await home.FindAsync(Old.Id, Stop))!;

        await home.ChangeAsync(stored with { Decisions = [new Decision("Version", "", $"{Old.OtherId:N}", "Rosa", default)], Columns = new Dictionary<string, object?>(stored.Columns) { ["ReplacedBy"] = Old.OtherId } }, Stop);

        Assert.Equal(["ReplacedBy", "Decisions"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Fact]
    public async Task A_record_that_was_cut_or_has_a_broken_file_needs_somebody_who_agreed()
    {
        var document = Old.Document("Letter") with { IsTruncated = true, Files = [new("plan.wpd", "plan.wpd", default, IsReadable: false)] };
        var (home, office) = await MovedAsync([document], new Answer(Old.Id, "Record", "", "Move it", "Rosa", default), new Answer(Old.Id, "File plan.wpd", "plan.wpd", "Leave it out", "Rosa", default));
        var result = await Checker.CheckAsync(office, home, Stop);
        Assert.True(result.IsComplete);
        Assert.Equal(0, result.Files); // because nobody can open it

        await home.ChangeAsync((await home.FindAsync(Old.Id, Stop))! with { Decisions = [] }, Stop);
        Assert.Equal(["Record", "File plan.wpd"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Fact]
    public async Task A_file_that_the_export_has_left_out_does_not_go_unnoticed()
    {
        // The old server's list says how many files each record has.
        var (home, office) = await MovedAsync(Documents);
        var list = office.List.Select(line => line with { Files = line.Files + (line.Id == Id(6) ? 1 : 0) });

        Assert.Equal(["Files on the list"], Names(await Checker.CheckAsync(office with { List = [.. list] }, home, Stop)));
    }

    [Fact]
    public async Task A_file_of_which_only_the_name_is_left_needs_somebody_who_agreed()
    {
        const string nameOnly = "<item name='$FILE'><object><file name='plan.wpd'/></object></item>";
        var (asking, unanswered) = await MovedAsync(nameOnly);
        Assert.Equal([Old.Id], (await Checker.CheckAsync(unanswered, asking, Stop)).Held);

        var (home, office) = await MovedAsync(nameOnly, new Answer(Old.Id, "File plan.wpd", "plan.wpd", "Leave it out", "Rosa", default));
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        await home.ChangeAsync((await home.FindAsync(Old.Id, Stop))! with { Decisions = [] }, Stop);
        Assert.Equal(["File plan.wpd"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Theory]
    [InlineData("<text/>")]
    [InlineData("<text> </text>")]
    [InlineData("<textlist><text/><text/></textlist>")]
    public async Task An_empty_list_of_readers_means_everybody(string names)
    {
        var (home, office) = await MovedAsync($"<item name='DocReaders' names='true' readers='true'>{names}</item>");
        var stored = (await home.FindAsync(Old.Id, Stop))!;
        Assert.Empty(stored.Readers);
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        // The database would show the record only to somebody without a name, so to nobody.
        await home.ChangeAsync(stored with { Readers = ["CN="] }, Stop);
        Assert.Equal(["Readers"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Theory]
    [InlineData("<par>Cost: <run><font style='strikethrough'/>RM 300</run></par>", "<p>Cost: RM 300</p>")]
    [InlineData("<par>one</par><par>two</par>", "<p>onetwo</p>")]
    [InlineData("<par>a &amp; b</par>", "<p>a &amp;amp; b</p>")]
    [InlineData("<table><tablerow><tablecell><par>1</par></tablecell><tablecell><par>2</par></tablecell></tablerow></table>", "<table><tr><td><p>1</p><p>2</p></td></tr></table>")]
    [InlineData("<par>one<break/>two</par>", "<p>one two</p>")]
    [InlineData("<par>text</par>", "")]
    [InlineData("<par>text</par>", "<p>text")]
    public async Task It_compares_the_whole_text_and_not_only_its_letters(string old, string wrong)
    {
        var (home, office) = await MovedAsync([Old.Document("Letter", Old.Body(old))]);
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        var stored = (await home.FindAsync(Old.Id, Stop))!;
        await home.ChangeAsync(stored with { Columns = new Dictionary<string, object?>(stored.Columns) { ["Body"] = wrong } }, Stop);
        Assert.Equal(["Body"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    static IEnumerable<string> Names(CheckResult result) => result.Different.SelectMany(record => record.Differences).Select(fact => fact.Name);

    /// <summary>Another value of the same type.</summary>
    static object? Other(object? value) => value switch
    {
        null => "something",
        string text when text.StartsWith('<') => text + "<p>!</p>",
        string text => text + "!",
        int number => number + 1,
        decimal amount => amount + 0.01m,
        bool yes => !yes,
        DateOnly day => day.AddDays(-1),
        DateTimeOffset moment => moment.AddMilliseconds(10),
        Guid => Id(99),
        IEnumerable<string> list => list.Skip(1).ToArray(),
        _ => throw new NotSupportedException(value.GetType().Name),
    };
}

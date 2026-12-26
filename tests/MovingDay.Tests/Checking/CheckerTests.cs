using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Notes;
using MovingDay.Records;
using static MovingDay.Notes.NotesItem;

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
                home.Overwrite(right with { Columns = new Dictionary<string, object?>(right.Columns) { [column] = Other(right.Columns[column]) } });

                var result = await Checker.CheckAsync(office, home, Stop);

                Assert.Equal((document.Id, column), (Assert.Single(result.Different).Id, Assert.Single(result.Different[0].Differences).Name));
                changes++;
            }

            home.Overwrite(right);
        }

        Assert.InRange(changes, 80, 120);
    }

    [Fact]
    public async Task It_finds_a_column_that_nobody_told_it_about()
    {
        var (home, office) = await MovedAsync(Documents);
        var right = (await home.FindAsync(Documents[0].Id, Stop))!;
        home.Overwrite(right with { Columns = new Dictionary<string, object?>(right.Columns) { ["Colour"] = "red" } });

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
        home.Overwrite(accident((await home.FindAsync(Id(4), Stop))!));

        Assert.Contains(fact, Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2 })]
    [InlineData(null)]
    public async Task It_opens_every_file_and_looks_inside(byte[]? content)
    {
        var (home, office) = await MovedAsync(Documents);
        home.OverwriteFile((await home.FindAsync(Id(4), Stop))!.Files[1].Sha256, content);

        Assert.Equal(["File 2"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Fact]
    public async Task It_finds_records_that_are_missing_and_records_that_should_not_be_there()
    {
        var (home, office) = await MovedAsync(Documents);
        home.Overwrite((await home.FindAsync(Id(1), Stop))! with { Id = Id(77) });
        home.Remove(Id(2));

        var result = await Checker.CheckAsync(office, home, Stop);

        Assert.False(result.IsComplete);
        Assert.Equal(([Id(2)], [Id(77)]), (result.Missing.ToArray(), result.Extra.ToArray()));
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

    [Theory]
    [InlineData("DateFrom", "31.02.2001", "28.02.2001")]
    [InlineData("DateFrom", "31.02.2001", "")]
    [InlineData("Fee", "free of charge", "0.00")]
    [InlineData("Boat", "Zoë; Zoë II", "Zoë II")]
    public async Task What_a_person_decided_is_right_when_it_is_kept_beside_the_old_words(string field, string oldText, string answer)
    {
        var item = field == "Boat" ? Of("Boat", "Zoë", "Zoë II") : Of(field, oldText);
        var (home, office) = await MovedAsync([Old.Document("Permit", item)], new Answer(Old.Id, field, answer, "Rosa Lindqvist/Harbour/PortOtter", DateTimeOffset.UnixEpoch));
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        var stored = (await home.FindAsync(Old.Id, Stop))!;
        home.Overwrite(stored with { Decisions = [] });
        Assert.False((await Checker.CheckAsync(office, home, Stop)).IsComplete);
        home.Overwrite(stored with { Decisions = [stored.Decisions[0] with { OldText = "something else" }] });
        Assert.False((await Checker.CheckAsync(office, home, Stop)).IsComplete);
    }

    [Fact]
    public async Task Of_two_versions_the_one_that_counts_is_the_one_that_somebody_chose()
    {
        NotesDocument[] documents = [Old.Document("Letter"), Old.Document("Letter") with { Id = Old.OtherId, Parent = Old.Id, IsConflict = true }];
        var (home, office) = await MovedAsync(documents, new Answer(Old.Id, "Version", Old.OtherId.ToString("N"), "Rosa", DateTimeOffset.UnixEpoch));
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        var stored = (await home.FindAsync(Old.Id, Stop))!;
        home.Overwrite(stored with { Columns = new Dictionary<string, object?>(stored.Columns) { ["ReplacedBy"] = null } });
        Assert.Equal(["ReplacedBy"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    [Fact]
    public async Task A_record_that_was_cut_or_has_a_broken_file_needs_somebody_who_agreed()
    {
        var document = Old.Document("Letter") with { IsTruncated = true, Files = [new("plan.wpd", "plan.wpd", default, IsReadable: false)] };
        var (home, office) = await MovedAsync([document], new Answer(Old.Id, "Record", "Move it", "Rosa", default), new Answer(Old.Id, "File plan.wpd", "Leave it out", "Rosa", default));
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        home.Overwrite((await home.FindAsync(Old.Id, Stop))! with { Decisions = [] });
        Assert.Equal(["Record", "File plan.wpd"], Names(await Checker.CheckAsync(office, home, Stop)));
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
        home.Overwrite(stored with { Columns = new Dictionary<string, object?>(stored.Columns) { ["Body"] = wrong } });
        Assert.Equal(["Body"], Names(await Checker.CheckAsync(office, home, Stop)));
    }

    static IEnumerable<string> Names(CheckResult result) => result.Different.SelectMany(record => record.Differences).Select(fact => fact.Name);

    /// <summary>Another value of the same type.</summary>
    static object? Other(object? value) => value switch
    {
        null => "something",
        string text when text.StartsWith('<') => text.Replace("</p>", "!</p>", StringComparison.Ordinal),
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

    static async Task<(MemoryHome, OldOffice)> MovedAsync(NotesDocument[] documents, params Answer[] answers)
    {
        var export = new MemoryStream();
        DxlWriter.Write(documents, export);
        var office = new OldOffice(
            [.. documents.Select(document => new ListedRecord(document.Id, document.Version, document.Form, document.Files.Count, document.IsConflict ? document.Parent : null))],
            [new Box("box", () => new MemoryStream(export.ToArray()))]);
        var home = new MemoryHome();
        await new Mover(home, new Patience(), answers).MoveAsync(office, workers: 1, Stop);
        return (home, office);
    }

    static readonly NotesFile Photo = new("PHOTO.BMP", "PHOTO.BMP", "one"u8.ToArray());

    static readonly NotesDocument[] Documents =
    [
        Old.Document("Berth Permit", Of("DocNo", "P-1"), Of("Subject", "Berth"), Of("Boat", "Zoë"), Of("Owner", "Nguyễn"), Of("Berth", "B-14"), Of("BoatLength", 12.5m), Of("DateFrom", Old.Day(2012, 4, 1)),
            Of("DateTo", Old.Day(2013, 3, 31)), Of("Fee", 1250m), Of("Status", "Approved"), Of("ApprovedBy", "CN=Rosa Lindqvist/OU=Harbour/O=PortOtter"), Old.Body("<par>Pay first.</par>")) with { Id = Id(1) },
        Old.Document("Permit", Of("DocNo", "P-2"), Of("Subject", "Berth"), Of("BoatLength", "7.5"), Of("DateFrom", "12.03.1999"), Of("DateTo", "1 Mar 2000"), Of("Fee", "RM 1,250.00"), Old.Body("<par>-</par>")) with { Id = Id(2) },
        Old.Document("Repair Order", Of("DocNo", "R-3"), Of("Subject", "Lamp"), Of("Place", "Pier 3\nBerth 12"), Of("Supplier", "Holm"), Of("Cost", "RM 300/-"), Of("Urgent", "Yes"), Of("DateDue", "7.11.02"),
            Of("DateDone", NotesTime.Parse("20120319T164500,07+08")), Of("Crew", "Ben Achterberg/Harbour/PortOtter", "CN=Tan Wei Ming/O=PortOtter"), Old.Body("<par>New lamp</par>")) with { Id = Id(3) },
        Old.Document("Incident Report", Of("DocNo", "I-4"), Of("Subject", "Fog"), Of("DocAuthor", "Rosa Lindqvist/Harbour/PortOtter"), Of("HappenedAt", NotesTime.Parse("20120311T234500,52-0330")), Of("Place", "Pier 4"), Of("Injured", 1m),
            Of("Witnesses", "José", "Old; Ibrahim"), Of("DocReaders", "[Safety]", "Rosa Lindqvist/Harbour/PortOtter") with { IsReaders = true }, Of("Weather", "fog", "rain"),
            Old.Body("<par>See <doclink document='00000001000000000000000000000000' description='the permit'/>, <attachmentref name='PHOTO.BMP'/></par>")) with
        {
            Id = Id(4),
            Files = [Photo, new("PHOTO.BMP", "ATT7Q2KD.BMP", "other"u8.ToArray())],
        },
        Old.Document("Complaint", Of("DocNo", "C-5"), Of("Subject", "Otters"), Of("ComplaintFrom", "陳美玲"), Of("Phone", "07-555 0142"), Of("Topics", "Noise", "Otters"), Old.Body("<pardef id='1' list='bullet'/><par def='1'>they sing</par>")) with { Id = Id(5) },
        Old.Document("Letter", Of("DocNo", "L-6"), Of("Subject", "Tides"), Of("SendTo", "Everybody"), Of("DateSent", "12/03/2012"), Old.Body("<par>Hello</par>")) with { Id = Id(6), Files = [Photo] },
        Old.Document("Reply", Of("DocNo", "A-7"), Of("Subject", "Re: Otters"), Old.Body("<par>Yes, <run highlight='yellow'>every night</run></par>")) with { Id = Id(7), Parent = Id(5) },
    ];

    static Guid Id(int number) => new(number, 0, 0, new byte[8]);
}

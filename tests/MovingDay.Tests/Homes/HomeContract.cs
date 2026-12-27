using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Tests.Homes;

/// <summary>What every new home has to promise, the one in the browser's memory and the one in SQL Server.</summary>
public abstract class HomeContract
{
    static readonly DateTimeOffset Morning = new(2012, 3, 12, 9, 15, 0, 250, TimeSpan.FromHours(8));
    static readonly Guid First = Guid.Parse("431A199A6FCC9C0985256A54005041A1");
    static readonly Guid Second = Guid.Parse("7711199A6FCC9C0985256A54005041A1");

    static CancellationToken Stop => TestContext.Current.CancellationToken;

    /// <summary>A new home with nothing in it.</summary>
    protected abstract Task<INewHome> EmptyAsync();

    /// <summary>Somebody who can change that home behind the mover's back.</summary>
    protected abstract IVandal Vandal(INewHome home);

    [Fact]
    public async Task A_permit_comes_back_as_it_was()
    {
        var stored = await SaveAndReadAsync(With(new BerthPermit
        {
            Boat = "Zoë",
            Owner = "Nguyễn Thị Hoa",
            Berth = "B-14",
            LengthInMetres = 12.5m,
            StartsOn = new DateOnly(2012, 4, 1),
            EndsOn = new DateOnly(2013, 3, 31),
            Fee = 1250.80m,
            Status = "Approved",
            ApprovedBy = "CN=Rosa Lindqvist/O=PortOtter",
        }));

        Assert.Equal("BerthPermit", stored.Kind);
        AssertColumns(stored, ("Boat", "Zoë"), ("Owner", "Nguyễn Thị Hoa"), ("Berth", "B-14"), ("LengthInMetres", 12.5m), ("StartsOn", new DateOnly(2012, 4, 1)),
            ("EndsOn", new DateOnly(2013, 3, 31)), ("Fee", 1250.80m), ("Status", "Approved"), ("ApprovedBy", "CN=Rosa Lindqvist/O=PortOtter"));
    }

    [Fact]
    public async Task What_all_kinds_have_in_common_comes_back_as_it_was()
    {
        var record = With(new Letter { Recipient = "陳美玲 🦦", SentOn = new DateOnly(2012, 3, 13) });
        record.Body = "<p>" + new string('x', 9000) + "</p>"; // longer than a normal text column
        record.AnswerTo = Second;
        record.ReplacedBy = Second;
        record.Files = [new("PHOTO.BMP", 3, new string('a', 64)), new("PHOTO.BMP", 4, new string('b', 64))];
        record.Readers = ["CN=Rosa Lindqvist/O=PortOtter", "[Safety]"];
        record.Links = [Second, First, Second];
        record.Decisions = [new("DateSent", "31.02.2012", "", "CN=Rosa Lindqvist/O=PortOtter", Morning)];
        record.OtherFields = [new("Remarks", "ask Rosa")];

        var stored = await SaveAndReadAsync(record);

        Assert.Equal((First, "Letter"), (stored.Id, stored.Kind));
        AssertColumns(stored, ("Version", 3), ("Number", "L-7"), ("Title", "Moorings"), ("Body", record.Body), ("CreatedAt", Morning), ("CreatedBy", "CN=Priya Nair/O=PortOtter"),
            ("ChangedAt", Morning.AddDays(1)), ("ChangedBy", "CN=Ben Achterberg/O=PortOtter"), ("AnswerTo", Second), ("ReplacedBy", Second), ("Recipient", "陳美玲 🦦"), ("SentOn", new DateOnly(2012, 3, 13)));
        Assert.Equal(record.Files, stored.Files);
        Assert.Equal(record.Readers, stored.Readers.Order(StringComparer.Ordinal));
        Assert.Equal(record.Links, stored.Links);
        Assert.Equal(record.Decisions, stored.Decisions);
        Assert.Equal(record.OtherFields, stored.OtherFields);
    }

    [Fact]
    public async Task Moments_keep_their_hundredths_and_their_time_zone()
    {
        var stored = await SaveAndReadAsync(With(new Incident { HappenedAt = Morning, Place = "Slipway", Injured = 0, Witnesses = ["José Muñoz", "Old; Ibrahim"] }));

        var happened = Assert.IsType<DateTimeOffset>(stored.Columns["HappenedAt"]);
        Assert.Equal((Morning, TimeSpan.FromHours(8)), (happened, happened.Offset));
        AssertColumns(stored, ("Place", "Slipway"), ("Injured", 0));
        Assert.Equal(["José Muñoz", "Old; Ibrahim"], Assert.IsAssignableFrom<IEnumerable<string>>(stored.Columns["Witnesses"]));
    }

    [Fact]
    public async Task Repairs_complaints_and_replies_have_their_own_columns_and_empty_ones_stay_empty()
    {
        var home = await EmptyAsync();
        var repair = With(new RepairOrder { Place = "Pier 3", Supplier = "Holm", Cost = 480.5m, IsUrgent = true, DueOn = new DateOnly(2012, 3, 20), DoneAt = Morning, Crew = ["CN=Ben/O=PortOtter"] });
        var complaint = With(new Complaint { From = "陳美玲", Phone = "07-555 0142", Topics = ["Noise", "Otters"] }, Second);
        var reply = With(new Reply(), Guid.Parse("99AA199A6FCC9C0985256A54005041A1"));
        reply.Number = null;
        foreach (var record in (OfficeRecord[])[repair, complaint, reply])
        {
            await home.ListAsync([Listed(record.Id)], Stop);
            Assert.True(await home.SaveAsync(record, Stop));
        }

        AssertColumns(await FindAsync(home, repair.Id), ("Place", "Pier 3"), ("Supplier", "Holm"), ("Cost", 480.5m), ("IsUrgent", true), ("DueOn", new DateOnly(2012, 3, 20)), ("DoneAt", Morning));
        AssertColumns(await FindAsync(home, complaint.Id), ("From", "陳美玲"), ("Phone", "07-555 0142"));
        Assert.Equal(["Noise", "Otters"], Assert.IsAssignableFrom<IEnumerable<string>>((await FindAsync(home, complaint.Id)).Columns["Topics"]));
        AssertColumns(await FindAsync(home, reply.Id), ("Number", null), ("AnswerTo", null));
    }

    [Fact]
    public async Task Saving_the_same_version_again_changes_nothing()
    {
        var home = await EmptyAsync();
        await home.ListAsync([Listed(First)], Stop);

        Assert.True(await home.SaveAsync(With(new Letter { Recipient = "Ben" }), Stop));
        Assert.False(await home.SaveAsync(With(new Letter { Recipient = "somebody else" }), Stop));

        AssertColumns(await FindAsync(home, First), ("Recipient", "Ben"));
        Assert.Equal(PackingState.Moved, (await home.PackingListAsync(Stop))[First].State);
    }

    [Fact]
    public async Task A_newer_version_replaces_everything_and_an_older_one_nothing()
    {
        var home = await EmptyAsync();
        var old = With(new Letter { Recipient = "Ben" });
        old.Files = [new("a.txt", 1, new string('a', 64)), new("b.txt", 1, new string('b', 64))];
        old.Readers = ["[Safety]"];
        var newer = With(new Letter { Recipient = "Rosa" });
        newer.Version = 4;
        newer.Files = [new("c.txt", 1, new string('c', 64))];

        await home.ListAsync([Listed(First)], Stop);
        await home.SaveAsync(old, Stop);
        await home.ListAsync([Listed(First, version: 4)], Stop);
        Assert.Equal(PackingState.Waiting, (await home.PackingListAsync(Stop))[First].State);
        Assert.True(await home.SaveAsync(newer, Stop));
        Assert.False(await home.SaveAsync(old, Stop));

        var stored = await FindAsync(home, First);
        AssertColumns(stored, ("Version", 4), ("Recipient", "Rosa"));
        Assert.Equal(["c.txt"], stored.Files.Select(file => file.Name));
        Assert.Empty(stored.Readers);
    }

    [Fact]
    public async Task A_late_older_version_does_not_count_while_the_newer_one_is_still_waiting()
    {
        var home = await EmptyAsync();
        await home.ListAsync([Listed(First, version: 4)], Stop);

        Assert.False(await home.SaveAsync(With(new Letter { Recipient = "Ben" }), Stop));
        Assert.Null(await home.FindAsync(First, Stop));
    }

    [Fact]
    public async Task An_older_list_does_not_send_a_record_back()
    {
        var home = await EmptyAsync();
        await home.ListAsync([Listed(First, version: 3)], Stop);
        await home.SaveAsync(With(new Letter()), Stop);

        await home.ListAsync([Listed(First, version: 2), Listed(First, version: 3)], Stop);

        Assert.Equal((3, PackingState.Moved), ((await home.PackingListAsync(Stop))[First].Version, (await home.PackingListAsync(Stop))[First].State));
    }

    [Fact]
    public async Task A_record_that_is_held_keeps_its_questions_until_it_moves()
    {
        var home = await EmptyAsync();
        await home.ListAsync([Listed(First)], Stop);

        await home.HoldAsync(First, 3, [new(First, "DateSent", "31.02.2012", Why.UnclearDate)], Stop);
        var line = (await home.PackingListAsync(Stop))[First];
        Assert.Equal(PackingState.Held, line.State);
        Assert.Equal([new Question(First, "DateSent", "31.02.2012", Why.UnclearDate)], line.Questions);

        await home.SaveAsync(With(new Letter()), Stop);
        line = (await home.PackingListAsync(Stop))[First];
        Assert.Equal(PackingState.Moved, line.State);
        Assert.Empty(line.Questions);
    }

    [Fact]
    public async Task A_record_that_moved_is_not_held_by_somebody_who_comes_late()
    {
        var home = await EmptyAsync();
        await home.ListAsync([Listed(First)], Stop);
        await home.SaveAsync(With(new Letter()), Stop);

        await home.HoldAsync(First, 3, [new(First, "DateSent", "31.02.2012", Why.UnclearDate)], Stop);

        Assert.Equal(PackingState.Moved, (await home.PackingListAsync(Stop))[First].State);
    }

    [Fact]
    public async Task It_counts_how_many_records_wait_and_how_many_have_moved()
    {
        var home = await EmptyAsync();
        Assert.Equal(0, (await home.CountAsync(Stop)).Values.Sum());

        await home.ListAsync([Listed(First), Listed(Second), Listed(Guid.NewGuid()), Listed(Guid.NewGuid())], Stop);
        await home.SaveAsync(With(new Letter()), Stop);
        await home.HoldAsync(Second, 3, [new(Second, "DateSent", "31.02.2012", Why.UnclearDate)], Stop);

        var count = await home.CountAsync(Stop);
        Assert.Equal((2, 1, 1), (count[PackingState.Waiting], count[PackingState.Moved], count[PackingState.Held]));
    }

    [Fact]
    public async Task A_damaged_copy_can_be_moved_again()
    {
        var home = await EmptyAsync();
        await home.ListAsync([Listed(First)], Stop);
        await home.SaveAsync(With(new Letter { Recipient = "B?n" }), Stop);

        await home.MoveAgainAsync([First], Stop);

        Assert.True(await home.SaveAsync(With(new Letter { Recipient = "Ben" }), Stop));
        AssertColumns(await FindAsync(home, First), ("Recipient", "Ben"));
    }

    [Fact]
    public async Task A_file_is_stored_once_under_its_hash()
    {
        var home = await EmptyAsync();
        var hash = "6ef7c9b15ecdd69083724b84cfdc2100351963488b51b4ea2fcbddf493fbec94";

        Assert.Null(await home.FileAsync(hash, Stop));
        await home.StoreAsync(hash, "high"u8.ToArray(), Stop);
        await home.StoreAsync(hash, "high"u8.ToArray(), Stop);

        Assert.Equal("high"u8.ToArray(), (await home.FileAsync(hash, Stop))!.Value.ToArray());
    }

    [Fact]
    public async Task Storing_a_file_again_repairs_it()
    {
        var home = await EmptyAsync();
        var hash = "6ef7c9b15ecdd69083724b84cfdc2100351963488b51b4ea2fcbddf493fbec94";
        await home.StoreAsync(hash, "high"u8.ToArray(), Stop);
        await Vandal(home).ChangeFileAsync(hash, "hi"u8.ToArray(), Stop);
        Assert.Equal("hi"u8.ToArray(), (await home.FileAsync(hash, Stop))!.Value.ToArray());

        await home.StoreAsync(hash, "high"u8.ToArray(), Stop);

        Assert.Equal("high"u8.ToArray(), (await home.FileAsync(hash, Stop))!.Value.ToArray());
    }

    [Fact]
    public async Task When_two_movers_save_the_same_record_only_one_of_them_does()
    {
        var home = await EmptyAsync();
        await home.ListAsync([Listed(First)], Stop);

        var saved = await Task.WhenAll(Enumerable.Range(1, 8).Select(number => Task.Run(() =>
        {
            var letter = With(new Letter { Recipient = $"Mover {number}" });
            letter.Files = [new($"{number}.txt", 1, new string('a', 64))];
            return home.SaveAsync(letter, Stop);
        }, Stop)));

        Assert.Single(saved, done => done);
        Assert.Single((await FindAsync(home, First)).Files);
    }

    static T With<T>(T record, Guid? id = null) where T : OfficeRecord
    {
        record.Id = id ?? First;
        record.Version = 3;
        record.Number = "L-7";
        record.Title = "Moorings";
        record.CreatedAt = Morning;
        record.CreatedBy = "CN=Priya Nair/O=PortOtter";
        record.ChangedAt = Morning.AddDays(1);
        record.ChangedBy = "CN=Ben Achterberg/O=PortOtter";
        return record;
    }

    static ListedRecord Listed(Guid id, int version = 3) => new(id, version, "Letter", 0);

    async Task<StoredRecord> SaveAndReadAsync(OfficeRecord record)
    {
        var home = await EmptyAsync();
        await home.ListAsync([Listed(record.Id)], Stop);
        Assert.True(await home.SaveAsync(record, Stop));
        return await FindAsync(home, record.Id);
    }

    static async Task<StoredRecord> FindAsync(INewHome home, Guid id)
    {
        var found = await home.FindAsync(id, Stop);
        Assert.NotNull(found);
        return found;
    }

    static void AssertColumns(StoredRecord stored, params (string Name, object? Value)[] columns) =>
        Assert.Equal(columns, columns.Select(column => (column.Name, stored.Columns[column.Name])));
}

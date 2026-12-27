using MovingDay.Checking;
using MovingDay.Moving;
using MovingDay.Notes;
using static MovingDay.Notes.NotesItem;
using static MovingDay.Tests.SmallOffice;

namespace MovingDay.Tests.Checking;

public class AccidentTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    static readonly NotesDocument[] Office =
    [
        .. Documents,
        Old.Document("Repair Order", Of("DocNo", "R-8"), Of("Subject", "Ropes & chains"), Of("Cost", "as agreed"),
            Old.Body("<par>Cost: <run><font style='strikethrough'/>RM 300</run> RM 450</par><par>Thanks</par>")) with { Id = Id(8) },
        Old.Document("Permit", Of("DocNo", "P-9"), Of("Subject", "Waiting for a berth"), Of("BoatLength", 5m)) with { Id = Id(9) },
    ];

    static readonly Answer Agreed = new(Id(8), "Cost", "as agreed", "450.00", "Rosa Lindqvist/Harbour/PortOtter", DateTimeOffset.UnixEpoch);

    public static TheoryData<string> Names => [.. Accidents.All.Select(accident => accident.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_checker_finds_every_accident_and_moving_again_repairs_it(string name)
    {
        var victims = 0;
        foreach (var document in Office)
        {
            var (home, office) = await MovedAsync(Office, Agreed);
            if (Accidents.Named(name).On((await home.FindAsync(document.Id, Stop))!) is not { } damage) continue;
            victims++;

            await damage.DoAsync(home, home, Stop);
            var result = await Checker.CheckAsync(office, home, Stop);

            Assert.False(result.IsComplete);
            var found = result.Different.SelectMany(record => record.Differences).Select(fact => fact.Name).ToList();
            if (result.Missing.Count > 0) found.Add("Missing");
            if (result.Extra.Count > 0) found.Add("Extra");
            Assert.Contains(damage.Fact, found);

            foreach (var extra in result.Extra) await home.RemoveAsync(extra, Stop);
            await home.MoveAgainAsync([.. result.Missing, .. result.Different.Select(record => record.Id)], Stop);
            await new Mover(home, new Patience()).MoveAsync(office, workers: 1, Stop);
            Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);
        }

        Assert.NotEqual(0, victims);
    }

    [Theory]
    [InlineData("comma", 1, "Fee")] // RM 1,250.00 becomes RM 1.25
    [InlineData("swapped", 1, "StartsOn")]
    [InlineData("day", 1, "StartsOn")]
    [InlineData("zone", 1, "CreatedAt")]
    [InlineData("cut", 8, "Body")]
    [InlineData("letters", 1, "Owner")] // Zoë survives in a Western European column, Nguyễn doesn't
    [InlineData("first-only", 3, "Crew")]
    [InlineData("file-lost", 4, "File 1")]
    [InlineData("file-half", 4, "File 1")]
    [InlineData("same-name", 4, "File 1")]
    [InlineData("public", 4, "Readers")]
    [InlineData("orphan", 7, "AnswerTo")]
    [InlineData("link", 4, "Links")]
    [InlineData("crossed-out", 8, "Body")]
    [InlineData("ampersand", 8, "Title")]
    [InlineData("phone", 5, "Phone")]
    [InlineData("author", 1, "CreatedBy")]
    [InlineData("zero", 9, "Fee")]
    [InlineData("zero", 6, null)]
    [InlineData("field", 4, "OtherFields")]
    [InlineData("guess", 8, "Cost")]
    [InlineData("lost", 1, "Missing")]
    [InlineData("twice", 1, "Extra")]
    [InlineData("phone", 1, null)]
    [InlineData("same-name", 6, null)]
    [InlineData("orphan", 1, null)]
    [InlineData("comma", 3, null)] // RM 300 has no comma
    public async Task An_accident_happens_only_to_a_record_that_has_what_it_damages(string name, int record, string? fact)
    {
        var (home, _) = await MovedAsync(Office, Agreed);

        Assert.Equal(fact, Accidents.Named(name).On((await home.FindAsync(Id(record), Stop))!)?.Fact);
    }

    [Fact]
    public async Task Every_accident_is_told_in_plain_words()
    {
        var (home, _) = await MovedAsync(Office, Agreed);

        Assert.Equal(Accidents.All.Count, Accidents.All.Select(accident => accident.Name).Distinct().Count());
        Assert.All(Accidents.All, accident => Assert.EndsWith("?", accident.WhatIf));
        Assert.All(Accidents.All, accident => Assert.EndsWith(".", accident.Story));
        Assert.InRange(Accidents.All.Count(accident => accident.On(home.FindAsync(Id(4), Stop).Result!) is not null), 10, 20);
    }
}

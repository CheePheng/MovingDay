using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Records;
using static MovingDay.Tests.SmallOffice;

namespace MovingDay.Tests.Checking;

/// <summary>
/// If the mover leaves something out and the checker doesn't look there either, then nobody ever hears about it. So both have to know what
/// they haven't used.
/// </summary>
public class NothingIsOverlookedTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("<item name='SendTo'><text>Holm</text></item><item name='SendTo'><text>The Rowing Club</text></item>", "SendTo", "The Rowing Club")] // twice
    [InlineData("<item name='Body'><text>The pier is closed.</text></item>", "Body", "The pier is closed.")] // without any formatting
    public async Task A_value_that_has_no_place_is_kept_as_it_was(string item, string name, string text)
    {
        var (home, office) = await MovedAsync(item);
        var stored = (await home.FindAsync(Old.Id, Stop))!;
        Assert.Equal([new OtherField(name, text)], stored.OtherFields);
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        await home.ChangeAsync(stored with { OtherFields = [] }, Stop);
        Assert.Equal(["OtherFields"], await DifferencesAsync(office, home));
    }

    [Theory]
    [InlineData("<item name='SendTo'><richtext><par>The Rowing Club</par></richtext></item>", "SendTo", "The Rowing Club")] // formatted, where a plain text should be
    [InlineData("<item name='Body'><richtext><par>one</par></richtext></item><item name='Body'><richtext><par>two</par></richtext></item>", "Body", "two")]
    [InlineData("<item name='Remarks'><itemdata type='600'>cGFpZCBpbiBjYXNo</itemdata></item>", "Remarks", "itemdata")]
    [InlineData("<item name='Total'><formula>1+1</formula></item>", "Total", "formula")]
    [InlineData("<item name='Body'><richtext><pardef id='1' list='check'/><par def='1'>gas is off</par></richtext></item>", "Body", "list=check")]
    [InlineData("<item name='Body'><richtext><pardef id='1' hide='read'/><par def='1'>He never pays.</par></richtext></item>", "Body", "hide=read")]
    [InlineData("<item name='Body'><richtext><table><tablerow tablabel='Winter'><tablecell><par>-</par></tablecell></tablerow></table></richtext></item>", "Body", "tablabel=Winter")]
    public async Task What_nobody_can_read_needs_somebody_who_agreed(string item, string field, string oldText)
    {
        var (asking, office) = await MovedAsync(item);
        Assert.Equal([new Question(Old.Id, field, oldText, Why.UnknownContent)], (await asking.PackingListAsync(Stop))[Old.Id].Questions);

        var (home, _) = await MovedAsync(item, new Answer(Old.Id, field, oldText, "Go on without it", "Rosa", default));
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        await home.ChangeAsync((await home.FindAsync(Old.Id, Stop))! with { Decisions = [] }, Stop);
        Assert.Equal([field], await DifferencesAsync(office, home));
    }

    [Fact]
    public async Task Everybody_who_changed_a_record_is_kept()
    {
        // The new home has a column for the first one, and one for the last.
        var letter = Old.Document("Letter") with { ChangedBy = ["CN=Priya Nair/O=PortOtter", "CN=Rosa Lindqvist/O=PortOtter", "CN=Ben Achterberg/O=PortOtter"] };
        var (home, office) = await MovedAsync([letter]);
        var stored = (await home.FindAsync(Old.Id, Stop))!;
        Assert.Equal([new OtherField("$UpdatedBy", "CN=Priya Nair/O=PortOtter; CN=Rosa Lindqvist/O=PortOtter; CN=Ben Achterberg/O=PortOtter")], stored.OtherFields);
        Assert.True((await Checker.CheckAsync(office, home, Stop)).IsComplete);

        await home.ChangeAsync(stored with { OtherFields = [] }, Stop);
        Assert.Equal(["OtherFields"], await DifferencesAsync(office, home));
    }

    static async Task<IEnumerable<string>> DifferencesAsync(OldOffice office, INewHome home) =>
        (await Checker.CheckAsync(office, home, Stop)).Different.SelectMany(record => record.Differences).Select(fact => fact.Name);
}

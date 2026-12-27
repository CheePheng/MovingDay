using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Office;
using MovingDay.Records;

namespace MovingDay.Tests.Checking;

/// <summary>Changes every single value of 600 records, one at a time. A checker that overlooks one of them would overlook a mistake, too.</summary>
public class EveryValueTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_checker_notices_every_single_change()
    {
        var office = InventedOffice.Big(600, seed: 11);
        var old = office.Answered();
        var home = new MemoryHome();
        await new Mover(home, new Patience()).MoveAsync(old, workers: 1, Stop);
        var background = new Background(old);

        var tried = 0;
        var overlooked = new SortedSet<string>();
        using var export = old.Boxes.Single().Open();
        foreach (var document in Checker.Documents(export))
        {
            var id = Checker.Id(document);
            var record = (await home.FindAsync(id, Stop))!;
            var contents = await Checker.OpenAsync(home, record.Files.Select(file => file.Sha256).Distinct(), Stop);
            Assert.Empty(Checker.Compare(document, record, contents, background).Differences);
            foreach (var (what, changed) in Changes(record))
            {
                tried++;
                if (!Checker.Compare(document, changed, contents, background).Differences.Any()) overlooked.Add($"{record.Kind}: {what}");
            }
        }

        Assert.Empty(overlooked);
        Assert.InRange(tried, 15_000, 25_000);
    }

    static IEnumerable<(string What, StoredRecord Changed)> Changes(StoredRecord record)
    {
        foreach (var (column, value) in record.Columns)
        {
            yield return ($"{column} is something else", With(column, Other(column, value)));
            if (value is not (null or bool or "" or IReadOnlyList<string>)) yield return ($"{column} is empty", With(column, null));
        }

        foreach (var file in record.Files)
        {
            yield return ("a file has another name", record with { Files = Replace(record.Files, file, file with { Name = $"{file.Name}x" }) });
            yield return ("a file has another size", record with { Files = Replace(record.Files, file, file with { Size = file.Size + 1 }) });
            yield return ("a file has another content", record with { Files = Replace(record.Files, file, file with { Sha256 = new string([.. file.Sha256.Reverse()]) }) });
            yield return ("a file is not there", record with { Files = [.. record.Files.Where(it => it != file)] });
        }

        foreach (var name in record.Readers) yield return ("a reader is not there", record with { Readers = [.. record.Readers.Where(it => it != name)] });
        yield return ("there is a reader too many", record with { Readers = [.. record.Readers, "Somebody"] });
        foreach (var link in record.Links) yield return ("a link is not there", record with { Links = [.. record.Links.Where(it => it != link)] });
        yield return ("there is a link too many", record with { Links = [.. record.Links, Guid.NewGuid()] });
        foreach (var field in record.OtherFields) yield return ("another field is not there", record with { OtherFields = [.. record.OtherFields.Where(it => it != field)] });
        yield return ("there is another field too many", record with { OtherFields = [.. record.OtherFields, new OtherField("Weather", "fog")] });

        foreach (var decision in record.Decisions)
        {
            yield return ("a decision is not there", record with { Decisions = [.. record.Decisions.Where(it => it != decision)] });
            yield return ("a decision is about another field", record with { Decisions = Replace(record.Decisions, decision, decision with { Field = $"{decision.Field}x" }) });
            yield return ("a decision says something else", record with { Decisions = Replace(record.Decisions, decision, decision with { NewText = $"{decision.NewText}!" }) });
            yield return ("somebody else made a decision", record with { Decisions = Replace(record.Decisions, decision, decision with { DecidedBy = "Somebody" }) });
            yield return ("a decision was made on another day", record with { Decisions = Replace(record.Decisions, decision, decision with { DecidedAt = decision.DecidedAt.AddDays(1) }) });
            yield return ("a decision is about another text", record with { Decisions = Replace(record.Decisions, decision, decision with { OldText = $"{decision.OldText}x" }) });
        }

        yield return ("there is a decision too many", record with { Decisions = [.. record.Decisions, new Decision("Fee", "as agreed", "", "Somebody", default)] });
        yield return ("it is of another kind", record with { Kind = record.Kind == "Letter" ? "Reply" : "Letter" });

        StoredRecord With(string column, object? value) => record with { Columns = new Dictionary<string, object?>(record.Columns) { [column] = value } };
    }

    static object Other(string column, object? value) => value switch
    {
        string text => column == "Body" ? $"{text}<p>!</p>" : $"{text}!",
        decimal amount => amount + 0.01m,
        int number => number + 1,
        bool yes => !yes,
        DateOnly day => day.AddDays(-1),
        DateTimeOffset moment => moment.AddMilliseconds(10),
        Guid => Guid.NewGuid(),
        IReadOnlyList<string> list => list.Append("somebody").ToList(),
        null when column is "Fee" or "Cost" or "LengthInMetres" => 0m,
        null when column is "Injured" => 0,
        null when column is "AnswerTo" or "ReplacedBy" => Guid.NewGuid(),
        null when column is "HappenedAt" or "DoneAt" => DateTimeOffset.UnixEpoch,
        null when column.EndsWith("On", StringComparison.Ordinal) => new DateOnly(2000, 1, 1),
        _ => "?",
    };

    static List<T> Replace<T>(IEnumerable<T> list, T old, T other)
        where T : notnull => [.. list.Select(it => it.Equals(old) ? other : it)];
}

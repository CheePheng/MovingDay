using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Notes;
using MovingDay.Office;
using MovingDay.Records;

namespace MovingDay.Tests.Office;

public class InventedOfficeTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public void The_same_seed_makes_the_same_office()
    {
        Assert.Equal(Export(InventedOffice.Small()), Export(InventedOffice.Small()));
        Assert.NotEqual(Export(InventedOffice.Big(400, seed: 1)), Export(InventedOffice.Big(400, seed: 2)));
    }

    [Fact]
    public async Task The_small_office_needs_four_decisions_and_then_everything_moves()
    {
        var office = InventedOffice.Small();
        var home = new MemoryHome();

        var first = await new Mover(home, new Patience()).MoveAsync(office.Export(), workers: 1, Stop);
        var questions = first.Held.SelectMany(line => line.Questions).Distinct().ToList();
        Assert.Equal(312, office.Records.Count);
        Assert.Equal([Why.UnclearDate, Why.UnclearAmount, Why.TwoVersions, Why.UnreadableFile], questions.Select(question => question.Why).Order());
        Assert.Equal((5, 307), (first.Held.Count, first.Moved)); // two versions of a record wait for the same answer

        var second = await new Mover(home, new Patience(), office.Answers).MoveAsync(office.Export(), workers: 1, Stop);
        Assert.Equal((5, true), (second.Moved, second.IsComplete));
        Assert.True((await Checker.CheckAsync(office.Export(), home, Stop)).IsComplete);
    }

    /// <summary>Because the office is invented, somebody knows what its records really mean, whatever notation they are in. Neither the mover nor the checker gets to see this.</summary>
    [Fact]
    public async Task What_arrives_is_what_the_office_had_meant()
    {
        var office = InventedOffice.Big(3000, seed: 5);
        var home = new MemoryHome();
        Assert.True((await new Mover(home, new Patience(), office.Answers).MoveAsync(office.Export(), workers: 1, Stop)).IsComplete);

        var facts = 0;
        foreach (var record in office.Records)
        {
            var stored = (await home.FindAsync(record.Document.Id, Stop))!;
            foreach (var (column, meant) in record.Meaning)
            {
                Assert.True(Same(meant, stored.Columns[column]), $"{record.Document.Form} {column}: {Shown(meant)}, but {Shown(stored.Columns[column])} arrived");
                facts++;
            }
        }

        Assert.InRange(facts, 15_000, 60_000);
        Assert.True((await Checker.CheckAsync(office.Export(), home, Stop)).IsComplete);
    }

    [Fact]
    public void A_big_office_has_everything_that_makes_a_move_hard()
    {
        var office = InventedOffice.Big(3000, seed: 5);
        var documents = office.Records.Select(record => record.Document).ToList();
        var texts = documents.SelectMany(document => document.Items).SelectMany(item => item.Texts).ToHashSet();
        var dxl = System.Text.Encoding.UTF8.GetString(Export(office));

        Assert.Equal(3000, documents.Select(document => document.Id).Distinct().Count());
        Assert.Equal(["Berth Permit", "Complaint", "Incident Report", "Letter", "Permit", "Repair Order", "Reply"], documents.Select(document => document.Form).Distinct().Order());
        Assert.InRange(documents.Sum(document => document.Files.Count), 700, 1200);
        Assert.True(documents.SelectMany(document => document.Files).Select(file => Convert.ToHexString(file.Bytes.Span)).Distinct().Count() > 500);
        Assert.Contains(documents, document => document.Files.Count > 1 && document.Files.Select(file => file.Name).Distinct().Count() < document.Files.Count);
        Assert.Contains(documents, document => document.Readers.Any());
        Assert.Contains("RM 300/-", texts);
        Assert.Contains(texts, text => text.Contains("Nguyễn", StringComparison.Ordinal));
        Assert.Contains(texts, text => text.Contains("陳美玲", StringComparison.Ordinal));
        foreach (var part in (string[])["<table", "strikethrough", "<doclink", "highlight=", "list='bullet'", "list='number'", "<break/>", "<attachmentref", "<urllink", "+01</", "+02</", "+08</"])
            Assert.True(dxl.Contains(part.Replace('\'', '"'), StringComparison.Ordinal), part);

        // It has all sorts of trouble, too, and an answer to every question.
        Assert.InRange(office.Answers.Count, 15, 60);
        Assert.Equal(["Record", "Version"], office.Answers.Select(answer => answer.Field).Where(field => field is "Record" or "Version").Distinct().Order());
    }

    [Fact]
    public async Task Every_accident_can_happen_in_the_small_office()
    {
        var office = InventedOffice.Small();
        var home = new MemoryHome();
        await new Mover(home, new Patience(), office.Answers).MoveAsync(office.Export(), workers: 1, Stop);
        var stored = new List<StoredRecord>();
        await foreach (var record in home.AllAsync(Stop)) stored.Add(record);

        Assert.All(Accidents.All, accident => Assert.Contains(stored, record => accident.On(record) is not null));
        Assert.All(office.Stars, star => Assert.InRange(Accidents.All.Count(accident => accident.On(stored.Single(record => record.Id == star)) is not null), 6, 22));
    }

    [Fact]
    public async Task The_office_keeps_working_during_the_move_and_a_later_export_brings_the_rest()
    {
        var office = InventedOffice.Big(1000, seed: 3);
        var home = new MemoryHome();
        await new Mover(home, new Patience(), office.Answers).MoveAsync(office.Export(), workers: 1, Stop);

        var later = office.Later(changed: 40, added: 10);
        var rest = await new Mover(home, new Patience(), later.Answers).MoveAsync(later.Export(), workers: 1, Stop);

        Assert.Equal((50, true), (rest.Moved, rest.IsComplete));
        Assert.Equal((1010, 1010), (later.Records.Count, (await home.PackingListAsync(Stop)).Count));
        var check = await Checker.CheckAsync(later.Export(), home, Stop);
        Assert.Equal((1010, true), (check.Records, check.IsComplete));
    }

    [Fact]
    public void Pictures_and_documents_are_real_files()
    {
        var files = InventedOffice.Big(1000, seed: 3).Records.SelectMany(record => record.Document.Files).Where(file => file.IsReadable).ToList();

        Assert.All(files.Where(file => file.Name.EndsWith(".BMP", StringComparison.OrdinalIgnoreCase)), file =>
        {
            Assert.Equal("BM"u8.ToArray(), file.Bytes[..2].ToArray());
            Assert.Equal(file.Bytes.Length, BitConverter.ToInt32(file.Bytes.Span[2..6]));
        });
        Assert.All(files.Where(file => file.Name.EndsWith(".PDF", StringComparison.OrdinalIgnoreCase)), file =>
        {
            var text = System.Text.Encoding.Latin1.GetString(file.Bytes.Span);
            Assert.StartsWith("%PDF-1.4", text);
            var table = int.Parse(text[(text.IndexOf("startxref", StringComparison.Ordinal) + 10)..].Split('\n')[0]);
            Assert.Equal("xref", text[table..(table + 4)]);
        });
    }

    static byte[] Export(InventedOffice office)
    {
        var all = new MemoryStream();
        foreach (var box in office.Export().Boxes)
        {
            using var stream = box.Open();
            stream.CopyTo(all);
        }

        return all.ToArray();
    }

    static bool Same(object? meant, object? arrived) => meant is IEnumerable<string> list ? arrived is IEnumerable<string> other && list.SequenceEqual(other) : Equals(meant, arrived);

    static string Shown(object? value) => value is IEnumerable<string> list and not string ? string.Join(" | ", list) : $"{value ?? "nothing"}";
}

using System.Text;
using MovingDay.Homes;
using MovingDay.Notes;
using static MovingDay.Notes.NotesItem;

namespace MovingDay.Tests.Notes;

public class DxlWriterTests
{
    [Fact]
    public void What_it_writes_the_reader_reads()
    {
        var document = Old.Document("Incident Report",
            Of("Subject", "  Fog horn & <otters>  "), Of("Place", "Pier 3\nBerth 12"), Of("Witnesses", "José Muñoz", "陳美玲"), Of("Injured", 1.5m), Of("Readings", 3m, -0.015m),
            Of("HappenedAt", NotesTime.Parse("20120311T234500,52+08")), Of("Tides", Old.Day(2012, 3, 11), Old.Day(2012, 3, 12)), Of("Empty", ""),
            Of("DocReaders", "[Safety]") with { IsReaders = true, IsNames = true },
            Old.Body("<par>Two photos: <attachmentref name='PHOTO.BMP' displayname='PHOTO.BMP'/><attachmentref name='ATT7Q2KD.BMP' displayname='PHOTO.BMP'/></par>")) with
        {
            Parent = Old.OtherId,
            IsConflict = true,
            IsTruncated = true,
            Files = [new("PHOTO.BMP", "PHOTO.BMP", "first"u8.ToArray()), new("PHOTO.BMP", "ATT7Q2KD.BMP", "second"u8.ToArray())],
        };

        var read = DxlReader.Read(Written([document])).Single();

        Assert.Equal((document.Id, document.Version, document.Form, document.Created, document.Changed), (read.Id, read.Version, read.Form, read.Created, read.Changed));
        Assert.Equal((document.Parent, true, true), (read.Parent, read.IsConflict, read.IsTruncated));
        Assert.Equal(document.ChangedBy, read.ChangedBy);
        Assert.Equal(document.Items.Select(Plain), read.Items.Select(Plain));
        Assert.Equal(document.Files.Select(file => (file.Name, file.StoredAs, Encoding.UTF8.GetString(file.Bytes.Span))), read.Files.Select(file => (file.Name, file.StoredAs, Encoding.UTF8.GetString(file.Bytes.Span))));
    }

    [Fact]
    public void An_export_holds_any_number_of_documents()
    {
        var documents = Enumerable.Range(1, 50).Select(number => Old.Document("Letter", Of("Subject", $"Letter {number}")));

        Assert.Equal(50, DxlReader.Read(Written(documents)).Count());
        Assert.Empty(DxlReader.Read(Written([])));
    }

    [Fact]
    public void The_old_server_can_list_its_documents()
    {
        ListedRecord[] list = [new(Old.Id, 3, "Letter", 2), new(Old.OtherId, 4, "Fax; \"Cover\"", 0, Old.Id)];
        using var file = new StringWriter();

        OldList.Write(list, file);

        Assert.StartsWith("unid;sequence;form;files;version of\n431A199A6FCC9C0985256A54005041A1;3;Letter;2;\n", file.ToString(), StringComparison.Ordinal);
        Assert.Equal(list, OldList.Read(new StringReader(file.ToString())));
    }

    [Theory]
    [InlineData("431A199A6FCC9C0985256A54005041A1;3;Letter")]
    [InlineData("431A199A;3;Letter;2;")]
    [InlineData("431A199A6FCC9C0985256A54005041A1;three;Letter;2;")]
    public void A_line_of_the_list_that_makes_no_sense_is_an_error(string line)
    {
        var error = Assert.Throws<FormatException>(() => OldList.Read(new StringReader($"unid;sequence;form;files;version of\n{line}\n")));

        Assert.Contains("line 2", error.Message, StringComparison.Ordinal);
    }

    static MemoryStream Written(IEnumerable<NotesDocument> documents)
    {
        var export = new MemoryStream();
        DxlWriter.Write(documents, export);
        return new MemoryStream(export.ToArray());
    }

    static string Plain(NotesItem item) => $"{item.Name} {item.IsNames} {item.IsReaders}: {string.Join('|', item.Texts)} {string.Join('|', item.Numbers)} {string.Join('|', item.Times)} {item.RichText}";
}

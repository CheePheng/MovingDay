using System.Text;
using MovingDay.Notes;

namespace MovingDay.Tests.Notes;

public class DxlReaderTests
{
    [Fact]
    public void It_reads_the_sample_from_the_documentation()
    {
        var document = Read("""
            <document form='Customers'>
             <noteinfo noteid='942' unid='431A199A6FCC9C0985256A54005041A1' sequence='1'>
              <created><datetime dst='true'>20010522T103636,81-04</datetime></created>
              <modified><datetime dst='true'>20010522T103709,78-04</datetime></modified>
              <revised><datetime dst='true'>20010522T103709,77-04</datetime></revised>
              <lastaccessed><datetime dst='true'>20010522T103709,77-04</datetime></lastaccessed>
              <addedtofile><datetime dst='true'>20010522T103709,77-04</datetime></addedtofile>
             </noteinfo>
             <updatedby><name>CN=Michelle Lally/OU=CAM/O=Acme</name></updatedby>
             <item name='date'><datetime>20010601</datetime></item>
             <item name='name'><text>Harry Hill</text></item>
            </document>
            """);

        Assert.Equal(Guid.Parse("431A199A6FCC9C0985256A54005041A1"), document.Id);
        Assert.Equal(1, document.Version);
        Assert.Equal("Customers", document.Form);
        Assert.Equal(new DateTimeOffset(2001, 5, 22, 10, 36, 36, 810, TimeSpan.FromHours(-4)), document.Created.Instant);
        Assert.Equal(new DateTimeOffset(2001, 5, 22, 10, 37, 9, 770, TimeSpan.FromHours(-4)), document.Changed.Instant);
        Assert.Equal(["CN=Michelle Lally/OU=CAM/O=Acme"], document.ChangedBy);
        Assert.Equal(new DateOnly(2001, 6, 1), document.Times("date").Single().Date);
        Assert.Equal("Harry Hill", document.Text("name"));
    }

    [Fact]
    public void A_field_can_hold_one_value_or_a_list()
    {
        var document = Document("""
            <item name='One'><text>Noise</text></item>
            <item name='Many'><textlist><text>Noise</text><text>Otters</text></textlist></item>
            <item name='Fee'><number>1250.5</number></item>
            <item name='Readings'><numberlist><number>3</number><number>-1.5E-2</number></numberlist></item>
            <item name='Tides'><datetimelist><datetime>20010601</datetime><datetime>20010602</datetime></datetimelist></item>
            """);

        Assert.Equal(["Noise"], document.Texts("One"));
        Assert.Equal(["Noise", "Otters"], document.Texts("Many"));
        Assert.Equal([1250.5m], document.Numbers("Fee"));
        Assert.Equal([3m, -0.015m], document.Numbers("Readings"));
        Assert.Equal([new NotesTime(new DateOnly(2001, 6, 1)), new NotesTime(new DateOnly(2001, 6, 2))], document.Times("Tides"));
    }

    [Fact]
    public void Names_of_fields_ignore_case_as_in_Notes()
    {
        Assert.Equal("Zoë", Document("<item name='Boat'><text>Zoë</text></item>").Text("BOAT"));
    }

    [Fact]
    public void A_field_that_is_missing_and_one_that_is_empty_are_both_no_text()
    {
        var document = Document("<item name='Empty'><text/></item>");

        Assert.Null(document.Text("Empty"));
        Assert.Null(document.Text("Missing"));
        Assert.Empty(document.Texts("Missing"));
    }

    [Fact]
    public void A_line_break_in_a_plain_text_stays_a_line_break()
    {
        // Notes writes it as an element. Whoever reads only the characters gets "Pier 3Berth 12".
        Assert.Equal("Pier 3\nBerth 12", Document("<item name='Place'><text>Pier 3<break/>Berth 12</text></item>").Text("Place"));
    }

    [Fact]
    public void Text_is_not_trimmed_or_changed()
    {
        Assert.Equal("  Nguyễn & 陳美玲 <3  ", Document("<item name='T'><text>  Nguyễn &amp; 陳美玲 &lt;3  </text></item>").Text("T"));
    }

    [Fact]
    public void It_knows_who_may_read_a_document()
    {
        var document = Document("""
            <item name='DocReaders' readers='true' names='true'><textlist><text>CN=Rosa Lindqvist/O=PortOtter</text><text>[Safety]</text></textlist></item>
            <item name='MoreReaders' readers='true' names='true'><text>CN=Tan Wei Ming/O=PortOtter</text></item>
            <item name='Crew' names='true'><text>CN=Ben Achterberg/O=PortOtter</text></item>
            """);

        Assert.Equal(["CN=Rosa Lindqvist/O=PortOtter", "[Safety]", "CN=Tan Wei Ming/O=PortOtter"], document.Readers);
    }

    [Fact]
    public void An_answer_knows_its_question_and_a_conflict_its_record()
    {
        const string parent = "431A199A6FCC9C0985256A54005041A1";

        var answer = Read($"<document form='Reply' response='true' parent='{parent}'>{Info}</document>");
        var conflict = Read($"<document form='Letter' response='true' conflict='true' parent='{parent}'>{Info}</document>");

        Assert.Equal((Guid.Parse(parent), false), (answer.Parent, answer.IsConflict));
        Assert.Equal((Guid.Parse(parent), true), (conflict.Parent, conflict.IsConflict));
    }

    [Fact]
    public void It_sees_that_a_document_was_already_cut_in_the_old_database()
    {
        Assert.True(Read($"<document form='Letter' truncated='true'>{Info}</document>").IsTruncated);
        Assert.False(Document("").IsTruncated);
    }

    [Fact]
    public void A_file_has_the_name_that_people_saw()
    {
        // Two files called PHOTO.BMP in one document: Notes gives the second one a name of its own, and shows the right one.
        var document = Document($"""
            <item name='Body'><richtext><pardef id='1'/>
             <par def='1'><attachmentref name='PHOTO.BMP' displayname='PHOTO.BMP'/><attachmentref name='ATT7Q2KD.BMP' displayname='PHOTO.BMP'/></par>
            </richtext></item>
            {FileItem("PHOTO.BMP", "Zmlyc3Q=")}
            {FileItem("ATT7Q2KD.BMP", "c2Vj\n b25k")}
            """);

        Assert.Equal(["PHOTO.BMP", "PHOTO.BMP"], document.Files.Select(file => file.Name));
        Assert.Equal(["PHOTO.BMP", "ATT7Q2KD.BMP"], document.Files.Select(file => file.StoredAs));
        Assert.Equal(["first", "second"], document.Files.Select(file => Encoding.UTF8.GetString(file.Bytes.Span)));
    }

    [Fact]
    public void A_file_that_nobody_mentions_in_the_text_is_still_a_file()
    {
        Assert.Equal("permit.pdf", Document(FileItem("permit.pdf", "Zmlyc3Q=")).Files.Single().Name);
    }

    [Fact]
    public void It_reads_document_after_document_and_skips_the_design()
    {
        var export = Export($"<form name='Letter'/>{Letter(1)}<view name='All'><column/></view>{Letter(2)}{Letter(3)}");

        Assert.Equal(["Letter 1", "Letter 2", "Letter 3"], DxlReader.Read(export).Select(document => document.Text("Subject")));
    }

    [Fact]
    public void A_document_that_nobody_wants_is_passed_over_without_unpacking_it()
    {
        // The date in the second letter can't be read. Whoever unpacks it notices that.
        var export = Export(Letter(1) + Unreadable(2) + Letter(3));
        var asked = new List<(Guid, int)>();

        var read = DxlReader.Read(export, (id, version) => { asked.Add((id, version)); return asked.Count != 2; }).ToList();

        Assert.Equal(["Letter 1", "Letter 3"], read.Select(document => document.Text("Subject")));
        Assert.Equal(Enumerable.Range(1, 3).Select(number => (Guid.Parse($"0C5E1A0{number}6FCC9C0985256A54005041A1"), 4)), asked);
    }

    [Fact]
    public void An_error_tells_the_number_of_the_document_even_if_others_were_passed_over()
    {
        var export = Export(Letter(1) + Letter(2) + Unreadable(3));
        var number = 0;

        var error = Assert.Throws<DxlException>(() => DxlReader.Read(export, (_, _) => ++number == 3).ToList());

        Assert.StartsWith("Document 3 of the export can't be read", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_export_that_ends_in_the_middle_is_an_error()
    {
        var whole = Export(Letter(1) + Letter(2) + Letter(3));
        var cut = new MemoryStream(whole.ToArray()[..(int)(whole.Length * 0.6)]);
        var read = new List<NotesDocument>();

        var error = Assert.Throws<DxlException>(() => read.AddRange(DxlReader.Read(cut)));

        Assert.Contains("ends in the middle", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_export_can_not_make_the_reader_open_other_files()
    {
        var secret = Path.GetTempFileName();
        File.WriteAllText(secret, "secret");
        var trap = $"<!DOCTYPE database [<!ENTITY file SYSTEM '{new Uri(secret)}'>]>{Root}{Letter(1).Replace("Letter 1", "&file;", StringComparison.Ordinal)}</database>";

        Assert.Throws<DxlException>(() => DxlReader.Read(new MemoryStream(Encoding.UTF8.GetBytes(trap))).ToList());
        File.Delete(secret);
    }

    const string Info = """
        <noteinfo noteid='942' unid='0C5E1A9F6FCC9C0985256A54005041A1' sequence='4'>
         <created><datetime>20010522T103636,81+08</datetime></created>
         <modified><datetime>20010522T103709,78+08</datetime></modified>
         <revised><datetime>20010522T103709,77+08</datetime></revised>
        </noteinfo>
        """;

    const string Root = "<database xmlns='http://www.lotus.com/dxl' version='9.0' replicaid='4825810A003C2B77' title='Harbour Records'>";

    static string FileItem(string name, string base64) => $"""
        <item name='$FILE' summary='true'><object><file hosttype='msdos' compression='none' flags='storedindoc' encoding='none' name='{name}'>
         <created><datetime>20010522T103636,81+08</datetime></created><modified><datetime>20010522T103636,81+08</datetime></modified>
         <filedata>{base64}</filedata></file></object></item>
        """;

    static string Letter(int number) =>
        $"<document form='Letter'>{Info.Replace("0C5E1A9F", $"0C5E1A0{number}", StringComparison.Ordinal)}<item name='Subject'><text>Letter {number}</text></item></document>";

    static string Unreadable(int number) => Letter(number).Replace("</document>", "<item name='Day'><datetime>soon</datetime></item></document>", StringComparison.Ordinal);

    static NotesDocument Document(string items) => Read($"<document form='Letter'>{Info}{items}</document>");

    static NotesDocument Read(string document) => DxlReader.Read(Export(document)).Single();

    static MemoryStream Export(string notes) =>
        new(Encoding.UTF8.GetBytes($"<?xml version='1.0' encoding='utf-8'?>\n<!DOCTYPE database SYSTEM 'xmlschemas/domino_9_0_1.dtd'>\n{Root}<databaseinfo/>{notes}</database>"));
}

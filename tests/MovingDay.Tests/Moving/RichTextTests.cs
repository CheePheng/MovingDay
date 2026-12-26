using System.Xml.Linq;
using MovingDay.Moving;
using MovingDay.Notes;

namespace MovingDay.Tests.Moving;

public class RichTextTests
{
    [Fact]
    public void Paragraphs_and_what_is_bold()
    {
        Assert.Equal(
            "<p>The <b>fog horn</b> blew all night.</p><p>Nobody slept.</p>",
            Html("<pardef id='1'/><par def='1'>The <run><font style='bold'/>fog horn</run> blew all night.</par><par def='1'><run>Nobody slept.</run></par>"));
    }

    [Fact]
    public void What_was_crossed_out_stays_crossed_out()
    {
        // Without the line through it, an amount that somebody cancelled looks like one that counts.
        Assert.Equal(
            "<p>Cost: <s>RM 300</s> RM 450</p>",
            Html("<par>Cost: <run><font style='strikethrough'/>RM 300</run> RM 450</par>"));
    }

    [Theory]
    [InlineData("style='italic'", "<i>x</i>")]
    [InlineData("style='underline'", "<u>x</u>")]
    [InlineData("style='superscript'", "<sup>x</sup>")]
    [InlineData("style='bold italic'", "<b><i>x</i></b>")]
    [InlineData("color='red'", "<span class=\"red\">x</span>")]
    [InlineData("color='red' style='bold'", "<span class=\"red\"><b>x</b></span>")]
    [InlineData("color='black' size='9pt' name='Helv'", "x")]
    public void Styles_and_colours(string font, string html)
    {
        Assert.Equal($"<p>{html}</p>", Html($"<par><run><font {font}/>x</run></par>"));
    }

    [Fact]
    public void Yellow_marker_stays()
    {
        Assert.Equal("<p><mark>ask Rosa</mark></p>", Html("<par><run highlight='yellow'>ask Rosa</run></par>"));
    }

    [Fact]
    public void Text_can_not_become_code()
    {
        Assert.Equal("<p>&lt;script&gt; &amp; 5 &lt; 6</p>", Html("<par>&lt;script&gt; &amp; 5 &lt; 6</par>"));
    }

    [Fact]
    public void Letters_stay_letters_so_that_a_search_finds_them()
    {
        Assert.Equal("<p>Zoë, Nguyễn, 陳美玲, “O'Brien” 🦦</p>", Html("<par>Zoë, Nguyễn, 陳美玲, “O'Brien” 🦦</par>"));
    }

    [Fact]
    public void Line_breaks_and_lists()
    {
        Assert.Equal(
            "<p>Bring:<br/>today</p><ul><li>rope</li><li>fish</li></ul><p>Thanks</p>",
            Html("<pardef id='1'/><pardef id='2' list='bullet'/><par def='1'>Bring:<break/>today</par><par def='2'>rope</par><par def='2'>fish</par><par def='1'>Thanks</par>"));
    }

    [Fact]
    public void A_table_keeps_its_rows_and_cells()
    {
        Assert.Equal(
            "<table><tr><td><p>Tide</p></td><td><p>Height</p></td></tr><tr><td colspan=\"2\"><p>none</p></td></tr></table>",
            Html("""
                <table widthtype='fixedleft'><tablecolumn width='1in'/><tablecolumn width='1in'/>
                 <tablerow><tablecell><par>Tide</par></tablecell><tablecell><par>Height</par></tablecell></tablerow>
                 <tablerow><tablecell columnspan='2'><par>none</par></tablecell></tablerow>
                </table>
                """));
    }

    [Fact]
    public void A_link_to_another_document_keeps_its_old_ID()
    {
        var text = RichText.Convert(Xml("<par>See <doclink document='431A199A6FCC9C0985256A54005041A1' view='00000000000000000000000000000000' database='4825810A003C2B77' description='Fog horn, repair'/></par>"), []);

        Assert.Equal("<p>See <a href=\"record:431a199a-6fcc-9c09-8525-6a54005041a1\">Fog horn, repair</a></p>", text.Html);
        Assert.Equal([Guid.Parse("431A199A6FCC9C0985256A54005041A1")], text.Links);
    }

    [Fact]
    public void A_web_address_stays_a_link_but_not_one_that_runs_code()
    {
        Assert.Equal("<p><a href=\"https://example.org/tides\">Tides</a></p>", Html("<par><urllink href='https://example.org/tides'>Tides</urllink></par>"));
        Assert.Equal(["urllink javascript:alert(1)"], RichText.Convert(Xml("<par><urllink href='javascript:alert(1)'>Tides</urllink></par>"), []).Unknown);
    }

    [Fact]
    public void The_place_of_a_file_in_the_text_points_to_the_right_file()
    {
        NotesFile[] files = [new("PHOTO.BMP", "PHOTO.BMP", default), new("PHOTO.BMP", "ATT7Q2KD.BMP", default)];

        var text = RichText.Convert(Xml("<par>Before <attachmentref name='ATT7Q2KD.BMP' displayname='PHOTO.BMP'/> after</par>"), files);

        Assert.Equal("<p>Before <a href=\"file:2\">PHOTO.BMP</a> after</p>", text.Html);
    }

    [Theory]
    [InlineData("<par>Look: <picture width='10px' height='10px'><gif>R0lG</gif></picture></par>", "picture")]
    [InlineData("<section><sectiontitle><text>More</text></sectiontitle><par>hidden</par></section>", "section")]
    [InlineData("<par><attachmentref name='lost.doc' displayname='lost.doc'/></par>", "attachmentref lost.doc")]
    public void What_it_does_not_know_is_reported_and_not_dropped(string xml, string unknown)
    {
        Assert.Equal([unknown], RichText.Convert(Xml(xml), []).Unknown);
    }

    static string Html(string xml)
    {
        var text = RichText.Convert(Xml(xml), []);
        Assert.Empty(text.Unknown);
        return text.Html;
    }

    static XElement Xml(string content) => XElement.Parse($"<richtext xmlns='http://www.lotus.com/dxl'>{content}</richtext>", LoadOptions.PreserveWhitespace);
}

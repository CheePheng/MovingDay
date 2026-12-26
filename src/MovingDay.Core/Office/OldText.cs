using System.Xml.Linq;
using MovingDay.Notes;

namespace MovingDay.Office;

/// <summary>Writes formatted text the way Notes keeps it.</summary>
sealed class OldText
{
    static readonly XNamespace Dxl = "http://www.lotus.com/dxl";

    readonly XElement text = new(Dxl + "richtext");

    public XElement Done => text;

    /// <summary>A paragraph. Everything in it is either a text or one of the pieces below.</summary>
    public OldText P(params object[] pieces) => Add(new XElement(Dxl + "par", pieces));

    public OldText Bullets(params string[] lines) => List("1", "bullet", lines);

    public OldText Numbers(params string[] lines) => List("2", "number", lines);

    /// <summary>A table. The first row is the heading.</summary>
    public OldText Table(params object[][] rows) => Add(new XElement(Dxl + "table", rows.Select((row, i) => new XElement(Dxl + "tablerow",
        row.Select(cell => new XElement(Dxl + "tablecell", new XElement(Dxl + "par", i == 0 ? Bold((string)cell) : cell)))))));

    public static XElement Bold(string text) => Run("bold", text);

    public static XElement Italic(string text) => Run("italic", text);

    public static XElement CrossedOut(string text) => Run("strikethrough", text);

    public static XElement Raised(string text) => Run("superscript", text);

    public static XElement Red(string text) => new(Dxl + "run", new XElement(Dxl + "font", new XAttribute("color", "red")), text);

    public static XElement Marked(string text) => new(Dxl + "run", new XAttribute("highlight", "yellow"), text);

    public static XElement Link(Guid record, string text) => new(Dxl + "doclink", new XAttribute("document", record.ToString("N").ToUpperInvariant()), new XAttribute("description", text));

    public static XElement Web(string address, string text) => new(Dxl + "urllink", new XAttribute("href", address), text);

    public static XElement File(NotesFile file) => new(Dxl + "attachmentref", new XAttribute("name", file.StoredAs), new XAttribute("displayname", file.Name));

    static XElement Run(string style, string text) => new(Dxl + "run", new XElement(Dxl + "font", new XAttribute("style", style)), text);

    OldText List(string id, string kind, string[] lines)
    {
        Add(new XElement(Dxl + "pardef", new XAttribute("id", id), new XAttribute("list", kind)));
        foreach (var line in lines) Add(new XElement(Dxl + "par", new XAttribute("def", id), line));
        return this;
    }

    OldText Add(XElement block)
    {
        text.Add(block);
        return this;
    }
}

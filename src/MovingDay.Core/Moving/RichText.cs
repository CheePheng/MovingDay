using System.Text;
using System.Xml.Linq;
using MovingDay.Notes;

namespace MovingDay.Moving;

/// <param name="Html">
/// A few harmless tags only. A link to another record is <c>record:ID</c>, the place of a file is <c>file:2</c> for the second file.
/// </param>
/// <param name="Links">The records that the text links to.</param>
/// <param name="Unknown">What the text holds and this program can't move. It is never left out without a word.</param>
public sealed record MovedText(string Html, IReadOnlyList<Guid> Links, IReadOnlyList<string> Unknown);

/// <summary>Turns the formatted text of Notes into HTML.</summary>
public sealed class RichText
{
    static readonly (string Style, string Tag)[] Styles =
        [("bold", "b"), ("italic", "i"), ("underline", "u"), ("strikethrough", "s"), ("superscript", "sup"), ("subscript", "sub")];

    static readonly HashSet<string> Colours = ["red", "maroon", "blue", "navy", "green", "purple", "gray"];

    readonly StringBuilder html = new();
    readonly List<Guid> links = [];
    readonly List<string> unknown = [];
    readonly IReadOnlyList<NotesFile> files;
    readonly Dictionary<string, string> lists;

    RichText(XElement text, IReadOnlyList<NotesFile> files)
    {
        this.files = files;
        lists = text.Descendants().Where(element => element.Name.LocalName == "pardef" && element.Attribute("list") is not null)
            .ToDictionary(element => Attribute(element, "id"), element => Attribute(element, "list") == "number" ? "ol" : "ul");
        unknown.AddRange(text.Descendants().Attributes().Where(IsMoreThanLayout).Select(attribute => $"{attribute.Name.LocalName}={attribute.Value}"));
    }

    /// <summary>A paragraph that not everybody was shown, a box in a list with or without a tick, and the name of a tab. Other attributes only say how something looks.</summary>
    static bool IsMoreThanLayout(XAttribute attribute) => (attribute.Name.LocalName, attribute.Value) is ("hide", _) or ("list", "check" or "uncheck") or ("tablabel", _);

    public static MovedText Convert(XElement text, IReadOnlyList<NotesFile> files)
    {
        var converter = new RichText(text, files);
        converter.Blocks(text);
        return new MovedText(converter.html.ToString(), converter.links, converter.unknown);
    }

    void Blocks(XElement parent)
    {
        string? open = null;
        foreach (var block in parent.Elements())
        {
            var name = block.Name.LocalName;
            if (name == "pardef") continue;
            var list = name == "par" ? lists.GetValueOrDefault(Attribute(block, "def")) : null;
            if (open != list)
            {
                if (open is not null) html.Append($"</{open}>");
                if (list is not null) html.Append($"<{list}>");
                open = list;
            }

            if (name == "par") Tagged(list is null ? "p" : "li", block);
            else if (name == "table") Table(block);
            else unknown.Add(name);
        }

        if (open is not null) html.Append($"</{open}>");
    }

    void Table(XElement table)
    {
        html.Append("<table>");
        foreach (var row in Children(table, "tablerow"))
        {
            html.Append("<tr>");
            foreach (var cell in Children(row, "tablecell"))
            {
                html.Append("<td");
                if (Attribute(cell, "columnspan") is { Length: > 0 } columns) html.Append($" colspan=\"{int.Parse(columns)}\"");
                if (Attribute(cell, "rowspan") is { Length: > 0 } rows) html.Append($" rowspan=\"{int.Parse(rows)}\"");
                html.Append('>');
                Blocks(cell);
                html.Append("</td>");
            }

            html.Append("</tr>");
        }

        html.Append("</table>");
    }

    void Tagged(string tag, XElement content)
    {
        html.Append($"<{tag}>");
        Inline(content);
        html.Append($"</{tag}>");
    }

    void Inline(XElement parent)
    {
        foreach (var node in parent.Nodes())
        {
            // Spaces with a line end between two elements are the layout of the export, not a part of the text.
            if (node is XText text && !(text.Value.Contains('\n') && string.IsNullOrWhiteSpace(text.Value))) html.Append(Escape(text.Value));
            if (node is not XElement element) continue;
            switch (element.Name.LocalName)
            {
                case "run": Run(element); break;
                case "break": html.Append("<br/>"); break;
                case "font": break; // describes the run around it
                case "doclink": Link(element); break;
                case "attachmentref": File(element); break;
                case "urllink" when Attribute(element, "href") is var address && IsHarmless(address):
                    html.Append($"<a href=\"{Escape(address)}\">");
                    Inline(element);
                    html.Append("</a>");
                    break;
                case "urllink": unknown.Add($"urllink {Attribute(element, "href")}"); break;
                default: unknown.Add(element.Name.LocalName); break;
            }
        }
    }

    void Run(XElement run)
    {
        var font = Children(run, "font").FirstOrDefault();
        var styles = font is null ? [] : Attribute(font, "style").Split(' ');
        var tags = Styles.Where(style => styles.Contains(style.Style)).Select(style => (Open: style.Tag, Close: style.Tag)).ToList();
        if (font is not null && Colours.Contains(Attribute(font, "color"))) tags.Insert(0, ($"span class=\"{Attribute(font, "color")}\"", "span"));
        if (Attribute(run, "highlight") is not ("" or "none")) tags.Insert(0, ("mark", "mark"));

        foreach (var (open, _) in tags) html.Append($"<{open}>");
        Inline(run);
        foreach (var (_, close) in Enumerable.Reverse(tags)) html.Append($"</{close}>");
    }

    void Link(XElement link)
    {
        var id = Guid.ParseExact(Attribute(link, "document"), "N");
        links.Add(id);
        html.Append($"<a href=\"record:{id}\">{Escape(Attribute(link, "description") is { Length: > 0 } shown ? shown : "Link")}</a>");
    }

    void File(XElement place)
    {
        var storedAs = Attribute(place, "name");
        var file = files.FirstOrDefault(file => file.StoredAs == storedAs);
        if (file is null) unknown.Add($"attachmentref {storedAs}");
        else if (!file.IsReadable) html.Append(Escape(file.Name));
        else html.Append($"<a href=\"file:{files.Where(other => other.IsReadable).TakeWhile(other => other != file).Count() + 1}\">{Escape(file.Name)}</a>");
    }

    static bool IsHarmless(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" or "mailto";

    static IEnumerable<XElement> Children(XElement parent, string name) => parent.Elements().Where(child => child.Name.LocalName == name);

    static string Attribute(XElement element, string name) => element.Attribute(name)?.Value ?? "";

    /// <summary>Only what HTML needs. <c>WebUtility.HtmlEncode</c> would also turn “ë” into a number, and no search would find it.</summary>
    static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);
}

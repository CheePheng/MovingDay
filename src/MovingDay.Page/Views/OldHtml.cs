using System.Net;
using System.Text;
using System.Xml.Linq;
using MovingDay.Notes;

namespace MovingDay.Page.Views;

/// <summary>Shows formatted text the way the old program did: pictures and documents are icons, links are little sheets of paper.</summary>
static class OldHtml
{
    public static string Of(NotesDocument document)
    {
        var html = new StringBuilder();
        if (document.RichText("Body") is { } body) Blocks(html, body, document);
        return html.ToString();
    }

    public static string Safe(string text) => WebUtility.HtmlEncode(text);

    static void Blocks(StringBuilder html, XElement parent, NotesDocument document)
    {
        var (lists, number) = (new Dictionary<string, string>(), 0);
        foreach (var block in parent.Elements())
        {
            switch (block.Name.LocalName)
            {
                case "pardef": lists[Attribute(block, "id")] = Attribute(block, "list"); break;
                case "par":
                    var list = lists.GetValueOrDefault(Attribute(block, "def"), "");
                    html.Append("<p>").Append(list switch { "bullet" => "• ", "number" => $"{++number}. ", _ => "" });
                    Inline(html, block, document);
                    html.Append("</p>");
                    break;
                case "table":
                    html.Append("<table>");
                    foreach (var row in block.Elements())
                    {
                        html.Append("<tr>");
                        foreach (var cell in row.Elements())
                        {
                            html.Append("<td>");
                            Blocks(html, cell, document);
                            html.Append("</td>");
                        }

                        html.Append("</tr>");
                    }

                    html.Append("</table>");
                    break;
            }
        }
    }

    static void Inline(StringBuilder html, XElement parent, NotesDocument document)
    {
        foreach (var node in parent.Nodes())
        {
            if (node is XText text) html.Append(Safe(text.Value));
            if (node is not XElement element) continue;
            switch (element.Name.LocalName)
            {
                case "run":
                    var font = element.Elements().FirstOrDefault(child => child.Name.LocalName == "font");
                    html.Append($"<span class=\"{Attribute(font, "style")} {Attribute(font, "color")} {(Attribute(element, "highlight").Length > 0 ? "marked" : "")}\">");
                    Inline(html, element, document);
                    html.Append("</span>");
                    break;
                case "break": html.Append("<br>"); break;
                case "urllink":
                    html.Append("<u>");
                    Inline(html, element, document);
                    html.Append("</u>");
                    break;
                case "doclink": html.Append($"<a class=\"doclink\" href=\"#/record/{Guid.Parse(Attribute(element, "document")):N}\" title=\"{Safe(Attribute(element, "description"))}\"></a>"); break;
                case "attachmentref":
                    var isBroken = document.Files.Any(file => file.StoredAs == Attribute(element, "name") && !file.IsReadable);
                    html.Append($"<span class=\"attachment{(isBroken ? " broken" : "")}\">{Safe(Attribute(element, "displayname"))}</span>");
                    break;
            }
        }
    }

    static string Attribute(XElement? element, string name) => (string?)element?.Attribute(name) ?? "";
}

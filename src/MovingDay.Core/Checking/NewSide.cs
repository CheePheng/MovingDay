using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using MovingDay.Records;

namespace MovingDay.Checking;

/// <summary>What stands in the tables of the new home, in the words in which the checker compares.</summary>
static class NewSide
{
    static readonly HashSet<string> People = ["CreatedBy", "ChangedBy", "ApprovedBy", "Crew"];

    public static string? Value(string column, object? value) => value switch
    {
        null => null,
        string html when column == "Body" => Body(html),
        string name when People.Contains(column) => Name(name),
        string text => text,
        int number => number.ToString(CultureInfo.InvariantCulture),
        decimal number => number.ToString("0.##########", CultureInfo.InvariantCulture),
        bool yes => yes ? "yes" : "no",
        DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset moment => moment.ToString("yyyy-MM-dd HH:mm:ss.ff zzz", CultureInfo.InvariantCulture),
        Guid id => id.ToString("N").ToUpperInvariant(),
        IEnumerable<string> list => string.Join(" | ", People.Contains(column) ? list.Select(Name) : list),
        _ => $"{value} ({value.GetType().Name})",
    };

    public static string Name(string name) => name.Replace("CN=", "", StringComparison.Ordinal).Replace("/OU=", "/", StringComparison.Ordinal).Replace("/O=", "/", StringComparison.Ordinal);

    public static string Decision(Decision decision) => Decision(decision.Field, decision.OldText, decision.NewText, Name(decision.DecidedBy), decision.DecidedAt);

    /// <summary>A decision in the checker's words, the same for both sides.</summary>
    public static string Decision(string field, string oldText, string newText, string by, DateTimeOffset at) =>
        string.Create(CultureInfo.InvariantCulture, $"{field}: “{oldText}” → “{newText}”, {by}, {at:yyyy-MM-dd HH:mm:ss.fffffff zzz}");

    static string Body(string html)
    {
        var flat = new Flat();
        try
        {
            Blocks(flat, XElement.Parse($"<body>{html}</body>", LoadOptions.PreserveWhitespace));
            return flat.ToString();
        }
        catch (XmlException)
        {
            return $"(broken HTML) {html}";
        }
    }

    static void Blocks(Flat flat, XElement parent, string paragraph = "¶")
    {
        foreach (var node in parent.Nodes())
        {
            if (node is not XElement block)
            {
                flat.Text($"(text outside of a paragraph) {node}", []);
                continue;
            }

            switch (block.Name.LocalName)
            {
                case "p" or "li":
                    flat.Mark(paragraph);
                    Inline(flat, block, []);
                    break;
                case "ul": Blocks(flat, block, "•"); break;
                case "ol": Blocks(flat, block, "#"); break;
                case "table":
                    flat.Mark("[");
                    foreach (var row in block.Elements())
                    {
                        flat.Mark("‖");
                        foreach (var cell in row.Elements())
                        {
                            flat.Mark($"|{(string?)cell.Attribute("colspan")}{((string?)cell.Attribute("rowspan") is { } rows ? "↓" + rows : "")}");
                            Blocks(flat, cell);
                        }
                    }

                    flat.Mark("]");
                    break;
                default: flat.Mark($"<{block.Name.LocalName}>"); break;
            }
        }
    }

    static void Inline(Flat flat, XElement parent, string[] styles)
    {
        foreach (var node in parent.Nodes())
        {
            if (node is XText text) flat.Text(text.Value, styles);
            if (node is not XElement element) continue;
            if (element.Name.LocalName == "br") flat.Mark("⏎");
            else Inline(flat, element, [.. styles, Style(element)]);
        }
    }

    static string Style(XElement element) => element.Name.LocalName switch
    {
        "b" => "bold",
        "i" => "italic",
        "u" => "underline",
        "s" => "strikethrough",
        "sup" => "superscript",
        "sub" => "subscript",
        "mark" => "marked",
        "span" => (string?)element.Attribute("class") ?? "span",
        "a" when (string?)element.Attribute("href") is { } address => address switch
        {
            ['r', 'e', 'c', 'o', 'r', 'd', ':', .. var id] => $"→{id.Replace("-", "", StringComparison.Ordinal).ToUpperInvariant()}",
            ['f', 'i', 'l', 'e', ':', .. var number] => $"file {number}",
            _ => $"→{address}",
        },
        var other => $"<{other}>",
    };
}

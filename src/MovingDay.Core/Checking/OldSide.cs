using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using MovingDay.Records;

namespace MovingDay.Checking;

/// <summary>
/// What an old document says, read straight from the export. This is not the code that the mover reads with, on purpose: if both used the
/// same, a mistake in it would look right to both. Dates and numbers stay texts here and are only put in order.
/// </summary>
sealed partial class OldSide
{
    static readonly XNamespace Dxl = "http://www.lotus.com/dxl";

    static readonly (string Column, string Item, Func<string, string?> Read)[] Permit =
    [
        ("Boat", "Boat", Text), ("Owner", "Owner", Text), ("Berth", "Berth", Text), ("LengthInMetres", "BoatLength", Amount), ("StartsOn", "DateFrom", Day),
        ("EndsOn", "DateTo", Day), ("Fee", "Fee", Amount), ("Status", "Status", Text), ("ApprovedBy", "ApprovedBy", Name),
    ];

    /// <summary>For each form: the kind of record, and where each column comes from.</summary>
    static readonly Dictionary<string, (string Kind, (string Column, string Item, Func<string, string?> Read)[] Columns)> Forms = new()
    {
        ["Berth Permit"] = ("BerthPermit", Permit),
        ["Permit"] = ("BerthPermit", Permit),
        ["Repair Order"] = ("RepairOrder", [("Place", "Place", Text), ("Supplier", "Supplier", Text), ("Cost", "Cost", Amount), ("DueOn", "DateDue", Day), ("DoneAt", "DateDone", Moment)]),
        ["Complaint"] = ("Complaint", [("From", "ComplaintFrom", Text), ("Phone", "Phone", Text)]),
        ["Incident Report"] = ("Incident", [("HappenedAt", "HappenedAt", Moment), ("Place", "Place", Text), ("Injured", "Injured", Amount)]),
        ["Letter"] = ("Letter", [("Recipient", "SendTo", Text), ("SentOn", "DateSent", Day)]),
        ["Reply"] = ("Reply", []),
    };

    readonly XElement document;
    readonly Dictionary<string, XElement> items = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<XElement> used = [];
    readonly List<Decision> decisions;
    readonly Background background;

    public OldSide(XElement document, IEnumerable<Decision> decisions, Background background)
    {
        this.document = document;
        this.decisions = [.. decisions];
        this.background = background;
        foreach (var item in document.Elements(Dxl + "item").Where(item => (string?)item.Attribute("name") != "$FILE")) items.TryAdd((string?)item.Attribute("name") ?? "", item);

        var info = document.Element(Dxl + "noteinfo")!;
        Id = Guid.Parse((string)info.Attribute("unid")!);
        IsConflict = (string?)document.Attribute("conflict") == "true";
        Version = (string?)info.Attribute("sequence");

        var form = (string?)document.Attribute("form") ?? "";
        if (!Forms.ContainsKey(form)) form = Answer("Form", form) ?? form;
        if ((string?)document.Attribute("truncated") == "true") Agreed("Record", "");
        Kind = Forms.TryGetValue(form, out var known) ? known.Kind : $"{form} (unknown)";
        foreach (var (column, item, how) in known.Columns ?? []) Columns[column] = Value(item, how);
        if (Kind == "RepairOrder") Columns["IsUrgent"] = Value("Urgent", YesNo) ?? "no";
        if (Kind == "RepairOrder") Columns["Crew"] = List("Crew", Name);
        if (Kind == "Complaint") Columns["Topics"] = List("Topics", Text);
        if (Kind == "Incident") Columns["Witnesses"] = List("Witnesses", Text);

        Columns["Number"] = Value("DocNo", Text);
        Columns["Title"] = Value("Subject", Text);
        var people = document.Elements(Dxl + "updatedby").Elements(Dxl + "name").Select(name => Name(name.Value)).ToList();
        Columns["CreatedBy"] = Value("DocAuthor", Name) ?? people.FirstOrDefault() ?? "";
        Columns["CreatedAt"] = Moment(info.Element(Dxl + "created")!.Value);
        Columns["ChangedBy"] = people.LastOrDefault() ?? "";
        Columns["ChangedAt"] = Moment((info.Element(Dxl + "revised") ?? info.Element(Dxl + "modified"))!.Value);
        Columns["Version"] = Version;
        Columns["AnswerTo"] = IsConflict ? null : (string?)document.Attribute("parent");
        Columns["ReplacedBy"] = background.Versions(Id).Count > 0 ? Replacement() : null;

        Files = [.. ReadFiles()];
        Columns["Body"] = Body();
        Readers = string.Join(" | ", document.Elements(Dxl + "item").Where(item => (string?)item.Attribute("readers") == "true").SelectMany(Values).Select(Name).Where(name => name.Length > 0).Order(StringComparer.Ordinal));
        OtherFields = string.Join(" | ", Rest().Concat(people.Exists(person => person != Columns["CreatedBy"] && person != Columns["ChangedBy"]) ? [Everybody()] : []));
    }

    public Guid Id { get; }

    public bool IsConflict { get; }

    public string? Version { get; }

    public string Kind { get; }

    public Dictionary<string, string?> Columns { get; } = [];

    public IReadOnlyList<string> Files { get; }

    public List<string> Links { get; } = [];

    public string Readers { get; }

    public string OtherFields { get; }

    /// <summary>Whether somebody has decided what had to be decided, and whether that is what the new home says about it.</summary>
    public List<Fact> Decided { get; } = [];

    /// <summary>Decisions about something that was never a question.</summary>
    public IEnumerable<Decision> Unasked => decisions;

    /// <summary>All documents in a file of the export.</summary>
    public static IEnumerable<XElement> Documents(Stream export)
    {
        using var reader = XmlReader.Create(export, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        reader.MoveToContent();
        reader.Read();
        while (!reader.EOF)
        {
            if (reader.IsStartElement("document", Dxl.NamespaceName)) yield return (XElement)XNode.ReadFrom(reader);
            else reader.Read();
        }
    }

    /// <summary>The value of a field in the checker's words. Something that can't be read counts only together with a decision.</summary>
    string? Value(string name, Func<string, string?> how)
    {
        if (Take(name) is not { } item || Values(item).ToList() is not { Count: > 0 } values) return null;
        if (values.Count == 1 && how(values[0]) is { } value) return value;
        var old = string.Join("; ", values);
        return Answer(name, old) switch
        {
            null => $"{old} (nobody has decided what this means)",
            "" => null,
            var words => how(words) ?? $"{words} (an answer that makes no sense)",
        };
    }

    string List(string name, Func<string, string?> how) => Take(name) is { } item ? string.Join(" | ", Values(item).Select(how)) : "";

    /// <summary>The field with this name, if there are only values in it.</summary>
    XElement? Take(string name) => items.TryGetValue(name, out var item) && Riddle(item) is null && used.Add(item) ? item : null;

    /// <summary>What is in a field besides values: a formatted text, or something that only Notes knows. Null when there is nothing like that.</summary>
    static string? Riddle(XElement item) =>
        item.Element(Dxl + "richtext") is { } text ? text.Value.Trim() : item.Descendants().FirstOrDefault(part => part.Name.LocalName is not ("text" or "textlist" or "number" or "numberlist" or "datetime" or "datetimelist" or "break"))?.Name.LocalName;

    /// <summary>What somebody has said about these words. The new home has to know that, too: what they said, who it was, and when.</summary>
    string? Answer(string field, string oldText)
    {
        var decision = decisions.Find(decision => decision.Field == field && decision.OldText == oldText);
        if (decision is null) return null;
        decisions.Remove(decision);

        // Only the mover has written the decision down. So this looks at the answers themselves.
        var answer = background.Answer(field == "Version" ? background.Versions(Id)[0] : Id, field, oldText);
        Decided.Add(new Fact("Decisions", answer is null ? null : NewSide.Decision(field, oldText, answer.Text, Name(answer.By), answer.At), NewSide.Decision(decision)));
        return answer?.Text ?? decision.NewText;
    }

    string? Replacement()
    {
        if (Answer("Version", "") is not { } counts) return "(nobody has decided which version counts)";
        if (!Guid.TryParse(counts, out var one) || !background.Versions(Id).Contains(one)) return $"{counts} (an answer that makes no sense)";
        return one == Id ? null : one.ToString("N").ToUpperInvariant();
    }

    void Agreed(string field, string oldText)
    {
        if (Answer(field, oldText) is null) Decided.Add(new Fact(field, $"{oldText} (nobody has agreed)", null));
    }

    /// <summary>What is left when everything above has taken its part. Notes keeps its own things in fields with a $, and only who may read a document matters there.</summary>
    IEnumerable<string> Rest()
    {
        foreach (var item in document.Elements(Dxl + "item").Where(item => !used.Contains(item) && !item.Elements(Dxl + "object").Elements(Dxl + "file").Any()))
        {
            var name = (string?)item.Attribute("name") ?? "";
            var isForReaders = (string?)item.Attribute("readers") == "true";
            if (name.StartsWith('$') && !isForReaders) continue;
            if (Riddle(item) is { } riddle) Agreed(name, riddle);
            else if (!isForReaders && string.Join("; ", Values(item)) is { Length: > 0 } values) yield return $"{name}: {values}";
        }
    }

    /// <summary>Notes writes down everybody who has saved a document. The new home has columns for the first one and for the last.</summary>
    string Everybody() => $"$UpdatedBy: {string.Join("; ", document.Elements(Dxl + "updatedby").Elements(Dxl + "name").Select(name => name.Value))}";

    /// <summary>The values of a field as texts, whatever type it has. A line break is an element in the export.</summary>
    static IEnumerable<string> Values(XElement item)
    {
        foreach (var value in item.Descendants().Where(element => element.Name.LocalName is "text" or "number" or "datetime"))
        {
            var text = string.Concat(value.Nodes().Select(node => node is XElement { Name.LocalName: "break" } ? "\n" : (node as XText)?.Value));
            if (value.Name.LocalName == "number") text = Plain(decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture));
            if (text.Length > 0) yield return text;
        }
    }

    static string? Text(string text) => text;

    /// <summary>“CN=Rosa/OU=Harbour/O=PortOtter” and “Rosa/Harbour/PortOtter” are the same.</summary>
    static string Name(string name) => string.Join('/', name.Trim().Split('/').Select(part => part[(part.IndexOf('=', StringComparison.Ordinal) + 1)..]));

    static string? YesNo(string text) => text.Trim() is [var first, ..] ? char.ToUpperInvariant(first) switch { 'Y' or '1' => "yes", 'N' or '0' => "no", _ => null } : null;

    static string? Amount(string text)
    {
        var plain = Currency().Replace(text, "").Trim();
        if (plain.EndsWith("/-", StringComparison.Ordinal)) plain = plain[..^2].Trim();
        var (whole, cents) = plain.Split('.') switch { [var all] => (all, "0"), [var front, { Length: 1 or 2 } back] => (front, back), _ => ("?", "?") };
        var groups = whole.Split(',', ' ');
        if (groups.Length > 1 && (groups[0].Length > 3 || groups.Skip(1).Any(group => group.Length != 3))) return null;
        var digits = string.Concat(groups);
        return digits.Length > 0 && (digits.TrimStart('-') + cents).All(char.IsAsciiDigit) ? Plain(decimal.Parse($"{digits}.{cents}", CultureInfo.InvariantCulture)) : null;
    }

    static string? Day(string text)
    {
        if (text.Length == 8 && text.All(char.IsAsciiDigit)) return $"{text[..4]}-{text[4..6]}-{text[6..]}";
        var parts = text.Trim().Split('.', '/', '-', ' ');
        if (parts.Length != 3 || !int.TryParse(parts[0], out var day) || !int.TryParse(parts[2], out var year)) return null;
        if (!int.TryParse(parts[1], out var month)) month = Array.FindIndex(Months, name => parts[1].StartsWith(name, StringComparison.OrdinalIgnoreCase)) + 1;
        if (parts[2].Length == 2) year += year >= 98 ? 1900 : 2000;
        if (month is < 1 or > 12 || year is < 1900 or > 2026 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
        return $"{year:0000}-{month:00}-{day:00}";
    }

    /// <summary>“20120311T234500,52+08” or, in an answer, “2012-03-11T23:45+08:00”.</summary>
    static string? Moment(string text)
    {
        var match = MomentPattern().Match(text);
        if (!match.Success) return null;
        string Part(string name, string otherwise) => match.Groups[name] is { Success: true } part ? part.Value : otherwise;
        return $"{Part("y", "")}-{Part("m", "")}-{Part("d", "")} {Part("h", "")}:{Part("min", "")}:{Part("s", "00")}.{Part("c", "00")} {Part("zone", "")}:{Part("zonemin", "00")}";
    }

    string Body()
    {
        var flat = new Flat();
        if (items.TryGetValue("Body", out var body) && body.Element(Dxl + "richtext") is { } text && used.Add(body))
        {
            Blocks(flat, text);
            foreach (var saying in text.Descendants().SelectMany(Sayings)) Agreed("Body", saying);
        }

        return flat.ToString();
    }

    /// <summary>What stands in the attributes and isn't about looks: who sees a paragraph, whether a box has a tick, and what a tab is called.</summary>
    static IEnumerable<string> Sayings(XElement element)
    {
        if ((string?)element.Attribute("hide") is { } hidden) yield return $"hide={hidden}";
        if ((string?)element.Attribute("list") is "check" or "uncheck") yield return $"list={(string?)element.Attribute("list")}";
        if ((string?)element.Attribute("tablabel") is { } tab) yield return $"tablabel={tab}";
    }

    void Blocks(Flat flat, XElement parent)
    {
        foreach (var block in parent.Elements())
        {
            switch (block.Name.LocalName)
            {
                case "pardef": break;
                case "par":
                    var look = document.Descendants(Dxl + "pardef").LastOrDefault(one => (string?)one.Attribute("id") == (string?)block.Attribute("def"));
                    flat.Mark((string?)look?.Attribute("list") switch { null => "¶", "number" => "#", _ => "•" });
                    Inline(flat, block, []);
                    break;
                case "table":
                    flat.Mark("[");
                    foreach (var row in block.Elements(Dxl + "tablerow"))
                    {
                        flat.Mark("‖");
                        foreach (var cell in row.Elements(Dxl + "tablecell"))
                        {
                            flat.Mark($"|{(string?)cell.Attribute("columnspan")}{((string?)cell.Attribute("rowspan") is { } rows ? "↓" + rows : "")}");
                            Blocks(flat, cell);
                        }
                    }

                    flat.Mark("]");
                    break;
                default: Agreed("Body", block.Name.LocalName); break;
            }
        }
    }

    void Inline(Flat flat, XElement parent, string[] styles)
    {
        foreach (var node in parent.Nodes())
        {
            if (node is XText text && (text.Value.Trim().Length > 0 || !text.Value.Contains('\n'))) flat.Text(text.Value, styles);
            if (node is not XElement element) continue;
            switch (element.Name.LocalName)
            {
                case "font": break;
                case "break": flat.Mark("⏎"); break;
                case "run": Inline(flat, element, [.. styles, .. Styles(element)]); break;
                case "urllink" when Regex.IsMatch((string?)element.Attribute("href") ?? "", "^(https?|mailto):"): Inline(flat, element, [.. styles, $"→{(string?)element.Attribute("href")}"]); break;
                case "doclink":
                    Links.Add(((string)element.Attribute("document")!).ToUpperInvariant());
                    flat.Text((string?)element.Attribute("description") is { Length: > 0 } shown ? shown : "Link", [.. styles, $"→{Links[^1]}"]);
                    break;
                case "attachmentref" when places.TryGetValue((string?)element.Attribute("name") ?? "", out var place): flat.Text(place.Name, place.Number > 0 ? [.. styles, $"file {place.Number}"] : styles); break;
                default: Agreed("Body", $"{element.Name.LocalName} {(string?)element.Attribute("name") ?? (string?)element.Attribute("href")}".Trim()); break;
            }
        }
    }

    static IEnumerable<string> Styles(XElement run)
    {
        if ((string?)run.Attribute("highlight") is { } marker and not "none" && marker.Length > 0) yield return "marked";
        if (run.Element(Dxl + "font") is not { } font) yield break;
        foreach (var style in ((string?)font.Attribute("style") ?? "").Split(' ').Where(style => style is not ("" or "normal"))) yield return style;
        if ((string?)font.Attribute("color") is { } colour && colour != "black") yield return colour;
    }

    /// <summary>Where each file ended up: its number among the files that could be opened (0 for one that couldn't), and the name that people saw.</summary>
    readonly Dictionary<string, (int Number, string Name)> places = [];

    static IEnumerable<XElement> FilesIn(XElement document) => document.Elements(Dxl + "item").Elements(Dxl + "object").Elements(Dxl + "file");

    /// <summary>How many files a document has, whether they can be opened or not.</summary>
    public static int CountFiles(XElement document) => FilesIn(document).Count();

    IEnumerable<string> ReadFiles()
    {
        foreach (var file in FilesIn(document))
        {
            var storedAs = (string?)file.Attribute("name") ?? "";
            var name = (string?)document.Descendants(Dxl + "attachmentref").FirstOrDefault(place => (string?)place.Attribute("name") == storedAs)?.Attribute("displayname") ?? storedAs;
            byte[]? content = null;
            try
            {
                if (file.Element(Dxl + "filedata") is { } data) content = System.Convert.FromBase64String(data.Value);
            }
            catch (FormatException)
            {
                // It isn't a file.
            }

            if (content is null) Agreed($"File {storedAs}", name);
            places[storedAs] = (content is null ? 0 : places.Values.Count(place => place.Number > 0) + 1, name);
            if (content is not null) yield return Shown(name, content.Length, System.Convert.ToHexStringLower(SHA256.HashData(content)));
        }
    }

    /// <summary>A file in the checker's words, the same for both sides.</summary>
    public static string Shown(string name, int size, string hash) => string.Create(CultureInfo.InvariantCulture, $"{name}, {size} bytes, {hash}");

    static string Plain(decimal number) => number.ToString("0.##########", CultureInfo.InvariantCulture);

    static readonly string[] Months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    [GeneratedRegex(@"^\s*rm", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Currency();

    [GeneratedRegex(@"^(?<y>\d{4})-?(?<m>\d\d)-?(?<d>\d\d)T(?<h>\d\d):?(?<min>\d\d)(:?(?<s>\d\d))?(,(?<c>\d\d))?(?<zone>[+-]\d\d):?(?<zonemin>\d\d)?\z")]
    private static partial Regex MomentPattern();
}

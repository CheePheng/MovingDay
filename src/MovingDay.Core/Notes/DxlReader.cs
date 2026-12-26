using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace MovingDay.Notes;

/// <summary>The export isn't what Notes would write: it is damaged, or a part is missing.</summary>
public sealed class DxlException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Reads an export in DXL, Notes's own XML format, one document at a time. So the size of the export doesn't matter.</summary>
public static class DxlReader
{
    static readonly XNamespace Dxl = "http://www.lotus.com/dxl";

    // An export comes from outside: it must not make this program open files or addresses.
    static readonly XmlReaderSettings Settings = new() { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };

    /// <summary>All documents of an export. Forms, views and other parts of the design are skipped.</summary>
    /// <exception cref="DxlException">The export is damaged or ends in the middle.</exception>
    public static IEnumerable<NotesDocument> Read(Stream export)
    {
        using var reader = XmlReader.Create(export, Settings);
        for (var number = 0; Next(reader, number) is { } document; number++) yield return document;
    }

    static NotesDocument? Next(XmlReader reader, int number)
    {
        try
        {
            while (!reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element || (reader.Depth == 0 && reader.LocalName == "database")) reader.Read();
                else if (reader.LocalName == "document" && reader.NamespaceURI == Dxl.NamespaceName) return Document((XElement)XNode.ReadFrom(reader));
                else reader.Skip();
            }

            return null;
        }
        catch (XmlException error)
        {
            throw new DxlException($"The export is damaged or ends in the middle, after {number} documents (line {error.LineNumber})", error);
        }
        catch (FormatException error)
        {
            throw new DxlException($"Document {number + 1} of the export can't be read: {error.Message}", error);
        }
    }

    static NotesDocument Document(XElement document)
    {
        var info = document.Element(Dxl + "noteinfo") ?? throw new FormatException("it has no <noteinfo>");
        var items = document.Elements(Dxl + "item").ToList();
        return new NotesDocument
        {
            Id = Guid.ParseExact(Attribute(info, "unid") ?? "", "N"),
            Version = int.Parse(Attribute(info, "sequence") ?? "1", CultureInfo.InvariantCulture),
            Form = Attribute(document, "form") ?? "",
            Created = Time(info.Element(Dxl + "created")),
            Changed = Time(info.Element(Dxl + "revised") ?? info.Element(Dxl + "modified")),
            ChangedBy = [.. document.Elements(Dxl + "updatedby").Elements(Dxl + "name").Select(name => name.Value)],
            Parent = Attribute(document, "parent") is { } parent ? Guid.ParseExact(parent, "N") : null,
            IsConflict = Attribute(document, "conflict") == "true",
            IsTruncated = Attribute(document, "truncated") == "true",
            Items = [.. items.Where(item => item.Element(Dxl + "object") is null).Select(Item)],
            Files = [.. items.Elements(Dxl + "object").Elements(Dxl + "file").Select(file => File(file, document))],
        };
    }

    static NotesItem Item(XElement item) => new()
    {
        Name = Attribute(item, "name") ?? "",
        IsNames = Attribute(item, "names") == "true",
        IsReaders = Attribute(item, "readers") == "true",
        Texts = [.. Values(item, "text").Select(Text)],
        Numbers = [.. Values(item, "number").Select(number => decimal.Parse(number.Value, NumberStyles.Float, CultureInfo.InvariantCulture))],
        Times = [.. Values(item, "datetime").Select(time => NotesTime.Parse(time.Value))],
        RichText = item.Element(Dxl + "richtext"),
    };

    /// <summary>A single value, or the values of a list: <c>text</c> or <c>textlist</c>.</summary>
    static IEnumerable<XElement> Values(XElement item, string type) => item.Elements(Dxl + type).Concat(item.Elements(Dxl + $"{type}list").Elements(Dxl + type));

    /// <summary>In a plain text a line break is an element. So is a control character, which nobody ever saw: it is left out.</summary>
    static string Text(XElement element)
    {
        var text = new StringBuilder();
        foreach (var node in element.Nodes())
        {
            if (node is XText characters) text.Append(characters.Value);
            else if (node is XElement { Name.LocalName: "break" }) text.Append('\n');
        }

        return text.ToString();
    }

    static NotesTime Time(XElement? parent) =>
        NotesTime.Parse(parent?.Element(Dxl + "datetime")?.Value ?? throw new FormatException("a date of the document is missing"));

    static NotesFile File(XElement file, XElement document)
    {
        var storedAs = Attribute(file, "name") ?? "";
        var shown = document.Descendants(Dxl + "attachmentref").FirstOrDefault(place => Attribute(place, "name") == storedAs);
        var name = shown is null ? storedAs : Attribute(shown, "displayname") ?? storedAs;
        var data = file.Element(Dxl + "filedata")?.Value ?? "";
        var bytes = new byte[data.Length];
        return Convert.TryFromBase64String(data, bytes, out var length)
            ? new NotesFile(name, storedAs, bytes.AsMemory(0, length))
            : new NotesFile(name, storedAs, default, IsReadable: false);
    }

    static string? Attribute(XElement element, string name) => element.Attribute(name)?.Value;
}

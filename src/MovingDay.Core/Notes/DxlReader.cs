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
    /// <param name="isWanted">
    /// Hears the ID and the version of every document, and says whether it is needed. One that isn't is passed over without unpacking it,
    /// which takes only a fraction of the time.
    /// </param>
    /// <exception cref="DxlException">The export is damaged or ends in the middle.</exception>
    public static IEnumerable<NotesDocument> Read(Stream export, Func<Guid, int, bool>? isWanted = null)
    {
        using var reader = XmlReader.Create(export, Settings);
        var number = 0;
        while (Next(reader, isWanted, ref number) is { } document) yield return document;
    }

    static NotesDocument? Next(XmlReader reader, Func<Guid, int, bool>? isWanted, ref int number)
    {
        try
        {
            while (!reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element || (reader.Depth == 0 && reader.LocalName == "database"))
                {
                    reader.Read();
                    continue;
                }

                if (reader.LocalName != "document" || reader.NamespaceURI != Dxl.NamespaceName)
                {
                    reader.Skip();
                    continue;
                }

                var document = Unpack(reader, isWanted) is { } wanted ? Document(wanted) : null;
                number++;
                if (document is not null) return document;
            }

            return null;
        }
        catch (XmlException error)
        {
            throw new DxlException($"The export is damaged or ends in the middle, after {number} documents (line {error.LineNumber})", error);
        }
        catch (FormatException error)
        {
            // This goes into the log. The reason would quote the document.
            throw new DxlException($"Document {number + 1} of the export can't be read", error);
        }
    }

    /// <summary>Reads a document as far as its ID, and the rest only if somebody wants it. Otherwise there is nothing to return.</summary>
    static XElement? Unpack(XmlReader reader, Func<Guid, int, bool>? isWanted)
    {
        var (document, depth, isEmpty) = (new XElement(Dxl + "document"), reader.Depth, reader.IsEmptyElement);
        while (reader.MoveToNextAttribute()) document.SetAttributeValue(reader.LocalName, reader.Value);
        reader.Read();
        while (!isEmpty && reader.Depth > depth)
        {
            var part = XNode.ReadFrom(reader);
            document.Add(part);
            if (isWanted is null || part is not XElement { Name.LocalName: "noteinfo" } info || isWanted(Id(info), Version(info))) continue;
            while (reader.Depth > depth) reader.Skip();
            return null;
        }

        return document;
    }

    static NotesDocument Document(XElement document)
    {
        var info = document.Element(Dxl + "noteinfo") ?? throw new FormatException("it has no <noteinfo>");
        var items = document.Elements(Dxl + "item").ToList();
        return new NotesDocument
        {
            Id = Id(info),
            Version = Version(info),
            Form = Attribute(document, "form") ?? "",
            Created = Time(info.Element(Dxl + "created")),
            Changed = Time(info.Element(Dxl + "revised") ?? info.Element(Dxl + "modified")),
            ChangedBy = [.. document.Elements(Dxl + "updatedby").Elements(Dxl + "name").Select(name => name.Value)],
            Parent = Attribute(document, "parent") is { } parent ? Guid.ParseExact(parent, "N") : null,
            IsConflict = Attribute(document, "conflict") == "true",
            IsTruncated = Attribute(document, "truncated") == "true",
            Items = [.. items.Where(item => !item.Elements(Dxl + "object").Elements(Dxl + "file").Any()).Select(Item)],
            Files = [.. items.Elements(Dxl + "object").Elements(Dxl + "file").Select(file => File(file, document))],
        };
    }

    static Guid Id(XElement info) => Guid.ParseExact(Attribute(info, "unid") ?? "", "N");

    static int Version(XElement info) => int.Parse(Attribute(info, "sequence") ?? "1", CultureInfo.InvariantCulture);

    static NotesItem Item(XElement item) => new()
    {
        Name = Attribute(item, "name") ?? "",
        IsNames = Attribute(item, "names") == "true",
        IsReaders = Attribute(item, "readers") == "true",
        Texts = [.. Values(item, "text").Select(Text)],
        Numbers = [.. Values(item, "number").Select(number => decimal.Parse(number.Value, NumberStyles.Float, CultureInfo.InvariantCulture))],
        Times = [.. Values(item, "datetime").Select(time => NotesTime.Parse(time.Value))],
        RichText = item.Element(Dxl + "richtext"),
        Unknown = item.Elements().SelectMany(part => part.Name.LocalName.EndsWith("list", StringComparison.Ordinal) ? part.Elements() : [part])
            .FirstOrDefault(part => part.Name.LocalName is not ("text" or "number" or "datetime" or "richtext"))?.Name.LocalName,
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
        var data = file.Element(Dxl + "filedata")?.Value;
        var bytes = new byte[data?.Length ?? 0];
        return data is not null && Convert.TryFromBase64String(data, bytes, out var length)
            ? new NotesFile(name, storedAs, bytes.AsMemory(0, length))
            : new NotesFile(name, storedAs, default, IsReadable: false);
    }

    static string? Attribute(XElement element, string name) => element.Attribute(name)?.Value;
}

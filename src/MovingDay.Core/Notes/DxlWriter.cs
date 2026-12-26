using System.Globalization;
using System.Text;
using System.Xml;

namespace MovingDay.Notes;

/// <summary>Writes an export the way Notes does. The records of the invented office come from here.</summary>
public static class DxlWriter
{
    const string Dxl = "http://www.lotus.com/dxl";

    static readonly XmlWriterSettings Settings = new() { Encoding = new UTF8Encoding(false), NewLineChars = "\n", CloseOutput = false };

    public static void Write(IEnumerable<NotesDocument> documents, Stream export, string title = "Harbour Records")
    {
        using var xml = XmlWriter.Create(export, Settings);
        xml.WriteStartDocument();
        xml.WriteDocType("database", null, "xmlschemas/domino_9_0_1.dtd", null);
        xml.WriteStartElement("database", Dxl);
        xml.WriteAttributeString("version", "9.0");
        xml.WriteAttributeString("maintenanceversion", "1.8");
        xml.WriteAttributeString("replicaid", "4825810A003C2B77");
        xml.WriteAttributeString("path", "harbour\\records.nsf");
        xml.WriteAttributeString("title", title);
        foreach (var document in documents)
        {
            xml.WriteWhitespace("\n");
            Document(xml, document);
        }

        xml.WriteEndElement();
    }

    static void Document(XmlWriter xml, NotesDocument document)
    {
        xml.WriteStartElement("document", Dxl);
        xml.WriteAttributeString("form", document.Form);
        if (document.Parent is { } parent)
        {
            xml.WriteAttributeString("response", "true");
            xml.WriteAttributeString("parent", Unid(parent));
        }

        if (document.IsConflict) xml.WriteAttributeString("conflict", "true");
        if (document.IsTruncated) xml.WriteAttributeString("truncated", "true");

        xml.WriteStartElement("noteinfo", Dxl);
        xml.WriteAttributeString("unid", Unid(document.Id));
        xml.WriteAttributeString("sequence", document.Version.ToString(CultureInfo.InvariantCulture));
        Time(xml, "created", document.Created);
        Time(xml, "modified", document.Changed);
        Time(xml, "revised", document.Changed);
        xml.WriteEndElement();

        xml.WriteStartElement("updatedby", Dxl);
        foreach (var name in document.ChangedBy) xml.WriteElementString("name", Dxl, name);
        xml.WriteEndElement();

        foreach (var item in document.Items) Item(xml, item);
        foreach (var file in document.Files) File(xml, file, document.Created);
        xml.WriteEndElement();
    }

    static void Item(XmlWriter xml, NotesItem item)
    {
        xml.WriteStartElement("item", Dxl);
        xml.WriteAttributeString("name", item.Name);
        if (item.IsNames) xml.WriteAttributeString("names", "true");
        if (item.IsReaders) xml.WriteAttributeString("readers", "true");
        if (item.RichText is { } text) text.WriteTo(xml);
        else if (item.Numbers.Count > 0) Values(xml, "number", item.Numbers, number => xml.WriteString(number.ToString(CultureInfo.InvariantCulture)));
        else if (item.Times.Count > 0) Values(xml, "datetime", item.Times, time => xml.WriteString(time.ToString()));
        else Values(xml, "text", item.Texts, value => Text(xml, value));
        xml.WriteEndElement();
    }

    static void Values<T>(XmlWriter xml, string type, IReadOnlyList<T> values, Action<T> write)
    {
        if (values.Count != 1) xml.WriteStartElement($"{type}list", Dxl);
        foreach (var value in values)
        {
            xml.WriteStartElement(type, Dxl);
            write(value);
            xml.WriteEndElement();
        }

        if (values.Count != 1) xml.WriteEndElement();
    }

    static void Text(XmlWriter xml, string text)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) xml.WriteElementString("break", Dxl, null);
            xml.WriteString(lines[i]);
        }
    }

    static void File(XmlWriter xml, NotesFile file, NotesTime created)
    {
        xml.WriteStartElement("item", Dxl);
        xml.WriteAttributeString("name", "$FILE");
        xml.WriteAttributeString("summary", "true");
        xml.WriteStartElement("object", Dxl);
        xml.WriteStartElement("file", Dxl);
        xml.WriteAttributeString("hosttype", "msdos");
        xml.WriteAttributeString("compression", "none");
        xml.WriteAttributeString("flags", "storedindoc");
        xml.WriteAttributeString("encoding", "none");
        xml.WriteAttributeString("name", file.StoredAs);
        Time(xml, "created", created);
        Time(xml, "modified", created);
        xml.WriteElementString("filedata", Dxl, file.IsReadable ? Convert.ToBase64String(file.Bytes.Span) : "?");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    static void Time(XmlWriter xml, string name, NotesTime time)
    {
        xml.WriteStartElement(name, Dxl);
        xml.WriteElementString("datetime", Dxl, time.ToString());
        xml.WriteEndElement();
    }

    static string Unid(Guid id) => id.ToString("N").ToUpperInvariant();
}

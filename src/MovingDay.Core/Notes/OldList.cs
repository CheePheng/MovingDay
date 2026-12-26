using System.Globalization;
using MovingDay.Homes;

namespace MovingDay.Notes;

/// <summary>
/// The old server's own list of all its documents, a view exported as a table. It doesn't come from the export of the documents, so it
/// shows when that one left something out.
/// </summary>
public static class OldList
{
    const string Head = "unid;sequence;form;files;version of";

    public static void Write(IEnumerable<ListedRecord> records, TextWriter file)
    {
        file.Write(Head + "\n");
        foreach (var record in records)
            file.Write(string.Create(CultureInfo.InvariantCulture, $"{Unid(record.Id)};{record.Version};{Quoted(record.Form)};{record.Files};{(record.VersionOf is { } other ? Unid(other) : "")}\n"));
    }

    /// <exception cref="FormatException">A line isn't what it should be. Nothing is skipped.</exception>
    public static IReadOnlyList<ListedRecord> Read(TextReader file)
    {
        if (file.ReadLine() != Head) throw new FormatException($"The list doesn't begin with “{Head}”");
        var records = new List<ListedRecord>();
        for (var number = 2; file.ReadLine() is { } line; number++)
        {
            var cells = Cells(line);
            if (cells.Count != 5
                || !Guid.TryParseExact(cells[0], "N", out var id)
                || !int.TryParse(cells[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version)
                || !int.TryParse(cells[3], NumberStyles.None, CultureInfo.InvariantCulture, out var files)) throw new FormatException($"The list makes no sense in line {number}: {line}");
            records.Add(new ListedRecord(id, version, cells[2], files, Guid.TryParseExact(cells[4], "N", out var other) ? other : null));
        }

        return records;
    }

    static List<string> Cells(string line)
    {
        var cells = new List<string>();
        for (var i = 0; i <= line.Length; i++)
        {
            var cell = "";
            if (i < line.Length && line[i] == '"')
            {
                for (i++; i < line.Length; i++)
                {
                    if (line[i] == '"' && (i + 1 == line.Length || line[++i] != '"')) break;
                    cell += line[i];
                }
            }

            while (i < line.Length && line[i] != ';') cell += line[i++];
            cells.Add(cell);
        }

        return cells;
    }

    static string Quoted(string text) => text.IndexOfAny([';', '"']) < 0 ? text : $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    static string Unid(Guid id) => id.ToString("N").ToUpperInvariant();
}

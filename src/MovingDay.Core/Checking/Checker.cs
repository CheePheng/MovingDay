using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Xml.Linq;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Checking;

/// <summary>What is really in a file of the new home.</summary>
public sealed record FileContent(int Size, string Sha256);

/// <summary>
/// Compares every record in the new home with the old document, field by field, and opens every file. It looks at the export again and at
/// the tables themselves, and it uses nothing of the mover's code.
/// </summary>
public static class Checker
{
    /// <param name="old">A full export. It is read a second time, from the beginning.</param>
    /// <param name="seen">Hears about every record that has been compared.</param>
    public static async Task<CheckResult> CheckAsync(OldOffice old, INewHome home, CancellationToken stop, Func<CheckedRecord, Task>? seen = null)
    {
        var packing = await home.PackingListAsync(stop).ConfigureAwait(false);
        var stored = new Dictionary<Guid, StoredRecord>();
        await foreach (var record in home.AllAsync(stop).ConfigureAwait(false)) stored[record.Id] = record;
        var contents = await OpenAsync(home, stored.Values.SelectMany(record => record.Files).Select(file => file.Sha256).Distinct(), stop).ConfigureAwait(false);

        var listed = old.List.GroupBy(line => line.Id).ToDictionary(lines => lines.Key, lines => lines.MaxBy(line => line.Version)!);
        var late = new HashSet<Guid>(); // Written after the old server had made its list, so that only the export knows them.
        var inTwoVersions = InTwoVersions(old.List);
        var notCompared = listed.Keys.Where(stored.ContainsKey).ToHashSet();
        var different = new List<CheckedRecord>();
        var (records, files, facts) = (0, 0, 0);
        foreach (var box in old.Boxes)
        {
            using var export = box.Open();
            foreach (var document in OldSide.Documents(export))
            {
                stop.ThrowIfCancellationRequested();
                var id = Id(document);
                if (!listed.TryGetValue(id, out var line)) late.Add(id);

                // A record may be in more than one box when the office kept working. The list says which version counts.
                if (!stored.TryGetValue(id, out var record) || (line is not null && Version(document) != line.Version)) continue;
                notCompared.Remove(id);
                var compared = Compare(document, record, contents, inTwoVersions.Contains(id));
                if (line is not null) compared = compared with { Facts = [.. compared.Facts, new Fact("Files on the list", $"{line.Files}", $"{OldSide.CountFiles(document)}")] };
                records++;
                files += record.Files.Count;
                facts += compared.Facts.Count;
                if (compared.Differences.Any()) different.Add(compared);
                if (seen is not null) await seen(compared).ConfigureAwait(false);
            }
        }

        var absent = listed.Keys.Concat(late).Where(id => !stored.ContainsKey(id)).ToList();
        var held = absent.Where(id => packing.TryGetValue(id, out var line) && line.State == PackingState.Held).ToHashSet();
        return new CheckResult(records, files, facts, different, [.. absent.Where(id => !held.Contains(id))], [.. stored.Keys.Where(id => !listed.ContainsKey(id) && !late.Contains(id))], [.. held], [.. notCompared]);
    }

    /// <summary>All documents in a file of the export, as they stand there.</summary>
    public static IEnumerable<XElement> Documents(Stream export) => OldSide.Documents(export);

    public static Guid Id(XElement document) => Guid.Parse((string)Info(document).Attribute("unid")!);

    static int Version(XElement document) => (int)Info(document).Attribute("sequence")!;

    static XElement Info(XElement document) => document.Elements().First(element => element.Name.LocalName == "noteinfo");

    /// <summary>Opens files and says what is really in them.</summary>
    public static async Task<IReadOnlyDictionary<string, FileContent>> OpenAsync(INewHome home, IEnumerable<string> files, CancellationToken stop)
    {
        var contents = new ConcurrentDictionary<string, FileContent>();
        using var next = files.GetEnumerator();
        await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => WorkAsync())).ConfigureAwait(false);
        return contents;

        async Task WorkAsync()
        {
            while (Next() is { } hash)
                if (await home.FileAsync(hash, stop).ConfigureAwait(false) is { } content) contents[hash] = new FileContent(content.Length, System.Convert.ToHexStringLower(SHA256.HashData(content.Span)));
        }

        string? Next()
        {
            lock (next) return next.MoveNext() ? next.Current : null;
        }
    }

    /// <summary>Records that two people had saved at the same time, so that there are two versions. Only the old server's list says that.</summary>
    public static IReadOnlySet<Guid> InTwoVersions(IReadOnlyCollection<ListedRecord> list)
    {
        var listed = list.Select(line => line.Id).ToHashSet();
        return list.Where(line => line.VersionOf is { } other && listed.Contains(other)).SelectMany(line => new[] { line.Id, line.VersionOf!.Value }).ToHashSet();
    }

    /// <summary>Everything on which an old document and its copy have to agree.</summary>
    /// <param name="contents">What is in the files of the new home, from <see cref="OpenAsync"/>.</param>
    /// <param name="inTwoVersions">Whether there is another version of this record, from <see cref="InTwoVersions"/>.</param>
    public static CheckedRecord Compare(XElement document, StoredRecord stored, IReadOnlyDictionary<string, FileContent> contents, bool inTwoVersions)
    {
        var old = new OldSide(document, stored.Decisions, inTwoVersions);
        var facts = new List<Fact> { new("Kind", old.Kind, stored.Kind) };
        foreach (var (column, value) in old.Columns) facts.Add(new Fact(column, value, stored.Columns.TryGetValue(column, out var copy) ? NewSide.Value(column, copy) : "(no such column)"));

        // A column that the old side doesn't know is a difference, too. Otherwise a new column would go unchecked without anybody noticing.
        foreach (var (column, copy) in stored.Columns)
            if (!old.Columns.ContainsKey(column)) facts.Add(new Fact(column, "(the checker doesn't know this column)", NewSide.Value(column, copy) ?? ""));

        for (var i = 0; i < Math.Max(old.Files.Count, stored.Files.Count); i++) facts.Add(new Fact($"File {i + 1}", old.Files.ElementAtOrDefault(i), stored.Files.ElementAtOrDefault(i) is { } file ? File(file, contents) : null));
        facts.Add(new Fact("Readers", old.Readers, string.Join(" | ", stored.Readers.Select(name => NewSide.Name(name) is { Length: > 0 } shown ? shown : "(somebody without a name)").Order(StringComparer.Ordinal))));
        facts.Add(new Fact("Links", string.Join(" | ", old.Links), string.Join(" | ", stored.Links.Select(link => link.ToString("N").ToUpperInvariant()))));
        facts.Add(new Fact("OtherFields", old.OtherFields, string.Join(" | ", stored.OtherFields.Select(field => $"{field.Name}: {field.Text}"))));
        facts.AddRange(old.Undecided);
        foreach (var decision in old.Unasked) facts.Add(new Fact("Decisions", null, NewSide.Decision(decision)));
        return new CheckedRecord(old.Id, facts);
    }

    static string File(RecordFile file, IReadOnlyDictionary<string, FileContent> contents) =>
        !contents.TryGetValue(file.Sha256, out var content) ? $"{file.Name}, not in the store"
        : content.Size != file.Size || content.Sha256 != file.Sha256 ? $"{OldSide.Shown(file.Name, content.Size, content.Sha256)}, but the table says {file.Size} bytes, {file.Sha256}"
        : OldSide.Shown(file.Name, content.Size, content.Sha256);
}

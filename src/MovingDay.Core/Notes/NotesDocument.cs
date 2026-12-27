using System.Globalization;
using System.Xml.Linq;

namespace MovingDay.Notes;

/// <summary>One document of the old database, as the export describes it. Nothing is converted or corrected here.</summary>
public sealed record NotesDocument
{
    /// <summary>The universal ID: 32 hexadecimal digits, the same in every copy of the database.</summary>
    public required Guid Id { get; init; }

    /// <summary>How often the document was saved.</summary>
    public required int Version { get; init; }

    public required string Form { get; init; }

    public required NotesTime Created { get; init; }

    public required NotesTime Changed { get; init; }

    /// <summary>Everybody who saved the document, the first one first.</summary>
    public IReadOnlyList<string> ChangedBy { get; init; } = [];

    /// <summary>The document that this one answers, or the one that it is another version of (<see cref="IsConflict"/>).</summary>
    public Guid? Parent { get; init; }

    /// <summary>Two people saved the same document at the same time, and Notes kept both.</summary>
    public bool IsConflict { get; init; }

    /// <summary>A part of the document was already missing in the old database.</summary>
    public bool IsTruncated { get; init; }

    public IReadOnlyList<NotesItem> Items { get; init; } = [];

    /// <summary>The attached files, each with the name that people saw.</summary>
    public IReadOnlyList<NotesFile> Files { get; init; } = [];

    /// <summary>Who may read the document. Nobody listed means everybody, and an empty name is nobody.</summary>
    public IReadOnlyList<string> Readers => [.. Items.Where(item => item.IsReaders).SelectMany(item => item.Texts).Where(name => !string.IsNullOrWhiteSpace(name))];

    /// <summary>The text of a field, or null when the field is empty or missing.</summary>
    public string? Text(string name) => Texts(name) is [{ Length: > 0 } text, ..] ? text : null;

    public IReadOnlyList<string> Texts(string name) => Item(name)?.Texts ?? [];

    public IReadOnlyList<decimal> Numbers(string name) => Item(name)?.Numbers ?? [];

    public IReadOnlyList<NotesTime> Times(string name) => Item(name)?.Times ?? [];

    /// <summary>Formatted text with everything in it: tables, links, places of files.</summary>
    public XElement? RichText(string name) => Item(name)?.RichText;

    public NotesItem? Item(string name) => Items.FirstOrDefault(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A field of a document. The same field can hold a text in one document and a number in the next.</summary>
public sealed record NotesItem
{
    public required string Name { get; init; }

    /// <summary>The field holds names of people.</summary>
    public bool IsNames { get; init; }

    /// <summary>The names in the field are the ones who may read the document.</summary>
    public bool IsReaders { get; init; }

    public IReadOnlyList<string> Texts { get; init; } = [];

    public IReadOnlyList<decimal> Numbers { get; init; } = [];

    public IReadOnlyList<NotesTime> Times { get; init; } = [];

    public XElement? RichText { get; init; }

    /// <summary>What the export calls the content when it is of another kind, such as “formula”.</summary>
    public string? Unknown { get; init; }

    /// <summary>How many values the field has. An empty text is none.</summary>
    public int Count => Texts.Count(text => text.Length > 0) + Numbers.Count + Times.Count;

    /// <summary>All values as one text.</summary>
    public string Shown => string.Join("; ", Texts.Where(text => text.Length > 0).Concat(Numbers.Select(number => number.ToString(CultureInfo.InvariantCulture))).Concat(Times.Select(time => time.ToString())));

    public static NotesItem Of(string name, params string[] texts) => new() { Name = name, Texts = texts };

    public static NotesItem Of(string name, params decimal[] numbers) => new() { Name = name, Numbers = numbers };

    public static NotesItem Of(string name, params NotesTime[] times) => new() { Name = name, Times = times };
}

/// <param name="Name">The name that people saw.</param>
/// <param name="StoredAs">The name inside the database. It differs when a document has two files with the same name.</param>
/// <param name="Bytes">Empty when <paramref name="IsReadable"/> is false.</param>
/// <param name="IsReadable">False when the export holds something that isn't a file.</param>
public sealed record NotesFile(string Name, string StoredAs, ReadOnlyMemory<byte> Bytes, bool IsReadable = true);

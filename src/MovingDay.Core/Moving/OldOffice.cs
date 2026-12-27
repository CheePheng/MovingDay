using MovingDay.Homes;

namespace MovingDay.Moving;

/// <summary>The old side: what the old server says it has, what it gave us, and what people have decided about it.</summary>
/// <param name="List">The old server's own list of all its documents.</param>
/// <param name="Boxes">The export, in several files. It may hold only what has changed since the last one.</param>
public sealed record OldOffice(IReadOnlyCollection<ListedRecord> List, IReadOnlyList<Box> Boxes)
{
    /// <summary>What people have decided so far, because an old record wasn't clear.</summary>
    public IReadOnlyList<Answer> Answers { get; init; } = [];
}

/// <summary>One file of the export.</summary>
public sealed record Box(string Name, Func<Stream> Open);

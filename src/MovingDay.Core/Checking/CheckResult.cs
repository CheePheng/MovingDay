namespace MovingDay.Checking;

/// <summary>One thing on which the old and the new record have to agree, both written in the same way.</summary>
public sealed record Fact(string Name, string? Old, string? New)
{
    public bool IsSame => Old == New;
}

public sealed record CheckedRecord(Guid Id, IReadOnlyList<Fact> Facts)
{
    public IEnumerable<Fact> Differences => Facts.Where(fact => !fact.IsSame);
}

/// <param name="Records">How many records were compared.</param>
/// <param name="Files">How many files were opened and compared.</param>
/// <param name="Facts">How many single things were compared.</param>
/// <param name="Missing">On the old server's list or in the export, but not in the new home.</param>
/// <param name="Extra">In the new home, but neither on the old server's list nor in the export.</param>
/// <param name="Held">Not in the new home yet, because a person has to decide something.</param>
/// <param name="NotCompared">In the new home and on the list, but the export doesn't hold the version that the list names.</param>
public sealed record CheckResult(
    int Records,
    int Files,
    int Facts,
    IReadOnlyList<CheckedRecord> Different,
    IReadOnlyList<Guid> Missing,
    IReadOnlyList<Guid> Extra,
    IReadOnlyList<Guid> Held,
    IReadOnlyList<Guid> NotCompared)
{
    public bool IsComplete => Different.Count == 0 && Missing.Count == 0 && Extra.Count == 0 && Held.Count == 0 && NotCompared.Count == 0;
}

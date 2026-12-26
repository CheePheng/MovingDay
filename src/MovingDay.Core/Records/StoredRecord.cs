namespace MovingDay.Records;

/// <summary>
/// A record as it stands in the tables of the new home, column by column. The checker compares this with the old document, and so it also
/// notices when a value ended up in the wrong column.
/// </summary>
/// <param name="Kind">The table of this kind of record, such as BerthPermit.</param>
public sealed record StoredRecord(
    Guid Id,
    string Kind,
    IReadOnlyDictionary<string, object?> Columns,
    IReadOnlyList<RecordFile> Files,
    IReadOnlyList<string> Readers,
    IReadOnlyList<Guid> Links,
    IReadOnlyList<Decision> Decisions,
    IReadOnlyList<OtherField> OtherFields);

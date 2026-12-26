namespace MovingDay.Records;

/// <summary>A record in its new home. Each kind of record has its own class, and in the database its own table.</summary>
public abstract class OfficeRecord
{
    /// <summary>The ID that the record had in Notes, so every old link still leads to it.</summary>
    public Guid Id { get; set; }

    /// <summary>How often the record was saved in Notes. A newer version replaces an older one, never the other way round.</summary>
    public int Version { get; set; }

    /// <summary>The number that the office gave it, such as P-2012-0031.</summary>
    public string? Number { get; set; }

    public string? Title { get; set; }

    /// <summary>HTML with a few harmless tags. <c>record:ID</c> links to a record, <c>file:2</c> to its second file.</summary>
    public string Body { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    public string CreatedBy { get; set; } = "";

    public DateTimeOffset ChangedAt { get; set; }

    public string ChangedBy { get; set; } = "";

    /// <summary>The record that this one answers.</summary>
    public Guid? AnswerTo { get; set; }

    /// <summary>Two people had saved the record at the same time, and this is the version that doesn't count.</summary>
    public Guid? ReplacedBy { get; set; }

    public List<RecordFile> Files { get; set; } = [];

    /// <summary>Who may read the record. Nobody listed means everybody.</summary>
    public List<string> Readers { get; set; } = [];

    /// <summary>The records that the text links to.</summary>
    public List<Guid> Links { get; set; } = [];

    /// <summary>What a person decided because the old record wasn't clear.</summary>
    public List<Decision> Decisions { get; set; } = [];

    /// <summary>Fields that only some old documents have. They are kept as they were.</summary>
    public List<OtherField> OtherFields { get; set; } = [];
}

/// <param name="Sha256">The hash of the content, and the name under which it is stored. The same file is stored once.</param>
public sealed record RecordFile(string Name, int Size, string Sha256);

/// <param name="OldText">What the old record says.</param>
/// <param name="NewText">What counts from now on. Empty means that the field stays empty.</param>
public sealed record Decision(string Field, string OldText, string NewText, string DecidedBy, DateTimeOffset DecidedAt);

public sealed record OtherField(string Name, string Text);

public sealed class BerthPermit : OfficeRecord
{
    public string? Boat { get; set; }
    public string? Owner { get; set; }
    public string? Berth { get; set; }
    public decimal? LengthInMetres { get; set; }
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public decimal? Fee { get; set; }
    public string? Status { get; set; }
    public string? ApprovedBy { get; set; }
}

public sealed class RepairOrder : OfficeRecord
{
    public string? Place { get; set; }
    public string? Supplier { get; set; }
    public decimal? Cost { get; set; }
    public bool IsUrgent { get; set; }
    public DateOnly? DueOn { get; set; }
    public DateTimeOffset? DoneAt { get; set; }
    public List<string> Crew { get; set; } = [];
}

public sealed class Complaint : OfficeRecord
{
    public string? From { get; set; }
    public string? Phone { get; set; }
    public List<string> Topics { get; set; } = [];
}

public sealed class Incident : OfficeRecord
{
    public DateTimeOffset? HappenedAt { get; set; }
    public string? Place { get; set; }
    public int? Injured { get; set; }
    public List<string> Witnesses { get; set; } = [];
}

public sealed class Letter : OfficeRecord
{
    public string? Recipient { get; set; }
    public DateOnly? SentOn { get; set; }
}

public sealed class Reply : OfficeRecord;

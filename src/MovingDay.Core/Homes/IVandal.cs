using MovingDay.Records;

namespace MovingDay.Homes;

/// <summary>
/// Changes the new home behind the mover's back, as somebody with access to the database could. For tests, and for the page on which
/// visitors may break things. The mover never gets one.
/// </summary>
public interface IVandal
{
    /// <summary>Overwrites what stands in the tables about a record, or puts a new one there.</summary>
    Task ChangeAsync(StoredRecord record, CancellationToken stop);

    Task RemoveAsync(Guid record, CancellationToken stop);

    /// <summary>Changes what is in a file, or loses it (null).</summary>
    Task ChangeFileAsync(string sha256, byte[]? content, CancellationToken stop);
}

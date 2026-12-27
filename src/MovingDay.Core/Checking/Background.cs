using MovingDay.Moving;

namespace MovingDay.Checking;

/// <summary>
/// What the checker has to know beside a document: what people have decided about it, and whether there are other versions of it. Only the
/// old server's list says that.
/// </summary>
public sealed class Background
{
    readonly ILookup<(Guid, string, string), Answer> answers;
    readonly Dictionary<Guid, Guid[]> versions = [];

    public Background(OldOffice old)
    {
        answers = old.Answers.ToLookup(answer => (answer.Record, answer.Field, answer.OldText));
        var listed = old.List.Select(line => line.Id).ToHashSet();
        foreach (var others in old.List.Where(line => line.VersionOf is { } record && listed.Contains(record)).GroupBy(line => line.VersionOf!.Value, line => line.Id))
        {
            Guid[] all = [others.Key, .. others.Distinct()];
            foreach (var one in all) versions[one] = all;
        }
    }

    /// <summary>All versions of a record, because several people had saved it at the same time. The first one comes first. Empty when there is only one.</summary>
    public IReadOnlyList<Guid> Versions(Guid record) => versions.GetValueOrDefault(record) ?? [];

    /// <summary>What somebody has said last about these words in a record.</summary>
    public Answer? Answer(Guid record, string field, string oldText) => answers[(record, field, oldText)].LastOrDefault();
}

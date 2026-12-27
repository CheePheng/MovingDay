using MovingDay.Homes;
using MovingDay.Notes;

namespace MovingDay.Moving;

public enum MoverStep
{
    FileStored,
    Moved,

    /// <summary>Another mover was quicker, or this one didn't hear the answer the first time.</summary>
    AlreadyThere,
    Held,

    /// <summary>The new home doesn't answer. The mover waits and asks again.</summary>
    NoAnswer,
}

public readonly record struct MoverNews(MoverStep Step, Guid? Record);

/// <param name="Moved">How many records this run has saved.</param>
/// <param name="Held">Records with a question that nobody has answered yet.</param>
/// <param name="Missing">Records that the old server lists, but that haven't come out of any box.</param>
public sealed record MoveResult(int Moved, IReadOnlyList<PackingLine> Held, IReadOnlyList<PackingLine> Missing, IReadOnlyList<string> DamagedBoxes)
{
    /// <summary>Every record on the packing list has arrived.</summary>
    public bool IsComplete => Held.Count == 0 && Missing.Count == 0 && DamagedBoxes.Count == 0;
}

/// <summary>
/// Moves the records of the old office into the new home. It may be killed at any moment, and any number of movers may run at the same
/// time: the packing list knows what is done, and a record is ticked off in the same transaction that saves it.
/// </summary>
public sealed class Mover(INewHome home, Patience patience, Action<MoverNews>? tell = null)
{
    int moved;

    public async Task<MoveResult> MoveAsync(OldOffice old, int workers, CancellationToken stop)
    {
        moved = 0;
        var packing = await ListAsync(old.List, stop).ConfigureAwait(false);

        var listed = old.List.Select(line => line.Id).ToHashSet();
        var otherVersions = old.List.Where(line => line.VersionOf is { } record && listed.Contains(record)).DistinctBy(line => line.Id).ToDictionary(line => line.Id, line => line.VersionOf!.Value);
        var converter = new Converter(old.Answers, otherVersions);

        var damaged = new List<string>();
        var hadWork = false;
        foreach (var box in old.Boxes)
        {
            // While this mover was at work, others have done something, too. But a box with nothing left to do takes next to no time. So a
            // mover that starts again soon gets to what still waits, however much has moved already.
            if (hadWork) packing = await PackingListAsync(stop).ConfigureAwait(false);
            hadWork = await UnpackAsync(box, packing, converter, workers, damaged, stop).ConfigureAwait(false);
        }

        packing = await PackingListAsync(stop).ConfigureAwait(false);
        return new MoveResult(
            moved,
            [.. packing.Values.Where(line => line.State == PackingState.Held)],
            [.. packing.Values.Where(line => line.State == PackingState.Waiting)],
            damaged);
    }

    /// <summary>Puts the old server's list on the packing list. When this isn't the first time, most of it is there already.</summary>
    /// <returns>The packing list with everything on it.</returns>
    async Task<IReadOnlyDictionary<Guid, PackingLine>> ListAsync(IReadOnlyCollection<ListedRecord> list, CancellationToken stop)
    {
        var packing = await PackingListAsync(stop).ConfigureAwait(false);
        var news = list.Where(line => !(packing.TryGetValue(line.Id, out var known) && known.Version >= line.Version)).ToList();
        if (news.Count == 0) return packing;

        await AskAsync(async () => { await home.ListAsync(news, stop).ConfigureAwait(false); return true; }, stop).ConfigureAwait(false);
        return await PackingListAsync(stop).ConfigureAwait(false);
    }

    /// <returns>Whether there was something to move in this box.</returns>
    async Task<bool> UnpackAsync(Box box, IReadOnlyDictionary<Guid, PackingLine> packing, Converter converter, int workers, List<string> damaged, CancellationToken stop)
    {
        using var waiting = Documents(box, damaged, (id, version) => !(packing.TryGetValue(id, out var line) && line.State == PackingState.Moved && line.Version >= version)).GetEnumerator();
        using var trouble = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var hadWork = false;
        await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => WorkAsync())).ConfigureAwait(false);
        return hadWork;

        // Takes the next document until there are no more. When one worker fails, the others stop, too.
        async Task WorkAsync()
        {
            try
            {
                while (Next() is { } document)
                    if (await MoveAsync(document, converter, isListed: packing.ContainsKey(document.Id), trouble.Token).ConfigureAwait(false)) hadWork = true;
            }
            catch
            {
                await trouble.CancelAsync().ConfigureAwait(false);
                throw;
            }
        }

        NotesDocument? Next()
        {
            lock (waiting)
            {
                trouble.Token.ThrowIfCancellationRequested();
                return waiting.MoveNext() ? waiting.Current : null;
            }
        }
    }

    /// <returns>False when the record has to wait for a person.</returns>
    async Task<bool> MoveAsync(NotesDocument document, Converter converter, bool isListed, CancellationToken stop)
    {
        if (!isListed)
        {
            ListedRecord late = new(document.Id, document.Version, document.Form, document.Files.Count);
            await AskAsync(async () => { await home.ListAsync([late], stop).ConfigureAwait(false); return true; }, stop).ConfigureAwait(false);
        }

        var conversion = converter.Convert(document);
        if (conversion.Record is not { } record) return await HoldAsync(document, conversion.Questions, stop).ConfigureAwait(false);

        // Files first. If the mover dies here, nobody misses them, and the next one stores the same content under the same name.
        foreach (var (hash, content) in conversion.Contents)
        {
            await AskAsync(async () => { await home.StoreAsync(hash, content, stop).ConfigureAwait(false); return true; }, stop).ConfigureAwait(false);
            Tell(MoverStep.FileStored, document.Id);
        }

        try
        {
            var isNew = await AskAsync(() => home.SaveAsync(record, stop), stop).ConfigureAwait(false);
            if (isNew) Interlocked.Increment(ref moved);
            Tell(isNew ? MoverStep.Moved : MoverStep.AlreadyThere, document.Id);
            return true;
        }
        catch (RefusedException refused)
        {
            // Without this, one record that doesn't fit would stop every mover that comes to it, and the records behind it would never move.
            return await HoldAsync(document, [new Question(document.Id, "Record", refused.Message, Why.Refused)], stop).ConfigureAwait(false);
        }
    }

    /// <returns>Always false: the record has to wait.</returns>
    async Task<bool> HoldAsync(NotesDocument document, IReadOnlyList<Question> questions, CancellationToken stop)
    {
        await AskAsync(async () => { await home.HoldAsync(document.Id, document.Version, questions, stop).ConfigureAwait(false); return true; }, stop).ConfigureAwait(false);
        Tell(MoverStep.Held, document.Id);
        return false;
    }

    /// <summary>The wanted documents of a box. When it ends in the middle, what came before that moves, and so do the other boxes.</summary>
    static IEnumerable<NotesDocument> Documents(Box box, List<string> damaged, Func<Guid, int, bool> isWanted)
    {
        using var export = box.Open();
        using var documents = DxlReader.Read(export, isWanted).GetEnumerator();
        while (true)
        {
            try
            {
                if (!documents.MoveNext()) break;
            }
            catch (DxlException error)
            {
                damaged.Add($"{box.Name}: {error.Message}");
                break;
            }

            yield return documents.Current;
        }
    }

    Task<IReadOnlyDictionary<Guid, PackingLine>> PackingListAsync(CancellationToken stop) => AskAsync(() => home.PackingListAsync(stop), stop);

    Task<T> AskAsync<T>(Func<Task<T>> call, CancellationToken stop) => patience.AskAsync(call, () => Tell(MoverStep.NoAnswer, null), stop);

    void Tell(MoverStep step, Guid? record) => tell?.Invoke(new MoverNews(step, record));
}

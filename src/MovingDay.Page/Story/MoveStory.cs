using System.Xml.Linq;
using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Notes;
using MovingDay.Office;
using MovingDay.Records;

namespace MovingDay.Page.Story;

public enum Stage
{
    Packed,
    Moving,
    PowerCut,

    /// <summary>Some records wait for the visitor.</summary>
    Questions,
    Checking,
    Checked,

    /// <summary>The visitor has damaged something, and the checker has looked at everything again.</summary>
    Broken,
}

public enum CrateState
{
    Waiting,
    Moved,
    Held,
    Checked,
    Damaged,
}

public enum Pace
{
    Move,
    Check,
}

/// <summary>A record as a square on the packing list.</summary>
public sealed class Crate(ListedRecord line, string title)
{
    public Guid Id { get; } = line.Id;

    public string Title { get; } = title;

    /// <summary>How many files the old server's list names.</summary>
    public int Files { get; } = line.Files;

    /// <summary>How many of them have arrived. One that nobody could open any more stays behind.</summary>
    public int FilesThere { get; internal set; }

    public CrateState State { get; internal set; }

    public bool IsThere => State is CrateState.Moved or CrateState.Checked or CrateState.Damaged;
}

/// <param name="New">Null as long as it hasn't moved.</param>
/// <param name="Facts">What the checker compares. Empty as long as there is nothing to compare.</param>
public sealed record OpenedRecord(Guid Id, NotesDocument Old, StoredRecord? New, IReadOnlyList<Fact> Facts);

/// <summary>
/// What happens on the page, without anything that is visible. The mover, the converter and the checker are the real ones; only the new
/// home is in the memory of the browser and takes its time.
/// </summary>
public sealed class MoveStory
{
    const int Movers = 3;

    readonly InventedOffice office = InventedOffice.Small();
    readonly OldOffice old;
    readonly MemoryHome home = new();
    readonly Func<Pace, CancellationToken, Task> pause;
    readonly Dictionary<Guid, Crate> crates;
    readonly Lazy<Dictionary<Guid, NotesDocument>> documents;
    readonly Lazy<Dictionary<Guid, XElement>> exported;
    readonly Dictionary<Question, Answer> answers = [];
    readonly HashSet<Guid> halfway = [];
    readonly List<(Guid Record, string Fact)> accidents = [];
    Action pull = () => { };

    public MoveStory(Func<Pace, CancellationToken, Task> pause)
    {
        this.pause = pause;
        old = office.Export();
        crates = office.Records.Zip(old.List).ToDictionary(pair => pair.Second.Id, pair => new Crate(pair.Second, pair.First.Document.Text("Subject") ?? ""));
        Crates = [.. old.List.Select(line => crates[line.Id])];
        documents = new(() => old.Boxes.SelectMany(box => Read(box, export => DxlReader.Read(export))).ToDictionary(document => document.Id));
        exported = new(() => old.Boxes.SelectMany(box => Read(box, Checker.Documents)).ToDictionary(Checker.Id));
    }

    public event Action? Changed;

    public Stage Stage { get; private set; }

    /// <summary>All records, in the order in which they were written.</summary>
    public IReadOnlyList<Crate> Crates { get; }

    public int Files => Crates.Sum(crate => crate.Files);

    public int Moved => Crates.Count(crate => crate.IsThere);

    public int FilesStored => Crates.Where(crate => crate.IsThere).Sum(crate => crate.FilesThere);

    /// <summary>How many records had moved when the plug was pulled. Forgotten after a repair, because then some of them do move again.</summary>
    public int MovedBeforeTheCut { get; private set; }

    /// <summary>Records whose file was there already when the plug was pulled, but not the record itself.</summary>
    public int Halfway { get; private set; }

    /// <summary>Records that were saved a second time after the power cut. There should be none.</summary>
    public int MovedTwice { get; private set; }

    /// <summary>What only a person can decide.</summary>
    public IReadOnlyList<Question> Questions { get; private set; } = [];

    public bool IsAnswered => Questions.All(HasAnswer);

    public CheckResult? Check { get; private set; }

    /// <summary>How many facts the checker has compared so far.</summary>
    public int FactsSeen { get; private set; }

    /// <summary>How many accidents the visitor has caused, and how many of them the checker has named.</summary>
    public int Broken => accidents.Count;

    public int Found { get; private set; }

    /// <summary>What the checker says about the record that the visitor has damaged.</summary>
    public Fact? Verdict { get; private set; }

    /// <summary>Records that are worth a look, the best one first.</summary>
    public IReadOnlyList<Guid> Stars => office.Stars;

    public OpenedRecord? Opened { get; private set; }

    /// <summary>What can happen to the open record.</summary>
    public IReadOnlyList<Accident> Possible => Stage is Stage.Checked or Stage.Broken && Opened?.New is { } record ? [.. Accidents.All.Where(accident => accident.On(record) is not null)] : [];

    /// <summary>Starts the move, or goes on with it. When nothing is left to move, the checker looks at everything.</summary>
    public async Task StartAsync()
    {
        Enter(Stage.Moving);
        using var plug = new CancellationTokenSource();
        pull = plug.Cancel;
        halfway.Clear();
        MoveResult result;
        try
        {
            result = await new Mover(new SlowHome(home, stop => pause(Pace.Move, stop)), new Patience(), Hear).MoveAsync(Answered, Movers, plug.Token);
        }
        catch (OperationCanceledException)
        {
            (MovedBeforeTheCut, Halfway) = (Moved, halfway.Count);
            Enter(Stage.PowerCut);
            return;
        }
        finally
        {
            pull = () => { };
        }

        Questions = [.. result.Held.SelectMany(line => line.Questions).Distinct().OrderBy(question => question.Why)];
        if (Questions.Count > 0) Enter(Stage.Questions);
        else await CheckAsync(Stage.Checked);
    }

    /// <summary>Kills all movers, wherever they are. None of them gets the chance to clean up.</summary>
    public void PullThePlug() => pull();

    public IReadOnlyList<Choice> ChoicesFor(Question question) => PlainWords.Choices(question, documents.Value);

    public bool HasAnswer(Question question) => answers.ContainsKey(question);

    public bool HasAnswer(Question question, Choice choice) => answers.TryGetValue(question, out var answer) && answer.Text == choice.Text;

    public void Answer(Question question, Choice choice)
    {
        answers[question] = new Answer(question.Record, question.Field, question.OldText, choice.Text, "You", DateTimeOffset.Now);
        Changed?.Invoke();
    }

    public void Open(Guid record)
    {
        var stored = Now(home.FindAsync(record, default));
        var facts = stored is null ? [] : Checker.Compare(exported.Value[record], stored, Now(Checker.OpenAsync(home, stored.Files.Select(file => file.Sha256).Distinct(), default)), new Background(Answered)).Facts;
        Opened = new OpenedRecord(record, documents.Value[record], stored, facts);
        Changed?.Invoke();
    }

    /// <summary>What is in a file of the new home, or null when it isn't there.</summary>
    public byte[]? File(string sha256) => Now(home.FileAsync(sha256, default))?.ToArray();

    /// <summary>Damages the open record, and lets the checker look at everything again.</summary>
    public async Task BreakAsync(Accident accident)
    {
        if (Opened?.New is not { } record || accident.On(record) is not { } damage) return;
        await damage.DoAsync(home, home, default);
        accidents.Add((record.Id, damage.Fact));
        Stage = Stage.Checking;
        Open(record.Id);
        await CheckAsync(Stage.Broken);
        Open(record.Id);
    }

    /// <summary>Damages several records, each in its own way.</summary>
    public async Task BreakManyAsync(int count, Random dice)
    {
        var victims = Crates.Where(crate => crate.State == CrateState.Checked).ToArray();
        dice.Shuffle(victims);
        foreach (var victim in victims.Take(count))
        {
            var record = (await home.FindAsync(victim.Id, default))!;
            var possible = Accidents.All.Where(accident => accident.On(record) is not null).ToArray();
            var damage = possible[dice.Next(possible.Length)].On(record)!;
            await damage.DoAsync(home, home, default);
            accidents.Add((victim.Id, damage.Fact));
        }

        await CheckAsync(Stage.Broken);
        Open(accidents[0].Record);
    }

    /// <summary>Moves everything again that the checker has complained about, and nothing else.</summary>
    public async Task MoveAgainAsync()
    {
        if (Check is not { } check) return;
        foreach (var extra in check.Extra) await home.RemoveAsync(extra, default);
        Guid[] damaged = [.. check.Different.Select(record => record.Id), .. check.Missing];
        await home.MoveAgainAsync(damaged, default);
        foreach (var record in damaged) crates[record].State = CrateState.Waiting;
        accidents.Clear();
        MovedBeforeTheCut = 0;
        await StartAsync();
        if (Opened is { } open) Open(open.Id);
    }

    /// <summary>The old office, with everything that the visitor has decided so far.</summary>
    OldOffice Answered => old with { Answers = [.. answers.Values] };

    async Task CheckAsync(Stage next)
    {
        foreach (var crate in Crates.Where(crate => crate.IsThere)) crate.State = CrateState.Moved;
        (Check, FactsSeen, Found, Verdict) = (null, 0, 0, null);
        Enter(Stage.Checking);
        var result = await Checker.CheckAsync(Answered, home, default, async record =>
        {
            crates[record.Id].State = record.Differences.Any() ? CrateState.Damaged : CrateState.Checked;
            FactsSeen += record.Facts.Count;
            Changed?.Invoke();
            await pause(Pace.Check, default);
        });

        foreach (var missing in result.Missing) crates[missing].State = CrateState.Damaged;
        foreach (var (record, fact) in accidents) Judge(result, record, fact);
        Check = result;
        Enter(next);
    }

    /// <summary>Has the checker named this accident?</summary>
    void Judge(CheckResult result, Guid record, string fact)
    {
        var verdict = fact switch
        {
            "Missing" when result.Missing.Contains(record) => new Fact("Record", "on the old server's list", "not there"),
            "Extra" when result.Extra.Count > 0 => new Fact("Record", "once on the old server's list", "there twice"),
            _ => result.Different.FirstOrDefault(different => different.Id == record)?.Differences.FirstOrDefault(difference => difference.Name == fact),
        };
        if (verdict is null) return;
        Found++;
        Verdict = verdict;
        crates[record].State = CrateState.Damaged;
    }

    void Hear(MoverNews news)
    {
        if (news.Record is not { } record) return;
        switch (news.Step)
        {
            case MoverStep.FileStored: halfway.Add(record); break;
            case MoverStep.Moved:
                if (crates[record].IsThere) MovedTwice++;
                crates[record].State = CrateState.Moved;
                crates[record].FilesThere = Now(home.FindAsync(record, default))!.Files.Count;
                halfway.Remove(record);
                if (Opened?.Id == record) Open(record);
                break;
            case MoverStep.Held: crates[record].State = CrateState.Held; break;
        }

        Changed?.Invoke();
    }

    void Enter(Stage stage)
    {
        Stage = stage;
        Changed?.Invoke();
    }

    /// <summary>The home in memory answers at once, so there is nothing to wait for.</summary>
    static T Now<T>(Task<T> task) => task.GetAwaiter().GetResult();

    static List<T> Read<T>(Box box, Func<Stream, IEnumerable<T>> read)
    {
        using var export = box.Open();
        return [.. read(export)];
    }
}

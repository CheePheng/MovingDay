using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Notes;
using MovingDay.Records;
using MovingDay.Tests.Homes;
using static MovingDay.Notes.NotesItem;

namespace MovingDay.Tests.Moving;

/// <summary>
/// Three movers work at the same time, two on the first export and one on a newer one. A dice decides whose step comes next, who dies and
/// whose answer gets lost. Nothing here depends on a clock or on threads, so the same seed plays the same storm again.
/// </summary>
public class StormTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    static int Storms => int.TryParse(Environment.GetEnvironmentVariable("STORMS"), out var number) ? number : 500;

    [Fact]
    public async Task After_the_storm_every_record_is_there_once_in_its_newest_version()
    {
        var deaths = 0;
        for (var seed = 1; seed <= Storms; seed++)
        {
            var home = new MemoryHome();
            deaths += await new Storm(seed, home).RageAsync();
            Assert.True(await ProblemAsync(home) is not { } problem, $"seed {seed}: {await ProblemAsync(home)}");
        }

        Assert.True(deaths > Storms, $"only {deaths} movers died in {Storms} storms");
    }

    [Fact]
    public async Task A_home_without_the_tick_on_the_list_would_not_survive()
    {
        var damaged = 0;
        for (var seed = 1; seed <= 100; seed++)
        {
            var home = new MemoryHome();
            await new Storm(seed, new CarelessHome(home)).RageAsync();
            if (await ProblemAsync(home) is not null) damaged++;
        }

        Assert.InRange(damaged, 1, 100);
    }

    static async Task<string?> ProblemAsync(MemoryHome home)
    {
        var packing = await home.PackingListAsync(Stop);
        if (packing.Count != 7) return $"{packing.Count} lines on the list";
        for (var number = 1; number <= 7; number++)
        {
            var line = packing[Id(number)];
            if (line.State != (number == 7 ? PackingState.Held : PackingState.Moved)) return $"{number} is {line.State}";
            if (number == 7) continue;
            var expected = Newer.FirstOrDefault(document => document.Id == Id(number)) ?? First.First(document => document.Id == Id(number));
            var stored = await home.FindAsync(Id(number), Stop);
            if (stored is null) return $"{number} is missing";
            if (!Equals(stored.Columns["Version"], expected.Version) || !Equals(stored.Columns["Title"], expected.Text("Subject"))) return $"{number} is version {stored.Columns["Version"]}";
            if (stored.Files.Count != expected.Files.Count) return $"{number} has {stored.Files.Count} files";
            foreach (var file in stored.Files)
                if (await home.FileAsync(file.Sha256, Stop) is null) return $"a file of {number} is missing";
        }

        return null;
    }

    sealed class Storm(int seed, INewHome home)
    {
        readonly INewHome home = home;
        readonly Random dice = new(seed);
        readonly List<Gate> waiting = [];
        int deathsLeft = 6;

        public async Task<int> RageAsync()
        {
            Life[] lives = [new(this, OfficeOf(First)), new(this, OfficeOf(First)), new(this, OfficeOf(Newer))];
            foreach (var life in lives) life.Start();
            while (waiting.Count > 0)
            {
                var gate = waiting[dice.Next(waiting.Count)];
                waiting.Remove(gate);
                var fate = dice.Next(100);
                if (fate < 6 && deathsLeft > 0)
                {
                    deathsLeft--;
                    var dying = waiting.Where(other => other.Life == gate.Life).ToList();
                    waiting.RemoveAll(dying.Contains);
                    foreach (var other in dying.Prepend(gate)) other.Way.SetException(new PowerCutException());
                    gate.Life.Start();
                }
                else if (fate < 16)
                {
                    gate.Way.SetException(new NotReachableException("no answer"));
                }
                else
                {
                    gate.Way.SetResult();
                }
            }

            foreach (var life in lives) await life.Work;
            await new Mover(home, new Patience()).MoveAsync(OfficeOf(First), workers: 1, Stop); // somebody looks whether anything is left
            return 6 - deathsLeft;
        }

        sealed record Gate(Life Life, TaskCompletionSource Way);

        /// <summary>A mover that is started again whenever it dies.</summary>
        sealed class Life(Storm storm, OldOffice office)
        {
            public Task Work { get; private set; } = Task.CompletedTask;

            public void Start()
            {
                var mover = new Mover(new ShakyHome(storm.home, _ => WaitAsync()), new Patience((_, _) => Task.CompletedTask));
                Work = mover.MoveAsync(office, workers: 2, Stop);
            }

            Task WaitAsync()
            {
                var gate = new Gate(this, new TaskCompletionSource());
                storm.waiting.Add(gate);
                return gate.Way.Task;
            }
        }
    }

    /// <summary>Saves whatever comes, whether the packing list expects it or not.</summary>
    sealed class CarelessHome(MemoryHome home) : INewHome
    {
        public async Task<bool> SaveAsync(OfficeRecord record, CancellationToken stop)
        {
            if (await home.SaveAsync(record, stop)) return true;
            var other = new MemoryHome();
            await other.ListAsync([new ListedRecord(record.Id, record.Version, "", 0)], stop);
            await other.SaveAsync(record, stop);
            await home.ChangeAsync((await other.FindAsync(record.Id, stop))!, stop);
            return true;
        }

        public Task ListAsync(IReadOnlyCollection<ListedRecord> records, CancellationToken stop) => home.ListAsync(records, stop);
        public Task<IReadOnlyDictionary<Guid, PackingLine>> PackingListAsync(CancellationToken stop) => home.PackingListAsync(stop);
        public Task StoreAsync(string sha256, ReadOnlyMemory<byte> content, CancellationToken stop) => home.StoreAsync(sha256, content, stop);
        public Task HoldAsync(Guid record, int version, IReadOnlyList<Question> questions, CancellationToken stop) => home.HoldAsync(record, version, questions, stop);
        public Task MoveAgainAsync(IReadOnlyCollection<Guid> records, CancellationToken stop) => home.MoveAgainAsync(records, stop);
        public Task<StoredRecord?> FindAsync(Guid record, CancellationToken stop) => home.FindAsync(record, stop);
        public IAsyncEnumerable<StoredRecord> AllAsync(CancellationToken stop) => home.AllAsync(stop);
        public Task<ReadOnlyMemory<byte>?> FileAsync(string sha256, CancellationToken stop) => home.FileAsync(sha256, stop);
    }

    static readonly NotesDocument[] First =
    [
        Letter(1), Letter(2, "same file"), Letter(3, "same file"), Letter(4), Letter(5), Letter(6),
        Old.Document("Permit", Of("DateFrom", "31.02.2001")) with { Id = Id(7), Version = 1 },
    ];

    static readonly NotesDocument[] Newer = [Letter(2, "same file", "other file") with { Version = 2 }, Letter(5) with { Version = 3 }];

    static NotesDocument Letter(int number, params string[] files) => Old.Document("Letter", Of("Subject", $"Letter {number} with {files.Length} files")) with
    {
        Id = Id(number),
        Version = 1,
        Files = [.. files.Select((file, place) => new NotesFile($"{place}.txt", $"{place}.txt", System.Text.Encoding.UTF8.GetBytes(file)))],
    };

    static OldOffice OfficeOf(NotesDocument[] documents)
    {
        var export = new MemoryStream();
        DxlWriter.Write(documents, export);
        return new OldOffice([.. documents.Select(document => new ListedRecord(document.Id, document.Version, document.Form, document.Files.Count))], [new Box("box", () => new MemoryStream(export.ToArray()))]);
    }

    static Guid Id(int number) => new(number, 0, 0, new byte[8]);
}

using System.Net;
using System.Net.Sockets;
using MovingDay.Checking;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Office;
using MovingDay.Records;
using MovingDay.Tests.Homes;

namespace MovingDay.Azure.Tests;

/// <summary>SQL Server and Blob Storage keep the same promises as the home in memory.</summary>
public sealed class AzureHomeTests : HomeContract, IAsyncDisposable
{
    readonly Servers servers = new();

    static CancellationToken Stop => TestContext.Current.CancellationToken;

    protected override async Task<INewHome> EmptyAsync() => await servers.NewHomeAsync();

    protected override IVandal Vandal(INewHome home) => new AzureVandal((AzureHome)home);

    public ValueTask DisposeAsync() => servers.DisposeAsync();

    [Fact]
    public async Task A_whole_office_moves_in_and_the_checker_finds_every_accident()
    {
        var (home, office) = await MovedAsync(InventedOffice.Big(600, seed: 11));
        var check = await Checker.CheckAsync(office.Answered(), home, Stop);
        Assert.Equal((600, true), (check.Records, check.IsComplete));

        var vandal = new AzureVandal(home);
        var victims = new List<StoredRecord>();
        await foreach (var record in home.AllAsync(Stop)) victims.Add(record);
        foreach (var accident in Accidents.All)
        {
            var (victim, damage) = victims.Select(record => (Record: record, Damage: accident.On(record))).First(pair => pair.Damage is not null);
            await damage!.DoAsync(home, vandal, Stop);

            check = await Checker.CheckAsync(office.Answered(), home, Stop);
            Assert.False(check.IsComplete, accident.Name);

            foreach (var extra in check.Extra) await vandal.RemoveAsync(extra, Stop);
            await home.MoveAgainAsync([.. check.Missing, .. check.Different.Select(record => record.Id)], Stop);
            await new Mover(home, new Patience()).MoveAsync(office.Answered(), workers: 4, Stop);
            Assert.True((await Checker.CheckAsync(office.Answered(), home, Stop)).IsComplete, accident.Name);
        }
    }

    /// <summary>A column that nobody checks could be wrong for years. So every column of every table is damaged once, by hand, and the checker has to say so.</summary>
    [Fact]
    public async Task There_is_no_column_that_the_checker_does_not_look_at()
    {
        var (home, office) = await MovedAsync(InventedOffice.Big(600, seed: 11));
        var vandal = new AzureVandal(home);
        var unnoticed = new List<string>();
        var columns = await vandal.ColumnsAsync(Stop);
        foreach (var column in columns)
        {
            var undo = await vandal.SpoilAsync(column, Stop);
            var check = await Checker.CheckAsync(office.Answered(), home, Stop);
            if (check.IsComplete) unnoticed.Add($"{column}");
            await undo(Stop);
        }

        Assert.Empty(unnoticed);
        Assert.InRange(columns.Count, 45, 80);
        Assert.True((await Checker.CheckAsync(office.Answered(), home, Stop)).IsComplete);
    }

    /// <summary>In Notes, a field of the record said who may read it. Here the database itself knows, whatever program asks.</summary>
    [Fact]
    public async Task A_private_record_stays_private()
    {
        var (home, office) = await MovedAsync(InventedOffice.Big(600, seed: 11));
        var secret = office.Records.Count(record => record.Document.Readers.Count > 0);
        var forSafety = office.Records.Count(record => record.Document.Readers.Contains("[Safety]"));
        Assert.True(secret > forSafety && forSafety > 0);

        Assert.Equal(600 - secret, await home.CountAsReaderAsync([], Stop));
        Assert.Equal(600 - secret + forSafety, await home.CountAsReaderAsync(["[Safety]"], Stop));
        Assert.Equal(600, await home.CountAsReaderAsync(["CN=Rosa Lindqvist/OU=Harbour/O=PortOtter"], Stop));
    }

    [Fact]
    public async Task A_text_that_is_too_long_is_refused_instead_of_being_cut()
    {
        var home = await servers.NewHomeAsync();
        var letter = new Letter { Id = Guid.NewGuid(), Version = 1, Title = new string('x', 5000) };
        await home.ListAsync([new ListedRecord(letter.Id, 1, "Letter", 0)], Stop);

        // The server's own words would quote the text.
        Assert.Equal("error 2628", (await Assert.ThrowsAsync<RefusedException>(() => home.SaveAsync(letter, Stop))).Message);
        Assert.Null(await home.FindAsync(letter.Id, Stop));
        Assert.Equal(PackingState.Waiting, (await home.PackingListAsync(Stop))[letter.Id].State);
    }

    [Fact]
    public async Task When_the_servers_do_not_answer_it_says_so_and_nothing_else()
    {
        var nowhere = new AzureHome(new AzureAddress("Server=127.0.0.1,1;User Id=sa;Password=x;Connect Timeout=1;TrustServerCertificate=true;Database=none", "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=AAAA;BlobEndpoint=http://127.0.0.1:1/devstoreaccount1", "none"));

        await Assert.ThrowsAsync<NotReachableException>(() => nowhere.PrepareAsync(Stop));
        await Assert.ThrowsAsync<NotReachableException>(() => nowhere.PackingListAsync(Stop));
        await Assert.ThrowsAsync<NotReachableException>(() => nowhere.StoreAsync("aa", "x"u8.ToArray(), Stop));
        await Assert.ThrowsAsync<NotReachableException>(() => nowhere.FileAsync("aa", Stop));
    }

    [Fact]
    public async Task When_it_is_asked_again_it_really_tries_again()
    {
        // A server that hangs up on everybody, and counts how often somebody has called.
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var calls = 0;
        _ = Task.Run(async () =>
        {
            while (true)
            {
                using var caller = await server.AcceptTcpClientAsync(Stop);
                Interlocked.Increment(ref calls);
            }
        }, Stop);
        var home = new AzureHome(new AzureAddress($"Server={server.LocalEndpoint.ToString()!.Replace(':', ',')};User Id=sa;Password=x;Connect Timeout=1;TrustServerCertificate=true", "UseDevelopmentStorage=true", "none"));

        await Assert.ThrowsAsync<NotReachableException>(() => home.CountAsync(Stop));
        var before = calls;
        await Assert.ThrowsAsync<NotReachableException>(() => home.CountAsync(Stop));

        Assert.InRange(before, 1, int.MaxValue);
        Assert.True(calls > before, $"It has repeated the last error without calling the server: {before} calls before, {calls} after.");
    }

    async Task<(AzureHome, InventedOffice)> MovedAsync(InventedOffice office)
    {
        var home = await servers.NewHomeAsync();
        var result = await new Mover(home, new Patience()).MoveAsync(office.Answered(), workers: 4, Stop);
        Assert.True(result.IsComplete);
        return (home, office);
    }
}

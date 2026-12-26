using MovingDay.Azure;

namespace MovingDay.Azure.Tests;

/// <summary>
/// The servers for these tests: a SQL Server and Azurite, Microsoft's own copy of Azure's storage. On GitHub they are started before the
/// tests. Without them the tests are skipped, and the page that shows the results says how many ran.
/// </summary>
public sealed class Servers : IAsyncDisposable
{
    static readonly string? Sql = Environment.GetEnvironmentVariable("MOVINGDAY_SQL");
    static readonly string? Files = Environment.GetEnvironmentVariable("MOVINGDAY_FILES");

    readonly List<AzureHome> homes = [];

    /// <summary>A new home with a database and a container of its own.</summary>
    public async Task<AzureHome> NewHomeAsync()
    {
        Assert.SkipWhen(Sql is null || Files is null, "Needs MOVINGDAY_SQL and MOVINGDAY_FILES");
        var name = $"test{Guid.NewGuid():N}";
        var home = new AzureHome(new AzureAddress($"{Sql};Database={name}", Files!, name));
        homes.Add(home);
        await home.PrepareAsync(TestContext.Current.CancellationToken);
        return home;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var home in homes) await home.DemolishAsync();
    }
}

using System.Security.Cryptography;
using MovingDay.Homes;

namespace MovingDay.Azure.Tests;

/// <summary>The storage alone. These only need Azurite.</summary>
public sealed class FilesTests : IAsyncLifetime
{
    static readonly string? Files = Environment.GetEnvironmentVariable("MOVINGDAY_FILES");
    static readonly byte[] Photo = [.. Enumerable.Range(0, 70_000).Select(i => (byte)(i * 7))];
    static readonly string Name = Convert.ToHexStringLower(SHA256.HashData(Photo));

    readonly AzureHome home = new(new AzureAddress("Server=nowhere", Files ?? "UseDevelopmentStorage=true", $"test{Guid.NewGuid():N}"));

    static CancellationToken Stop => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipWhen(Files is null, "Needs MOVINGDAY_FILES");
        await home.Blobs.CreateAsync(cancellationToken: Stop);
    }

    public async ValueTask DisposeAsync()
    {
        if (Files is not null) await home.Blobs.DeleteIfExistsAsync();
    }

    [Fact]
    public async Task A_file_comes_back_byte_for_byte_and_can_be_stored_again()
    {
        Assert.Null(await home.FileAsync(Name, Stop));

        await home.StoreAsync(Name, Photo, Stop);
        await home.StoreAsync(Name, Photo, Stop);

        Assert.Equal(Photo, (await home.FileAsync(Name, Stop))!.Value.ToArray());
    }

    [Fact]
    public async Task A_damaged_file_is_repaired_by_storing_it_again()
    {
        var vandal = new AzureVandal(home);
        await home.StoreAsync(Name, Photo, Stop);

        await vandal.ChangeFileAsync(Name, Photo[..100], Stop);
        Assert.Equal(100, (await home.FileAsync(Name, Stop))!.Value.Length);
        await vandal.ChangeFileAsync(Name, null, Stop);
        Assert.Null(await home.FileAsync(Name, Stop));

        await home.StoreAsync(Name, Photo, Stop);
        Assert.Equal(Photo, (await home.FileAsync(Name, Stop))!.Value.ToArray());
    }

    [Fact]
    public async Task An_empty_file_is_a_file_and_not_a_missing_one()
    {
        await home.StoreAsync("empty", Array.Empty<byte>(), Stop);

        Assert.Equal(0, (await home.FileAsync("empty", Stop))?.Length);
    }

    [Fact]
    public async Task A_storage_that_does_not_answer_is_worth_another_try()
    {
        var nowhere = new AzureHome(new AzureAddress("Server=nowhere", "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=AAAA;BlobEndpoint=http://127.0.0.1:1/devstoreaccount1", "none"));

        await Assert.ThrowsAsync<NotReachableException>(() => nowhere.StoreAsync(Name, Photo, Stop));
        await Assert.ThrowsAsync<NotReachableException>(() => nowhere.FileAsync(Name, Stop));
    }

    [Fact]
    public async Task Whoever_stops_the_move_gets_no_excuses()
    {
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => home.StoreAsync(Name, Photo, stop.Token));
    }
}

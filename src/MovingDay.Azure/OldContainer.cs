using Azure.Identity;
using Azure.Storage.Blobs;
using MovingDay.Moving;

namespace MovingDay.Azure;

public static class StorageAccount
{
    /// <param name="account">
    /// The address of the account. Then the program signs in as itself, and there is no password that could get lost. Or a connection
    /// string with a key, for an account on the own computer.
    /// </param>
    public static BlobContainerClient Container(string account, string name, BlobClientOptions? options = null) => account.StartsWith("https://", StringComparison.Ordinal)
        ? new BlobServiceClient(new Uri(account), new DefaultAzureCredential(), options).GetBlobContainerClient(name)
        : new BlobContainerClient(account, name, options);
}

/// <summary>The old office in a container of the storage account. The files are the same as in a folder.</summary>
public static class OldContainer
{
    public static async Task UploadAsync(string folder, BlobContainerClient container, CancellationToken stop)
    {
        await container.CreateIfNotExistsAsync(cancellationToken: stop).ConfigureAwait(false);
        foreach (var file in Directory.GetFiles(folder)) await container.GetBlobClient(Path.GetFileName(file)).UploadAsync(file, overwrite: true, stop).ConfigureAwait(false);
    }

    public static (OldOffice Office, IReadOnlyList<Answer> Answers) Read(BlobContainerClient container)
    {
        var names = container.GetBlobs().Select(file => file.Name).ToList();
        return (OldFolder.Read(names, Open), OldFolder.ReadAnswers(names, Open));

        Stream Open(string name) => container.GetBlobClient(name).OpenRead();
    }
}

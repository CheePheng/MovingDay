using System.Data;
using System.Net.Sockets;
using System.Text.Json;
using Azure;
using Azure.Core;
using Azure.Storage;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Azure;

/// <param name="Sql">The connection to the database.</param>
/// <param name="Files">The storage account, by its address or by a connection string.</param>
/// <param name="Container">The container for the files.</param>
public sealed record AzureAddress(string Sql, string Files, string Container);

/// <summary>The new home in SQL Server and Blob Storage. The packing list is a table beside the records, so one transaction covers both.</summary>
public sealed class AzureHome : INewHome
{
    /// <summary>
    /// Numbers of errors after which it makes sense to ask again: timeouts, broken connections, a server that is still starting (it may
    /// refuse the right password, too), a deadlock, and what Azure says while it moves a database to another computer.
    /// </summary>
    static readonly HashSet<int> AskAgain = [-2, 20, 64, 121, 233, 258, 922, 1205, 4060, 4221, 10053, 10054, 10060, 10061, 11001, 18456, 40143, 40197, 40501, 40540, 40613, 49918, 49919, 49920];

    /// <summary>What SQL Server says when a value doesn't fit into its column: a number is too big, a text too long, or something has to be there and isn't.</summary>
    static readonly HashSet<int> Refusals = [220, 515, 547, 2628, 8115, 8152];

    /// <summary>
    /// A call that takes more than ten seconds counts as unanswered. In one piece, a big file on a slow line would never arrive, however
    /// often it is sent.
    /// </summary>
    const int PartSize = 4 << 20;

    readonly AzureAddress address;
    readonly DbContextOptions<HarbourDb> options;
    readonly BlobContainerClient files;

    public AzureHome(AzureAddress address)
    {
        // The mover has its own patience. If the clients waited, too, nobody would know for how long. SQL Server's client would even repeat
        // its last error for up to a minute, without asking the server.
        this.address = address with { Sql = new SqlConnectionStringBuilder(address.Sql) { PoolBlockingPeriod = PoolBlockingPeriod.NeverBlock }.ConnectionString };
        options = new DbContextOptionsBuilder<HarbourDb>().UseSqlServer(this.address.Sql).Options;
        files = StorageAccount.Container(address.Files, address.Container, new BlobClientOptions { Retry = { MaxRetries = 0, NetworkTimeout = TimeSpan.FromSeconds(10), Mode = RetryMode.Fixed } });
    }

    /// <summary>Makes the database, its tables and the container, unless they are there already.</summary>
    public Task PrepareAsync(CancellationToken stop) => ReachAsync(async () =>
    {
        await using var db = Open();
        await db.Database.EnsureCreatedAsync(stop).ConfigureAwait(false);
        foreach (var step in Privacy.Steps(db.Model)) await db.Database.ExecuteSqlRawAsync(step, stop).ConfigureAwait(false);
        return await files.CreateIfNotExistsAsync(cancellationToken: stop).ConfigureAwait(false);
    }, stop);

    /// <summary>Tears it all down. Only for tests.</summary>
    public async Task DemolishAsync()
    {
        await using var db = Open();
        await db.Database.EnsureDeletedAsync().ConfigureAwait(false);
        await files.DeleteIfExistsAsync().ConfigureAwait(false);
    }

    public Task ListAsync(IReadOnlyCollection<ListedRecord> records, CancellationToken stop) => ReachAsync(async () =>
    {
        // All lines in one statement, as JSON. HOLDLOCK, because several movers may bring the same list at the same moment.
        var lines = JsonSerializer.Serialize(records.GroupBy(record => record.Id).Select(versions => versions.MaxBy(record => record.Version)!).Select(line => new { line.Id, line.Version, line.Form, line.Files }));
        await using var db = Open();
        return await db.Database.ExecuteSqlAsync(
            $"""
             MERGE PackingList WITH (HOLDLOCK) AS line
             USING (SELECT * FROM OPENJSON({lines}) WITH (Id uniqueidentifier, Version int, Form nvarchar(200), Files int)) AS listed ON line.Id = listed.Id
             WHEN MATCHED AND line.Version < listed.Version THEN
                 UPDATE SET Version = listed.Version, Form = listed.Form, Files = listed.Files, State = N'Waiting', Questions = N'[]'
             WHEN NOT MATCHED THEN
                 INSERT (Id, Version, Form, Files, State, Questions) VALUES (listed.Id, listed.Version, listed.Form, listed.Files, N'Waiting', N'[]');
             """, stop).ConfigureAwait(false);
    }, stop);

    public Task<IReadOnlyDictionary<Guid, PackingLine>> PackingListAsync(CancellationToken stop) => ReachAsync<IReadOnlyDictionary<Guid, PackingLine>>(async () =>
    {
        await using var db = Open();
        return await db.PackingList.AsNoTracking().ToDictionaryAsync(row => row.Id, row => row.Line(), stop).ConfigureAwait(false);
    }, stop);

    public Task<IReadOnlyDictionary<PackingState, int>> CountAsync(CancellationToken stop) => ReachAsync<IReadOnlyDictionary<PackingState, int>>(async () =>
    {
        await using var db = Open();
        return await db.PackingList.GroupBy(row => row.State).Select(rows => new { State = rows.Key, Count = rows.Count() }).ToDictionaryAsync(rows => rows.State, rows => rows.Count, stop).ConfigureAwait(false);
    }, stop);

    public Task StoreAsync(string sha256, ReadOnlyMemory<byte> content, CancellationToken stop) => ReachAsync(async () =>
    {
        // The storage computes the checksum of what arrives, and refuses a file that was damaged on its way.
        var careful = new BlobUploadOptions
        {
            TransferValidation = new UploadTransferValidationOptions { ChecksumAlgorithm = StorageChecksumAlgorithm.MD5 },
            TransferOptions = new StorageTransferOptions { InitialTransferSize = PartSize, MaximumTransferSize = PartSize, MaximumConcurrency = 1 },
        };
        return await files.GetBlobClient(sha256).UploadAsync(BinaryData.FromBytes(content), careful, stop).ConfigureAwait(false);
    }, stop);

    public Task<bool> SaveAsync(OfficeRecord record, CancellationToken stop) => ReachAsync(async () =>
    {
        await using var db = Open();
        await using var everything = await db.Database.BeginTransactionAsync(stop).ConfigureAwait(false);

        // The tick on the packing list comes first, because it also locks the line: another mover with the same record waits here until
        // this one is done, and then finds that there is nothing left to do.
        var ticked = await db.Database.ExecuteSqlAsync(
            $"UPDATE PackingList SET State = N'Moved', Version = {record.Version}, Questions = N'[]' WHERE Id = {record.Id} AND State <> N'Moved' AND Version <= {record.Version}", stop).ConfigureAwait(false);
        if (ticked == 0) return false;

        try
        {
            await WriteAsync(db, record, stop).ConfigureAwait(false);
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException sql && Refusals.Contains(sql.Number))
        {
            throw new RefusedException(sql.Number);
        }

        await everything.CommitAsync(stop).ConfigureAwait(false);
        return true;
    }, stop);

    public Task HoldAsync(Guid record, int version, IReadOnlyList<Question> questions, CancellationToken stop) => ReachAsync(async () =>
    {
        await using var db = Open();
        return await db.Database.ExecuteSqlAsync(
            $"UPDATE PackingList SET State = N'Held', Questions = {JsonSerializer.Serialize(questions)} WHERE Id = {record} AND State <> N'Moved' AND Version <= {version}", stop).ConfigureAwait(false);
    }, stop);

    public Task MoveAgainAsync(IReadOnlyCollection<Guid> records, CancellationToken stop) => ReachAsync(async () =>
    {
        await using var db = Open();
        return await db.Database.ExecuteSqlAsync(
            $"UPDATE PackingList SET State = N'Waiting' WHERE Id IN (SELECT CAST(value AS uniqueidentifier) FROM OPENJSON({JsonSerializer.Serialize(records)}))", stop).ConfigureAwait(false);
    }, stop);

    public Task<StoredRecord?> FindAsync(Guid record, CancellationToken stop) => ReachAsync(async () =>
    {
        await foreach (var found in Tables().ReadAsync(record, stop).ConfigureAwait(false)) return found;
        return null;
    }, stop);

    public IAsyncEnumerable<StoredRecord> AllAsync(CancellationToken stop) => Tables().ReadAsync(null, stop);

    public Task<ReadOnlyMemory<byte>?> FileAsync(string sha256, CancellationToken stop) => ReachAsync<ReadOnlyMemory<byte>?>(async () =>
    {
        try
        {
            return (await files.GetBlobClient(sha256).DownloadContentAsync(stop).ConfigureAwait(false)).Value.Content.ToMemory();
        }
        catch (RequestFailedException error) when (error.Status == 404)
        {
            return null;
        }
    }, stop);

    /// <summary>How many records somebody with these names may see. The database decides that, not this program.</summary>
    public async Task<int> CountAsReaderAsync(IReadOnlyCollection<string> names, CancellationToken stop)
    {
        await using var sql = new SqlConnection(address.Sql);
        await sql.OpenAsync(stop).ConfigureAwait(false);
        await using var count = sql.CreateCommand();
        count.CommandText = $"EXECUTE AS USER = N'{Privacy.User}'; EXEC sp_set_session_context N'names', @names; SELECT COUNT(*) FROM Records; REVERT;";
        count.Parameters.Add("@names", SqlDbType.NVarChar, 4000).Value = $"|{string.Join('|', names)}|";
        return (int)(await count.ExecuteScalarAsync(stop).ConfigureAwait(false))!;
    }

    internal HarbourDb Open() => new(options);

    internal BlobContainerClient Blobs => files;

    /// <summary>Writes a record and everything that belongs to it, in place of what may be there.</summary>
    internal static async Task WriteAsync(HarbourDb db, OfficeRecord record, CancellationToken stop)
    {
        await db.Database.ExecuteSqlAsync($"DELETE FROM Records WHERE Id = {record.Id}", stop).ConfigureAwait(false); // the rest of it goes, too (ON DELETE CASCADE)
        db.Add(record);
        db.AddRange(record.Files.Select((file, i) => new FileRow(record.Id, i, file.Name, file.Size, file.Sha256)));
        db.AddRange(record.Readers.Select((name, i) => new ReaderRow(record.Id, i, name)));
        db.AddRange(record.Links.Select((to, i) => new LinkRow(record.Id, i, to)));
        db.AddRange(record.Decisions.Select((it, i) => new DecisionRow(record.Id, i, it.Field, it.OldText, it.NewText, it.DecidedBy, it.DecidedAt)));
        db.AddRange(record.OtherFields.Select((field, i) => new OtherFieldRow(record.Id, i, field.Name, field.Text)));
        await db.SaveChangesAsync(stop).ConfigureAwait(false);
    }

    Tables Tables()
    {
        using var db = Open();
        return new Tables(address.Sql, db.Model);
    }

    /// <summary>Tells apart a server that doesn't answer, which is worth another try, from a mistake, which isn't.</summary>
    static async Task<T> ReachAsync<T>(Func<Task<T>> call, CancellationToken stop)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (Exception error) when (stop.IsCancellationRequested)
        {
            throw new OperationCanceledException(error.Message, error, stop);
        }
        catch (Exception error) when (IsNotReachable(error))
        {
            throw new NotReachableException(error.Message, error);
        }
    }

    static bool IsNotReachable(Exception? error) => error switch
    {
        null => false,
        SqlException sql => sql.Class >= 20 || AskAgain.Contains(sql.Number),
        RequestFailedException request => request.Status is 0 or 408 or 429 or >= 500,
        OperationCanceledException or IOException or SocketException or TimeoutException => true,
        AggregateException several => several.InnerExceptions.All(IsNotReachable),
        _ => IsNotReachable(error.InnerException),
    };
}

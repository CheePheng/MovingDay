using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovingDay.Homes;
using MovingDay.Records;

namespace MovingDay.Azure;

public sealed record Column(string Table, string Name, string Type)
{
    public override string ToString() => $"{Table}.{Name}";
}

/// <summary>Somebody with access to the database and the storage, and bad luck. Only for tests.</summary>
public sealed class AzureVandal(AzureHome home) : IVandal
{
    public async Task ChangeAsync(StoredRecord record, CancellationToken stop)
    {
        var type = typeof(OfficeRecord).Assembly.GetType($"{typeof(OfficeRecord).Namespace}.{record.Kind}")!;
        var copy = (OfficeRecord)Activator.CreateInstance(type)!;
        copy.Id = record.Id;
        foreach (var (column, value) in record.Columns) type.GetProperty(column)!.SetValue(copy, value is IEnumerable<string> list ? list.ToList() : value);
        (copy.Files, copy.Readers, copy.Links, copy.Decisions, copy.OtherFields) = ([.. record.Files], [.. record.Readers], [.. record.Links], [.. record.Decisions], [.. record.OtherFields]);

        await using var db = home.Open();
        await using var everything = await db.Database.BeginTransactionAsync(stop).ConfigureAwait(false);
        await AzureHome.WriteAsync(db, copy, stop).ConfigureAwait(false);
        await everything.CommitAsync(stop).ConfigureAwait(false);
    }

    public async Task RemoveAsync(Guid record, CancellationToken stop)
    {
        await using var db = home.Open();
        await db.Database.ExecuteSqlAsync($"DELETE FROM Records WHERE Id = {record}", stop).ConfigureAwait(false);
    }

    public async Task ChangeFileAsync(string sha256, byte[]? content, CancellationToken stop)
    {
        var file = home.Blobs.GetBlobClient(sha256);
        if (content is null) await file.DeleteIfExistsAsync(cancellationToken: stop).ConfigureAwait(false);
        else await file.UploadAsync(BinaryData.FromBytes(content), overwrite: true, stop).ConfigureAwait(false);
    }

    /// <summary>
    /// Every column that holds something about a record. Without the keys, and without who decided something and when: the old server
    /// can't know that.
    /// </summary>
    public async Task<IReadOnlyList<Column>> ColumnsAsync(CancellationToken stop)
    {
        var columns = new List<Column>();
        await using var db = home.Open();
        await using var sql = new SqlConnection(db.Database.GetConnectionString());
        await sql.OpenAsync(stop).ConfigureAwait(false);
        await using var select = sql.CreateCommand();
        select.CommandText = "SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME <> 'PackingList' AND COLUMN_NAME NOT IN ('Id', 'RecordId', 'Position', 'DecidedBy', 'DecidedAt') ORDER BY 1, 2";
        await using var rows = await select.ExecuteReaderAsync(stop).ConfigureAwait(false);
        while (await rows.ReadAsync(stop).ConfigureAwait(false)) columns.Add(new Column(rows.GetString(0), rows.GetString(1), rows.GetString(2)));
        return columns;
    }

    /// <summary>Changes one value in a column, as little as possible.</summary>
    /// <returns>Puts it back.</returns>
    public async Task<Func<CancellationToken, Task>> SpoilAsync(Column column, CancellationToken stop)
    {
        var name = $"[{column.Name}]";
        var other = column switch
        {
            { Name: "Crew" or "Topics" or "Witnesses" } => "N'[\"somebody\"]'",
            { Name: "Body" } => $"{name} + N'<p>!</p>'",
            { Name: "Sha256" } => $"REVERSE({name})",
            { Type: "nvarchar" } => $"{name} + N'!'",
            { Type: "int" } => $"{name} + 1",
            { Type: "decimal" } => $"{name} + 0.01",
            { Type: "bit" } => $"1 - {name}",
            { Type: "date" } => $"DATEADD(day, -1, {name})",
            { Type: "datetimeoffset" } => $"DATEADD(millisecond, 10, {name})",
            { Type: "uniqueidentifier" } => "NEWID()",
            _ => throw new NotSupportedException($"{column} is of type {column.Type}"),
        };
        var isPart = column.Table is "Files" or "Readers" or "Links" or "Decisions" or "OtherFields";

        // Whoever says that a cut record may move all the same can put it in any words. The checker sees that they have agreed, not how.
        var comparable = column is { Table: "Decisions", Name: "NewText" } ? " AND [Field] NOT IN (N'Record', N'Body') AND [Field] NOT LIKE N'File %'" : "";
        var (key, position) = isPart ? ("RecordId", "Position") : ("Id", "0");

        await using var db = home.Open();
        var connection = db.Database.GetConnectionString();
        object[] was;
        await using (var sql = new SqlConnection(connection))
        {
            await sql.OpenAsync(stop).ConfigureAwait(false);
            await using var spoil = sql.CreateCommand();
            spoil.CommandText = $"UPDATE TOP (1) [{column.Table}] SET {name} = {other} OUTPUT deleted.[{key}], {(isPart ? "deleted.[Position]" : "0")}, deleted.{name} WHERE {name} IS NOT NULL{comparable}";
            await using var row = await spoil.ExecuteReaderAsync(stop).ConfigureAwait(false);
            if (!await row.ReadAsync(stop).ConfigureAwait(false)) throw new InvalidOperationException($"{column} is empty in every row");
            was = [row.GetValue(0), row.GetValue(1), row.GetValue(2)];
        }

        return async stop =>
        {
            await using var sql = new SqlConnection(connection);
            await sql.OpenAsync(stop).ConfigureAwait(false);
            await using var undo = sql.CreateCommand();
            undo.CommandText = $"UPDATE [{column.Table}] SET {name} = @was WHERE [{key}] = @key AND {position} = @position";
            undo.Parameters.AddWithValue("@was", was[2]);
            undo.Parameters.Add("@key", SqlDbType.UniqueIdentifier).Value = was[0];
            undo.Parameters.Add("@position", SqlDbType.Int).Value = was[1];
            await undo.ExecuteNonQueryAsync(stop).ConfigureAwait(false);
        };
    }
}

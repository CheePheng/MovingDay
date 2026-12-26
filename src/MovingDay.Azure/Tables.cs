using System.Data;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using MovingDay.Records;

namespace MovingDay.Azure;

/// <summary>
/// Reads the tables as they stand, column by column, and not through the classes with which the mover writes them. So the checker also
/// sees a column that nobody has told it about.
/// </summary>
sealed class Tables(string connection, IModel model)
{
    /// <summary>These columns hold a list, as JSON.</summary>
    static readonly HashSet<string> Lists = ["Crew", "Topics", "Witnesses"];

    /// <param name="only">One record, or all of them.</param>
    public async IAsyncEnumerable<StoredRecord> ReadAsync(Guid? only, [EnumeratorCancellation] CancellationToken stop)
    {
        await using var sql = new SqlConnection(connection);
        await sql.OpenAsync(stop).ConfigureAwait(false);

        var kinds = new Dictionary<Guid, (string Kind, Dictionary<string, object?> Columns)>();
        foreach (var kind in model.GetEntityTypes().Where(type => type.BaseType is not null))
        {
            await foreach (var row in RowsAsync(sql, kind.GetTableName()!, "Id", only, stop).ConfigureAwait(false))
            {
                var id = (Guid)row["Id"]!;
                kinds[id] = kinds.TryGetValue(id, out var other) ? ($"{other.Kind} and {kind.ClrType.Name}", other.Columns) : (kind.ClrType.Name, row);
            }
        }

        var files = await PartsAsync(sql, "Files", only, row => new RecordFile((string)row["Name"]!, (int)row["Size"]!, (string)row["Sha256"]!), stop).ConfigureAwait(false);
        var readers = await PartsAsync(sql, "Readers", only, row => (string)row["Name"]!, stop).ConfigureAwait(false);
        var links = await PartsAsync(sql, "Links", only, row => (Guid)row["To"]!, stop).ConfigureAwait(false);
        var decisions = await PartsAsync(sql, "Decisions", only, row => new Decision((string)row["Field"]!, (string)row["OldText"]!, (string)row["NewText"]!, (string)row["DecidedBy"]!, (DateTimeOffset)row["DecidedAt"]!), stop).ConfigureAwait(false);
        var others = await PartsAsync(sql, "OtherFields", only, row => new OtherField((string)row["Name"]!, (string)row["Text"]!), stop).ConfigureAwait(false);

        await foreach (var row in RowsAsync(sql, "Records", "Id", only, stop).ConfigureAwait(false))
        {
            var id = (Guid)row["Id"]!;
            var (kind, columns) = kinds.TryGetValue(id, out var known) ? known : ("", []);
            foreach (var (name, value) in columns) row[name] = value;
            row.Remove("Id");
            yield return new StoredRecord(id, kind, row, [.. files[id]], [.. readers[id]], [.. links[id]], [.. decisions[id]], [.. others[id]]);
        }
    }

    static async Task<ILookup<Guid, T>> PartsAsync<T>(SqlConnection sql, string table, Guid? only, Func<Dictionary<string, object?>, T> read, CancellationToken stop)
    {
        var parts = new List<(Guid Record, int Position, T Part)>();
        await foreach (var row in RowsAsync(sql, table, "RecordId", only, stop).ConfigureAwait(false)) parts.Add(((Guid)row["RecordId"]!, (int)row["Position"]!, read(row)));
        return parts.OrderBy(part => part.Position).ToLookup(part => part.Record, part => part.Part);
    }

    static async IAsyncEnumerable<Dictionary<string, object?>> RowsAsync(SqlConnection sql, string table, string key, Guid? only, [EnumeratorCancellation] CancellationToken stop)
    {
        await using var select = sql.CreateCommand();
        select.CommandText = $"SELECT * FROM [{table}]{(only is null ? "" : $" WHERE [{key}] = @only")}"; // the names come from the model, never from outside
        if (only is { } id) select.Parameters.Add("@only", SqlDbType.UniqueIdentifier).Value = id;
        await using var rows = await select.ExecuteReaderAsync(stop).ConfigureAwait(false);
        while (await rows.ReadAsync(stop).ConfigureAwait(false))
        {
            var row = new Dictionary<string, object?>(rows.FieldCount);
            for (var i = 0; i < rows.FieldCount; i++) row[rows.GetName(i)] = Value(rows, i);
            yield return row;
        }
    }

    static object? Value(SqlDataReader rows, int column)
    {
        if (rows.IsDBNull(column)) return null;
        if (Lists.Contains(rows.GetName(column))) return JsonSerializer.Deserialize<string[]>(rows.GetString(column));
        return rows.GetDataTypeName(column) == "date" ? rows.GetFieldValue<DateOnly>(column) : rows.GetValue(column);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace MovingDay.Azure;

/// <summary>
/// Who may read what (row-level security). The new office program signs in as a user who only sees the records that are open to
/// everybody, and those that name one of the names it has given to the session. Whoever owns the database, such as the mover, sees all.
/// </summary>
static class Privacy
{
    public const string User = "office";

    /// <summary>Every step can be done again without harm.</summary>
    public static IEnumerable<string> Steps(IModel model)
    {
        yield return $"IF USER_ID(N'{User}') IS NULL CREATE USER [{User}] WITHOUT LOGIN";

        yield return """
            IF OBJECT_ID(N'dbo.MayRead') IS NULL EXEC(N'
            CREATE FUNCTION dbo.MayRead(@record uniqueidentifier) RETURNS TABLE WITH SCHEMABINDING AS RETURN
                SELECT 1 AS Yes
                WHERE IS_ROLEMEMBER(N''db_owner'') = 1
                   OR NOT EXISTS (SELECT 1 FROM dbo.Readers WHERE RecordId = @record)
                   OR EXISTS (SELECT 1 FROM dbo.Readers WHERE RecordId = @record AND CHARINDEX(N''|'' + Name + N''|'', CAST(SESSION_CONTEXT(N''names'') AS nvarchar(4000))) > 0)')
            """;

        // Readers and the packing list stay out of reach: the office program has no business there.
        var tables = model.GetEntityTypes().Select(type => (Name: type.GetTableName()!, Key: type.FindProperty("RecordId") is null ? "Id" : "RecordId")).Where(table => table.Name is not ("Readers" or "PackingList")).Distinct().ToList();
        yield return $"IF NOT EXISTS (SELECT 1 FROM sys.security_policies WHERE name = N'ReadersOnly') EXEC(N'CREATE SECURITY POLICY dbo.ReadersOnly {string.Join(", ", tables.Select(table => $"ADD FILTER PREDICATE dbo.MayRead([{table.Key}]) ON dbo.[{table.Name}]"))}')";
        foreach (var (name, _) in tables) yield return $"GRANT SELECT ON dbo.[{name}] TO [{User}]";
    }
}

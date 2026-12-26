using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MovingDay.Records;

namespace MovingDay.Azure.Tests;

/// <summary>What can be said about the tables without a server.</summary>
public partial class TablesTests
{
    static readonly string Script = new AzureHome(new AzureAddress("Server=.;Database=x", "UseDevelopmentStorage=true", "x")).Open().Database.GenerateCreateScript();

    [Fact]
    public void Every_kind_of_record_has_its_own_table()
    {
        var kinds = typeof(OfficeRecord).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(OfficeRecord))).ToList();
        var tables = Table().Matches(Script).Select(match => match.Groups[1].Value).ToList();

        Assert.Equal(["BerthPermits", "Complaints", "Decisions", "Files", "Incidents", "Letters", "Links", "OtherFields", "PackingList", "Readers", "Records", "RepairOrders", "Replies"], tables.Order());
        Assert.Equal(6, kinds.Count);
    }

    /// <summary>These are meant to hold any length. Everything else has a limit, and SQL Server refuses what is longer.</summary>
    [Fact]
    public void Only_a_few_texts_have_no_limit()
    {
        var endless = Endless().Matches(Script).Select(match => match.Groups[1].Value).Distinct().Order();

        Assert.Equal(["Body", "Crew", "NewText", "OldText", "Questions", "Text", "Topics", "Witnesses"], endless);
    }

    [Fact]
    public void Everything_that_belongs_to_a_record_goes_with_it()
    {
        Assert.Equal(11, Cascade().Count(Script)); // six kinds and five sorts of parts
        Assert.DoesNotContain("ON DELETE NO ACTION", Script);
    }

    [Fact]
    public void Amounts_keep_four_places_because_SQL_Server_rounds_the_rest_without_a_word()
    {
        Assert.Equal(["Cost", "Fee", "LengthInMetres"], Amount().Matches(Script).Select(match => match.Groups[1].Value).Order());
    }

    [GeneratedRegex(@"CREATE TABLE \[(\w+)\]")]
    private static partial Regex Table();

    [GeneratedRegex(@"\[(\w+)\] nvarchar\(max\)")]
    private static partial Regex Endless();

    [GeneratedRegex("REFERENCES \\[Records\\] \\(\\[Id\\]\\) ON DELETE CASCADE")]
    private static partial Regex Cascade();

    [GeneratedRegex(@"\[(\w+)\] decimal\(\d+,4\)")]
    private static partial Regex Amount();
}

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Records;

namespace MovingDay.Azure;

/// <summary>
/// The tables. What all records have in common stands in <c>Records</c>, and every kind of record has a table of its own for the rest.
/// The texts have generous limits, and SQL Server refuses one that is still too long instead of cutting it. That record has to wait then.
/// </summary>
sealed class HarbourDb(DbContextOptions<HarbourDb> options) : DbContext(options)
{
    public DbSet<PackingRow> PackingList => Set<PackingRow>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<OfficeRecord>(record =>
        {
            record.ToTable("Records").UseTptMappingStrategy();
            record.Property(it => it.Id).ValueGeneratedNever();
            record.Property(it => it.Number).HasMaxLength(40);
            record.Property(it => it.Title).HasMaxLength(1000);
            record.HasIndex(it => it.Number);

            // No foreign key: an answer may arrive before its letter. The checker looks at both.
            record.HasIndex(it => it.AnswerTo);
            record.Property(it => it.CreatedBy).HasMaxLength(400);
            record.Property(it => it.ChangedBy).HasMaxLength(400);
            record.Ignore(it => it.Files).Ignore(it => it.Readers).Ignore(it => it.Links).Ignore(it => it.Decisions).Ignore(it => it.OtherFields);
        });

        model.Entity<BerthPermit>(permit =>
        {
            permit.ToTable("BerthPermits");
            permit.Property(it => it.Boat).HasMaxLength(400);
            permit.Property(it => it.Owner).HasMaxLength(400);
            permit.Property(it => it.Berth).HasMaxLength(40);
            permit.Property(it => it.LengthInMetres).HasPrecision(9, 4);
            permit.Property(it => it.Fee).HasPrecision(19, 4); // SQL Server rounds what doesn't fit, without a word
            permit.Property(it => it.Status).HasMaxLength(100);
            permit.Property(it => it.ApprovedBy).HasMaxLength(400);
        });

        model.Entity<RepairOrder>(repair =>
        {
            repair.ToTable("RepairOrders");
            repair.Property(it => it.Place).HasMaxLength(1000);
            repair.Property(it => it.Supplier).HasMaxLength(400);
            repair.Property(it => it.Cost).HasPrecision(19, 4);
        });

        model.Entity<Complaint>(complaint =>
        {
            complaint.ToTable("Complaints");
            complaint.Property(it => it.From).HasMaxLength(400);
            complaint.Property(it => it.Phone).HasMaxLength(100);
        });

        model.Entity<Incident>().ToTable("Incidents").Property(it => it.Place).HasMaxLength(1000);
        model.Entity<Letter>().ToTable("Letters").Property(it => it.Recipient).HasMaxLength(1000);
        model.Entity<Reply>().ToTable("Replies");

        Part<FileRow>(model, "Files", file =>
        {
            file.Property(it => it.Name).HasMaxLength(400);
            file.Property(it => it.Sha256).HasMaxLength(64);
            file.HasIndex(it => it.Sha256);
        });
        Part<ReaderRow>(model, "Readers", reader => reader.Property(it => it.Name).HasMaxLength(400));
        Part<LinkRow>(model, "Links", link => link.HasIndex(it => it.To));
        Part<DecisionRow>(model, "Decisions", decision =>
        {
            decision.Property(it => it.Field).HasMaxLength(200);
            decision.Property(it => it.DecidedBy).HasMaxLength(400);
        });
        Part<OtherFieldRow>(model, "OtherFields", field => field.Property(it => it.Name).HasMaxLength(200));

        model.Entity<PackingRow>(line =>
        {
            line.ToTable("PackingList");
            line.Property(it => it.Id).ValueGeneratedNever();
            line.Property(it => it.Form).HasMaxLength(200);
            line.Property(it => it.State).HasConversion<string>().HasMaxLength(10);
            line.HasIndex(it => it.State);
        });
    }

    /// <summary>Rows that belong to a record, in their order, and go when it goes.</summary>
    static void Part<T>(ModelBuilder model, string table, Action<EntityTypeBuilder<T>> more)
        where T : PartOfRecord =>
        model.Entity<T>(part =>
        {
            part.ToTable(table).HasKey(it => new { it.RecordId, it.Position });
            part.HasOne<OfficeRecord>().WithMany().HasForeignKey(it => it.RecordId).OnDelete(DeleteBehavior.Cascade);
            more(part);
        });
}

abstract record PartOfRecord(Guid RecordId, int Position);

sealed record FileRow(Guid RecordId, int Position, string Name, int Size, string Sha256) : PartOfRecord(RecordId, Position);

sealed record ReaderRow(Guid RecordId, int Position, string Name) : PartOfRecord(RecordId, Position);

sealed record LinkRow(Guid RecordId, int Position, Guid To) : PartOfRecord(RecordId, Position);

sealed record DecisionRow(Guid RecordId, int Position, string Field, string OldText, string NewText, string DecidedBy, DateTimeOffset DecidedAt) : PartOfRecord(RecordId, Position);

sealed record OtherFieldRow(Guid RecordId, int Position, string Name, string Text) : PartOfRecord(RecordId, Position);

/// <param name="Questions">As JSON. They are only there until somebody has answered them.</param>
sealed record PackingRow(Guid Id, int Version, string Form, int Files, PackingState State, string Questions)
{
    public PackingLine Line() => new(Id, Version, Form, Files, State, JsonSerializer.Deserialize<Question[]>(Questions) ?? []);
}

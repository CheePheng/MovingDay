using System.Text;
using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Notes;
using static MovingDay.Notes.NotesItem;

namespace MovingDay.Tests;

/// <summary>An office with one or two documents of each kind, and in them about everything that can stand in a document.</summary>
static class SmallOffice
{
    /// <summary>A new home into which these documents have moved.</summary>
    public static Task<(MemoryHome, OldOffice)> MovedAsync(NotesDocument[] documents, params Answer[] answers)
    {
        var export = new MemoryStream();
        DxlWriter.Write(documents, export);
        return MovedAsync(documents, export.ToArray(), answers);
    }

    /// <summary>The same with a letter that also holds something that our own writer never writes, but Notes does.</summary>
    public static Task<(MemoryHome, OldOffice)> MovedAsync(string item, params Answer[] answers)
    {
        var export = new MemoryStream();
        DxlWriter.Write([Old.Document("Letter")], export);
        var bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(export.ToArray()).Replace("</document>", $"{item}</document>", StringComparison.Ordinal));
        return MovedAsync([.. DxlReader.Read(new MemoryStream(bytes))], bytes, answers);
    }

    static async Task<(MemoryHome, OldOffice)> MovedAsync(NotesDocument[] documents, byte[] export, Answer[] answers)
    {
        var office = new OldOffice(
            [.. documents.Select(document => new ListedRecord(document.Id, document.Version, document.Form, document.Files.Count, document.IsConflict ? document.Parent : null))],
            [new Box("box", () => new MemoryStream(export))])
        {
            Answers = answers,
        };
        var home = new MemoryHome();
        await new Mover(home, new Patience()).MoveAsync(office, workers: 1, TestContext.Current.CancellationToken);
        return (home, office);
    }

    static readonly NotesFile Photo = new("PHOTO.BMP", "PHOTO.BMP", "one"u8.ToArray());

    public static readonly NotesDocument[] Documents =
    [
        Old.Document("Berth Permit", Of("DocNo", "P-1"), Of("Subject", "Berth"), Of("Boat", "Zoë"), Of("Owner", "Nguyễn"), Of("Berth", "B-14"), Of("BoatLength", 12.5m), Of("DateFrom", Old.Day(2012, 4, 1)),
            Of("DateTo", Old.Day(2013, 3, 31)), Of("Fee", 1250m), Of("Status", "Approved"), Of("ApprovedBy", "CN=Rosa Lindqvist/OU=Harbour/O=PortOtter"), Old.Body("<par>Pay first.</par>")) with { Id = Id(1) },
        Old.Document("Permit", Of("DocNo", "P-2"), Of("Subject", "Berth"), Of("BoatLength", "7.5"), Of("DateFrom", "12.03.1999"), Of("DateTo", "1 Mar 2000"), Of("Fee", "RM 1,250.00"), Old.Body("<par>-</par>")) with { Id = Id(2) },
        Old.Document("Repair Order", Of("DocNo", "R-3"), Of("Subject", "Lamp"), Of("Place", "Pier 3\nBerth 12"), Of("Supplier", "Holm"), Of("Cost", "RM 300/-"), Of("Urgent", "Yes"), Of("DateDue", "7.11.02"),
            Of("DateDone", NotesTime.Parse("20120319T164500,07+08")), Of("Crew", "Ben Achterberg/Harbour/PortOtter", "CN=Tan Wei Ming/O=PortOtter"), Old.Body("<par>New lamp</par>")) with { Id = Id(3) },
        Old.Document("Incident Report", Of("DocNo", "I-4"), Of("Subject", "Fog"), Of("DocAuthor", "Rosa Lindqvist/Harbour/PortOtter"), Of("HappenedAt", NotesTime.Parse("20120311T234500,52-0330")), Of("Place", "Pier 4"), Of("Injured", 1m),
            Of("Witnesses", "José", "Old; Ibrahim"), Of("DocReaders", "[Safety]", "Rosa Lindqvist/Harbour/PortOtter") with { IsReaders = true }, Of("Weather", "fog", "rain"),
            Old.Body("<par>See <doclink document='00000001000000000000000000000000' description='the permit'/>, <attachmentref name='PHOTO.BMP'/> and <attachmentref name='ATT7Q2KD.BMP' displayname='PHOTO.BMP'/></par>")) with
        {
            Id = Id(4),
            Files = [Photo, new("PHOTO.BMP", "ATT7Q2KD.BMP", "other"u8.ToArray())],
        },
        Old.Document("Complaint", Of("DocNo", "C-5"), Of("Subject", "Otters"), Of("ComplaintFrom", "陳美玲"), Of("Phone", "07-555 0142"), Of("Topics", "Noise", "Otters"), Old.Body("<pardef id='1' list='bullet'/><par def='1'>they sing</par>")) with { Id = Id(5) },
        Old.Document("Letter", Of("DocNo", "L-6"), Of("Subject", "Tides"), Of("SendTo", "Everybody"), Of("DateSent", "12/03/2012"), Old.Body("<par>Hello</par>")) with { Id = Id(6), Files = [Photo] },
        Old.Document("Reply", Of("DocNo", "A-7"), Of("Subject", "Re: Otters"), Old.Body("<par>Yes, <run highlight='yellow'>every night</run></par>")) with { Id = Id(7), Parent = Id(5) },
    ];

    public static Guid Id(int number) => new(number, 0, 0, new byte[8]);
}

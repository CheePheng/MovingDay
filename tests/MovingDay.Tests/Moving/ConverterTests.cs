using MovingDay.Moving;
using MovingDay.Notes;
using MovingDay.Records;
using static MovingDay.Notes.NotesItem;

namespace MovingDay.Tests.Moving;

public class ConverterTests
{
    const string Rosa = "CN=Rosa Lindqvist/OU=Harbour/O=PortOtter";

    [Fact]
    public void Every_record_keeps_its_ID_its_dates_and_its_people()
    {
        var letter = Moved<Letter>(Old.Document("Letter",
            Of("DocNo", "L-2012-0007"), Of("Subject", "Moorings"), Of("DocAuthor", "Priya Nair/Harbour/PortOtter"), Old.Body("<par>Dear Ben</par>")));

        Assert.Equal(Old.Id, letter.Id);
        Assert.Equal(3, letter.Version);
        Assert.Equal(("L-2012-0007", "Moorings", "<p>Dear Ben</p>"), (letter.Number, letter.Title, letter.Body));
        Assert.Equal(new DateTimeOffset(2012, 3, 12, 9, 15, 0, 250, TimeSpan.FromHours(8)), letter.CreatedAt);
        Assert.Equal(new DateTimeOffset(2012, 3, 14, 17, 1, 2, TimeSpan.FromHours(8)), letter.ChangedAt);
        Assert.Equal("CN=Priya Nair/OU=Harbour/O=PortOtter", letter.CreatedBy);
        Assert.Equal("CN=Ben Achterberg/OU=Harbour/O=PortOtter", letter.ChangedBy);
    }

    [Fact]
    public void A_berth_permit()
    {
        var permit = Moved<BerthPermit>(Old.Document("Berth Permit",
            Of("Boat", "Zoë"), Of("Owner", "Nguyễn Thị Hoa"), Of("Berth", "B-14"), Of("BoatLength", 12.5m),
            Of("DateFrom", Old.Day(2012, 4, 1)), Of("DateTo", Old.Day(2013, 3, 31)), Of("Fee", 1250m), Of("Status", "Approved"), Of("ApprovedBy", Rosa)));

        Assert.Equal(("Zoë", "Nguyễn Thị Hoa", "B-14", 12.5m), (permit.Boat, permit.Owner, permit.Berth, permit.LengthInMetres));
        Assert.Equal((new DateOnly(2012, 4, 1), new DateOnly(2013, 3, 31)), (permit.StartsOn, permit.EndsOn));
        Assert.Equal((1250m, "Approved", Rosa), (permit.Fee, permit.Status, permit.ApprovedBy));
    }

    [Fact]
    public void An_old_permit_with_an_older_form_and_typed_amounts_and_dates()
    {
        var permit = Moved<BerthPermit>(Old.Document("Permit",
            Of("Fee", "RM 1,250.00"), Of("DateFrom", "12.03.1999"), Of("DateTo", "11/03/2000"), Of("BoatLength", "7.5")));

        Assert.Equal((1250m, new DateOnly(1999, 3, 12), new DateOnly(2000, 3, 11), 7.5m), (permit.Fee, permit.StartsOn, permit.EndsOn, permit.LengthInMetres));
    }

    [Fact]
    public void A_repair_order()
    {
        var repair = Moved<RepairOrder>(Old.Document("Repair Order",
            Of("Place", "Pier 3"), Of("Supplier", "Holm & Sons"), Of("Cost", 480.5m), Of("Urgent", "Yes"), Of("DateDue", Old.Day(2012, 3, 20)),
            Of("DateDone", NotesTime.Parse("20120319T164500,00+08")), Of("Crew", "CN=Ben Achterberg/O=PortOtter", "Tan Wei Ming/PortOtter")));

        Assert.Equal(("Pier 3", "Holm & Sons", 480.5m, true), (repair.Place, repair.Supplier, repair.Cost, repair.IsUrgent));
        Assert.Equal((new DateOnly(2012, 3, 20), new DateTimeOffset(2012, 3, 19, 16, 45, 0, TimeSpan.FromHours(8))), (repair.DueOn, repair.DoneAt));
        Assert.Equal(["CN=Ben Achterberg/O=PortOtter", "CN=Tan Wei Ming/O=PortOtter"], repair.Crew);
    }

    [Fact]
    public void A_box_that_nobody_ticked_means_no()
    {
        Assert.False(Moved<RepairOrder>(Old.Document("Repair Order")).IsUrgent);
        Assert.False(Moved<RepairOrder>(Old.Document("Repair Order", Of("Urgent", ""))).IsUrgent);
    }

    [Fact]
    public void A_complaint_keeps_all_its_topics_and_the_zero_of_a_phone_number()
    {
        var complaint = Moved<Complaint>(Old.Document("Complaint", Of("ComplaintFrom", "陳美玲"), Of("Phone", "07-555 0142"), Of("Topics", "Noise", "Otters")));

        Assert.Equal(("陳美玲", "07-555 0142"), (complaint.From, complaint.Phone));
        Assert.Equal(["Noise", "Otters"], complaint.Topics);
    }

    [Fact]
    public void An_incident_report_stays_private()
    {
        var incident = Moved<Incident>(Old.Document("Incident Report",
            Of("HappenedAt", NotesTime.Parse("20120311T234500,00+08")), Of("Place", "Slipway"), Of("Injured", 1m), Of("Witnesses", "José Muñoz", "Old Ibrahim"),
            Of("DocReaders", "Rosa Lindqvist/Harbour/PortOtter", "[Safety]") with { IsReaders = true }));

        Assert.Equal(new DateTimeOffset(2012, 3, 11, 23, 45, 0, TimeSpan.FromHours(8)), incident.HappenedAt);
        Assert.Equal(("Slipway", 1), (incident.Place, incident.Injured));
        Assert.Equal(["José Muñoz", "Old Ibrahim"], incident.Witnesses);
        Assert.Equal([Rosa, "[Safety]"], incident.Readers);
    }

    [Fact]
    public void An_answer_stays_with_its_question()
    {
        var reply = Moved<Reply>(Copy(Old.Document("Reply"), parent: Old.OtherId));

        Assert.Equal(Old.OtherId, reply.AnswerTo);
    }

    [Fact]
    public void Files_are_known_by_their_content()
    {
        var document = Copy(Old.Document("Letter"), files: [new("tides.txt", "tides.txt", "high"u8.ToArray()), new("again.txt", "again.txt", "high"u8.ToArray())]);

        var files = Moved<Letter>(document).Files;

        Assert.Equal(["tides.txt", "again.txt"], files.Select(file => file.Name));
        Assert.Equal([4, 4], files.Select(file => file.Size));
        Assert.All(files, file => Assert.Equal("e8e6e4e6fcb63b2eac1ec25ac5eba1e6f2a9e3dc3b1fb7d3b1c3b1d3f2ba8d3c".Length, file.Sha256.Length));
        Assert.Equal(files[0].Sha256, files[1].Sha256);
    }

    [Fact]
    public void Links_in_the_text_are_known()
    {
        var letter = Moved<Letter>(Old.Document("Letter", Old.Body("<par><doclink document='7711199A6FCC9C0985256A54005041A1' description='Permit'/></par>")));

        Assert.Equal([Old.OtherId], letter.Links);
    }

    static T Moved<T>(NotesDocument document) where T : OfficeRecord
    {
        var conversion = new Converter().Convert(document);
        Assert.Empty(conversion.Questions);
        return Assert.IsType<T>(conversion.Record);
    }

    static NotesDocument Copy(NotesDocument document, Guid? parent = null, IReadOnlyList<NotesFile>? files = null) => new()
    {
        Id = document.Id,
        Version = document.Version,
        Form = document.Form,
        Created = document.Created,
        Changed = document.Changed,
        ChangedBy = document.ChangedBy,
        Items = document.Items,
        Parent = parent,
        Files = files ?? [],
    };
}

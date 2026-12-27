using static MovingDay.Office.OldText;
using static MovingDay.Office.Words;

namespace MovingDay.Office;

/// <summary>The records that are written by hand. Together they tell what happened in Port Otter in March 2012.</summary>
partial class OfficeMaker
{
    static readonly Guid Fog = new Dice(1).Id();
    static readonly Guid Zoe = new Dice(2).Id();
    static readonly Guid LampOut = new Dice(3).Id();
    static readonly Guid Singing = new Dice(4).Id();
    static readonly Guid Promise = new Dice(5).Id();
    static readonly Guid Tides = new Dice(6).Id();
    static readonly Guid OldBoat = new Dice(7).Id();

    static readonly Guid[] WorthALook = [Fog, Zoe, LampOut, Singing, Tides, OldBoat, Promise];

    Queue<(DateTimeOffset Written, Action Make)> Stars() => new(
    [
        Star(At(1999, 3, 10, 10, 20), OldBoat, "Berth Permit", Priya, "Berth A-2 for the Old Promise", draft => draft
            .Text("Boat", "Boat", "Old Promise").Text("Owner", "Owner", "Old Ibrahim").Text("Berth", "Berth", "A-2").Typed("BoatLength", "LengthInMetres", 7.5m, "7.5")
            .Typed("DateFrom", "StartsOn", new DateOnly(1999, 3, 12), "12.3.99").Typed("DateTo", "EndsOn", new DateOnly(2000, 3, 1), "1 Mar 2000").Typed("Fee", "Fee", 300m, "RM 300/-")
            .Text("Status", "Status", "Approved").Person("ApprovedBy", "ApprovedBy", Rosa).Extra("OldFileNo", "12/1991")
            .Body(new OldText().P("Ibrahim pays in fish, on Fridays.").P("Rosa has agreed."))),

        Star(At(2000, 2, 25, 14, 5), new Dice(8).Id(), "Berth Permit", Ben, "Berth C-7 for the Half Moon", draft => Asked(draft
            .Text("Boat", "Boat", "Half Moon").Text("Owner", "Owner", "Grace Okonkwo").Text("Berth", "Berth", "C-7").Typed("BoatLength", "LengthInMetres", 9.5m, "9.5")
            .Typed("DateFrom", "StartsOn", new DateOnly(2000, 3, 1), "01.03.2000").Typed("DateTo", "EndsOn", new DateOnly(2001, 2, 28), "31.02.2001").Typed("Fee", "Fee", 950m, "RM 950.00")
            .Text("Status", "Status", "Approved").Person("ApprovedBy", "ApprovedBy", Rosa)
            .Body(new OldText().P("From March to the end of February, as always.")), "DateTo", "28.02.2001")),

        Star(At(2003, 6, 12, 9, 40), new Dice(9).Id(), "Berth Permit", Priya, "Berth A-1 for the otter rescue", draft => Asked(draft
            .Text("Boat", "Boat", "Salt & Pepper").Text("Owner", "Owner", "Otter rescue, volunteers").Text("Berth", "Berth", "A-1").Typed("BoatLength", "LengthInMetres", 6m, "6")
            .Typed("DateFrom", "StartsOn", new DateOnly(2003, 7, 1), "1 July 2003").Typed("DateTo", "EndsOn", new DateOnly(2004, 6, 30), "30 June 2004").Typed("Fee", "Fee", 0m, "free of charge")
            .Text("Status", "Status", "Approved").Person("ApprovedBy", "ApprovedBy", Rosa)
            .Body(new OldText().P("They bring their own coffee, too.")), "Fee", "0.00")),

        Star(At(2012, 1, 3, 9, 15), Tides, "Letter", Rosa, "Tide tables for 2012", draft => draft
            .Text("SendTo", "Recipient", "All boat owners").Day("DateSent", "SentOn", new DateOnly(2012, 1, 4))
            .Body(new OldText().P("Dear neighbours,")
                .P("The highest tide comes on 9 April. The water will stand ", Bold("20 cm"), " above Pier 1. On a berth of 30 m", Raised("2"), " that makes 6 m", Raised("3"), " of sea.")
                .Numbers("Move your car.", "Check the ropes.", "Take the otter food inside.")
                .P("The table: ", File(draft.File("TIDES.PDF", InventedFiles.Page("Tide tables for 2012", "High water, Port Otter", "9 April: 3.8 m, the highest of the year", "17 September: 3.7 m"))), ". It is also on ", Web("https://example.org/port-otter/tides", "our page"), ".")
                .P("Port Otter Harbour Office"))),

        Star(At(2012, 3, 12, 8, 20), Fog, "Incident Report", Ben, "Fog: two boats touched", draft => draft
            .Moment("HappenedAt", "HappenedAt", At(2012, 3, 11, 23, 45)).Text("Place", "Place", "Pier 3").Whole("Injured", "Injured", 0).Texts("Witnesses", "Witnesses", "José Muñoz", "Old Ibrahim")
            .Readers("[Safety]", Rosa).Extra("Weather", "fog", "no wind")
            .Body(new OldText().P("It was so foggy that nobody saw anything, not even the otters.")
                .P("The Zoë came back late, and the Second Wind lay in her berth. The lamp on Pier 3 was out: see ", Link(LampOut, "the repair order"), ".")
                .Table(["Boat", "Damage", "Cost"], ["Zoë", "scratch, 40 cm", "RM 300"], ["Second Wind", "one lamp", CrossedOut("RM 120")], ["", "the same lamp, used", "RM 85"])
                .P("Two photos: ", File(draft.File("PHOTO.BMP", InventedFiles.Picture(InventedFiles.Fog, dice))), " and ", File(draft.File("PHOTO.BMP", InventedFiles.Picture(InventedFiles.Boat, dice))))
                .P(Red("Only for the safety team:"), " Old Ibrahim had fallen asleep.")), 4, At(2012, 3, 19, 17, 2), Rosa),

        Star(At(2012, 3, 12, 10, 5), LampOut, "Repair Order", Ben, "Lamp out at Pier 3", draft => draft
            .Text("Place", "Place", "Pier 3\nbeside berth B-14").Text("Supplier", "Supplier", "Holm & Daughters").Money("Cost", "Cost", 480m).YesNo("Urgent", "IsUrgent", true)
            .Day("DateDue", "DueOn", new DateOnly(2012, 3, 20)).Moment("DateDone", "DoneAt", At(2012, 3, 19, 16, 45)).People("Crew", "Crew", Ben, WeiMing)
            .Body(new OldText().P("The lamp has been out since Saturday. ", Marked("That is why two boats touched on Sunday"), ": see ", Link(Fog, "the report"), ".")
                .Table(["Part", "Price"], ["Lamp", "RM 300"], ["Cable, 5 m", "RM 45"], [CrossedOut("Paint"), CrossedOut("RM 95")], ["Work, 2 h", "RM 135"])
                .P("The new lamp: ", File(draft.File("PHOTO.BMP", InventedFiles.Picture(InventedFiles.Lamp, dice))))
                .P("Keep the old one. It still works a little.")), 3, At(2012, 3, 19, 16, 50), WeiMing),

        Star(At(2012, 3, 14, 11, 30), Singing, "Complaint", Priya, "Otters sing at night", draft => draft
            .Text("ComplaintFrom", "From", "陳美玲").Text("Phone", "Phone", "07-555 0142").Texts("Topics", "Topics", "Noise", "Night", "Otters")
            .Body(new OldText().P("They start at two in the morning. There are four of them, and ", Italic("one is very loud"), ".")
                .P(Bold("Ben:"), " The neighbour on the Zoë feeds them. See ", Link(Zoe, "her permit"), ".")), 3, At(2012, 3, 21, 9, 12), Ben),

        Star(At(2012, 3, 15, 15, 48), Promise, "Reply", Rosa, "Re: Otters sing at night", draft => draft.Answers(Singing)
            .Body(new OldText().P("We have talked to the otters. They promised nothing.").P("Please call again if it gets worse."))),

        Star(At(2012, 3, 20, 13, 25), Zoe, "Berth Permit", Priya, "Berth B-14 for the Zoë", draft => draft
            .Text("Boat", "Boat", "Zoë").Text("Owner", "Owner", "Nguyễn Thị Hoa").Text("Berth", "Berth", "B-14").Number("BoatLength", "LengthInMetres", 12.5m)
            .Day("DateFrom", "StartsOn", new DateOnly(2012, 4, 1)).Day("DateTo", "EndsOn", new DateOnly(2013, 3, 31)).Money("Fee", "Fee", 1250m)
            .Text("Status", "Status", "Approved").Person("ApprovedBy", "ApprovedBy", Rosa)
            .Body(new OldText().P("The fee is ", CrossedOut("RM 1,400"), " ", Bold("RM 1,250"), ", because the boat is away in July.")
                .Bullets("Two keys for the gate", "One parking space", "Shore power")
                .P("An otter sleeps on the deck. It is one of those in ", Link(Singing, "the complaint of 14 March"), ".")
                .P("The contract: ", File(draft.File("CONTRACT.PDF", InventedFiles.Page("Berth B-14", "Boat: Zoë, 12.5 m", "Fee: RM 1,250.00", "From 2012-04-01 to 2013-03-31", "The otter may stay."))),
                    ". The otter: ", File(draft.File("OTTER.BMP", InventedFiles.Picture(InventedFiles.Otter, dice))))), 2, At(2012, 3, 21, 9, 5), Rosa),

        Star(At(2012, 3, 22, 10, 10), new Dice(10).Id(), "Reply", Ben, "Re: Otters sing at night", draft => draft.Answers(Singing)
            .Body(new OldText().P("She called. It is worse.").P("The loud one has a name now: Foghorn."))),

        (At(2012, 6, 5, 16, 2), Crane),

        Star(At(2015, 9, 21, 10, 0), new Dice(13).Id(), "Letter", Rosa, "The plan of the new slipway", draft => Asked(draft
            .Text("SendTo", "Recipient", "The Rowing Club").Day("DateSent", "SentOn", new DateOnly(2015, 9, 22))
            .Body(new OldText().P("The plan: ", File(draft.File("PLAN.WPD", null)), ". Please look at the small door on the left side.").P("That one is for the otters.")), "File PLAN.WPD", "Leave it out")),
    ]);

    /// <summary>Ben and Priya had the same repair order open. Both saved, two minutes apart, and Notes kept both.</summary>
    void Crane()
    {
        var (first, second) = (new Dice(11).Id(), new Dice(12).Id());
        var number = NextNumber("Repair Order", At(2012, 6, 5, 16, 2));
        var (bens, priyas) = (Write(first, 480m, "New bearing. It is quiet now.", At(2012, 6, 7, 16, 2), Ben), Write(second, 840m, "New bearing and a new rope. The rope is on the second invoice.", At(2012, 6, 7, 16, 4), Priya));
        records.Add(bens with { Meaning = new Dictionary<string, object?>(bens.Meaning) { ["ReplacedBy"] = second } });
        records.Add(priyas with { Document = priyas.Document with { Parent = first, IsConflict = true }, VersionOf = first });
        Asked(first, "Version", "", second.ToString("N").ToUpperInvariant());

        InventedRecord Write(Guid id, decimal cost, string text, DateTimeOffset saved, string by) => new Draft(dice, id, "Repair Order", At(2012, 6, 5, 9, 30), WeiMing, number, "The crane makes a noise")
            .Text("Place", "Place", "Slipway").Text("Supplier", "Supplier", "Three Gulls Electric").Money("Cost", "Cost", cost).YesNo("Urgent", "IsUrgent", false)
            .Day("DateDue", "DueOn", new DateOnly(2012, 6, 8)).Moment("DateDone", "DoneAt", At(2012, 6, 7, 15, 30)).People("Crew", "Crew", WeiMing)
            .Body(new OldText().P(text)).Done(3, saved, by);
    }

    (DateTimeOffset, Action) Star(DateTimeOffset written, Guid id, string form, string author, string title, Action<Draft> fill, int version = 1, DateTimeOffset? changed = null, string? by = null) => (written, () =>
    {
        var draft = new Draft(dice, id, form, written, author, NextNumber(form, written), title);
        fill(draft);
        records.Add(draft.Done(version, changed ?? written, by ?? author));
        earlier.Add((id, title, form is "Complaint" or "Letter"));
    }
    );

    static DateTimeOffset At(int year, int month, int day, int hour, int minute) => new(year, month, day, hour, minute, 25, 520, Malaysia);
}

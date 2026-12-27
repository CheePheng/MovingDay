using System.Globalization;
using System.Xml.Linq;
using MovingDay.Moving;
using MovingDay.Notes;
using static MovingDay.Office.OldText;
using static MovingDay.Office.Words;

namespace MovingDay.Office;

/// <summary>Writes 28 years of records, a dozen of them by hand (<c>Stars.cs</c>) and the rest with dice.</summary>
sealed partial class OfficeMaker
{
    static readonly TimeSpan Malaysia = TimeSpan.FromHours(8);
    static readonly DateTimeOffset FirstDay = new(1998, 2, 2, 0, 0, 0, Malaysia);
    static readonly DateTimeOffset LastDay = new(2026, 12, 11, 0, 0, 0, Malaysia);
    static readonly DateTimeOffset Decided = new(2026, 12, 14, 9, 0, 0, Malaysia);

    readonly ulong seed;
    readonly bool trouble;
    readonly List<InventedRecord> records = [];
    readonly List<Answer> answers = [];
    readonly Dictionary<string, int> numbers = [];

    /// <summary>What can be answered or linked to.</summary>
    readonly List<(Guid Id, string Title, bool CanBeAnswered)> earlier = [];

    Dice dice = new(0);

    OfficeMaker(ulong seed, bool trouble) => (this.seed, this.trouble) = (seed, trouble);

    public static InventedOffice Make(int count, ulong seed, bool trouble)
    {
        var maker = new OfficeMaker(seed, trouble);
        var stars = maker.Stars();
        while (maker.records.Count < count)
        {
            var day = FirstDay + (LastDay - FirstDay) * ((double)maker.records.Count / count);
            maker.dice = new Dice(seed * 1_000_003 + (ulong)maker.records.Count);
            if (stars.TryPeek(out var star) && star.Written <= day) stars.Dequeue().Make();
            else maker.Any(day, isLast: maker.records.Count == count - 1);
        }

        return new InventedOffice(seed, [.. maker.records.OrderBy(record => record.Document.Created.Instant)], maker.answers, WorthALook);
    }

    public static InventedOffice Later(InventedOffice office, ulong seed, int changed, int added)
    {
        var maker = new OfficeMaker(seed + 1, trouble: false) { dice = new Dice(seed * 31) };
        foreach (var record in office.Records)
        {
            var parts = ((string)record.Meaning["Number"]!).Split('-');
            maker.numbers[$"{parts[0]}-{parts[1]}"] = Math.Max(maker.numbers.GetValueOrDefault($"{parts[0]}-{parts[1]}"), int.Parse(parts[2], CultureInfo.InvariantCulture));
            maker.records.Add(record);
        }

        // Somebody adds a line to a few old records.
        var asked = office.Answers.Select(answer => answer.Record).ToHashSet();
        var touched = new HashSet<int>();
        while (touched.Count < changed)
        {
            var i = maker.dice.Below(office.Records.Count);
            var (document, meaning, versionOf) = office.Records[i];
            if (versionOf is not null || asked.Contains(document.Id) || !touched.Add(i)) continue;
            var now = Decided.AddMinutes(7 * touched.Count);
            maker.records[i] = new InventedRecord(
                document with
                {
                    Version = document.Version + 1,
                    Changed = NotesTime.Of(now),
                    ChangedBy = [.. document.ChangedBy, Priya],
                    Items = [.. document.Items.Select(item => item.Name == "Body" ? item with { RichText = WithLine(item.RichText!, "Checked before the move.") } : item)],
                },
                new Dictionary<string, object?>(meaning) { ["Version"] = document.Version + 1, ["ChangedAt"] = now, ["ChangedBy"] = Priya });
        }

        maker.earlier.AddRange(office.Records.Where(record => record.VersionOf is null).Select(record => (record.Document.Id, (string)record.Meaning["Title"]!, record.Document.Form is "Complaint" or "Letter")));
        for (var i = 0; i < added; i++) maker.Any(Decided.AddDays(1), isLast: true);
        return new InventedOffice(seed, maker.records, office.Answers, office.Stars);

        static XElement WithLine(XElement text, string line)
        {
            var copy = new XElement(text);
            copy.Add(new OldText().P(line).Done.Elements());
            return copy;
        }
    }

    void Any(DateTimeOffset day, bool isLast)
    {
        var date = day.Date.AddDays(day.DayOfWeek == DayOfWeek.Sunday ? 1 : 0); // closed on Sundays
        var written = new DateTimeOffset(date, Malaysia).AddHours(dice.Between(8, 17)).AddMinutes(dice.Below(60)).AddSeconds(dice.Below(60)).AddMilliseconds(10 * dice.Below(100));
        var draft = dice.Below(100) switch
        {
            < 30 => Permit(written),
            < 50 => Repair(written),
            < 65 => Complaint(written),
            < 73 => Incident(written),
            < 90 => Letter(written),
            _ when earlier.Exists(record => record.CanBeAnswered) => Reply(written),
            _ => Letter(written),
        };

        if (draft.IsOld && dice.Chance(6)) draft.Extra("OldFileNo", $"{dice.Between(1, 40)}/{dice.Between(1970, 1997)}");
        if (dice.Chance(3)) draft.Extra("Remarks", dice.Of(["ask Rosa", "see the green folder", "paid in cash", "copy for the insurance"]));
        var version = dice.Chance(45) ? 1 : dice.Between(2, 6);
        var record = draft.Done(version, version == 1 ? written : written.AddMinutes(dice.Between(3, 20_000)).AddMilliseconds(10 * dice.Below(100)), version == 1 ? draft.Author : dice.Of(Staff));
        if (trouble && dice.Below(600) == 0) record = Cut(record);
        records.Add(record);
        if (trouble && !isLast && dice.Below(500) == 0 && record.Document.Parent is null && !answers.Exists(answer => answer.Record == draft.Id)) SavedTwice(record);
        else earlier.Add((draft.Id, (string)record.Meaning["Title"]!, record.Document.Form is "Complaint" or "Letter"));
    }

    Draft New(string form, DateTimeOffset written, string title) => new(dice, dice.Id(), form, written, dice.Of(Staff), NextNumber(form, written), title);

    string NextNumber(string form, DateTimeOffset written)
    {
        var kind = $"{(form == "Reply" ? 'A' : form[^6..] == "Permit" ? 'P' : form[0])}-{written.Year}";
        numbers[kind] = numbers.GetValueOrDefault(kind) + 1;
        return $"{kind}-{numbers[kind]:0000}";
    }

    Draft Permit(DateTimeOffset written)
    {
        var (boat, berth) = (dice.Of(Boats), $"{"ABCD"[dice.Below(4)]}-{dice.Between(1, 24)}");
        var isWaiting = dice.Chance(12);
        var draft = New("Berth Permit", written, isWaiting ? $"The {boat} is waiting for a berth" : $"Berth {berth} for the {boat}");
        var length = dice.Between(8, 36) / 2m;
        var fee = dice.Chance(20) ? length * 95 + 0.5m : decimal.Round(length * 100 / 50) * 50;
        var start = new DateOnly(written.Year, written.Month, 1).AddMonths(dice.Between(1, 3));
        var end = start.AddMonths(dice.Of([3, 6, 12, 12, 12])).AddDays(-1);

        if (trouble && dice.Below(300) == 0) Asked(draft.Typed("Boat", "Boat", boat, boat, $"{boat} (new)"), "Boat", boat);
        else draft.Text("Boat", "Boat", boat);
        draft.Text("Owner", "Owner", dice.Of(Owners)).Text("Berth", "Berth", isWaiting ? null : berth).Number("BoatLength", "LengthInMetres", length);
        if (trouble && !isWaiting && dice.Below(200) == 0)
        {
            var february = new DateOnly(written.Year + 1, 2, DateTime.DaysInMonth(written.Year + 1, 2));
            var (text, means) = dice.Of<(string, DateOnly?)>([($"31.02.{february.Year}", february), ($"30/2/{february.Year}", february), ("when the owner is back", null), ("open end", null)]);
            Asked(draft.Day("DateFrom", "StartsOn", start).Typed("DateTo", "EndsOn", means, text), "DateTo", means?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "");
        }
        else
        {
            draft.Day("DateFrom", "StartsOn", isWaiting ? null : start).Day("DateTo", "EndsOn", isWaiting ? null : end);
        }

        if (trouble && !isWaiting && dice.Below(200) == 0)
        {
            var (text, means) = dice.Of<(string, decimal?)>([("free of charge", 0m), ("as last year", fee), ("RM 300 + tax", 318m), ("see letter", null)]);
            Asked(draft.Typed("Fee", "Fee", means, text), "Fee", means?.ToString(CultureInfo.InvariantCulture) ?? "");
        }
        else
        {
            draft.Money("Fee", "Fee", isWaiting ? null : fee);
        }

        draft.Text("Status", "Status", isWaiting ? "Waiting" : dice.Of(["Approved", "Approved", "Approved", "Expired", "Refused"])).Person("ApprovedBy", "ApprovedBy", isWaiting ? null : Rosa);
        var text1 = new OldText();
        if (!isWaiting && dice.Chance(35)) text1.P("The fee is ", CrossedOut(Money(fee + 150)), " ", Bold(Money(fee)), dice.Of([", because the boat is away in July.", ". Rosa has agreed.", " for good neighbours."]));
        Sentences(text1, AboutPermits, dice.Between(1, 2));
        LinkBack(text1);
        if (!isWaiting && dice.Chance(25)) text1.P("The contract: ", File(draft.File("CONTRACT.PDF", InventedFiles.Page($"Berth {berth}", $"Boat: {boat}, {length.ToString(CultureInfo.InvariantCulture)} m", $"Fee: {Money(fee)}", $"From {start:yyyy-MM-dd} to {end:yyyy-MM-dd}", $"No. {dice.Between(100000, 999999)}"))));
        return draft.Body(text1);
    }

    Draft Repair(DateTimeOffset written)
    {
        var place = dice.Of(Places);
        var draft = New("Repair Order", written, $"{dice.Of(Repairs)}: {place}");
        var due = DateOnly.FromDateTime(written.DateTime).AddDays(dice.Between(2, 60));
        var isDone = dice.Chance(80);
        var parts = Enumerable.Range(0, dice.Between(2, 4)).Select(_ => (Part: dice.Of(Parts), Price: dice.Between(3, 160) * 5m)).ToList();
        var cost = parts.Sum(part => part.Price);
        draft.Text("Place", "Place", dice.Chance(25) ? $"{place}\nBerth {dice.Between(1, 24)}" : place).Text("Supplier", "Supplier", dice.Of(Suppliers));
        if (trouble && dice.Below(250) == 0)
        {
            var (text, means) = dice.Of<(string, decimal?)>([("as usual", null), ("about RM 200", 200m), ("RM 80 or 90", 90m)]);
            Asked(draft.Typed("Cost", "Cost", means, text), "Cost", means?.ToString(CultureInfo.InvariantCulture) ?? "");
        }
        else
        {
            draft.Money("Cost", "Cost", isDone ? cost : null);
        }

        if (trouble && dice.Below(600) == 0) Asked(draft.Typed("Urgent", "IsUrgent", true, "before the party"), "Urgent", "Yes");
        else draft.YesNo("Urgent", "IsUrgent", dice.Chance(25));
        draft.Day("DateDue", "DueOn", due).Moment("DateDone", "DoneAt", isDone ? new DateTimeOffset(due.ToDateTime(new TimeOnly(dice.Between(8, 17), dice.Below(60), dice.Below(60))), Malaysia).AddDays(-dice.Below(3)) : null);
        draft.People("Crew", "Crew", dice.Of<string[]>([[Ben], [Ben, WeiMing], [WeiMing], [WeiMing, Ben, Priya]]));

        var text1 = new OldText();
        if (dice.Chance(50)) text1.Table([["Part", "Price"], .. parts.Select(part => (object[])[part.Part, dice.Chance(15) ? CrossedOut(Money(part.Price)) : Money(part.Price)])]);
        else text1.Bullets([.. parts.Select(part => $"{part.Part}: {Money(part.Price)}")]);
        Sentences(text1, AboutRepairs, dice.Between(1, 2));
        LinkBack(text1);
        if (dice.Chance(25)) text1.P("Before: ", File(draft.File("PHOTO.BMP", InventedFiles.Picture(InventedFiles.Lamp, dice))));
        if (dice.Chance(15)) text1.P("The invoice: ", File(draft.File("INVOICE.PDF", InventedFiles.Page("Invoice", $"{place}, {parts.Count} parts", Money(cost), $"No. {dice.Between(100000, 999999)}"))));
        return draft.Body(text1);
    }

    Draft Complaint(DateTimeOffset written)
    {
        var (title, story, topics) = dice.Of(Complaints);
        var draft = New("Complaint", written, title).Text("ComplaintFrom", "From", dice.Of(Owners)).Text("Phone", "Phone", dice.Chance(20) ? null : $"07-555 0{dice.Between(100, 199)}").Texts("Topics", "Topics", topics);
        var text = new OldText().P(story);
        if (dice.Chance(40)) text.P("They called ", Marked($"{dice.Between(2, 9)} times"), " this ", Italic("week"), ".");
        LinkBack(text);
        if (dice.Chance(15)) text.P("They sent a picture: ", File(draft.File("PHOTO.BMP", InventedFiles.Picture(InventedFiles.Otter, dice))));
        if (dice.Chance(5)) draft.Readers(Rosa, Priya);
        return draft.Body(text);
    }

    Draft Incident(DateTimeOffset written)
    {
        var place = dice.Of(Places);
        var draft = New("Incident Report", written, $"{dice.Of(Incidents)}, {place}").Moment("HappenedAt", "HappenedAt", written.AddMinutes(-dice.Between(30, 1400))).Text("Place", "Place", place)
            .Whole("Injured", "Injured", dice.Chance(85) ? 0 : dice.Between(1, 3)).Texts("Witnesses", "Witnesses", dice.Of<string[]>([["José Muñoz"], ["Old Ibrahim", "陳美玲"], ["Nguyễn Thị Hoa", "José Muñoz", "Mrs Abernathy"]]));
        if (dice.Chance(60)) draft.Readers("[Safety]", Rosa);
        if (dice.Chance(35)) draft.Extra("Weather", [.. Weather.Skip(dice.Below(3)).Take(dice.Between(1, 2))]);
        var text = Sentences(new OldText(), AboutIncidents, dice.Between(1, 3));
        if (dice.Chance(30)) text.P(Red("Rosa has to sign this."), " The report goes to the coast guard.");
        LinkBack(text);
        for (var photos = dice.Chance(70) ? dice.Between(1, 3) : 0; photos > 0; photos--) text.P(File(draft.File("PHOTO.BMP", InventedFiles.Picture(dice.Of(InventedFiles.Pictures), dice))));
        return draft.Body(text);
    }

    Draft Letter(DateTimeOffset written)
    {
        var isTides = dice.Chance(25);
        var draft = New("Letter", written, isTides ? $"Tide tables for {written.Year}" : dice.Of(Letters)).Text("SendTo", "Recipient", dice.Of(Recipients)).Day("DateSent", "SentOn", DateOnly.FromDateTime(written.DateTime).AddDays(dice.Below(4)));
        var text = new OldText().P("Dear neighbours,");
        Sentences(text, AboutLetters, dice.Between(1, 3));
        if (dice.Chance(25)) text.Numbers("Close the windows.", "Check the ropes.", "Come to the office for tea.");
        if (dice.Chance(20)) text.P("More about this on ", Web("https://example.org/port-otter", "our page"), ".");
        if (isTides) text.P(File(draft.File("TIDES.PDF", InventedFiles.Page($"Tide tables for {written.Year}", "High water, Port Otter", "The same table for everybody")))); // the same file in many letters
        else if (trouble && dice.Below(120) == 0) Asked(Lost(draft, text), "File PLAN.WPD", "Leave it out");
        else if (dice.Chance(20)) text.P("The notice for the door: ", File(draft.File("NOTICE.PDF", InventedFiles.Page("Notice", $"No. {dice.Between(100000, 999999)}", "Please leave the door closed. The otters can open it."))));
        return draft.Body(text.P("Port Otter Harbour Office"));

        static Draft Lost(Draft draft, OldText text)
        {
            text.P("The plan: ", File(draft.File("PLAN.WPD", null)));
            return draft;
        }
    }

    Draft Reply(DateTimeOffset written)
    {
        var letters = earlier.Where(record => record.CanBeAnswered).TakeLast(40).ToList();
        var (parent, title, _) = letters[dice.Below(letters.Count)];
        var text = new OldText().P(dice.Of(Replies));
        if (dice.Chance(40)) text.P(dice.Of(["Best wishes, Priya", "Rosa asked me to write this.", "The file is closed."]));
        return New("Reply", written, $"Re: {title}").Answers(parent).Body(text);
    }

    OldText Sentences(OldText text, string[] all, int count)
    {
        var first = dice.Below(all.Length);
        for (var i = 0; i < count; i++) text.P(all[(first + i * 2) % all.Length]);
        return text;
    }

    void LinkBack(OldText text)
    {
        if (earlier.Count == 0 || !dice.Chance(20)) return;
        var (id, title, _) = earlier[^(dice.Below(Math.Min(earlier.Count, 60)) + 1)];
        text.P("See ", Link(id, title), ".");
    }

    void Asked(Draft draft, string field, string answer) => Asked(draft.Id, field, draft.Shown(field), answer);

    void Asked(Guid record, string field, string oldText, string answer) => answers.Add(new Answer(record, field, oldText, answer, Rosa, Decided));

    InventedRecord Cut(InventedRecord record)
    {
        Asked(record.Document.Id, "Record", "", "Move it as it is");
        return record with { Document = record.Document with { IsTruncated = true } };
    }

    /// <summary>Two people had the record open at the same time. Notes keeps both versions and marks one of them.</summary>
    void SavedTwice(InventedRecord record)
    {
        var other = dice.Id();
        var otherCounts = dice.Chance(50);
        Asked(record.Document.Id, "Version", "", (otherCounts ? other : record.Document.Id).ToString("N").ToUpperInvariant());
        records[^1] = record with { Meaning = new Dictionary<string, object?>(record.Meaning) { ["ReplacedBy"] = otherCounts ? other : null } };
        records.Add(new InventedRecord(
            record.Document with { Id = other, Parent = record.Document.Id, IsConflict = true },
            new Dictionary<string, object?>(record.Meaning) { ["ReplacedBy"] = otherCounts ? null : record.Document.Id },
            VersionOf: record.Document.Id));
    }

    static string Money(decimal amount) => string.Create(CultureInfo.InvariantCulture, $"RM {amount:#,0.##}");
}

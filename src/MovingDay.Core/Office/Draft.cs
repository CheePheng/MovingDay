using System.Globalization;
using MovingDay.Notes;

namespace MovingDay.Office;

/// <summary>
/// A document while somebody is filling in the form. It writes every value in the notation of its year, and beside that it remembers
/// what the value means.
/// </summary>
sealed class Draft
{
    /// <summary>Until then, amounts and dates were typed into text fields, and the server stood in Hamburg.</summary>
    static readonly DateTimeOffset NewForms = new(2004, 7, 1, 0, 0, 0, TimeSpan.FromHours(8));

    static readonly TimeSpan Malaysia = TimeSpan.FromHours(8);

    readonly Dice dice;
    readonly string form;
    readonly List<NotesItem> items = [];
    readonly List<NotesFile> files = [];
    readonly Dictionary<string, object?> meaning = [];
    readonly DateTimeOffset created;

    public Draft(Dice dice, Guid id, string form, DateTimeOffset created, string author, string number, string title)
    {
        this.dice = dice;
        this.created = created;
        IsOld = created < NewForms;
        this.form = form == "Berth Permit" && IsOld ? "Permit" : form;
        Id = id;
        Author = author;
        Text("DocNo", "Number", number);
        Text("Subject", "Title", title);
        meaning["AnswerTo"] = null;
        meaning["ReplacedBy"] = null;
    }

    public Guid Id { get; }

    public bool IsOld { get; }

    public string Author { get; }

    public Guid? Parent { get; private set; }

    /// <summary>What stands in a field, or the name of a file.</summary>
    public string Shown(string field) => items.Find(item => item.Name == field)?.Shown ?? files.Find(file => field == $"File {file.StoredAs}")!.Name;

    public Draft Text(string item, string column, string? value)
    {
        items.Add(NotesItem.Of(item, value ?? ""));
        meaning[column] = value;
        return this;
    }

    public Draft Texts(string item, string column, params string[] values)
    {
        items.Add(NotesItem.Of(item, values));
        meaning[column] = values;
        return this;
    }

    public Draft Day(string item, string column, DateOnly? day)
    {
        items.Add(day is not { } value ? NotesItem.Of(item, "") : IsOld ? NotesItem.Of(item, Typed(value)) : NotesItem.Of(item, new NotesTime(value)));
        meaning[column] = day;
        return this;
    }

    public Draft Moment(string item, string column, DateTimeOffset? moment)
    {
        if (moment is { } value) items.Add(NotesItem.Of(item, NotesTime.Of(OnTheServer(value))));
        meaning[column] = moment;
        return this;
    }

    public Draft Money(string item, string column, decimal? amount)
    {
        items.Add(amount is not { } value ? NotesItem.Of(item, "") : IsOld ? NotesItem.Of(item, Typed(value)) : NotesItem.Of(item, value));
        meaning[column] = amount;
        return this;
    }

    public Draft Number(string item, string column, decimal number)
    {
        items.Add(IsOld ? NotesItem.Of(item, number.ToString("0.##", CultureInfo.InvariantCulture)) : NotesItem.Of(item, number));
        meaning[column] = number;
        return this;
    }

    public Draft Whole(string item, string column, int number)
    {
        items.Add(NotesItem.Of(item, (decimal)number));
        meaning[column] = number;
        return this;
    }

    public Draft YesNo(string item, string column, bool yes)
    {
        if (yes || dice.Chance(70)) items.Add(NotesItem.Of(item, IsOld ? (yes ? "Yes" : "No") : yes ? "1" : "0"));
        meaning[column] = yes;
        return this;
    }

    public Draft Person(string item, string column, string? name)
    {
        items.Add(NotesItem.Of(item, name is null ? "" : InItsYear(name)) with { IsNames = true });
        meaning[column] = name;
        return this;
    }

    public Draft People(string item, string column, params string[] names)
    {
        items.Add(NotesItem.Of(item, [.. names.Select(InItsYear)]) with { IsNames = true });
        meaning[column] = names;
        return this;
    }

    /// <summary>A field that only some documents have.</summary>
    public Draft Extra(string item, params string[] values)
    {
        items.Add(NotesItem.Of(item, values));
        return this;
    }

    /// <summary>A field with exactly these words in it, and what they mean.</summary>
    public Draft Typed(string item, string column, object? means, params string[] texts)
    {
        items.Add(NotesItem.Of(item, texts));
        meaning[column] = means;
        return this;
    }

    public Draft Readers(params string[] names)
    {
        items.Add(NotesItem.Of("DocReaders", [.. names.Select(InItsYear)]) with { IsNames = true, IsReaders = true });
        return this;
    }

    public Draft Answers(Guid parent)
    {
        meaning["AnswerTo"] = Parent = parent;
        return this;
    }

    public Draft Body(OldText text)
    {
        items.Add(new NotesItem { Name = "Body", RichText = text.Done });
        return this;
    }

    /// <summary>Attaches a file. The second one with the same name gets another name inside the database, as in Notes.</summary>
    public NotesFile File(string name, byte[]? content)
    {
        var storedAs = files.Exists(file => file.StoredAs == name) ? $"ATT{dice.Between(10000, 99999)}{name[name.LastIndexOf('.')..]}" : name;
        files.Add(new NotesFile(name, storedAs, content, IsReadable: content is not null));
        return files[^1];
    }

    public InventedRecord Done(int version, DateTimeOffset changed, string changedBy)
    {
        if (dice.Chance(40)) items.Insert(0, NotesItem.Of("DocAuthor", InItsYear(Author)) with { IsNames = true });
        if (version > 1) items.Add(NotesItem.Of("$Revisions", NotesTime.Of(OnTheServer(created))));
        meaning["Version"] = version;
        meaning["CreatedAt"] = created;
        meaning["CreatedBy"] = Author;
        meaning["ChangedAt"] = changed;
        meaning["ChangedBy"] = changedBy;
        var document = new NotesDocument
        {
            Id = Id,
            Version = version,
            Form = form,
            Created = NotesTime.Of(OnTheServer(created)),
            Changed = NotesTime.Of(OnTheServer(changed)),
            ChangedBy = version == 1 ? [InItsYear(Author)] : [InItsYear(Author), InItsYear(changedBy)],
            Parent = Parent,
            Items = items,
            Files = files,
        };
        return new InventedRecord(document, meaning);
    }

    /// <summary>The time as the clock of the server showed it.</summary>
    static DateTimeOffset OnTheServer(DateTimeOffset moment)
    {
        if (moment >= NewForms) return moment.ToOffset(Malaysia);
        var (spring, autumn) = (LastSunday(moment.Year, 3), LastSunday(moment.Year, 10));
        return moment.ToOffset(TimeSpan.FromHours(moment >= spring && moment < autumn ? 2 : 1));
    }

    /// <summary>One o'clock in London on the last Sunday of a month, when Europe changes its clocks.</summary>
    static DateTimeOffset LastSunday(int year, int month)
    {
        var last = new DateTimeOffset(year, month, 31, 1, 0, 0, TimeSpan.Zero);
        return last.AddDays(-(int)last.DayOfWeek);
    }

    /// <summary>The old server wrote names in the short form.</summary>
    string InItsYear(string name) => IsOld ? name.Replace("CN=", "", StringComparison.Ordinal).Replace("OU=", "", StringComparison.Ordinal).Replace("O=", "", StringComparison.Ordinal) : name;

    string Typed(DateOnly day) => dice.Below(6) switch
    {
        0 => $"{day.Day}.{day.Month}.{day.Year % 100:00}",
        1 => $"{day.Day}/{day.Month}/{day.Year}",
        2 => $"{day.Day:00}-{day.Month:00}-{day.Year % 100:00}",
        3 => $"{day.Day} {day.ToString("MMM", CultureInfo.InvariantCulture)} {day.Year}",
        4 => $"{day.Day} {day.ToString("MMMM", CultureInfo.InvariantCulture)} {day.Year}",
        _ => $"{day.Day:00}.{day.Month:00}.{day.Year}",
    };

    string Typed(decimal amount)
    {
        var isRound = decimal.IsInteger(amount);
        return dice.Below(5) switch
        {
            0 when isRound => string.Create(CultureInfo.InvariantCulture, $"RM {amount:0}/-"),
            1 when isRound => string.Create(CultureInfo.InvariantCulture, $"rm {amount:#,0}"),
            2 => string.Create(CultureInfo.InvariantCulture, $"{amount:#,0.00}"),
            3 when isRound => string.Create(CultureInfo.InvariantCulture, $"{amount:0}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"RM {amount:#,0.00}"),
        };
    }
}

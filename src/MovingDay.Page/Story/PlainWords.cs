using System.Globalization;
using MovingDay.Moving;
using MovingDay.Notes;
using MovingDay.Records;

namespace MovingDay.Page.Story;

/// <param name="Label">What stands on the button.</param>
/// <param name="Text">The answer that the converter gets.</param>
public sealed record Choice(string Label, string Text);

/// <summary>Says in plain words what the program means.</summary>
public static class PlainWords
{
    /// <summary>What the visitor is asked, and why the program can't answer it.</summary>
    public static (string Ask, string Because) Of(Question question) => question.Why switch
    {
        Why.UnclearDate => ("When does it end?", $"The old record says “{question.OldText}”. There is no such day."),
        Why.UnclearAmount => ("What does it cost?", $"The old record says “{question.OldText}”. That is no number."),
        Why.TwoVersions => ("Which of the two counts?", "Two people had the same record open and saved it two minutes apart. The old server kept both."),
        Why.UnreadableFile => ("What about the file?", $"{question.OldText} is broken. The old server can’t open it any more, either."),
        _ => ($"What does “{question.Field}” mean?", $"The old record says “{question.OldText}”."),
    };

    public static IReadOnlyList<Choice> Choices(Question question, IReadOnlyDictionary<Guid, NotesDocument> documents) => question.Why switch
    {
        Why.UnclearDate => [new("28 February 2001", "28.02.2001"), new("3 March 2001", "03.03.2001"), new("Leave it empty", "")],
        Why.UnclearAmount => [new("RM 0.00", "0.00"), new("Leave it empty", "")],
        Why.TwoVersions => [.. documents.Values.Where(document => document.Parent == question.Record && document.IsConflict).Append(documents[question.Record]).Select(Version)],
        Why.UnreadableFile => [new("Move the letter without it", "Leave it out"), new("Without it, and ask the club for a copy", "Leave it out. Ask the Rowing Club for a copy.")],
        _ => [new("Leave it empty", "")],
    };

    /// <summary>A field that only some old records have. Notes itself keeps the names of all who saved a record.</summary>
    public static (string Label, string Text) Of(OtherField field) =>
        field.Name == "$UpdatedBy" ? ("All who changed it", string.Join(", ", field.Text.Split("; ").Select(Name))) : (field.Name, field.Text);

    /// <summary>“Tan Wei Ming” for “CN=Tan Wei Ming/OU=Workshop/O=PortOtter”.</summary>
    public static string Name(string name) => PersonName.Of(name).Shown;

    /// <summary>“Length in metres” for “LengthInMetres”.</summary>
    public static string Label(string column) => string.Concat(column.Select((letter, i) => i > 0 && char.IsUpper(letter) ? $" {char.ToLowerInvariant(letter)}" : $"{letter}"));

    public static string Number(int number) => number.ToString("#,0", CultureInfo.InvariantCulture);

    /// <summary>“22 seconds”, “14 minutes”, “3 hours” or “2 days”.</summary>
    public static string Duration(double minutes) => minutes switch
    {
        < 2 => Count(minutes * 60, "second"),
        < 90 => Count(minutes, "minute"),
        < 36 * 60 => Count(minutes / 60, "hour"),
        _ => Count(minutes / 60 / 24, "day"),
    };

    static string Count(double number, string what) => $"{Math.Round(number, MidpointRounding.AwayFromZero)} {what}{(Math.Round(number, MidpointRounding.AwayFromZero) == 1 ? "" : "s")}";

    static Choice Version(NotesDocument document) => new(
        string.Create(CultureInfo.InvariantCulture, $"{Name(document.ChangedBy[^1])}, {document.Changed.Instant:HH:mm}: RM\u00a0{document.Numbers("Cost")[0]:0}"),
        document.Id.ToString("N").ToUpperInvariant());
}

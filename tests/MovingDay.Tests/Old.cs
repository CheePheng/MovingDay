using System.Xml.Linq;
using MovingDay.Notes;

namespace MovingDay.Tests;

/// <summary>Old documents for tests, with only the fields that a test talks about.</summary>
static class Old
{
    public static readonly Guid Id = Guid.Parse("431A199A6FCC9C0985256A54005041A1");
    public static readonly Guid OtherId = Guid.Parse("7711199A6FCC9C0985256A54005041A1");

    public static NotesDocument Document(string form, params NotesItem[] items) => new()
    {
        Id = Id,
        Version = 3,
        Form = form,
        Created = NotesTime.Parse("20120312T091500,25+08"),
        Changed = NotesTime.Parse("20120314T170102,00+08"),
        ChangedBy = ["CN=Priya Nair/OU=Harbour/O=PortOtter", "CN=Ben Achterberg/OU=Harbour/O=PortOtter"],
        Items = items,
    };

    public static NotesItem Body(string xml) =>
        new() { Name = "Body", RichText = XElement.Parse($"<richtext xmlns='http://www.lotus.com/dxl'>{xml}</richtext>", LoadOptions.PreserveWhitespace) };

    public static NotesTime Day(int year, int month, int day) => new(new DateOnly(year, month, day));
}

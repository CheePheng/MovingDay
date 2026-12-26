using MovingDay.Notes;

namespace MovingDay.Tests.Notes;

public class NotesTimeTests
{
    [Fact]
    public void A_date_with_a_time_has_hundredths_and_a_zone()
    {
        // The sample in the documentation of the Domino Designer: a document made in Cambridge, Massachusetts, in May.
        var time = NotesTime.Parse("20010522T103636,81-04");

        Assert.Equal(new DateTimeOffset(2001, 5, 22, 10, 36, 36, 810, TimeSpan.FromHours(-4)), time.Instant);
    }

    [Theory]
    [InlineData("19990713T060306,52+05", 5, 0)]
    [InlineData("19990713T060306,52+0530", 5, 30)]
    [InlineData("19990713T060306,52-0330", -3, -30)]
    [InlineData("19990713T060306,52+00", 0, 0)]
    public void The_zone_has_two_or_four_digits(string text, int hours, int minutes)
    {
        Assert.Equal(new TimeSpan(hours, minutes, 0), NotesTime.Parse(text).Zone);
    }

    [Fact]
    public void A_date_alone_is_no_moment()
    {
        // Midnight in some time zone would turn 13 July into 12 July for somebody else.
        var time = NotesTime.Parse("19990713");

        Assert.Equal(new DateOnly(1999, 7, 13), time.Date);
        Assert.Null(time.Time);
        Assert.Null(time.Instant);
    }

    [Fact]
    public void A_time_alone_has_no_date()
    {
        var time = NotesTime.Parse("T060306,52");

        Assert.Null(time.Date);
        Assert.Equal(new TimeOnly(6, 3, 6, 520), time.Time);
        Assert.Null(time.Instant);
    }

    [Theory]
    [InlineData("")]
    [InlineData("tomorrow")]
    [InlineData("20010231")]
    [InlineData("20010522T256036,81-04")]
    [InlineData("20010522T103636,81-04 and more")]
    [InlineData("2001-05-22T10:36:36Z")]
    public void Anything_else_is_an_error_and_not_a_guess(string text)
    {
        Assert.Throws<FormatException>(() => NotesTime.Parse(text));
    }

    [Theory]
    [InlineData("20010522T103636,81-04")]
    [InlineData("19990713T060306,52+0530")]
    [InlineData("19990713")]
    [InlineData("T060306,52")]
    public void It_is_written_the_way_it_was_read(string text)
    {
        Assert.Equal(text, NotesTime.Parse(text).ToString());
    }
}

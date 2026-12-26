using MovingDay.Moving;

namespace MovingDay.Tests.Moving;

public class OldWordsTests
{
    [Theory]
    [InlineData("1250", "1250")]
    [InlineData("1,250.00", "1250.00")]
    [InlineData("RM 1,250.00", "1250.00")]
    [InlineData("RM1250.5", "1250.5")]
    [InlineData("rm 1 250.00", "1250.00")]
    [InlineData("RM 12,345,678.90", "12345678.90")]
    [InlineData("RM 300/-", "300")]
    [InlineData(" RM 0.80 ", "0.80")]
    public void An_amount_that_was_typed_as_a_text(string text, string amount)
    {
        Assert.Equal(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), OldWords.Money(text));
    }

    [Theory]
    [InlineData("free of charge")]
    [InlineData("1.250,00")]
    [InlineData("12,50")]
    [InlineData("1.250")]
    [InlineData("300 or 350")]
    [InlineData("USD 300")]
    [InlineData("300??")]
    [InlineData("")]
    public void An_amount_that_could_mean_two_things_is_not_guessed(string text)
    {
        Assert.Null(OldWords.Money(text));
    }

    [Theory]
    [InlineData("12.03.1999", 1999, 3, 12)]
    [InlineData("12/03/1999", 1999, 3, 12)]
    [InlineData("2-3-99", 1999, 3, 2)]
    [InlineData("07.11.02", 2002, 11, 7)]
    [InlineData("12 March 1999", 1999, 3, 12)]
    [InlineData("1 Mar 1999", 1999, 3, 1)]
    [InlineData("29.02.2000", 2000, 2, 29)]
    public void A_date_that_was_typed_as_a_text_starts_with_the_day(string text, int year, int month, int day)
    {
        Assert.Equal(new DateOnly(year, month, day), OldWords.Date(text));
    }

    [Theory]
    [InlineData("31.02.2001")]
    [InlineData("03/25/1999")]
    [InlineData("29.02.1999")]
    [InlineData("12.03.45")]
    [InlineData("after the monsoon")]
    [InlineData("12.03.")]
    [InlineData("")]
    public void A_day_that_never_was_is_not_guessed(string text)
    {
        Assert.Null(OldWords.Date(text));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("Yes", true)]
    [InlineData("y", true)]
    [InlineData("0", false)]
    [InlineData("No", false)]
    [InlineData("n", false)]
    public void Yes_and_no_were_written_in_many_ways(string text, bool yes)
    {
        Assert.Equal(yes, OldWords.YesNo(text));
    }

    [Fact]
    public void Maybe_is_neither_yes_nor_no()
    {
        Assert.Null(OldWords.YesNo("maybe"));
    }
}

using MovingDay.Page.Story;

namespace MovingDay.Page.Tests;

/// <summary>Hundreds of records move in a few seconds. The page doesn't have to be drawn for each of them, but it has to be right in the end.</summary>
public class PainterTests
{
    [Fact]
    public async Task The_last_change_is_always_drawn()
    {
        var (changes, drawn, times) = (0, 0, 0);
        var painter = new Painter(TimeSpan.FromMilliseconds(50), () => (drawn, times) = (changes, times + 1));

        for (var i = 0; i < 100; i++)
        {
            changes++;
            painter.Changed();
        }

        for (var tries = 0; drawn < 100 && tries < 200; tries++) await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.Equal(100, drawn);
        Assert.InRange(times, 2, 20);
    }

    [Fact]
    public void What_matters_is_drawn_at_once()
    {
        var drawn = 0;
        var painter = new Painter(TimeSpan.FromHours(1), () => drawn++);

        painter.Changed();
        painter.Changed();
        Assert.Equal(1, drawn);

        painter.Changed(atOnce: true);
        Assert.Equal(2, drawn);
    }
}

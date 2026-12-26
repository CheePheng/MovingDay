using System.Diagnostics;

namespace MovingDay.Page.Story;

/// <summary>Draws at most once in a while, however quickly the changes come. The last one is never left out: it is drawn a little later.</summary>
public sealed class Painter(TimeSpan pause, Action draw)
{
    long? drawn;
    bool isWaiting;

    public void Changed(bool atOnce = false)
    {
        var left = drawn is { } last ? pause - Stopwatch.GetElapsedTime(last) : TimeSpan.Zero;
        if (atOnce || left <= TimeSpan.Zero) Draw();
        else if (!isWaiting) _ = DrawLaterAsync(left);
    }

    async Task DrawLaterAsync(TimeSpan left)
    {
        isWaiting = true;
        await Task.Delay(left);
        isWaiting = false;
        Draw();
    }

    void Draw()
    {
        drawn = Stopwatch.GetTimestamp();
        draw();
    }
}

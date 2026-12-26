using MovingDay.Homes;

namespace MovingDay.Moving;

/// <summary>
/// Asks again when the new home doesn't answer, with longer and longer pauses, for as long as it takes. An outage stops the move, but it
/// never ends it. An error that isn't an outage goes through: a text that is too long doesn't get shorter by waiting.
/// </summary>
public sealed class Patience(Func<TimeSpan, CancellationToken, Task>? wait = null)
{
    static readonly TimeSpan First = TimeSpan.FromSeconds(0.5);
    static readonly TimeSpan Longest = TimeSpan.FromSeconds(15);

    readonly Func<TimeSpan, CancellationToken, Task> wait = wait ?? Task.Delay;

    public async Task<T> AskAsync<T>(Func<Task<T>> call, Action noAnswer, CancellationToken stop)
    {
        for (var pause = First; ; pause = pause * 2 < Longest ? pause * 2 : Longest)
        {
            try
            {
                return await call().ConfigureAwait(false);
            }
            catch (NotReachableException)
            {
                noAnswer();
            }

            await wait(pause, stop).ConfigureAwait(false);
        }
    }
}

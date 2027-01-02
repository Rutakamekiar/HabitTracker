using System.Diagnostics;

namespace HabitTracker.Tests.Infrastructure;

/// <summary>
/// Waits for work that the bot does in the background. The bot's own delays use <see cref="TestClock"/>,
/// so the timeout is reached only when a test fails.
/// </summary>
public static class Wait
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public static async Task UntilAsync(Func<Task<bool>> condition, Func<string> describe)
    {
        var watch = Stopwatch.StartNew();
        while (!await condition())
        {
            if (watch.Elapsed > Timeout)
            {
                Assert.Fail($"Waited {Timeout.TotalSeconds} s in vain. {describe()}");
            }

            await Task.Delay(5);
        }
    }

    public static Task UntilAsync(Func<bool> condition, Func<string> describe) =>
        UntilAsync(() => Task.FromResult(condition()), describe);

    /// <summary>Waits for a value and shows the last one if it never comes.</summary>
    public static async Task ForAsync<T>(T expected, Func<Task<T>> getActual)
    {
        T actual = default!;
        await UntilAsync(async () => Equals(actual = await getActual(), expected), () => $"Expected: {expected}\nActual: {actual}");
    }

    public static Task ForAsync<T>(T expected, Func<T> getActual) => ForAsync(expected, () => Task.FromResult(getActual()));
}

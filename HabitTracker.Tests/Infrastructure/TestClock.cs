using Microsoft.Extensions.Time.Testing;

namespace HabitTracker.Tests.Infrastructure;

/// <summary>
/// A clock that moves only when a test moves it. It also knows when the waiting timers end, so a test can check
/// the exact time of a delayed action and does not move the clock before the delay has started.
/// </summary>
public sealed class TestClock(DateTimeOffset start) : FakeTimeProvider(start)
{
    private readonly List<Timer> _timers = [];

    public DateTimeOffset Now => GetUtcNow();

    public DateTimeOffset[] TimerEnds
    {
        get
        {
            lock (_timers)
            {
                return _timers.Select(x => x.End).Order().ToArray();
            }
        }
    }

    public void AdvanceTo(DateTimeOffset time) => Advance(time - Now);

    public Task WaitForTimerAsync(DateTimeOffset end) =>
        Wait.UntilAsync(() => TimerEnds.Contains(end),
                        () => $"Expected a timer that ends at {end:u}, but there are: {string.Join(", ", TimerEnds.Select(x => $"{x:u}"))}");

    public Task WaitForAnyTimerAsync() => Wait.UntilAsync(() => TimerEnds.Length > 0, () => "No timer was started.");

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Timer(this, Now + dueTime);
        lock (_timers)
        {
            _timers.Add(timer);
        }

        // The callback can run at once, so the timer is in the list before this line
        timer.Inner = base.CreateTimer(x =>
        {
            Remove(timer);
            callback(x);
        }, state, dueTime, period);
        return timer;
    }

    private void Remove(Timer timer)
    {
        lock (_timers)
        {
            _timers.Remove(timer);
        }
    }

    private sealed class Timer(TestClock clock, DateTimeOffset end) : ITimer
    {
        public DateTimeOffset End { get; } = end;

        public ITimer? Inner { get; set; }

        // The bot waits with Task.Delay, which never changes its timer
        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

        public void Dispose()
        {
            clock.Remove(this);
            Inner?.Dispose();
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

using System.Globalization;
using HabitTracker.Api.Constants;

namespace HabitTracker.Api.Background;

/// <summary>
/// Runs an action once its key has been quiet for a while, so a burst of events costs one action.
/// On shutdown the waiting actions run at once.
/// </summary>
public class Debouncer : IHostedService
{
    private readonly Dictionary<string, Pending> _pending = new();
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<Debouncer> _logger;

    public Debouncer(TimeProvider timeProvider, ILogger<Debouncer> logger)
    {
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Replaces the action that waits under the same key and starts the delay again.</summary>
    public void Schedule(string key, TimeSpan delay, Func<Task> action, bool runOnShutdown = true)
    {
        var pending = new Pending(action, runOnShutdown, new CancellationTokenSource());
        lock (_pending)
        {
            if (_pending.TryGetValue(key, out var previous))
            {
                previous.Cancellation.Cancel();
            }

            _pending[key] = pending;
        }

        _ = RunLaterAsync(key, pending, delay);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // There is no request here to take the language from
        CultureInfo.CurrentUICulture = new CultureInfo(Cultures.Default);

        // An action can schedule another one, for example a new count updates the leaderboard
        while (true)
        {
            Pending[] waiting;
            lock (_pending)
            {
                waiting = _pending.Values.ToArray();
                _pending.Clear();
            }

            if (waiting.Length == 0)
            {
                return;
            }

            foreach (var pending in waiting)
            {
                pending.Cancellation.Cancel();
            }

            await Task.WhenAll(waiting.Where(x => x.RunOnShutdown).Select(RunAsync)).WaitAsync(cancellationToken);
        }
    }

    private async Task RunLaterAsync(string key, Pending pending, TimeSpan delay)
    {
        try
        {
            await Task.Delay(delay, _timeProvider, pending.Cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        lock (_pending)
        {
            if (!_pending.TryGetValue(key, out var current) || current != pending)
            {
                return;
            }

            _pending.Remove(key);
        }

        await RunAsync(pending);
    }

    private async Task RunAsync(Pending pending)
    {
        try
        {
            await pending.Action();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "A delayed action failed");
        }
    }

    private sealed record Pending(Func<Task> Action, bool RunOnShutdown, CancellationTokenSource Cancellation);
}

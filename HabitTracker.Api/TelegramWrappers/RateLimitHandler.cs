using System.Net;
using Newtonsoft.Json.Linq;

namespace HabitTracker.Api.TelegramWrappers;

/// <summary>Waits and repeats a request when Telegram answers "too many requests" (about 20 messages a minute per group).</summary>
public class RateLimitHandler : DelegatingHandler
{
    private const int MaxRetries = 5;
    private static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RateLimitHandler> _logger;

    public RateLimitHandler(HttpMessageHandler innerHandler, TimeProvider timeProvider, ILogger<RateLimitHandler> logger) : base(innerHandler)
    {
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (var retry = 0;; retry++)
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (response.StatusCode != HttpStatusCode.TooManyRequests || retry == MaxRetries)
            {
                return response;
            }

            var delay = await GetDelayAsync(response, cancellationToken);
            response.Dispose();
            _logger.LogWarning($"Telegram limits the bot, waiting {delay.TotalSeconds} s");
            await Task.Delay(delay, _timeProvider, cancellationToken);
        }
    }

    private static async Task<TimeSpan> GetDelayAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = JObject.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            return body.SelectToken("parameters.retry_after")?.Value<int>() is { } seconds
                ? TimeSpan.FromSeconds(seconds)
                : DefaultDelay;
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return DefaultDelay;
        }
    }
}

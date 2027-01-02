using System.Net;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace HabitTracker.Tests.Unit;

public class RateLimitHandlerTests
{
    private readonly TestClock _clock = new(DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData("""{ "ok": false, "error_code": 429, "parameters": { "retry_after": 12 } }""", 12)]
    [InlineData("""{ "ok": false, "error_code": 429 }""", 5)]
    [InlineData("not json", 5)]
    public async Task Request_is_repeated_after_the_delay(string body, int seconds)
    {
        var server = new Server(body, rejections: 1);
        var response = SendAsync(server);

        await _clock.WaitForTimerAsync(_clock.Now.AddSeconds(seconds));
        Assert.Equal(1, server.Requests);
        _clock.Advance(TimeSpan.FromSeconds(seconds));

        Assert.Equal(HttpStatusCode.OK, (await response).StatusCode);
        Assert.Equal(2, server.Requests);
    }

    [Fact]
    public async Task Handler_gives_up_after_five_repeats()
    {
        var server = new Server("{}", rejections: int.MaxValue);
        var response = SendAsync(server);

        for (var i = 0; i < 5; i++)
        {
            await _clock.WaitForTimerAsync(_clock.Now.AddSeconds(5));
            _clock.Advance(TimeSpan.FromSeconds(5));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await response).StatusCode);
        Assert.Equal(6, server.Requests);
    }

    [Fact]
    public async Task Other_errors_are_not_repeated()
    {
        var server = new Server("{}", rejections: 1, HttpStatusCode.InternalServerError);

        Assert.Equal(HttpStatusCode.InternalServerError, (await SendAsync(server)).StatusCode);
        Assert.Equal(1, server.Requests);
    }

    private Task<HttpResponseMessage> SendAsync(Server server)
    {
        var client = new HttpClient(new RateLimitHandler(server, _clock, NullLogger<RateLimitHandler>.Instance));
        return client.GetAsync("https://telegram.test/").WaitAsync(TimeSpan.FromSeconds(20));
    }

    private sealed class Server(string body, int rejections, HttpStatusCode status = HttpStatusCode.TooManyRequests) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(Requests > rejections ? HttpStatusCode.OK : status) { Content = new StringContent(body) });
        }
    }
}

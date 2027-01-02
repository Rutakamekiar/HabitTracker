using System.Net;
using HabitTracker.Tests.Infrastructure;
using Newtonsoft.Json.Linq;

namespace HabitTracker.Tests.Scenarios;

public class ReliabilityTests(PostgresFixture postgres) : BotTest(postgres)
{
    [Fact]
    public async Task Rejected_reply_is_sent_again_after_the_time_that_Telegram_asks_for()
    {
        await StartAsync("⚽");
        Bot.Telegram.FailNext("sendMessage", HttpStatusCode.TooManyRequests, "Too Many Requests: retry after 7", retryAfter: 7);
        var message = CreateText(Alice, "⚽");

        Assert.Equal(HttpStatusCode.OK, await Bot.PostAsync(message));
        await Bot.Clock.WaitForTimerAsync(Bot.Clock.Now.AddSeconds(7));
        Assert.Empty(Bot.Replies(message));
        Bot.Clock.Advance(TimeSpan.FromSeconds(7));
        await Bot.WaitForQueueAsync();

        Assert.Equal("Зараховано!", Bot.Reply(message).Text);
        Assert.Equal(1, await Bot.CountRecordsAsync(message));
    }

    [Fact]
    public async Task Waiting_messages_are_processed_on_shutdown()
    {
        await StartAsync("⚽");
        var hold = Bot.Telegram.HoldNext("sendMessage");
        UserMessage[] messages = [CreateText(Alice, "⚽"), CreateText(Bob, "⚽ 2"), CreateText(Carol, "⚽ 3")];
        foreach (var message in messages)
        {
            Assert.Equal(HttpStatusCode.OK, await Bot.PostAsync(message));
        }

        await hold.Reached;
        var stop = Bot.StopAsync();
        Assert.Equal(1, await Bot.CountRecordsAsync());
        hold.Release();
        await stop;

        Assert.Equal(6, await Bot.CountRecordsAsync());
        Assert.All(messages, x => Assert.Single(Bot.Replies(x)));
        // The clock did not move: the leaderboard did not wait for its delay
        Assert.Equal("🏆 2026\n\n⚽\ncarol: 3\nbob: 2\nalice: 1", Bot.Telegram.Pinned(Chat).Single().Text);
    }

    [Fact]
    public async Task Webhook_refuses_messages_that_the_stopping_bot_would_lose()
    {
        await StartAsync("⚽");
        var hold = Bot.Telegram.HoldNext("sendMessage");
        await Bot.PostAsync(CreateText(Alice, "⚽"));
        await hold.Reached;

        var stop = Bot.StopAsync();
        try
        {
            await Wait.ForAsync(HttpStatusCode.ServiceUnavailable, () => Bot.PostAsync(CreateText(Alice, "привіт")));
        }
        finally
        {
            hold.Release();
            await stop;
        }
    }

    [Fact]
    public async Task Failed_command_is_reported_and_does_not_stop_the_queue()
    {
        Bot.Errors.Expect("Cannot process message");
        await StartAsync("⚽");
        Bot.Telegram.FailNext("sendMessage", HttpStatusCode.InternalServerError, "Internal Server Error");

        var failed = await Bot.SendAsync(Alice, "/rules");
        var next = await Bot.SendAsync(Alice, "⚽");

        Assert.Equal("ойойой що ж це коїться", Bot.Reply(failed).Text);
        Assert.Equal("Зараховано!", Bot.Reply(next).Text);
    }

    private UserMessage CreateText(TestUser user, string text) => Bot.CreateMessage(user, new JObject { ["text"] = text });
}

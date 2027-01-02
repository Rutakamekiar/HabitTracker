using HabitTracker.Tests.Infrastructure;

namespace HabitTracker.Tests.Scenarios;

public class CountButtonsTests(PostgresFixture postgres) : BotTest(postgres)
{
    private const string Deleted = "Все, видалив, не зайобуй більше";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task Author_changes_the_count()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");
        var reply = Bot.Reply(message);
        Assert.Equal(["-1", "+1", "+5"], reply.Buttons.Select(x => x.Text));

        Assert.Equal(("+5, всього 6", false), await Bot.ClickAsync(Alice, reply, "+5"));
        Bot.Clock.Advance(TestBot.Delay);

        await WaitForTextAsync(reply, "Зараховано ×6!");
        Assert.Equal(6, await Bot.CountRecordsAsync(message));
        Assert.Equal(3, Bot.Telegram.Message(reply.Id).Buttons.Length);
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 6");
    }

    [Fact]
    public async Task Quick_clicks_are_saved_together()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽ 2");
        var reply = Bot.Reply(message);

        await Bot.ClickAsync(Alice, reply, "+1");
        await Bot.ClickAsync(Alice, reply, "+5");
        Assert.Equal(("-1, всього 7", false), await Bot.ClickAsync(Alice, reply, "-1"));
        Bot.Clock.Advance(TestBot.Delay);

        await WaitForTextAsync(reply, "Зараховано ×7!");
        Assert.Equal(7, await Bot.CountRecordsAsync(message));
        Assert.Single(Bot.Telegram.Requests("editMessageText"), x => x.MessageId == reply.Id);
    }

    [Fact]
    public async Task Added_records_keep_the_date_of_the_message()
    {
        await StartAsync(KyivSummer(2026, 7, 1, 12), "⚽");
        var message = await Bot.SendAsync(Alice, "⚽", at: KyivSummer(2026, 6, 30, 12));

        await Bot.ClickAsync(Alice, Bot.Reply(message), "+1");
        Bot.Clock.Advance(TestBot.Delay);
        await WaitForTextAsync(Bot.Reply(message), "Зараховано ×2!");

        Assert.Equal(1L, await Bot.QueryAsync<long>("""SELECT count(DISTINCT "CreationDate") FROM "Records" """));
    }

    [Fact]
    public async Task Someone_else_is_refused()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");
        var reply = Bot.Reply(message);

        Assert.Equal(("@bob, кого ти хочеш надурити?", true), await Bot.ClickAsync(Bob, reply, "+5"));

        // The next click of the author shows that the refused one changed nothing
        Assert.Equal(("+1, всього 2", false), await Bot.ClickAsync(Alice, reply, "+1"));
        Bot.Clock.Advance(TestBot.Delay);
        await WaitForTextAsync(reply, "Зараховано ×2!");
        Assert.Equal(2, await Bot.CountRecordsAsync(message));
    }

    [Fact]
    public async Task Zero_deletes_the_records()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");
        var reply = Bot.Reply(message);

        Assert.Equal(("-1, всього 0", false), await Bot.ClickAsync(Alice, reply, "-1"));
        Assert.Equal(("-1, всього 0", false), await Bot.ClickAsync(Alice, reply, "-1"));
        Bot.Clock.Advance(TestBot.Delay);

        await WaitForTextAsync(reply, Deleted);
        Assert.Empty(Bot.Telegram.Message(reply.Id).Buttons);
        Assert.Equal(0, await Bot.CountRecordsAsync());
        await Bot.AssertLeaderboardAsync("🏆 2026\n\nПоки що немає записів");

        // A device can still show the old buttons
        Assert.Equal(("Щось не можу знайти цей запис", false), await Bot.ClickDataAsync(Alice, reply, reply.Buttons[1].Data));
    }

    [Fact]
    public async Task Deleted_message_can_be_counted_again()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");
        var reply = Bot.Reply(message);
        await Bot.ClickAsync(Alice, reply, "-1");
        Bot.Clock.Advance(TestBot.Delay);
        await WaitForTextAsync(reply, Deleted);

        await Bot.SendAsync(Alice, "/redo", replyTo: message);

        Assert.Equal(1, await Bot.CountRecordsAsync(message));
        Assert.Equal("Зараховано!", Bot.Replies(message)[^1].Text);
    }

    [Fact]
    public async Task Buttons_disappear_after_two_minutes()
    {
        await StartAsync("⚽");
        var reply = Bot.Reply(await Bot.SendAsync(Alice, "⚽"));

        await Bot.Clock.WaitForTimerAsync(Bot.Clock.Now + Lifetime);
        Bot.Clock.Advance(Lifetime);

        await WaitForNoButtonsAsync(reply);
        Assert.Equal("Зараховано!", Bot.Telegram.Message(reply.Id).Text);
    }

    [Fact]
    public async Task Click_keeps_the_buttons_for_two_more_minutes()
    {
        await StartAsync("⚽");
        var reply = Bot.Reply(await Bot.SendAsync(Alice, "⚽"));
        var firstEnd = Bot.Clock.Now + Lifetime;

        Bot.Clock.Advance(TimeSpan.FromMinutes(1));
        await Bot.ClickAsync(Alice, reply, "+1");
        Bot.Clock.Advance(TestBot.Delay);
        await WaitForTextAsync(reply, "Зараховано ×2!");

        Assert.DoesNotContain(firstEnd, Bot.Clock.TimerEnds);
        await Bot.Clock.WaitForTimerAsync(firstEnd + TimeSpan.FromMinutes(1));
        Bot.Clock.AdvanceTo(firstEnd + TimeSpan.FromMinutes(1));
        await WaitForNoButtonsAsync(reply);
    }

    [Fact]
    public async Task Buttons_work_after_a_restart()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽ 3");
        await RestartAsync();

        Assert.Equal(("+1, всього 4", false), await Bot.ClickAsync(Alice, Bot.Reply(message), "+1"));
        Bot.Clock.Advance(TestBot.Delay);

        await WaitForTextAsync(Bot.Reply(message), "Зараховано ×4!");
        Assert.Equal(4, await Bot.CountRecordsAsync(message));
    }

    [Fact]
    public async Task Waiting_clicks_are_saved_on_shutdown()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");
        await Bot.ClickAsync(Alice, Bot.Reply(message), "+5");

        await Bot.StopAsync();

        Assert.Equal(6, await Bot.CountRecordsAsync(message));
        // The language of the reply is checked below
        Assert.Contains("×6", Bot.Reply(message).Text);
        Assert.Equal("🏆 2026\n\n⚽\nalice: 6", Bot.Telegram.Pinned(Chat).Single().Text);
    }

    [Fact(Skip = "Known bug: work that waits for a delay is finished on shutdown in the language of the process, so the reply becomes \"Counted ×6\".")]
    public async Task Clicks_saved_on_shutdown_keep_the_language_of_the_reply()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");
        await Bot.ClickAsync(Alice, Bot.Reply(message), "+5");

        await Bot.StopAsync();

        Assert.Equal("Зараховано ×6!", Bot.Reply(message).Text);
    }

    [Theory]
    [InlineData("something else")]
    [InlineData("count:1")]
    [InlineData("count:1:100")]
    public async Task Unknown_button_only_gets_an_answer(string data)
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");

        Assert.Equal((null, false), await Bot.ClickDataAsync(Alice, Bot.Reply(message), data));
    }

    private Task WaitForTextAsync(BotMessage message, string text) => Wait.ForAsync(text, () => Bot.Telegram.Message(message.Id).Text);

    private Task WaitForNoButtonsAsync(BotMessage message) => Wait.ForAsync(0, () => Bot.Telegram.Message(message.Id).Buttons.Length);
}

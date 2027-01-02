using HabitTracker.Tests.Infrastructure;

namespace HabitTracker.Tests.Scenarios;

public class CancelAndRedoTests(PostgresFixture postgres) : BotTest(postgres)
{
    [Fact]
    public async Task Cancel_deletes_the_records_and_redo_counts_the_message_again()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽ 3");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 3");

        var cancel = await Bot.SendAsync(Alice, "/cancel", replyTo: message);
        Assert.Equal("Все, видалив, не зайобуй більше", Bot.Reply(cancel).Text);
        Assert.Equal(0, await Bot.CountRecordsAsync());
        await Bot.AssertLeaderboardAsync("🏆 2026\n\nПоки що немає записів");

        await Bot.SendAsync(Alice, "/redo", replyTo: message);
        Assert.Equal(3, await Bot.CountRecordsAsync(message));
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 3");
    }

    [Fact]
    public async Task Cancel_also_drops_clicks_that_are_not_saved_yet()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");
        await Bot.ClickAsync(Alice, Bot.Reply(message), "+5");

        await Bot.SendAsync(Alice, "/cancel", replyTo: message);

        await Bot.AssertLeaderboardAsync("🏆 2026\n\nПоки що немає записів");
        await Bot.StopAsync();
        Assert.Equal(0, await Bot.CountRecordsAsync());
    }

    [Fact]
    public async Task Cancel_of_a_foreign_message_is_refused()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");

        await Bot.SendAsync(Bob, "/cancel", replyTo: message);

        Assert.Equal("@bob, кого ти хочеш надурити?", LastText());
        Assert.Equal(1, await Bot.CountRecordsAsync(message));
    }

    [Fact]
    public async Task Cancel_needs_a_reply_to_a_counted_message()
    {
        await StartAsync("⚽");
        await Bot.SendAsync(Alice, "/cancel");
        Assert.Equal("Потрібно вибрати повідомлення, яке хочеш відмінити", LastText());

        var text = await Bot.SendAsync(Alice, "привіт");
        await Bot.SendAsync(Alice, "/cancel", replyTo: text);
        Assert.Equal("Щось не можу знайти цей запис", LastText());
    }

    [Fact]
    public async Task Redo_counts_a_missed_message_for_its_author_and_date()
    {
        await StartAsync("⚽");
        // The bot never got this message itself
        var missed = Bot.CreateMessage(Alice, new() { ["text"] = "⚽ 2" }, at: KyivSummer(2026, 5, 10, 12));

        await Bot.SendAsync(Bob, "/redo", replyTo: missed);

        Assert.Equal(2, await Bot.CountRecordsAsync(missed));
        Assert.Equal("Зараховано ×2!", Bot.Reply(missed).Text);
        await Bot.SendAsync(Alice, "/stats");
        Assert.Equal("📊 alice, Червень 2026\n\nПоки що немає записів", LastText());
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 2");
    }

    [Fact]
    public async Task Redo_does_not_count_twice()
    {
        await StartAsync("⚽");
        var message = await Bot.SendAsync(Alice, "⚽");

        await Bot.SendAsync(Alice, "/redo", replyTo: message);

        Assert.Equal("Запис вже існує", LastText());
        Assert.Equal(1, await Bot.CountRecordsAsync());
    }

    [Fact]
    public async Task Redo_needs_a_reply()
    {
        await StartAsync("⚽");

        await Bot.SendAsync(Alice, "/redo");

        Assert.Equal("Потрібно відповісти командою /redo на повідомлення з емодзі, яке не зарахувалось", LastText());
    }

    private string LastText() => Bot.Telegram.Messages(Chat)[^1].Text;
}

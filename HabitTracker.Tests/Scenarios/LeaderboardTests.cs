using System.Net;
using HabitTracker.Tests.Infrastructure;

namespace HabitTracker.Tests.Scenarios;

public class LeaderboardTests(PostgresFixture postgres) : BotTest(postgres)
{
    private const string UpdateFailed = "ойойой не зміг оновити статистику";

    [Fact]
    public async Task First_record_creates_and_pins_the_message_and_the_next_one_edits_it()
    {
        await StartAsync("⚽");

        await Bot.SendAsync(Alice, "⚽");
        Assert.Empty(Bot.Telegram.Pinned(Chat));
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 1");
        var id = Bot.Telegram.Pinned(Chat).Single().Id;

        await Bot.SendAsync(Bob, "⚽ 3");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nbob: 3\nalice: 1");

        Assert.Equal(id, Bot.Telegram.Pinned(Chat).Single().Id);
        Assert.Single(Leaderboards());
    }

    [Fact]
    public async Task Every_category_has_its_own_block()
    {
        await StartAsync("⚽", "🍺");

        await Bot.SendAsync(Alice, "⚽ 2");
        await Bot.SendAsync(Bob, "🍺 4");
        await Bot.SendAsync(Alice, "🍺");
        Bot.Clock.Advance(TestBot.Delay);

        await Wait.UntilAsync(() => Bot.Telegram.Pinned(Chat).Length == 1, () => "No leaderboard.");
        AssertBlocks(Bot.Telegram.Pinned(Chat).Single().Text, "🏆 2026", "⚽\nalice: 2", "🍺\nbob: 4\nalice: 1");
    }

    [Fact]
    public async Task Chats_have_separate_leaderboards()
    {
        await StartAsync("⚽");
        await Bot.SendAsync(Bob, "/add_category ⚽", chatId: OtherChat);

        await Bot.SendAsync(Alice, "⚽ 2");
        await Bot.SendAsync(Bob, "⚽ 3", chatId: OtherChat);
        Bot.Clock.Advance(TestBot.Delay);

        await Bot.WaitForLeaderboardAsync("🏆 2026\n\n⚽\nalice: 2");
        await Bot.WaitForLeaderboardAsync("🏆 2026\n\n⚽\nbob: 3", OtherChat);
    }

    [Fact]
    public async Task Quick_changes_share_one_update()
    {
        await StartAsync("⚽");
        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 1");

        for (var i = 0; i < 3; i++)
        {
            await Bot.SendAsync(Alice, "⚽");
            Bot.Clock.Advance(TestBot.Delay / 2);
        }

        Bot.Clock.Advance(TestBot.Delay / 2);
        await Bot.WaitForLeaderboardAsync("🏆 2026\n\n⚽\nalice: 4");
        Assert.Single(Bot.Telegram.Requests("editMessageText"));
    }

    [Fact]
    public async Task Deleted_message_is_replaced()
    {
        await StartAsync("⚽");
        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 1");
        var oldId = Bot.Telegram.Pinned(Chat).Single().Id;
        Bot.Telegram.DeleteMessage(oldId);

        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 2");
        var newId = Bot.Telegram.Pinned(Chat).Single().Id;
        Assert.NotEqual(oldId, newId);

        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 3");
        Assert.Equal(newId, Bot.Telegram.Pinned(Chat).Single().Id);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(null)]
    public async Task Temporary_error_does_not_replace_the_message(HttpStatusCode? status)
    {
        Bot.Errors.Expect("Cannot update statistics");
        await StartAsync("⚽");
        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 1");
        var id = Bot.Telegram.Pinned(Chat).Single().Id;

        Bot.Telegram.FailNext("editMessageText", status, "Internal Server Error");
        await Bot.SendAsync(Alice, "⚽");
        Bot.Clock.Advance(TestBot.Delay);
        await Wait.UntilAsync(() => Bot.Telegram.Messages(Chat).Any(x => x.Text == UpdateFailed), () => "The bot did not report the error.");

        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 3");
        Assert.Equal(id, Bot.Telegram.Pinned(Chat).Single().Id);
        Assert.Single(Leaderboards());
    }

    [Fact]
    public async Task Failed_pin_does_not_lead_to_a_second_message()
    {
        Bot.Errors.Expect("Cannot update statistics");
        await StartAsync("⚽");
        Bot.Telegram.FailNext("pinChatMessage", HttpStatusCode.BadRequest, "Bad Request: not enough rights to manage pinned messages in the chat");
        await Bot.SendAsync(Alice, "⚽");
        Bot.Clock.Advance(TestBot.Delay);
        await Wait.UntilAsync(() => Bot.Telegram.Messages(Chat).Any(x => x.Text == UpdateFailed), () => "The bot did not report the error.");

        await Bot.SendAsync(Alice, "⚽");
        Bot.Clock.Advance(TestBot.Delay);

        await Wait.ForAsync("🏆 2026\n\n⚽\nalice: 2", () => Leaderboards().Last().Text);
        Assert.Single(Leaderboards());
    }

    [Fact]
    public async Task Unchanged_text_is_not_an_error()
    {
        await StartAsync("⚽", "🍺");
        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 1");

        // The category has no records, so the text stays the same and Telegram rejects the edit
        await Bot.SendAsync(Alice, "/delete_category 🍺");
        Bot.Clock.Advance(TestBot.Delay);
        await Wait.ForAsync(1, () => Bot.Telegram.Requests("editMessageText").Count(x => !x.Succeeded));

        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 2");
        Assert.Single(Leaderboards());
    }

    [Fact]
    public async Task Restart_keeps_the_message()
    {
        await StartAsync("⚽");
        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 1");

        await RestartAsync();
        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 2");

        Assert.Single(Leaderboards());
    }

    [Fact]
    public async Task Pinned_message_is_used_when_its_id_is_unknown()
    {
        await StartAsync("⚽");
        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 1");
        await Bot.ExecuteAsync("""DELETE FROM "LeaderboardMessages" """);

        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 2");

        Assert.Single(Leaderboards());
    }

    [Fact]
    public async Task New_year_gets_a_new_message_and_the_old_one_keeps_its_last_counts()
    {
        await StartAsync(KyivWinter(2026, 12, 31, 23), "⚽");
        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 1");
        var oldId = Bot.Telegram.Pinned(Chat).Single().Id;

        // Counted in the last second of the year, but the leaderboard is updated in the new one
        Bot.Clock.AdvanceTo(KyivWinter(2026, 12, 31, 23, 59, 59));
        await Bot.SendAsync(Alice, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2027\n\nПоки що немає записів");
        await Bot.SendAsync(Bob, "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2027\n\n⚽\nbob: 1");

        var pinned = Bot.Telegram.Pinned(Chat);
        Assert.Equal(2, pinned.Length);
        Assert.Equal(oldId, pinned[0].Id);
        Assert.Equal("🏆 2026\n\n⚽\nalice: 2", pinned[0].Text);
    }

    private BotMessage[] Leaderboards() => Bot.Telegram.Messages(Chat).Where(x => x.Text.StartsWith("🏆 2026")).ToArray();
}

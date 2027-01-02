using HabitTracker.Tests.Infrastructure;

namespace HabitTracker.Tests.Scenarios;

public class StatisticsTests(PostgresFixture postgres) : BotTest(postgres)
{
    [Fact]
    public async Task Stats_shows_the_senders_month_and_year()
    {
        await StartAsync("⚽", "🍺");
        await Bot.SendAsync(Alice, "⚽ 2");
        await Bot.SendAsync(Alice, "🍺 5");
        await Bot.SendAsync(Alice, "⚽ 4", at: KyivSummer(2026, 5, 20));
        await Bot.SendAsync(Alice, "⚽ 7", at: KyivSummer(2025, 6, 15));
        await Bot.SendAsync(Bob, "⚽ 9");

        Assert.Equal("📊 alice, Червень 2026\n\n🍺 5\n⚽ 2", await AskAsync(Alice, "/stats"));
        Assert.Equal("📊 alice, 2026\n\n⚽ 6\n🍺 5", await AskAsync(Alice, "/stats 2026"));
        Assert.Equal("📊 alice, 2025\n\n⚽ 7", await AskAsync(Alice, "/stats 2025"));
        Assert.Equal("📊 alice, 2024\n\nПоки що немає записів", await AskAsync(Alice, "/stats 2024"));
    }

    [Fact]
    public async Task Stats_as_a_reply_shows_the_author_of_that_message()
    {
        await StartAsync("⚽");
        await Bot.SendAsync(Alice, "⚽ 2");
        var message = await Bot.SendAsync(Bob, "⚽ 3");

        Assert.Equal("📊 bob, Червень 2026\n\n⚽ 3", await AskAsync(Alice, "/stats", message));

        // The bot has no counts, so a reply to it shows the sender's
        var botMessage = Bot.CreateMessage(new TestUser(1, FakeTelegram.BotUsername), new() { ["text"] = "Зараховано!" });
        botMessage.Json["from"]!["is_bot"] = true;
        Assert.Equal("📊 alice, Червень 2026\n\n⚽ 2", await AskAsync(Alice, "/stats", botMessage));
    }

    [Fact]
    public async Task Top_shows_everyone()
    {
        await StartAsync("⚽", "🍺");
        await Bot.SendAsync(Bob, "/add_category ⚽", chatId: OtherChat);
        await Bot.SendAsync(Alice, "⚽ 2");
        await Bot.SendAsync(Bob, "⚽ 3");
        await Bot.SendAsync(Bob, "🍺");
        await Bot.SendAsync(Alice, "⚽ 4", at: KyivSummer(2026, 5, 20));
        await Bot.SendAsync(Bob, "⚽ 10", chatId: OtherChat);

        AssertBlocks(await AskAsync(Alice, "/top"), "🏆 Червень 2026", "⚽\nbob: 3\nalice: 2", "🍺\nbob: 1");
        AssertBlocks(await AskAsync(Alice, "/top 2026"), "🏆 2026", "⚽\nalice: 6\nbob: 3", "🍺\nbob: 1");
        Assert.Equal("🏆 2025\n\nПоки що немає записів", await AskAsync(Alice, "/top 2025"));
    }

    [Theory]
    [InlineData("/stats")]
    [InlineData("/top")]
    public async Task Wrong_year_is_explained(string command)
    {
        await StartAsync();

        foreach (var year in new[] { "abc", "1999", "2101", "-2026" })
        {
            Assert.Equal($"Напиши рік після команди, наприклад {command} 2026, або просто {command} за поточний місяць",
                         await AskAsync(Alice, $"{command} {year}"));
        }
    }

    [Fact]
    public async Task Month_changes_at_midnight_in_Kyiv()
    {
        // 21:00 UTC is midnight in Kyiv in summer
        await StartAsync(KyivSummer(2026, 7, 2), "⚽");
        await Bot.SendAsync(Alice, "⚽", at: new DateTimeOffset(2026, 6, 30, 20, 59, 59, TimeSpan.Zero));
        await Bot.SendAsync(Alice, "⚽ 2", at: new DateTimeOffset(2026, 6, 30, 21, 0, 0, TimeSpan.Zero));

        // The month is the one in which the question was asked
        Assert.Equal("📊 alice, Червень 2026\n\n⚽ 1", await AskAsync(Alice, "/stats", at: new DateTimeOffset(2026, 6, 30, 20, 59, 59, TimeSpan.Zero)));
        Assert.Equal("📊 alice, Липень 2026\n\n⚽ 2", await AskAsync(Alice, "/stats", at: new DateTimeOffset(2026, 6, 30, 21, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public async Task Year_changes_at_midnight_in_Kyiv()
    {
        // 22:00 UTC is midnight in Kyiv in winter
        await StartAsync(KyivWinter(2027, 1, 2), "⚽");
        await Bot.SendAsync(Alice, "⚽", at: new DateTimeOffset(2026, 12, 31, 21, 59, 59, TimeSpan.Zero));
        await Bot.SendAsync(Alice, "⚽ 2", at: new DateTimeOffset(2026, 12, 31, 22, 0, 0, TimeSpan.Zero));

        Assert.Equal("🏆 2026\n\n⚽\nalice: 1", await AskAsync(Bob, "/top 2026"));
        Assert.Equal("🏆 2027\n\n⚽\nalice: 2", await AskAsync(Bob, "/top 2027"));
        Assert.Equal("🏆 Грудень 2026\n\n⚽\nalice: 1", await AskAsync(Bob, "/top", at: new DateTimeOffset(2026, 12, 31, 21, 59, 59, TimeSpan.Zero)));
        await Bot.AssertLeaderboardAsync("🏆 2027\n\n⚽\nalice: 2");
    }

    [Fact]
    public async Task Equal_counts_are_ordered_by_the_first_record()
    {
        await StartAsync("⚽", "🍺");
        // The messages arrive in another order than they were sent
        await Bot.SendAsync(Alice, "⚽", at: KyivSummer(2026, 6, 4));
        await Bot.SendAsync(Carol, "⚽", at: KyivSummer(2026, 6, 3));
        await Bot.SendAsync(Alice, "🍺", at: KyivSummer(2026, 6, 1));
        await Bot.SendAsync(Bob, "⚽", at: KyivSummer(2026, 6, 2));

        Assert.Equal("🏆 Червень 2026\n\n🍺\nalice: 1\n\n⚽\nbob: 1\ncarol: 1\nalice: 1", await AskAsync(Alice, "/top"));
        Assert.Equal("📊 alice, Червень 2026\n\n🍺 1\n⚽ 1", await AskAsync(Alice, "/stats"));
    }

    [Fact]
    public async Task Renamed_user_has_one_total_under_the_current_name()
    {
        await StartAsync("⚽");
        await Bot.SendAsync(Alice, "⚽ 2");
        await Bot.SendAsync(Alice with { Username = "alice_new" }, "⚽ 3");

        Assert.Equal("🏆 Червень 2026\n\n⚽\nalice_new: 5", await AskAsync(Bob, "/top"));
    }

    [Fact]
    public async Task Totals_are_loaded_instead_of_records()
    {
        await StartAsync(KyivWinter(2026, 1, 20, 12), "⚽");
        await Bot.SendAsync(Alice, "⚽ 20");
        await Bot.SendAsync(Bob, "⚽ 19");

        // The leaderboard, both commands and the monthly summary
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 20\nbob: 19");
        Assert.Equal("📊 alice, Січень 2026\n\n⚽ 20", await AskAsync(Alice, "/stats"));
        Assert.Equal("🏆 Січень 2026\n\n⚽\nalice: 20\nbob: 19", await AskAsync(Alice, "/top"));
        Bot.Clock.AdvanceTo(KyivWinter(2026, 2, 1, 10));
        await Bot.Clock.WaitForTimerAsync(KyivWinter(2026, 3, 1, 10));
        Assert.Contains(Bot.Telegram.Messages(Chat), x => x.Text == "📊 Підсумок: Січень 2026\n\n⚽\n🥇 alice: 20\n🥈 bob: 19");

        // Two totals and the end
        Assert.InRange(Bot.Reads.Largest, 1, 3);
    }

    private async Task<string> AskAsync(TestUser user, string command, UserMessage? replyTo = null, DateTimeOffset? at = null) =>
        Bot.Reply(await Bot.SendAsync(user, command, replyTo, at)).Text;
}

using System.Net;
using HabitTracker.Tests.Infrastructure;

namespace HabitTracker.Tests.Scenarios;

public class MonthlySummaryTests(PostgresFixture postgres) : BotTest(postgres)
{
    private static readonly DateTimeOffset January = KyivWinter(2026, 1, 20, 12);
    private static readonly DateTimeOffset PostTime = KyivWinter(2026, 2, 1, 10);
    private static readonly DateTimeOffset NextPostTime = KyivWinter(2026, 3, 1, 10);

    [Fact]
    public async Task Summary_is_posted_on_the_first_day_at_ten_and_only_once()
    {
        await StartAsync(January, "⚽");
        await Bot.SendAsync(Alice, "⚽ 2");
        await Bot.Clock.WaitForTimerAsync(PostTime);

        Bot.Clock.AdvanceTo(PostTime);
        await Bot.Clock.WaitForTimerAsync(NextPostTime);
        Assert.Equal("📊 Підсумок: Січень 2026\n\n⚽\n🥇 alice: 2", Assert.Single(Summaries()).Text);

        await RestartAsync();
        await Bot.Clock.WaitForTimerAsync(NextPostTime);
        Assert.Single(Summaries());

        // Nobody counted anything in February, so March starts without a summary
        Bot.Clock.AdvanceTo(NextPostTime);
        await Bot.Clock.WaitForTimerAsync(KyivSummer(2026, 4, 1, 10));
        Assert.Single(Summaries());
    }

    [Fact]
    public async Task Summary_is_posted_late_when_the_bot_was_down()
    {
        await StartAsync(January, "⚽");
        await Bot.SendAsync(Alice, "⚽ 2");
        await Bot.StopAsync();

        Bot.Clock.AdvanceTo(KyivWinter(2026, 2, 3, 15));
        await Bot.StartAsync();
        await Bot.Clock.WaitForTimerAsync(NextPostTime);

        Assert.Equal("📊 Підсумок: Січень 2026\n\n⚽\n🥇 alice: 2", Assert.Single(Summaries()).Text);
    }

    [Fact]
    public async Task Summary_is_not_posted_before_ten_after_a_restart()
    {
        await StartAsync(January, "⚽");
        await Bot.SendAsync(Alice, "⚽");
        await Bot.StopAsync();

        Bot.Clock.AdvanceTo(PostTime.AddSeconds(-1));
        await Bot.StartAsync();
        await Bot.Clock.WaitForTimerAsync(PostTime);

        Assert.Empty(Summaries());
    }

    [Fact]
    public async Task Summary_shows_the_top_three_and_the_biggest_growth()
    {
        await StartAsync(January, "⚽", "🍺");
        await Bot.SendAsync(Alice, "⚽ 4", at: KyivWinter(2025, 12, 31, 23, 59, 59));
        await Bot.SendAsync(Alice, "⚽ 6", at: KyivWinter(2026, 1, 1));
        await Bot.SendAsync(Bob, "⚽ 5");
        await Bot.SendAsync(Carol, "⚽ 3");
        await Bot.SendAsync(Dave, "⚽ 1");
        await Bot.SendAsync(Dave, "🍺 2");
        await Bot.SendAsync(Alice, "⚽ 20", at: KyivWinter(2026, 2, 1));

        Bot.Clock.AdvanceTo(PostTime);
        await Bot.Clock.WaitForTimerAsync(NextPostTime);

        Assert.Equal("""
                     📊 Підсумок: Січень 2026

                     ⚽
                     🥇 alice: 6
                     🥈 bob: 5
                     🥉 carol: 3

                     🍺
                     🥇 dave: 2

                     📈 Найбільший ріст: bob, ⚽ +5 порівняно з попереднім місяцем
                     """.ReplaceLineEndings("\n"), Assert.Single(Summaries()).Text);
    }

    [Fact]
    public async Task Equal_counts_share_a_place()
    {
        await StartAsync(January, "⚽");
        await Bot.SendAsync(Alice, "⚽ 5");
        await Bot.SendAsync(Bob, "⚽ 5");
        await Bot.SendAsync(Carol, "⚽ 3");
        await Bot.SendAsync(Dave, "⚽ 1");

        Bot.Clock.AdvanceTo(PostTime);
        await Bot.Clock.WaitForTimerAsync(NextPostTime);

        var lines = Assert.Single(Summaries()).Text.Split('\n')[3..];
        Assert.Equal(3, lines.Length);
        Assert.Equal(["🥇 alice: 5", "🥇 bob: 5"], lines[..2].Order(StringComparer.Ordinal));
        Assert.Equal("🥉 carol: 3", lines[2]);
    }

    [Fact]
    public async Task Failed_chat_is_tried_again_and_the_others_are_not_repeated()
    {
        Bot.Errors.Expect("Cannot post the monthly summary to chat");
        await StartWithTwoChatsAsync();
        Bot.Telegram.FailNext("sendMessage", HttpStatusCode.InternalServerError, "Internal Server Error", chatId: OtherChat);

        Bot.Clock.AdvanceTo(PostTime);
        await Bot.Clock.WaitForTimerAsync(PostTime.AddMinutes(10));
        Assert.Single(Summaries());
        Assert.Empty(Summaries(OtherChat));

        Bot.Clock.Advance(TimeSpan.FromMinutes(10));
        await Bot.Clock.WaitForTimerAsync(NextPostTime);
        Assert.Single(Summaries());
        Assert.Single(Summaries(OtherChat));
    }

    [Fact]
    public async Task Chat_that_removed_the_bot_is_not_tried_again()
    {
        await StartWithTwoChatsAsync();
        Bot.Telegram.FailNext("sendMessage", HttpStatusCode.Forbidden, "Forbidden: bot was kicked from the supergroup chat", chatId: OtherChat);

        Bot.Clock.AdvanceTo(PostTime);
        await Bot.Clock.WaitForTimerAsync(NextPostTime);

        Assert.Single(Summaries());
        Assert.Empty(Summaries(OtherChat));
    }

    private async Task StartWithTwoChatsAsync()
    {
        await StartAsync(January, "⚽");
        await Bot.SendAsync(Bob, "/add_category ⚽", chatId: OtherChat);
        await Bot.SendAsync(Alice, "⚽");
        await Bot.SendAsync(Bob, "⚽", chatId: OtherChat);
        // The failure is meant for the summary, so the leaderboards must be ready before it
        Bot.Clock.Advance(TestBot.Delay);
        await Bot.WaitForLeaderboardAsync("🏆 2026\n\n⚽\nalice: 1");
        await Bot.WaitForLeaderboardAsync("🏆 2026\n\n⚽\nbob: 1", OtherChat);
    }

    private BotMessage[] Summaries(long chatId = Chat) =>
        Bot.Telegram.Messages(chatId).Where(x => x.Text.StartsWith("📊 Підсумок")).ToArray();
}

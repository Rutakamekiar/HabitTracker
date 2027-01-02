using HabitTracker.Api.CommandActions;
using HabitTracker.Domain.Models;
using HabitTracker.Tests.Infrastructure;

namespace HabitTracker.Tests.Unit;

public class LeaderboardTextTests
{
    [Fact]
    public void Highest_count_is_first_in_each_category()
    {
        StatisticResult[] results = [Result("alice", "⚽", 1), Result("bob", "⚽", 12), Result("carol", "⚽", 3), Result("alice", "🍺", 2)];

        Assert.Equal("🏆 2026\n\n⚽\nbob: 12\ncarol: 3\nalice: 1\n\n🍺\nalice: 2", Create(results));
    }

    [Fact]
    public void Empty_text_replaces_the_categories() => Assert.Equal("🏆 2026\n\nnothing", Create([]));

    private static string? Create(StatisticResult[] results) => FakeTelegram.NormalizeLines(LeaderboardText.Create("2026", results, "nothing"));

    private static StatisticResult Result(string user, string icon, int count) =>
        new() { UserId = user, Username = user, CategoryIcon = icon, Count = count };
}

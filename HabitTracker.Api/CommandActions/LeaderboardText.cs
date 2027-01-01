using HabitTracker.Domain.Models;

namespace HabitTracker.Api.CommandActions;

public static class LeaderboardText
{
    /// <summary>Lists the users of each category, the highest count first.</summary>
    public static string Create(string period, IEnumerable<StatisticResult> results, string emptyText)
    {
        var categories = results.GroupBy(x => x.CategoryIcon)
            .Select(category => category.OrderByDescending(x => x.Count).ToArray())
            .Select(orderedCategory => $"""
                                        {orderedCategory.First().CategoryIcon}
                                        {string.Join('\n', orderedCategory.Select(x => $"{x.Username}: {x.Count}"))}
                                        """)
            .ToArray();

        return $"🏆 {period}\n\n{(categories.Length == 0 ? emptyText : string.Join("\n\n", categories))}";
    }
}

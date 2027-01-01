using HabitTracker.Api.Background;
using HabitTracker.Api.Extensions;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using Microsoft.Extensions.Localization;
using Telegram.Bot;

namespace HabitTracker.Api.CommandActions;

/// <summary>Keeps the leaderboard in the chat's pinned message up to date.</summary>
public class PinnedStatistics
{
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);

    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Debouncer _debouncer;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly ILogger<PinnedStatistics> _logger;

    public PinnedStatistics(HabitTrackerTelegramClientWrapper wrapper, IServiceScopeFactory scopeFactory, Debouncer debouncer, IStringLocalizer<Messages> localizer, ILogger<PinnedStatistics> logger)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _scopeFactory = scopeFactory;
        _debouncer = debouncer;
        _localizer = localizer;
        _logger = logger;
    }

    /// <summary>Updates the leaderboard soon. Changes that follow each other quickly share one update.</summary>
    public void ScheduleUpdate(long chatId)
    {
        _debouncer.Schedule($"statistics:{chatId}", Delay, () => UpdateAsync(chatId));
    }

    private async Task UpdateAsync(long chatId)
    {
        try
        {
            await _telegramBotClient.ForceUpdatePinnedMessage(chatId, await GetTextAsync(chatId));
        }
        catch (Exception e)
        {
            _logger.LogError($"Cannot update statistics: {e.Message}");
            await _telegramBotClient.SendTextMessageAsync(chatId, _localizer["CantUpdateStatistic"]);
        }
    }

    private async Task<string> GetTextAsync(long chatId)
    {
        using var scope = _scopeFactory.CreateScope();
        var results = await scope.ServiceProvider.GetRequiredService<IRecordService>().GetStatisticsByChatIdAsync(chatId.ToString());
        var categories = results.GroupBy(x => x.CategoryIcon)
            .Select(category => category.OrderByDescending(x => x.Count).ToArray())
            .Select(orderedCategory => $"""
                                        {orderedCategory.First().CategoryIcon}
                                        {string.Join('\n', orderedCategory.Select(x => $"{x.Username}: {x.Count}"))}
                                        """)
            .ToArray();

        // The list is empty after the only record of the year is cancelled
        return categories.Length == 0 ? _localizer["StatisticsEmpty"] : string.Join("\n\n", categories);
    }
}

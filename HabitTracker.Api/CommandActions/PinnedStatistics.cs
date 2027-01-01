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
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IRecordService _recordService;
    private readonly IStringLocalizer<Messages> _localizer;

    public PinnedStatistics(HabitTrackerTelegramClientWrapper wrapper, IRecordService recordService, IStringLocalizer<Messages> localizer)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _recordService = recordService;
        _localizer = localizer;
    }

    public async Task UpdateAsync(long chatId)
    {
        var results = await _recordService.GetStatisticsByChatIdAsync(chatId.ToString());
        var categories = results.GroupBy(x => x.CategoryIcon)
            .Select(category => category.OrderByDescending(x => x.Count).ToArray())
            .Select(orderedCategory => $"""
                                        {orderedCategory.First().CategoryIcon}
                                        {string.Join('\n', orderedCategory.Select(x => $"{x.Username}: {x.Count}"))}
                                        """)
            .ToArray();

        // The list is empty after the only record of the year is cancelled
        var text = categories.Length == 0 ? _localizer["StatisticsEmpty"].Value : string.Join("\n\n", categories);
        await _telegramBotClient.ForceUpdatePinnedMessage(chatId, text);
    }
}

using HabitTracker.Api.Background;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Domain;
using HabitTracker.Infrastructure.Entities;
using HabitTracker.Infrastructure.UnitOfWork;
using Microsoft.Extensions.Localization;
using Telegram.Bot;
using Telegram.Bot.Exceptions;

namespace HabitTracker.Api.CommandActions;

/// <summary>Keeps the leaderboard in the chat's pinned message up to date. Each calendar year has its own message.</summary>
public class PinnedStatistics
{
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);

    // A slow update must not overlap the next one: both could send a new message, or the older text could win
    private readonly SemaphoreSlim _updateLock = new(1, 1);

    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Debouncer _debouncer;
    private readonly TimeProvider _timeProvider;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly ILogger<PinnedStatistics> _logger;

    public PinnedStatistics(HabitTrackerTelegramClientWrapper wrapper, IServiceScopeFactory scopeFactory, Debouncer debouncer, TimeProvider timeProvider, IStringLocalizer<Messages> localizer, ILogger<PinnedStatistics> logger)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _scopeFactory = scopeFactory;
        _debouncer = debouncer;
        _timeProvider = timeProvider;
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
        await _updateLock.WaitAsync();
        try
        {
            await UpdateMessageAsync(chatId, KyivTime.GetYear(_timeProvider.GetUtcNow().UtcDateTime));
        }
        catch (Exception e)
        {
            _logger.LogError($"Cannot update statistics: {e.Message}");
            await _telegramBotClient.SendTextMessageAsync(chatId, _localizer["CantUpdateStatistic"]);
        }
        finally
        {
            _updateLock.Release();
        }
    }

    private async Task UpdateMessageAsync(long chatId, int year)
    {
        var text = await GetTextAsync(chatId, year);
        using var scope = _scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var leaderboard = await unitOfWork.LeaderboardMessages.GetByIdAsync(chatId.ToString());
        if (leaderboard != null && leaderboard.Year != year)
        {
            await FinishYearAsync(chatId, leaderboard);
            await SendAndPinAsync(unitOfWork, leaderboard, chatId, year, text);
            return;
        }

        // Telegram sometimes says that nothing is pinned, so it is asked only while the message id is unknown
        var messageId = leaderboard?.MessageId ?? await FindPinnedMessageIdAsync(chatId, year);
        if (messageId == null || !await TryEditAsync(chatId, messageId.Value, text))
        {
            await SendAndPinAsync(unitOfWork, leaderboard, chatId, year, text);
            if (messageId != null)
            {
                await TryUnpinAsync(chatId, messageId.Value);
            }
        }
        else if (leaderboard == null)
        {
            await SaveMessageAsync(unitOfWork, leaderboard, chatId, messageId.Value, year);
        }
    }

    /// <summary>Writes the last counts of a past year to its message, which stays pinned.</summary>
    private async Task FinishYearAsync(long chatId, LeaderboardMessageEntity leaderboard)
    {
        try
        {
            await TryEditAsync(chatId, leaderboard.MessageId, await GetTextAsync(chatId, leaderboard.Year));
        }
        catch (Exception e)
        {
            _logger.LogWarning($"The last counts of {leaderboard.Year} were not written: {e.Message}");
        }
    }

    private async Task SendAndPinAsync(IUnitOfWork unitOfWork, LeaderboardMessageEntity? leaderboard, long chatId, int year, string text)
    {
        var messageId = (await _telegramBotClient.SendTextMessageAsync(chatId, text)).MessageId;
        // Saved before pinning: if pinning fails, the next update must not send one more message
        await SaveMessageAsync(unitOfWork, leaderboard, chatId, messageId, year);
        await _telegramBotClient.PinChatMessageAsync(chatId, messageId);
    }

    private async Task<int?> FindPinnedMessageIdAsync(long chatId, int year)
    {
        var pinnedMessage = (await _telegramBotClient.GetChatAsync(chatId)).PinnedMessage;
        // The bot can edit only its own messages, and a message last changed in another year shows that year
        return pinnedMessage?.From?.Id == _telegramBotClient.BotId && KyivTime.GetYear(pinnedMessage!.EditDate ?? pinnedMessage.Date) == year
            ? pinnedMessage.MessageId
            : null;
    }

    /// <summary>Returns false if the message can never be edited again. Other errors, such as a network failure, are thrown.</summary>
    private async Task<bool> TryEditAsync(long chatId, int messageId, string text)
    {
        try
        {
            await _telegramBotClient.EditMessageTextAsync(chatId, messageId, text);
            return true;
        }
        catch (ApiRequestException e) when (e.Message.Contains("message is not modified"))
        {
            // The text is already up to date
            return true;
        }
        catch (ApiRequestException e) when (e.Message.Contains("message to edit not found")
                                            || e.Message.Contains("message can't be edited")
                                            || e.Message.Contains("MESSAGE_ID_INVALID"))
        {
            _logger.LogWarning($"The leaderboard message {messageId} is replaced: {e.Message}");
            return false;
        }
    }

    private async Task TryUnpinAsync(long chatId, int messageId)
    {
        try
        {
            await _telegramBotClient.UnpinChatMessageAsync(chatId, messageId);
        }
        catch (ApiRequestException e)
        {
            // Expected when the old message was deleted
            _logger.LogInformation($"The old leaderboard message {messageId} was not unpinned: {e.Message}");
        }
    }

    private static async Task SaveMessageAsync(IUnitOfWork unitOfWork, LeaderboardMessageEntity? leaderboard, long chatId, int messageId, int year)
    {
        if (leaderboard == null)
        {
            await unitOfWork.LeaderboardMessages.AddAsync(new LeaderboardMessageEntity { ChatId = chatId.ToString(), MessageId = messageId, Year = year });
        }
        else
        {
            leaderboard.MessageId = messageId;
            leaderboard.Year = year;
        }

        await unitOfWork.CompleteAsync();
    }

    private async Task<string> GetTextAsync(long chatId, int year)
    {
        using var scope = _scopeFactory.CreateScope();
        var results = await scope.ServiceProvider.GetRequiredService<IRecordService>().GetStatisticsByChatIdAsync(chatId.ToString(), year);
        var categories = results.GroupBy(x => x.CategoryIcon)
            .Select(category => category.OrderByDescending(x => x.Count).ToArray())
            .Select(orderedCategory => $"""
                                        {orderedCategory.First().CategoryIcon}
                                        {string.Join('\n', orderedCategory.Select(x => $"{x.Username}: {x.Count}"))}
                                        """)
            .ToArray();

        // The list is empty after the only record of the year is cancelled
        var statistics = categories.Length == 0 ? _localizer["StatisticsEmpty"] : string.Join("\n\n", categories);
        return $"🏆 {year}\n\n{statistics}";
    }
}

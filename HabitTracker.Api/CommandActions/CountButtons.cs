using System.Collections.Concurrent;
using System.Globalization;
using HabitTracker.Api.Background;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Domain.Models;
using Microsoft.Extensions.Localization;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types.ReplyMarkups;

namespace HabitTracker.Api.CommandActions;

/// <summary>
/// The buttons under the "counted" reply that change how many times an emoji message counts.
/// A click changes only the number in memory and shows it in a popup. The database and the reply are updated once,
/// when the clicks stop. The buttons disappear after <see cref="Lifetime"/> without clicks.
/// </summary>
public class CountButtons
{
    private const string DataPrefix = "count:";
    private static readonly int[] Steps = [-1, 1, 5];
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<MessageKey, Counter> _counters = new();
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PinnedStatistics _pinnedStatistics;
    private readonly Debouncer _debouncer;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly ILogger<CountButtons> _logger;

    public CountButtons(HabitTrackerTelegramClientWrapper wrapper,
                        IServiceScopeFactory scopeFactory,
                        PinnedStatistics pinnedStatistics,
                        Debouncer debouncer,
                        IStringLocalizer<Messages> localizer,
                        ILogger<CountButtons> logger)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _scopeFactory = scopeFactory;
        _pinnedStatistics = pinnedStatistics;
        _debouncer = debouncer;
        _localizer = localizer;
        _logger = logger;
    }

    public async Task SendCountedReplyAsync(HookMessage message, int count)
    {
        var key = new MessageKey(message.Chat!.Id, message.Id);
        _counters[key] = new Counter(message.From!.Id.ToString(), count);

        var reply = await _telegramBotClient.SendTextMessageAsync(chatId: key.ChatId,
                                                                  text: GetCountedText(count),
                                                                  replyMarkup: CreateButtons(key),
                                                                  replyToMessageId: key.MessageId);
        ScheduleRemoval(key, reply.MessageId);
    }

    public async Task HandleClickAsync(HookCallbackQuery click)
    {
        if (click.Message?.Chat == null || !TryParse(click.Data, out var messageId, out var step))
        {
            await _telegramBotClient.AnswerCallbackQueryAsync(click.Id);
            return;
        }

        var key = new MessageKey(click.Message.Chat.Id, messageId);
        var counter = await GetCounterAsync(key);
        if (counter == null)
        {
            await _telegramBotClient.AnswerCallbackQueryAsync(click.Id, _localizer["CantFindRecord"]);
            return;
        }

        if (counter.UserId != click.From.Id.ToString())
        {
            await _telegramBotClient.AnswerCallbackQueryAsync(click.Id, _localizer["UnauthorizedAccess", click.From.GetUsername()], showAlert: true);
            return;
        }

        var count = counter.Add(step);
        var replyId = click.Message.Id;
        _debouncer.Schedule($"save:{key}", SaveDelay, () => SaveAsync(key, replyId));
        ScheduleRemoval(key, replyId);
        await _telegramBotClient.AnswerCallbackQueryAsync(click.Id, _localizer["CountChanged", FormatStep(step), count]);
    }

    /// <summary>Deletes all records of the message, including clicks that are not saved yet.</summary>
    public async Task DeleteRecordsAsync(long chatId, int messageId)
    {
        var key = new MessageKey(chatId, messageId);
        if (_counters.TryRemove(key, out var counter))
        {
            // Wait for a save in progress; a later one finds no counter and does nothing
            await counter.Gate.WaitAsync();
            counter.Gate.Release();
        }

        await SetCountAsync(key, 0);
    }

    private async Task SaveAsync(MessageKey key, int replyId)
    {
        if (!_counters.TryGetValue(key, out var counter))
        {
            return;
        }

        await counter.Gate.WaitAsync();
        try
        {
            var count = counter.Count;
            if (count == counter.SavedCount || !_counters.ContainsKey(key))
            {
                return;
            }

            try
            {
                await SetCountAsync(key, count);
                counter.SavedCount = count;
            }
            catch (Exception e)
            {
                // Forget the number in memory: the next click takes it from the database
                _counters.TryRemove(key, out _);
                _logger.LogError(e, "Cannot save the count of message {MessageId} in chat {ChatId}", key.MessageId, key.ChatId);
                await _telegramBotClient.SendTextMessageAsync(key.ChatId, _localizer["CantStoreRecord"], replyToMessageId: key.MessageId);
                return;
            }

            _pinnedStatistics.ScheduleUpdate(key.ChatId);
            if (count == 0)
            {
                // The edit also removes the buttons. The emoji message stays, so /redo can count it again.
                _counters.TryRemove(key, out _);
                await _telegramBotClient.EditMessageTextAsync(key.ChatId, replyId, _localizer["RecordWasDeleted"]);
            }
            else
            {
                await _telegramBotClient.EditMessageTextAsync(key.ChatId, replyId, GetCountedText(count), replyMarkup: CreateButtons(key));
            }
        }
        finally
        {
            counter.Gate.Release();
        }
    }

    // If the app restarts before this runs, the buttons stay and still work
    private void ScheduleRemoval(MessageKey key, int replyId)
    {
        _debouncer.Schedule($"remove:{key.ChatId}:{replyId}", Lifetime, async () =>
        {
            _counters.TryRemove(key, out _);
            try
            {
                await _telegramBotClient.EditMessageReplyMarkupAsync(key.ChatId, replyId);
            }
            catch (ApiRequestException e)
            {
                // Expected when the record was cancelled: there are no buttons left
                _logger.LogInformation("The count buttons of message {MessageId} in chat {ChatId} were not removed: {Reason}", key.MessageId, key.ChatId, e.Message);
            }
            catch (Exception e)
            {
                _logger.LogInformation(e, "The count buttons of message {MessageId} in chat {ChatId} were not removed", key.MessageId, key.ChatId);
            }
        }, runOnShutdown: false);
    }

    private async Task<Counter?> GetCounterAsync(MessageKey key)
    {
        if (_counters.TryGetValue(key, out var counter))
        {
            return counter;
        }

        using var scope = _scopeFactory.CreateScope();
        var recordService = scope.ServiceProvider.GetRequiredService<IRecordService>();
        var record = await recordService.GetByMessageIdAsync(key.ChatId.ToString(), key.MessageId);
        if (record == null)
        {
            return null;
        }

        var count = await recordService.CountByMessageIdAsync(key.ChatId.ToString(), key.MessageId);
        return _counters.GetOrAdd(key, new Counter(record.UserId, count));
    }

    private async Task SetCountAsync(MessageKey key, int count)
    {
        using var scope = _scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IRecordService>().SetCountAsync(key.ChatId.ToString(), key.MessageId, count);
    }

    private string GetCountedText(int count) => count == 1 ? _localizer["Counted"] : _localizer["CountedMany", count];

    private static InlineKeyboardMarkup CreateButtons(MessageKey key) =>
        new(Steps.Select(x => InlineKeyboardButton.WithCallbackData(FormatStep(x), $"{DataPrefix}{key.MessageId}:{x}")));

    private static string FormatStep(int step) => step.ToString("+0;-0", CultureInfo.InvariantCulture);

    private static bool TryParse(string? data, out int messageId, out int step)
    {
        messageId = 0;
        step = 0;
        if (data?.StartsWith(DataPrefix) != true)
        {
            return false;
        }

        var parts = data[DataPrefix.Length..].Split(':');
        return parts.Length == 2
               && int.TryParse(parts[0], CultureInfo.InvariantCulture, out messageId)
               && int.TryParse(parts[1], CultureInfo.InvariantCulture, out step)
               && Steps.Contains(step);
    }

    private readonly record struct MessageKey(long ChatId, int MessageId);

    private sealed class Counter(string userId, int count)
    {
        private int _count = count;

        public string UserId { get; } = userId;

        public int SavedCount { get; set; } = count;

        /// <summary>Allows one save at a time.</summary>
        public SemaphoreSlim Gate { get; } = new(1);

        public int Count
        {
            get
            {
                lock (Gate)
                {
                    return _count;
                }
            }
        }

        public int Add(int step)
        {
            lock (Gate)
            {
                return _count = Math.Max(0, _count + step);
            }
        }
    }
}

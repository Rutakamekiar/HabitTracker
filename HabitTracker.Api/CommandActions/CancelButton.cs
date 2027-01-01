using System.Globalization;
using HabitTracker.Api.Extensions;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Domain.Models;
using Microsoft.Extensions.Localization;
using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;

namespace HabitTracker.Api.CommandActions;

/// <summary>The button under the "counted" reply that cancels the record. It disappears after <see cref="Lifetime"/>.</summary>
public class CancelButton
{
    private const string DataPrefix = "cancel:";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IRecordService _recordService;
    private readonly PinnedStatistics _pinnedStatistics;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CancelButton> _logger;

    public CancelButton(HabitTrackerTelegramClientWrapper wrapper,
                        IRecordService recordService,
                        PinnedStatistics pinnedStatistics,
                        IStringLocalizer<Messages> localizer,
                        TimeProvider timeProvider,
                        ILogger<CancelButton> logger)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _recordService = recordService;
        _pinnedStatistics = pinnedStatistics;
        _localizer = localizer;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task SendCountedReplyAsync(HookMessage message)
    {
        var button = InlineKeyboardButton.WithCallbackData(_localizer["CancelButton"], $"{DataPrefix}{message.Id}");
        var reply = await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                                                                  text: _localizer["Counted"],
                                                                  replyMarkup: new InlineKeyboardMarkup(button),
                                                                  replyToMessageId: message.Id);

        // Not awaited, so the webhook answers at once. If the app restarts meanwhile, the button stays and still works.
        _ = RemoveLaterAsync(message.Chat.Id, reply.MessageId);
    }

    public async Task HandleClickAsync(HookCallbackQuery click)
    {
        if (click.Message?.Chat == null
            || click.Data?.StartsWith(DataPrefix) != true
            || !int.TryParse(click.Data[DataPrefix.Length..], CultureInfo.InvariantCulture, out var recordMessageId))
        {
            await _telegramBotClient.AnswerCallbackQueryAsync(click.Id);
            return;
        }

        var chatId = click.Message.Chat.Id;
        var record = await _recordService.GetByMessageIdAsync(chatId.ToString(), recordMessageId);
        if (record == null)
        {
            await _telegramBotClient.AnswerCallbackQueryAsync(click.Id, _localizer["CantFindRecord"]);
            return;
        }

        if (record.UserId != click.From.Id.ToString())
        {
            await _telegramBotClient.AnswerCallbackQueryAsync(click.Id, _localizer["UnauthorizedAccess", click.From.GetUsername()], showAlert: true);
            return;
        }

        await _recordService.DeleteAsync(record.Id);
        await _telegramBotClient.AnswerCallbackQueryAsync(click.Id);
        // Editing the text also removes the button. The emoji message stays, so /redo can count it again.
        await _telegramBotClient.EditMessageTextAsync(chatId, click.Message.Id, _localizer["RecordWasDeleted"]);

        try
        {
            await _pinnedStatistics.UpdateAsync(chatId);
        }
        catch (Exception e)
        {
            _logger.LogError($"Cannot update statistics: {e.Message}");
            await _telegramBotClient.SendTextMessageAsync(chatId, _localizer["CantUpdateStatistic"]);
        }
    }

    private async Task RemoveLaterAsync(long chatId, int messageId)
    {
        try
        {
            await Task.Delay(Lifetime, _timeProvider);
            await _telegramBotClient.EditMessageReplyMarkupAsync(chatId, messageId);
        }
        catch (Exception e)
        {
            // Expected when the record was cancelled: there is no button left to remove
            _logger.LogInformation($"The cancel button was not removed: {e.Message}");
        }
    }
}

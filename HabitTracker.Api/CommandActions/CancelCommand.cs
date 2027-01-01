using HabitTracker.Api.Constants;
using HabitTracker.Api.Extensions;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Domain.Models;
using Microsoft.Extensions.Localization;
using Telegram.Bot;

namespace HabitTracker.Api.CommandActions;

public class CancelCommand: ICommand
{
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IRecordService _recordService;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly PinnedStatistics _pinnedStatistics;

    public CancelCommand(HabitTrackerTelegramClientWrapper wrapper, IRecordService recordService, IStringLocalizer<Messages> localizer, PinnedStatistics pinnedStatistics)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _recordService = recordService;
        _localizer = localizer;
        _pinnedStatistics = pinnedStatistics;
    }

    public bool MatchesCommand(string message)
    {
        return message == Commands.Cancel;
    }

    public async Task ExecuteAsync(HookMessage message)
    {
        if (message.ReplyToMessage == null)
        {
            await _telegramBotClient.SendTextMessageAsync(message.Chat!.Id,
                _localizer["ReplyWasNotSelected"]);
            return;
        }
        
        var record = await _recordService.GetByMessageIdAsync(message.Chat?.Id.ToString()!, message.ReplyToMessage!.Id);
        if (record == null)
        {
            await _telegramBotClient.SendTextMessageAsync(message.Chat!.Id,
                _localizer["CantFindRecord"]);
            return;
        }
        
        if (record.UserId != message.From?.Id.ToString())
        {
            await _telegramBotClient.SendTextMessageAsync(message.Chat!.Id,
                _localizer["UnauthorizedAccess", message.From!.GetUsername()]);
            return;
        }
        
        await _recordService.DeleteAsync(record.Id);
        await _telegramBotClient.DeleteMessageAsync(message.Chat!.Id,
            message.ReplyToMessage.Id);
        await _telegramBotClient.SendTextMessageAsync(message.Chat!.Id,
            _localizer["RecordWasDeleted"],
            replyToMessageId: message.Id);
        try
        {
            await _pinnedStatistics.UpdateAsync(message.Chat!.Id);
        }
        catch (Exception)
        {
            await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                text: _localizer["CantUpdateStatistic"],
                replyToMessageId: message.Id);
        }
    }
}
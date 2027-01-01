using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Application.Services.TelegramUsers;
using HabitTracker.Domain.Models;
using HabitTracker.Infrastructure.UnitOfWork;
using Microsoft.Extensions.Localization;
using Telegram.Bot;

namespace HabitTracker.Api.CommandActions;

public class DefaultCommand: ICommand
{
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly ITelegramUserService _telegramUserService;
    private readonly IRecordService _recordService;
    private readonly ILogger<DefaultCommand> _logger;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly IUnitOfWork _unitOfWork;
    private readonly PinnedStatistics _pinnedStatistics;
    private readonly CancelButton _cancelButton;

    public DefaultCommand(HabitTrackerTelegramClientWrapper wrapper,
                          ITelegramUserService telegramUserService,
                          IRecordService recordService,
                          ILogger<DefaultCommand> logger,
                          IStringLocalizer<Messages> localizer,
                          IUnitOfWork unitOfWork,
                          PinnedStatistics pinnedStatistics,
                          CancelButton cancelButton)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _telegramUserService = telegramUserService;
        _recordService = recordService;
        _logger = logger;
        _localizer = localizer;
        _unitOfWork = unitOfWork;
        _pinnedStatistics = pinnedStatistics;
        _cancelButton = cancelButton;
    }

    public bool MatchesCommand(string message)
    {
        return message == Commands.Default;
    }

    public async Task ExecuteAsync(HookMessage message)
    {
        var record = await _recordService.GetByMessageIdAsync(message.Chat!.Id.ToString(), message.Id);
        if (record != null)
        {
            _logger.LogInformation("Duplication found");
            // ignore duplication
            return;
        }
        
        var user = await _telegramUserService.CreateOrUpdateAsync(message.From!);
            
        var category = (await _unitOfWork.Categories.GetAsync(x => x.ChatId == message.Chat!.Id.ToString() && x.Icon == message.GetText())).FirstOrDefault();
        if (category != null)
        {
            try
            {
                await _recordService.CreateAsync(category.ToModel(), user, message);
                await _cancelButton.SendCountedReplyAsync(message);
            }
            catch (Exception e)
            {
                _logger.LogError($"Cannot store record: {e.Message}");
                await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                                                              text: _localizer["CantStoreRecord"],
                                                              replyToMessageId: message.Id);
            }
            
            try
            {
                await _pinnedStatistics.UpdateAsync(message.Chat!.Id);
            }
            catch (Exception e)
            {
                _logger.LogError($"Cannot update statistics: {e.Message}");
                await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                                                              text: _localizer["CantUpdateStatistic"],
                                                              replyToMessageId: message.Id);
            }
        }
    }
}
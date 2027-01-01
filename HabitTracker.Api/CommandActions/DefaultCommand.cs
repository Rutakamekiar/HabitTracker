using System.Text.RegularExpressions;
using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Application.Services.TelegramUsers;
using HabitTracker.Domain.Models;
using HabitTracker.Infrastructure.Entities;
using HabitTracker.Infrastructure.UnitOfWork;
using Microsoft.Extensions.Localization;
using Telegram.Bot;

namespace HabitTracker.Api.CommandActions;

public class DefaultCommand: ICommand
{
    public const int MaxCount = 20;

    private readonly ITelegramBotClient _telegramBotClient;
    private readonly ITelegramUserService _telegramUserService;
    private readonly IRecordService _recordService;
    private readonly ILogger<DefaultCommand> _logger;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly IUnitOfWork _unitOfWork;
    private readonly PinnedStatistics _pinnedStatistics;
    private readonly CountButtons _countButtons;

    public DefaultCommand(HabitTrackerTelegramClientWrapper wrapper,
                          ITelegramUserService telegramUserService,
                          IRecordService recordService,
                          ILogger<DefaultCommand> logger,
                          IStringLocalizer<Messages> localizer,
                          IUnitOfWork unitOfWork,
                          PinnedStatistics pinnedStatistics,
                          CountButtons countButtons)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _telegramUserService = telegramUserService;
        _recordService = recordService;
        _logger = logger;
        _localizer = localizer;
        _unitOfWork = unitOfWork;
        _pinnedStatistics = pinnedStatistics;
        _countButtons = countButtons;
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
            
        var (category, count) = await FindCategoryAsync(message);
        if (category != null)
        {
            if (count is < 1 or > MaxCount)
            {
                await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                                                              text: _localizer["CountOutOfRange", MaxCount],
                                                              replyToMessageId: message.Id);
                return;
            }

            try
            {
                await _recordService.CreateAsync(category.ToModel(), user, message, count);
                _pinnedStatistics.ScheduleUpdate(message.Chat!.Id);
                await _countButtons.SendCountedReplyAsync(message, count);
            }
            catch (Exception e)
            {
                _logger.LogError($"Cannot store record: {e.Message}");
                await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                                                              text: _localizer["CantStoreRecord"],
                                                              replyToMessageId: message.Id);
            }
        }
    }

    // The text is an emoji, or an emoji and a number: "⚽ 5"
    private async Task<(CategoryEntity? Category, int Count)> FindCategoryAsync(HookMessage message)
    {
        var chatId = message.Chat!.Id.ToString();
        var text = message.GetText();
        var category = (await _unitOfWork.Categories.GetAsync(x => x.ChatId == chatId && x.Icon == text)).FirstOrDefault();
        if (category != null)
        {
            return (category, 1);
        }

        var match = Regex.Match(text, @"^(\D+?)\s*([0-9]+)$");
        if (!match.Success)
        {
            return (null, 0);
        }

        var icon = match.Groups[1].Value;
        category = (await _unitOfWork.Categories.GetAsync(x => x.ChatId == chatId && x.Icon == icon)).FirstOrDefault();
        // A number too long for int is out of range anyway
        return (category, int.TryParse(match.Groups[2].Value, out var count) ? count : int.MaxValue);
    }
}
using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Domain.Models;
using HabitTracker.Infrastructure.Entities;
using HabitTracker.Infrastructure.UnitOfWork;
using Microsoft.Extensions.Localization;
using Telegram.Bot;

namespace HabitTracker.Api.CommandActions;

public class AddCategoryCommand: ICommand
{
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly IUnitOfWork _unitOfWork;
    private readonly PinnedStatistics _pinnedStatistics;

    public AddCategoryCommand(HabitTrackerTelegramClientWrapper habitTrackerTelegramClientWrapper, IStringLocalizer<Messages> localizer, IUnitOfWork unitOfWork, PinnedStatistics pinnedStatistics)
    {
        _telegramBotClient = habitTrackerTelegramClientWrapper.TelegramBotClient;
        _localizer = localizer;
        _unitOfWork = unitOfWork;
        _pinnedStatistics = pinnedStatistics;
    }

    public bool MatchesCommand(string message)
    {
        return CommandText.Split(message).FirstOrDefault() == Commands.AddCategory;
    }

    public async Task ExecuteAsync(HookMessage message)
    {
        var icon = CommandText.Split(message.GetOriginalText()).ElementAtOrDefault(1);
        if (icon == null)
        {
            // Telegram sends the bare command when it is picked from the menu
            await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id, text: _localizer["CategoryIconMissing", Commands.AddCategory], replyToMessageId: message.Id);
            return;
        }

        var chatId = message.Chat!.Id.ToString();
        var category = await _unitOfWork.Categories.FindByIconAsync(chatId, icon, includeDeleted: true);
        var resultText = "CategoryWasAdded";
        // A longer icon is the same emoji with the invisible characters that the stored one has lost
        var isIconRepaired = category != null && icon.Length > category.Icon.Length;
        if (category == null)
        {
            await _unitOfWork.Categories.AddAsync(new CategoryEntity
            {
                Id = Guid.NewGuid().ToString(),
                ChatId = chatId,
                Icon = icon,
                OwnerId = message.From!.Id.ToString()
            });
        }
        else if (isIconRepaired || category.IsDeleted)
        {
            // A restored category keeps its owner and its records
            resultText = category.IsDeleted ? "CategoryWasRestored" : "CategoryWasUpdated";
            category.IsDeleted = false;
            if (isIconRepaired)
            {
                category.Icon = icon;
            }
        }
        else
        {
            await _telegramBotClient.SendTextMessageAsync(chatId:message.Chat!.Id, text: _localizer["CategoryAlreadyExists"], replyToMessageId: message.Id);
            return;
        }

        await _unitOfWork.CompleteAsync();
        if (category != null)
        {
            _pinnedStatistics.ScheduleUpdate(message.Chat.Id);
        }

        var categories = await _unitOfWork.Categories.GetActiveAsync(chatId);
        await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                                                      text: _localizer[resultText, category?.Icon ?? icon],
                                                      replyMarkup: ReplyKeyboard.Create(categories),
                                                      replyToMessageId: message.Id);
    }
}
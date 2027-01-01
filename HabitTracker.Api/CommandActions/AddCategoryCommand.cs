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

    public AddCategoryCommand(HabitTrackerTelegramClientWrapper habitTrackerTelegramClientWrapper, IStringLocalizer<Messages> localizer, IUnitOfWork unitOfWork)
    {
        _telegramBotClient = habitTrackerTelegramClientWrapper.TelegramBotClient;
        _localizer = localizer;
        _unitOfWork = unitOfWork;
    }

    public bool MatchesCommand(string message)
    {
        return SplitWords(message).FirstOrDefault() == Commands.AddCategory;
    }

    public async Task ExecuteAsync(HookMessage message)
    {
        var icon = SplitWords(message.GetText()).ElementAtOrDefault(1);
        if (icon == null)
        {
            // Telegram sends the bare command when it is picked from the menu
            await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id, text: _localizer["CategoryIconMissing", Commands.AddCategory], replyToMessageId: message.Id);
            return;
        }

        var categories = (await _unitOfWork.Categories.GetAsync(x => x.ChatId == message.Chat!.Id.ToString() && x.Icon == icon)).ToArray();
        if (categories.Length != 0)
        {
            await _telegramBotClient.SendTextMessageAsync(chatId:message.Chat!.Id, text: _localizer["CategoryAlreadyExists"], replyToMessageId: message.Id);
            return;
        }

        await _unitOfWork.Categories.AddAsync(new CategoryEntity
        {
            Id = Guid.NewGuid().ToString(),
            ChatId = message.Chat!.Id.ToString(),
            Icon = icon
        });

        await _unitOfWork.CompleteAsync();
        
        categories = (await _unitOfWork.Categories.GetAsync(x => x.ChatId == message.Chat!.Id.ToString())).ToArray();
        await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                                                      text: _localizer["CategoryWasAdded", icon],
                                                      replyMarkup: ReplyKeyboard.Create(categories),
                                                      replyToMessageId: message.Id);
    }

    private static string[] SplitWords(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
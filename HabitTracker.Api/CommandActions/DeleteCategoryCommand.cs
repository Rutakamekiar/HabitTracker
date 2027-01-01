using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Domain.Models;
using HabitTracker.Infrastructure.UnitOfWork;
using Microsoft.Extensions.Localization;
using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;

namespace HabitTracker.Api.CommandActions;

/// <summary>Hides a category from the keyboard and the leaderboard. Its records stay, so /add_category can bring it back.</summary>
public class DeleteCategoryCommand : ICommand
{
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly IUnitOfWork _unitOfWork;
    private readonly PinnedStatistics _pinnedStatistics;

    public DeleteCategoryCommand(HabitTrackerTelegramClientWrapper wrapper, IStringLocalizer<Messages> localizer, IUnitOfWork unitOfWork, PinnedStatistics pinnedStatistics)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _localizer = localizer;
        _unitOfWork = unitOfWork;
        _pinnedStatistics = pinnedStatistics;
    }

    public bool MatchesCommand(string message)
    {
        return CommandText.Split(message).FirstOrDefault() == Commands.DeleteCategory;
    }

    public async Task ExecuteAsync(HookMessage message)
    {
        var icon = CommandText.Split(message.GetOriginalText()).ElementAtOrDefault(1);
        if (icon == null)
        {
            // Telegram sends the bare command when it is picked from the menu
            await ReplyAsync(message, _localizer["CategoryIconMissing", Commands.DeleteCategory]);
            return;
        }

        var chatId = message.Chat!.Id.ToString();
        var category = await _unitOfWork.Categories.FindByIconAsync(chatId, icon);
        if (category == null)
        {
            await ReplyAsync(message, _localizer["CategoryNotFound", icon]);
            return;
        }

        if (category.OwnerId != message.From!.Id.ToString())
        {
            await ReplyAsync(message, _localizer["CategoryDeleteForbidden", category.Icon]);
            return;
        }

        category.IsDeleted = true;
        await _unitOfWork.CompleteAsync();
        _pinnedStatistics.ScheduleUpdate(message.Chat.Id);

        var categories = await _unitOfWork.Categories.GetActiveAsync(chatId);
        await ReplyAsync(message, _localizer["CategoryWasDeleted", category.Icon, Commands.AddCategory], ReplyKeyboard.Create(categories));
    }

    private Task ReplyAsync(HookMessage message, string text, IReplyMarkup? replyMarkup = null)
    {
        return _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id, text: text, replyMarkup: replyMarkup, replyToMessageId: message.Id);
    }
}

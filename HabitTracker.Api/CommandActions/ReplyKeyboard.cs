using HabitTracker.Api.Constants;
using HabitTracker.Infrastructure.Entities;
using Telegram.Bot.Types.ReplyMarkups;

namespace HabitTracker.Api.CommandActions;

public static class ReplyKeyboard
{
    private const int CategoriesPerRow = 5;

    public static ReplyKeyboardMarkup Create(IEnumerable<CategoryEntity> categories)
    {
        var categoryRows = categories.Select(x => new KeyboardButton(x.Icon)).Chunk(CategoriesPerRow);
        var commandRow = new[] { Commands.Start, Commands.Help, Commands.Rules }.Select(x => new KeyboardButton(x));

        return new ReplyKeyboardMarkup([..categoryRows, commandRow])
        {
            ResizeKeyboard = true,
        };
    }
}

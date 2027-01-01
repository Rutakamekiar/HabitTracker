using HabitTracker.Infrastructure.Entities;
using Telegram.Bot.Types.ReplyMarkups;

namespace HabitTracker.Api.CommandActions;

public static class ReplyKeyboard
{
    private const int CategoriesPerRow = 5;

    public static IReplyMarkup Create(IEnumerable<CategoryEntity> categories)
    {
        var rows = categories.Select(x => new KeyboardButton(x.Icon)).Chunk(CategoriesPerRow).ToArray();
        if (rows.Length == 0)
        {
            // Telegram rejects a keyboard without buttons
            return new ReplyKeyboardRemove();
        }

        return new ReplyKeyboardMarkup(rows)
        {
            ResizeKeyboard = true,
        };
    }
}

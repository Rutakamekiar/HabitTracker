using Telegram.Bot;

namespace HabitTracker.Api.TelegramWrappers;

public class HabitTrackerTelegramClientWrapper
{
    public const string HttpHandlerKey = "Telegram";

    public readonly ITelegramBotClient TelegramBotClient;
    
    public HabitTrackerTelegramClientWrapper(ITelegramBotClient telegramBotClient)
    {
        TelegramBotClient = telegramBotClient;
    }
}
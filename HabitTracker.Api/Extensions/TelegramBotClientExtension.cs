using Telegram.Bot;
using Telegram.Bot.Exceptions;

namespace HabitTracker.Api.Extensions;

public static class TelegramBotClientExtensions
{
    public static async Task ForceUpdatePinnedMessage(this ITelegramBotClient telegramBotClient, long chatId, string text)
    {
        var chat = await telegramBotClient.GetChatAsync(chatId);

        try
        {
            if (chat.PinnedMessage == null)
            {
                var messageToPin = await telegramBotClient.SendTextMessageAsync(chat.Id, text);
                await telegramBotClient.PinChatMessageAsync(chat.Id, messageToPin.MessageId);
            }
            else
            {
                await telegramBotClient.EditMessageTextAsync(chat.Id, chat.PinnedMessage.MessageId, text);
            }
        }
        catch (ApiRequestException e) when (e.Message.Contains("message is not modified"))
        {
            // The text is already up to date
        }
        catch (Exception)
        {
            var messageToPin = await telegramBotClient.SendTextMessageAsync(chat.Id, text);
            await telegramBotClient.PinChatMessageAsync(chat.Id, messageToPin.MessageId);
        }
    }
}
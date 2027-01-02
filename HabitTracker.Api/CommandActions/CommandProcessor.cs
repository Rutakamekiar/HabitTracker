using System.Text.RegularExpressions;
using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Domain.Models;
using Microsoft.Extensions.Localization;
using Telegram.Bot;

namespace HabitTracker.Api.CommandActions;

public class CommandProcessor
{
    private readonly IRecordService _recordService;
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IEnumerable<ICommand> _commands;
    private readonly IStringLocalizer<Messages> _localizer;

    public CommandProcessor(IEnumerable<ICommand> commands, IRecordService recordService, HabitTrackerTelegramClientWrapper wrapper, IStringLocalizer<Messages> localizer)
    {
        _recordService = recordService;
        _telegramBotClient = wrapper.TelegramBotClient;
        _localizer = localizer;
        _commands = commands;
    }

    /// <summary>
    /// Returns what must be saved to process the message after a crash, or null for a text that the bot does not act on.
    /// The chat's ordinary texts must not be stored, also when a command replies to them.
    /// </summary>
    public async Task<HookMessage?> GetContentToSaveAsync(HookMessage message)
    {
        // The name of the mentioned bot is not checked here: that can need a request to Telegram
        var text = message.GetText();
        var mention = MatchMention(text);
        if (mention.Success)
        {
            text = RemoveMention(text, mention);
        }

        var isCommand = text == Commands.Redo || (text.StartsWith('/') && _commands.Any(x => x.MatchesCommand(text)));
        if (!isCommand)
        {
            return await IsCategoryAsync(message) ? Copy(message, withText: true) : null;
        }

        var content = Copy(message, withText: true);
        if (message.ReplyToMessage != null)
        {
            // Only /redo reads the text of the other message
            content.ReplyToMessage = Copy(message.ReplyToMessage, withText: text == Commands.Redo && await IsCategoryAsync(message.ReplyToMessage));
        }

        return content;
    }

    public async Task ProcessCommandAsync(HookMessage message)
    {
        var text = await RemoveBotMentionAsync(message.GetText());
        var command = _commands.FirstOrDefault(x => x.MatchesCommand(text));
        if (command != null)
        {
            await command.ExecuteAsync(message);
        }
        else
        {
            if (text == Commands.Redo)
            {
                if (message.ReplyToMessage == null)
                {
                    await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                        text: _localizer["RedoReplyMissing"],
                        replyToMessageId: message.Id);
                    return;
                }

                message = message.ReplyToMessage;
                var record = await _recordService.GetByMessageIdAsync(message.Chat!.Id.ToString(), message.Id);
                if (record != null)
                {
                    await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                        text: _localizer["RecordAlreadyExists"],
                        replyToMessageId: message.Id);
                    return;
                }
            }

            var defaultCommand = _commands.FirstOrDefault(x => x.MatchesCommand(Commands.Default))!;
            await defaultCommand.ExecuteAsync(message);
        }
    }

    // In groups Telegram sends "/start@BotName". Commands for other bots keep their mention, so they match nothing.
    private async Task<string> RemoveBotMentionAsync(string text)
    {
        var mention = MatchMention(text);
        if (!mention.Success)
        {
            return text;
        }

        var bot = await _telegramBotClient.GetMeAsync();
        var name = mention.Groups[1];
        return name.Value.Equals($"@{bot.Username}", StringComparison.OrdinalIgnoreCase)
            ? RemoveMention(text, mention)
            : text;
    }

    private static Match MatchMention(string text) => Regex.Match(text, @"^/\w+(@\w+)");

    private static string RemoveMention(string text, Match mention) => text.Remove(mention.Groups[1].Index, mention.Groups[1].Length);

    private async Task<bool> IsCategoryAsync(HookMessage message) =>
        message.Chat != null && (await _commands.OfType<DefaultCommand>().Single().FindCategoryAsync(message)).Category != null;

    private static HookMessage Copy(HookMessage message, bool withText) => new()
    {
        Id = message.Id,
        Chat = message.Chat,
        From = message.From,
        UnixTimestamp = message.UnixTimestamp,
        // The emoji of a sticker or a dice becomes a text, which is processed in the same way
        Text = withText ? message.GetOriginalText() : null,
    };
}
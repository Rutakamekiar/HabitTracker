using System.Globalization;
using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Domain;
using HabitTracker.Domain.Models;
using Microsoft.Extensions.Localization;
using Telegram.Bot;

namespace HabitTracker.Api.CommandActions;

/// <summary>
/// /stats shows one user's counts and /top shows everyone's: for the current month, or for a year, such as "/top 2026".
/// </summary>
public class StatisticsCommand : ICommand
{
    private const int MinYear = 2000;
    private const int MaxYear = 2100;

    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IRecordService _recordService;
    private readonly IStringLocalizer<Messages> _localizer;

    public StatisticsCommand(HabitTrackerTelegramClientWrapper wrapper, IRecordService recordService, IStringLocalizer<Messages> localizer)
    {
        _telegramBotClient = wrapper.TelegramBotClient;
        _recordService = recordService;
        _localizer = localizer;
    }

    public bool MatchesCommand(string message)
    {
        return CommandText.Split(message).FirstOrDefault() is Commands.Stats or Commands.Top;
    }

    public async Task ExecuteAsync(HookMessage message)
    {
        var words = CommandText.Split(message.GetText());
        // In groups the command can be "/top@BotName"
        var command = words[0].Split('@')[0];
        await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                                                      text: await GetTextAsync(message, command, words.ElementAtOrDefault(1)),
                                                      replyToMessageId: message.Id);
    }

    private async Task<string> GetTextAsync(HookMessage message, string command, string? yearText)
    {
        string periodName;
        (DateTime StartUtc, DateTime EndUtc) period;
        if (yearText == null)
        {
            var now = KyivTime.FromUtc(message.GetDate());
            var month = now.ToString("MMMM yyyy", CultureInfo.CurrentUICulture);
            periodName = char.ToUpper(month[0], CultureInfo.CurrentUICulture) + month[1..];
            period = KyivTime.GetMonthPeriod(now.Year, now.Month);
        }
        else if (int.TryParse(yearText, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is >= MinYear and <= MaxYear)
        {
            periodName = year.ToString(CultureInfo.InvariantCulture);
            period = KyivTime.GetYearPeriod(year);
        }
        else
        {
            return _localizer["StatisticsYearInvalid", command];
        }

        var chatId = message.Chat!.Id.ToString();
        if (command == Commands.Top)
        {
            var everyone = await _recordService.GetStatisticsByChatIdAsync(chatId, period.StartUtc, period.EndUtc);
            return LeaderboardText.Create(periodName, everyone, _localizer["StatisticsEmpty"]);
        }

        // A reply asks about the author of that message. The bot has no counts, so a reply to it asks about the sender.
        var user = message.ReplyToMessage?.From is { IsBot: false } author ? author : message.From!;
        var results = await _recordService.GetStatisticsByChatIdAsync(chatId, period.StartUtc, period.EndUtc, user.Id.ToString());
        var lines = results.OrderByDescending(x => x.Count).Select(x => $"{x.CategoryIcon} {x.Count}").ToArray();
        return $"📊 {user.GetUsername()}, {periodName}\n\n{(lines.Length == 0 ? _localizer["StatisticsEmpty"] : string.Join('\n', lines))}";
    }
}

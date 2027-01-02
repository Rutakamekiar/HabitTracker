using System.Globalization;
using HabitTracker.Api.CommandActions;
using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Domain;
using HabitTracker.Domain.Models;
using HabitTracker.Infrastructure.Entities;
using HabitTracker.Infrastructure.UnitOfWork;
using Microsoft.Extensions.Localization;
using Telegram.Bot;
using Telegram.Bot.Exceptions;

namespace HabitTracker.Api.Background;

/// <summary>
/// Posts last month's leaders to every chat on the first day of the month. If the bot is not running at that time,
/// it posts them when it starts.
/// </summary>
public class MonthlySummary : BackgroundService
{
    public const int PostHour = 10;
    private const int Places = 3;
    private static readonly string[] Medals = ["🥇", "🥈", "🥉"];
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MonthlySummary> _logger;

    public MonthlySummary(IServiceScopeFactory scopeFactory, HabitTrackerTelegramClientWrapper wrapper, IStringLocalizer<Messages> localizer, TimeProvider timeProvider, ILogger<MonthlySummary> logger)
    {
        _scopeFactory = scopeFactory;
        _telegramBotClient = wrapper.TelegramBotClient;
        _localizer = localizer;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // There is no request here to take the language from
        CultureInfo.CurrentUICulture = new CultureInfo(Cultures.Default);

        while (!stoppingToken.IsCancellationRequested)
        {
            // The database is read only when a summary is due, so that it can sleep for the rest of the month
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var kyivNow = KyivTime.FromUtc(now);
            var thisMonth = new DateTime(kyivNow.Year, kyivNow.Month, 1);
            var postTime = KyivTime.ToUtc(thisMonth.AddHours(PostHour));
            if (now >= postTime)
            {
                postTime = await TryPostAsync(thisMonth.AddMonths(-1), stoppingToken)
                    ? KyivTime.ToUtc(thisMonth.AddMonths(1).AddHours(PostHour))
                    : now + RetryDelay;
            }

            await Task.Delay(postTime - now, _timeProvider, stoppingToken);
        }
    }

    /// <summary>Returns false if some chats did not get their summary and it is worth trying again.</summary>
    private async Task<bool> TryPostAsync(DateTime month, CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var (startUtc, endUtc) = KyivTime.GetMonthPeriod(month.Year, month.Month);
            var chatIds = await scope.ServiceProvider.GetRequiredService<IRecordService>().GetChatIdsAsync(startUtc, endUtc);
            var succeeded = true;
            foreach (var chatId in chatIds)
            {
                stoppingToken.ThrowIfCancellationRequested();
                succeeded &= await TryPostToChatAsync(chatId, month);
            }

            return succeeded;
        }
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            _logger.LogError(e, "Cannot post monthly summaries");
            return false;
        }
    }

    private async Task<bool> TryPostToChatAsync(string chatId, DateTime month)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var monthNumber = month.Year * 100 + month.Month;
            var summary = await unitOfWork.MonthlySummaries.GetByIdAsync(chatId);
            if (summary?.Month >= monthNumber)
            {
                return true;
            }

            var recordService = scope.ServiceProvider.GetRequiredService<IRecordService>();
            var results = await GetStatisticsAsync(recordService, chatId, month);
            var previousResults = await GetStatisticsAsync(recordService, chatId, month.AddMonths(-1));
            try
            {
                await _telegramBotClient.SendTextMessageAsync(long.Parse(chatId, CultureInfo.InvariantCulture), CreateText(month, results, previousResults));
            }
            catch (ApiRequestException e) when (e.ErrorCode is 400 or 403)
            {
                // Telegram refuses for good, for example because the bot was removed from the chat
                _logger.LogWarning("Chat {ChatId} gets no monthly summary: {Reason}", chatId, e.Message);
            }

            if (summary == null)
            {
                await unitOfWork.MonthlySummaries.AddAsync(new MonthlySummaryEntity { ChatId = chatId, Month = monthNumber });
            }
            else
            {
                summary.Month = monthNumber;
            }

            await unitOfWork.CompleteAsync();
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Cannot post the monthly summary to chat {ChatId}", chatId);
            return false;
        }
    }

    private static Task<List<StatisticResult>> GetStatisticsAsync(IRecordService recordService, string chatId, DateTime month)
    {
        var (startUtc, endUtc) = KyivTime.GetMonthPeriod(month.Year, month.Month);
        return recordService.GetStatisticsByChatIdAsync(chatId, startUtc, endUtc);
    }

    private string CreateText(DateTime month, List<StatisticResult> results, List<StatisticResult> previousResults)
    {
        List<string> blocks = [_localizer["MonthlySummaryTitle", MonthName.Get(month.Year, month.Month)]];
        blocks.AddRange(results.GroupBy(x => x.CategoryIcon)
                               .OrderByDescending(category => category.Sum(x => x.Count))
                               .Select(category => $"{category.Key}\n{string.Join('\n', GetLeaders(category.ToArray()))}"));

        // Without the month before, every count would look like growth
        if (previousResults.Count > 0)
        {
            var best = results.Select(x => (Result: x, Growth: x.Count - GetCount(previousResults, x)))
                              .OrderByDescending(x => x.Growth)
                              .ThenByDescending(x => x.Result.Count)
                              .First();
            if (best.Growth > 0)
            {
                blocks.Add(_localizer["MonthlySummaryGrowth", best.Result.Username, best.Result.CategoryIcon, best.Growth]);
            }
        }

        return string.Join("\n\n", blocks);
    }

    // Users with the same count share a place
    private static IEnumerable<string> GetLeaders(StatisticResult[] category) =>
        category.OrderByDescending(x => x.Count)
                .Select(x => (Result: x, Place: category.Count(other => other.Count > x.Count)))
                .Where(x => x.Place < Places)
                .Select(x => $"{Medals[x.Place]} {x.Result.Username}: {x.Result.Count}");

    private static int GetCount(List<StatisticResult> results, StatisticResult sample) =>
        results.FirstOrDefault(x => x.UserId == sample.UserId && x.CategoryIcon == sample.CategoryIcon)?.Count ?? 0;
}

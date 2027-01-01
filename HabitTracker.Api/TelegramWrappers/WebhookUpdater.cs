using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace HabitTracker.Api.TelegramWrappers;

/// <summary>
/// Makes Telegram send button clicks to the existing webhook. A webhook registered only for messages drops them silently.
/// </summary>
public class WebhookUpdater : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WebhookUpdater> _logger;

    public WebhookUpdater(IServiceScopeFactory scopeFactory, ILogger<WebhookUpdater> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var client = scope.ServiceProvider.GetRequiredService<HabitTrackerTelegramClientWrapper>().TelegramBotClient;

            var webhook = await client.GetWebhookInfoAsync(stoppingToken);
            var allowed = webhook.AllowedUpdates ?? [];
            // An empty list is Telegram's default, which includes button clicks
            if (string.IsNullOrEmpty(webhook.Url) || allowed.Length == 0 || allowed.Contains(UpdateType.CallbackQuery))
            {
                return;
            }

            if (webhook.HasCustomCertificate)
            {
                _logger.LogWarning("The webhook does not receive button clicks. Register it again with its certificate and callback_query.");
                return;
            }

            await client.SetWebhookAsync(webhook.Url,
                                         maxConnections: webhook.MaxConnections,
                                         allowedUpdates: allowed.Where(x => x != UpdateType.Unknown).Append(UpdateType.CallbackQuery),
                                         cancellationToken: stoppingToken);
            _logger.LogInformation("The webhook now receives button clicks");
        }
        catch (Exception e)
        {
            // Messages still arrive without this, so a failure here must not stop the bot
            _logger.LogError($"Cannot update the webhook: {e.Message}");
        }
    }
}

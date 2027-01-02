using System.Globalization;
using System.Threading.Channels;
using HabitTracker.Api.CommandActions;
using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Domain.Models;
using Microsoft.Extensions.Localization;
using Telegram.Bot;

namespace HabitTracker.Api.Background;

/// <summary>
/// Processes chat messages one by one, so the webhook can answer Telegram at once even when many arrive together.
/// The queue lives in memory. On shutdown the remaining messages are processed first.
/// </summary>
public class MessageQueue : BackgroundService
{
    private readonly Channel<HookMessage> _channel = Channel.CreateUnbounded<HookMessage>();
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly ILogger<MessageQueue> _logger;

    public MessageQueue(IServiceScopeFactory scopeFactory, HabitTrackerTelegramClientWrapper wrapper, IStringLocalizer<Messages> localizer, ILogger<MessageQueue> logger)
    {
        _scopeFactory = scopeFactory;
        _telegramBotClient = wrapper.TelegramBotClient;
        _localizer = localizer;
        _logger = logger;
    }

    /// <returns>False when the app is shutting down.</returns>
    public bool TryAdd(HookMessage message) => _channel.Writer.TryWrite(message);

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        _channel.Writer.TryComplete();
        return base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // There is no request here to take the language from
        CultureInfo.CurrentUICulture = new CultureInfo(Cultures.Default);

        // The token is not used on purpose: the loop ends when the completed channel is empty
        await foreach (var message in _channel.Reader.ReadAllAsync(CancellationToken.None))
        {
            await ProcessAsync(message);
        }
    }

    private async Task ProcessAsync(HookMessage message)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<CommandProcessor>().ProcessCommandAsync(message);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Cannot process message {MessageId} in chat {ChatId}", message.Id, message.Chat?.Id);
            try
            {
                await _telegramBotClient.SendTextMessageAsync(chatId: message.Chat!.Id,
                    text: _localizer["UnhandledException"],
                    replyToMessageId: message.Id);
            }
            catch (Exception e2)
            {
                _logger.LogCritical(e2, "Cannot report the error to chat {ChatId}", message.Chat?.Id);
            }
        }
    }
}

using System.Globalization;
using System.Threading.Channels;
using HabitTracker.Api.CommandActions;
using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Domain.Models;
using HabitTracker.Infrastructure.UnitOfWork;
using Microsoft.Extensions.Localization;
using Newtonsoft.Json;
using Telegram.Bot;

namespace HabitTracker.Api.Background;

/// <summary>
/// Processes chat messages one by one, so the webhook can answer Telegram at once even when many arrive together.
/// The queue lives in memory. On shutdown the remaining messages are processed first. Commands and category emojis are
/// also saved in the database until they are processed, and the ones that a crash left there go first after a restart.
/// </summary>
public class MessageQueue : BackgroundService
{
    private const int MaxAttempts = 3;

    private readonly Channel<QueuedMessage> _channel = Channel.CreateUnbounded<QueuedMessage>();
    private readonly SemaphoreSlim _addLock = new(1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly ILogger<MessageQueue> _logger;
    private volatile bool _isStopping;

    public MessageQueue(IServiceScopeFactory scopeFactory, HabitTrackerTelegramClientWrapper wrapper, IStringLocalizer<Messages> localizer, ILogger<MessageQueue> logger)
    {
        _scopeFactory = scopeFactory;
        _telegramBotClient = wrapper.TelegramBotClient;
        _localizer = localizer;
        _logger = logger;
    }

    /// <returns>False when the app is shutting down.</returns>
    public async Task<bool> TryAddAsync(HookMessage message)
    {
        // One by one, so that saving does not change the order of messages that arrive together
        await _addLock.WaitAsync();
        try
        {
            if (_isStopping)
            {
                return false;
            }

            using var scope = _scopeFactory.CreateScope();
            var content = await scope.ServiceProvider.GetRequiredService<CommandProcessor>().GetContentToSaveAsync(message);
            if (content != null)
            {
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().PendingMessages
                           .SaveAsync(message.Chat!.Id, message.Id, JsonConvert.SerializeObject(content));
            }

            // A repeated update is added too: when its turn comes, the saved message is already gone
            return _channel.Writer.TryWrite(new QueuedMessage(message.Chat!.Id, message.Id, message, IsSaved: content != null));
        }
        finally
        {
            _addLock.Release();
        }
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        // The webhook is not open yet, so these messages come before the new ones
        using (var scope = _scopeFactory.CreateScope())
        {
            foreach (var (chatId, messageId) in await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().PendingMessages.GetKeysAsync())
            {
                _channel.Writer.TryWrite(new QueuedMessage(chatId, messageId, Message: null, IsSaved: true));
            }
        }

        await base.StartAsync(cancellationToken);
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        _isStopping = true;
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

    private async Task ProcessAsync(QueuedMessage queued)
    {
        if (!queued.IsSaved)
        {
            await ProcessAsync(queued, queued.Message!);
            return;
        }

        try
        {
            // This scope holds the lock that keeps another instance of the app away from the message
            using var scope = _scopeFactory.CreateScope();
            var pendingMessages = scope.ServiceProvider.GetRequiredService<IUnitOfWork>().PendingMessages;
            var pending = await pendingMessages.TakeAsync(queued.ChatId, queued.MessageId);
            if (pending == null)
            {
                return;
            }

            if (pending.Attempts > MaxAttempts)
            {
                _logger.LogError("Gave up message {MessageId} in chat {ChatId}: the app stopped {MaxAttempts} times while processing it",
                                 queued.MessageId, queued.ChatId, MaxAttempts);
            }
            else
            {
                await ProcessAsync(queued, queued.Message ?? JsonConvert.DeserializeObject<HookMessage>(pending.Content)!);
            }

            await pendingMessages.DeleteTakenAsync(pending);
        }
        catch (Exception e)
        {
            // The message stays in the database until the next start
            _logger.LogError(e, "Cannot take or delete saved message {MessageId} in chat {ChatId}", queued.MessageId, queued.ChatId);
        }
    }

    private async Task ProcessAsync(QueuedMessage queued, HookMessage message)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<CommandProcessor>().ProcessCommandAsync(message);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Cannot process message {MessageId} in chat {ChatId}", queued.MessageId, queued.ChatId);
            try
            {
                await _telegramBotClient.SendTextMessageAsync(chatId: queued.ChatId,
                    text: _localizer["UnhandledException"],
                    replyToMessageId: queued.MessageId);
            }
            catch (Exception e2)
            {
                _logger.LogCritical(e2, "Cannot report the error to chat {ChatId}", queued.ChatId);
            }
        }
    }

    /// <param name="Message">Null for a message from before the restart: its content is in the database.</param>
    private sealed record QueuedMessage(long ChatId, int MessageId, HookMessage? Message, bool IsSaved);
}

using HabitTracker.Api.Background;
using HabitTracker.Api.CommandActions;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Domain.Models;
using Microsoft.AspNetCore.Mvc;
using Telegram.Bot;

namespace HabitTracker.Api.Controllers;

[ApiController]
[Route("[controller]")]
public class BotController : ControllerBase
{
    public const string ChatId = "-686408418";
    private const string TestChatId = "-1002023415544";

    // Telegram rejects longer messages
    private const int MaxMessageLength = 4096;

    private readonly MessageQueue _messageQueue;
    private readonly CountButtons _countButtons;
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly ILogger<BotController> _logger;

    public BotController(MessageQueue messageQueue, CountButtons countButtons, HabitTrackerTelegramClientWrapper habitTrackerTelegramClientWrapper, ILogger<BotController> logger)
    {
        _messageQueue = messageQueue;
        _countButtons = countButtons;
        _telegramBotClient = habitTrackerTelegramClientWrapper.TelegramBotClient;
        _logger = logger;
    }

    [HttpPost("webHook")]
    public async Task<IActionResult> HookUpdate(HookUpdate update)
    {
        if (update.CallbackQuery != null)
        {
            await HandleClickAsync(update.CallbackQuery);
            return Ok();
        }

        if (string.IsNullOrEmpty(update.Message.GetText()) || update.Message.From == null || update.Message.Chat == null)
        {
            return Ok();
        }
        
        // Telegram repeats the update later if the message cannot be saved or the app is shutting down
        try
        {
            return await _messageQueue.TryAddAsync(update.Message) ? Ok() : StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Cannot save message {MessageId} in chat {ChatId}", update.Message.Id, update.Message.Chat.Id);
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
    
    private async Task HandleClickAsync(HookCallbackQuery click)
    {
        try
        {
            await _countButtons.HandleClickAsync(click);
        }
        catch (Exception e)
        {
            // Telegram resends an update that fails, so the error must not leave the webhook
            _logger.LogError(e, "Cannot handle a button click in chat {ChatId}", click.Message?.Chat?.Id);
        }
    }

    [HttpGet("SendMessage")]
    public async Task<IActionResult> SendShortMessage(string message)
    {
        await _telegramBotClient.SendTextMessageAsync(ChatId,
            text: message);
        return Ok();
    }

    /// <summary>Sends the request body as it is. Unlike the GET version, it has room for a long text with line breaks.</summary>
    /// <param name="message">The text to send.</param>
    /// <param name="test">Sends to the test chat instead of the main one.</param>
    [HttpPost("SendMessage")]
    [Consumes("text/plain")]
    public async Task<IActionResult> SendMessage([FromBody] string message, [FromQuery] bool test = false)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
        {
            return BadRequest($"The message must have 1 to {MaxMessageLength} characters, but it has {message.Length}.");
        }

        await _telegramBotClient.SendTextMessageAsync(test ? TestChatId : ChatId, text: message);
        return Ok();
    }

    [HttpGet]
    [HttpHead]
    public IActionResult Get()
    {
        return Ok();
    }
}
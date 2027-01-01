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
        
        // Telegram repeats the update later if the app is shutting down
        return _messageQueue.TryAdd(update.Message) ? Ok() : StatusCode(StatusCodes.Status503ServiceUnavailable);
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
            _logger.LogError($"Cannot handle a button click: {e.Message}");
        }
    }

    [HttpGet("SendMessage")]
    public async Task<IActionResult> GetHistory(string message)
    {
        await _telegramBotClient.SendTextMessageAsync(ChatId,
            text: message);
        return Ok();
    }

    
    [HttpGet]
    [HttpHead]
    public IActionResult Get()
    {
        return Ok();
    }
}
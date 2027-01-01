using System.Globalization;
using HabitTracker.Api.Constants;
using HabitTracker.Api.Resources;
using HabitTracker.Api.TelegramWrappers;
using Microsoft.Extensions.Localization;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace HabitTracker.Api.CommandActions;

/// <summary>Publishes the commands that Telegram shows in the chat's "/" menu.</summary>
public class CommandMenuRegistrar : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly ILogger<CommandMenuRegistrar> _logger;

    public CommandMenuRegistrar(IServiceScopeFactory scopeFactory, IStringLocalizer<Messages> localizer, ILogger<CommandMenuRegistrar> logger)
    {
        _scopeFactory = scopeFactory;
        _localizer = localizer;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // There is no request here to take the language from
            CultureInfo.CurrentUICulture = new CultureInfo(Cultures.Default);

            using var scope = _scopeFactory.CreateScope();
            var client = scope.ServiceProvider.GetRequiredService<HabitTrackerTelegramClientWrapper>().TelegramBotClient;
            await client.SetMyCommandsAsync(
            [
                CreateCommand(Commands.Start, "StartDescription"),
                CreateCommand(Commands.Help, "HelpDescription"),
                CreateCommand(Commands.Rules, "RulesDescription"),
                CreateCommand(Commands.Stats, "StatsDescription"),
                CreateCommand(Commands.Top, "TopDescription"),
                CreateCommand(Commands.AddCategory, "AddCategoryDescription"),
                CreateCommand(Commands.DeleteCategory, "DeleteCategoryDescription"),
                CreateCommand(Commands.Cancel, "CancelDescription"),
                CreateCommand(Commands.Redo, "RedoDescription"),
            ], cancellationToken: stoppingToken);
        }
        catch (Exception e)
        {
            // The bot works without the menu, so a failure here must not stop it
            _logger.LogError($"Cannot register the command menu: {e.Message}");
        }
    }

    private BotCommand CreateCommand(string command, string descriptionKey) => new()
    {
        Command = command.TrimStart('/'),
        Description = _localizer[descriptionKey],
    };
}

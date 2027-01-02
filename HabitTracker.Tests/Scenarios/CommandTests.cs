using HabitTracker.Tests.Infrastructure;

namespace HabitTracker.Tests.Scenarios;

public class CommandTests(PostgresFixture postgres) : BotTest(postgres)
{
    [Fact]
    public async Task Start_shows_the_keyboard_five_per_row()
    {
        string[] icons = ["⚽", "🍺", "🏀", "🎳", "🎯", "🎲"];
        await StartAsync(icons);
        await Bot.SendAsync(Bob, "/add_category 🚲", chatId: OtherChat);

        await Bot.SendAsync(Alice, "/start");

        var message = Bot.Telegram.Messages(Chat)[^1];
        Assert.Equal("Шо ти", message.Text);
        Assert.Equal([5, 1], message.Keyboard!.Select(x => x.Length));
        Assert.Equal(icons.Order(StringComparer.Ordinal), message.Keyboard!.SelectMany(x => x).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Start_without_categories_removes_the_keyboard()
    {
        await StartAsync();

        await Bot.SendAsync(Alice, "/start");

        Assert.Equal(true, (bool?)Bot.Telegram.Messages(Chat).Single().Markup!["remove_keyboard"]);
    }

    [Fact]
    public async Task Help_lists_every_command_of_the_menu()
    {
        await StartAsync();

        await Bot.SendAsync(Alice, "/help");

        var help = Bot.Telegram.Messages(Chat).Single().Text;
        await Wait.UntilAsync(() => Bot.Telegram.Requests("setMyCommands").Length == 1, () => "No command menu.");
        var commands = Bot.Telegram.Requests("setMyCommands").Single().Body["commands"]!.Select(x => $"/{(string?)x["command"]}").ToArray();
        string[] expected = ["/start", "/help", "/rules", "/stats", "/top", "/add_category", "/delete_category", "/cancel", "/redo"];
        Assert.Equal(expected, commands);
        Assert.All(commands, x => Assert.Contains($"\n{x} ", help));
        Assert.DoesNotContain('{', help);
    }

    [Fact]
    public async Task Rules_are_shown()
    {
        await StartAsync();

        await Bot.SendAsync(Alice, "/rules");

        Assert.Contains("1 правило клубу", Bot.Telegram.Messages(Chat).Single().Text);
    }

    [Theory]
    [InlineData("/start@HabitTestBot", "Шо ти")]
    [InlineData("/start@habittestbot", "Шо ти")]
    [InlineData("/cancel@HabitTestBot", "Потрібно вибрати повідомлення, яке хочеш відмінити")]
    [InlineData("/add_category@HabitTestBot ⚽", "Категорію '⚽' було додано")]
    [InlineData("/top@HabitTestBot", "🏆 Червень 2026\n\nПоки що немає записів")]
    [InlineData("/stats@HabitTestBot 2025", "📊 alice, 2025\n\nПоки що немає записів")]
    public async Task Mention_of_this_bot_is_removed(string text, string answer)
    {
        await StartAsync();

        await Bot.SendAsync(Alice, text);

        Assert.Equal(answer, Bot.Telegram.Messages(Chat).Single().Text);
    }

    [Theory]
    [InlineData("/start@AnotherBot")]
    [InlineData("/add_category@AnotherBot ⚽")]
    [InlineData("/top@AnotherBot")]
    [InlineData("/redo@AnotherBot")]
    public async Task Command_for_another_bot_is_ignored(string text)
    {
        await StartAsync();

        await Bot.SendAsync(Alice, text);

        Assert.Empty(Bot.Telegram.Messages(Chat));
        Assert.Equal(0L, await Bot.QueryAsync<long>("""SELECT count(*) FROM "Categories" """));
    }
}

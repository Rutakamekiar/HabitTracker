using HabitTracker.Tests.Infrastructure;

namespace HabitTracker.Tests.Scenarios;

public class CategoryTests(PostgresFixture postgres) : BotTest(postgres)
{
    private const string FullIcon = "\U0001F468\u200D\U0001F4BB";
    private const string BrokenIcon = "\U0001F468\U0001F4BB";

    [Fact]
    public async Task Category_is_added_as_it_was_sent()
    {
        await StartAsync("⚽");

        var message = await Bot.SendAsync(Alice, $"/add_category {FullIcon}");

        Assert.Equal($"Категорію '{FullIcon}' було додано", Bot.Reply(message).Text);
        AssertKeyboard(message, "⚽", FullIcon);
    }

    [Fact]
    public async Task Existing_category_is_not_added_again()
    {
        await StartAsync(FullIcon);

        var message = await Bot.SendAsync(Bob, $"/add_category {BrokenIcon}");

        Assert.Equal("Категорія вже існує", Bot.Reply(message).Text);
        Assert.Equal(1L, await CountCategoriesAsync());
    }

    [Fact]
    public async Task Category_that_falls_apart_is_replaced_with_the_full_one()
    {
        await StartAsync(BrokenIcon);
        await Bot.SendAsync(Alice, BrokenIcon);
        await Bot.AssertLeaderboardAsync($"🏆 2026\n\n{BrokenIcon}\nalice: 1");

        var message = await Bot.SendAsync(Bob, $"/add_category {FullIcon}");

        Assert.Equal($"Емодзі категорії '{FullIcon}' оновлено", Bot.Reply(message).Text);
        AssertKeyboard(message, FullIcon);
        await Bot.AssertLeaderboardAsync($"🏆 2026\n\n{FullIcon}\nalice: 1");
    }

    [Theory]
    [InlineData("/add_category")]
    [InlineData("/delete_category")]
    public async Task Command_without_an_emoji_explains_itself(string command)
    {
        await StartAsync();

        var message = await Bot.SendAsync(Alice, command);

        Assert.Equal($"Додай емодзі після команди, наприклад: {command} 🍺", Bot.Reply(message).Text);
    }

    [Fact]
    public async Task Unknown_category_cannot_be_deleted()
    {
        await StartAsync("⚽");

        var message = await Bot.SendAsync(Alice, "/delete_category 🍺");

        Assert.Equal("Категорії '🍺' немає", Bot.Reply(message).Text);
    }

    [Fact]
    public async Task Only_the_owner_deletes_a_category()
    {
        await StartAsync("⚽");

        var message = await Bot.SendAsync(Bob, "/delete_category ⚽");

        Assert.Equal("Категорію '⚽' може видалити тільки той, хто її додав", Bot.Reply(message).Text);
        Assert.Equal(1, await Bot.CountRecordsAsync(await Bot.SendAsync(Bob, "⚽")));
    }

    [Fact]
    public async Task Deleted_category_is_hidden_and_comes_back_with_its_records()
    {
        await StartAsync("⚽", "🍺");
        var counted = await Bot.SendAsync(Alice, "⚽ 2");
        await Bot.SendAsync(Alice, "🍺");

        var deletion = await Bot.SendAsync(Alice, "/delete_category ⚽");
        Assert.Equal("Категорію '⚽' видалено. Записи збережено: /add_category ⚽ поверне її", Bot.Reply(deletion).Text);
        AssertKeyboard(deletion, "🍺");
        Assert.Equal(2, await Bot.CountRecordsAsync(counted));
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n🍺\nalice: 1");
        Assert.Empty(Bot.Replies(await Bot.SendAsync(Alice, "⚽")));

        var restoration = await Bot.SendAsync(Bob, "/add_category ⚽");
        Assert.Equal("Категорію '⚽' повернуто разом із записами", Bot.Reply(restoration).Text);
        AssertKeyboard(restoration, "⚽", "🍺");
        await Bot.SendAsync(Alice, "/delete_category 🍺");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nalice: 2");

        // The restored category still belongs to Alice
        Assert.Contains("може видалити тільки той", Bot.Reply(await Bot.SendAsync(Bob, "/delete_category ⚽")).Text);
    }

    [Fact]
    public async Task Deleting_the_last_category_removes_the_keyboard()
    {
        await StartAsync("⚽");

        var message = await Bot.SendAsync(Alice, "/delete_category ⚽");

        Assert.Equal(true, (bool?)Bot.Reply(message).Markup!["remove_keyboard"]);
    }

    private void AssertKeyboard(UserMessage message, params string[] icons) =>
        Assert.Equal(icons.Order(StringComparer.Ordinal), Bot.Reply(message).Keyboard!.SelectMany(x => x).Order(StringComparer.Ordinal));

    private Task<long> CountCategoriesAsync() => Bot.QueryAsync<long>("""SELECT count(*) FROM "Categories" """);
}

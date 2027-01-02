using System.Net;
using HabitTracker.Tests.Infrastructure;
using Newtonsoft.Json.Linq;

namespace HabitTracker.Tests.Scenarios;

public class CountingTests(PostgresFixture postgres) : BotTest(postgres)
{
    [Fact]
    public async Task Emoji_is_counted_once()
    {
        await StartAsync("⚽");

        var message = await Bot.SendAsync(Alice, "⚽");

        Assert.Equal("Зараховано!", Bot.Reply(message).Text);
        Assert.Equal(1, await Bot.CountRecordsAsync(message));
    }

    [Theory]
    [InlineData("⚽ 5", 5)]
    [InlineData("⚽5", 5)]
    [InlineData("⚽ 20", 20)]
    public async Task Emoji_with_a_number_is_counted_several_times(string text, int count)
    {
        await StartAsync("⚽");

        var message = await Bot.SendAsync(Alice, text);

        Assert.Equal($"Зараховано ×{count}!", Bot.Reply(message).Text);
        Assert.Equal(count, await Bot.CountRecordsAsync(message));
    }

    [Theory]
    [InlineData("⚽ 0")]
    [InlineData("⚽ 21")]
    [InlineData("⚽ 99999999999999999999")]
    public async Task Number_out_of_range_is_refused(string text)
    {
        await StartAsync("⚽");

        var message = await Bot.SendAsync(Alice, text);

        Assert.Equal("За раз можна зарахувати від 1 до 20", Bot.Reply(message).Text);
        Assert.Equal(0, await Bot.CountRecordsAsync());
    }

    [Fact]
    public async Task Repeated_update_is_counted_once()
    {
        await StartAsync("⚽");

        var message = await Bot.SendAsync(Alice, "⚽ 3");
        await Bot.SendAsync(message);

        Assert.Single(Bot.Replies(message));
        Assert.Equal(3, await Bot.CountRecordsAsync(message));
    }

    [Theory]
    [InlineData("\u2764\uFE0F", "\u2764")]
    [InlineData("\u2764", "\u2764\uFE0F")]
    [InlineData("\U0001F468\u200D\U0001F4BB", "\U0001F468\U0001F4BB")]
    [InlineData("\U0001F468\U0001F4BB", "\U0001F468\u200D\U0001F4BB")]
    [InlineData("\U0001F3CB\uFE0F\u200D\u2642\uFE0F", "\U0001F3CB\u200D\u2642")]
    public async Task Invisible_characters_do_not_matter(string category, string sent)
    {
        await StartAsync(category);

        var single = await Bot.SendAsync(Alice, sent);
        var several = await Bot.SendAsync(Alice, $"{sent} 2");

        Assert.Equal(1, await Bot.CountRecordsAsync(single));
        Assert.Equal(2, await Bot.CountRecordsAsync(several));
        await Bot.AssertLeaderboardAsync($"🏆 2026\n\n{category}\nalice: 3");
    }

    [Fact]
    public async Task Sticker_is_counted_by_its_emoji()
    {
        await StartAsync("⚽");

        var message = Bot.CreateMessage(Alice, new JObject { ["sticker"] = new JObject { ["file_id"] = "x", ["emoji"] = "⚽" } });
        await Bot.SendAsync(message);

        Assert.Equal("Зараховано!", Bot.Reply(message).Text);
        Assert.Equal(1, await Bot.CountRecordsAsync(message));
    }

    [Fact]
    public async Task Dice_is_counted_by_its_emoji()
    {
        await StartAsync("⚽");

        var message = Bot.CreateMessage(Alice, new JObject { ["dice"] = new JObject { ["emoji"] = "⚽", ["value"] = 4 } });
        await Bot.SendAsync(message);

        Assert.Equal("Зараховано!", Bot.Reply(message).Text);
        Assert.Equal(1, await Bot.CountRecordsAsync(message));
    }

    [Theory]
    [InlineData("Всім привіт")]
    [InlineData("🍺")]
    [InlineData("🍺 2")]
    [InlineData("⚽ сьогодні")]
    [InlineData("⚽⚽")]
    public async Task Other_text_is_ignored_but_its_author_is_saved(string text)
    {
        await StartAsync("⚽");
        var messagesBefore = Bot.Telegram.Messages(Chat).Length;

        await Bot.SendAsync(Bob, text);

        Assert.Equal(messagesBefore, Bot.Telegram.Messages(Chat).Length);
        Assert.Equal(0, await Bot.CountRecordsAsync());
        Assert.Equal("bob", await Bot.QueryAsync<string>($"""SELECT "Username" FROM "TelegramUsers" WHERE "Id" = '{Bob.Id}'"""));
    }

    [Fact]
    public async Task Update_without_text_is_accepted_and_ignored()
    {
        await StartAsync("⚽");
        var messagesBefore = Bot.Telegram.Messages(Chat).Length;

        var photo = Bot.CreateMessage(Alice, new JObject { ["photo"] = new JArray() });

        Assert.Equal(HttpStatusCode.OK, await Bot.PostAsync(photo));
        await Bot.WaitForQueueAsync();
        Assert.Equal(messagesBefore, Bot.Telegram.Messages(Chat).Length);
    }

    [Fact]
    public async Task Category_of_another_chat_is_not_counted()
    {
        await StartAsync("⚽");

        var message = await Bot.SendAsync(Alice, "⚽", chatId: OtherChat);

        Assert.Empty(Bot.Telegram.Messages(OtherChat));
        Assert.Equal(0, await Bot.CountRecordsAsync(message));
    }

    [Fact]
    public async Task User_without_a_username_is_shown_by_id_until_there_is_one()
    {
        await StartAsync("⚽");

        await Bot.SendAsync(new TestUser(77, null), "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\n77: 1");

        await Bot.SendAsync(new TestUser(77, "eve"), "⚽");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\neve: 2");
    }
}

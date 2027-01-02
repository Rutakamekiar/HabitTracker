using System.Net;
using System.Text;
using HabitTracker.Tests.Infrastructure;
using Newtonsoft.Json.Linq;

namespace HabitTracker.Tests.Scenarios;

public class StartupAndEndpointTests(PostgresFixture postgres) : BotTest(postgres)
{
    private const long MainChat = -686408418;
    private const long TestChat = -1002023415544;
    private const long NotificationsChat = -1002852432502;

    [Fact]
    public async Task Webhook_without_button_clicks_gets_them_at_startup()
    {
        Bot.Telegram.WebhookInfo["allowed_updates"] = new JArray("message");
        Bot.Telegram.WebhookInfo["max_connections"] = 40;

        await StartAsync();

        await Wait.UntilAsync(() => Bot.Telegram.Requests("setWebhook").Length == 1, () => "The webhook was not updated.");
        var body = Bot.Telegram.Requests("setWebhook").Single().Body;
        Assert.Equal("https://bot.test/Bot/webHook", (string?)body["url"]);
        Assert.Equal(40, (int?)body["max_connections"]);
        Assert.Equal(["message", "callback_query"], body["allowed_updates"]!.Select(x => (string?)x));
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    public async Task Health_check_answers(string method)
    {
        await StartAsync();

        using var response = await Bot.Client.SendAsync(new HttpRequestMessage(new HttpMethod(method), "/Bot"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Short_message_goes_to_the_main_chat()
    {
        await StartAsync();

        using var response = await Bot.Client.GetAsync("/Bot/SendMessage?message=hello", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("hello", Assert.Single(Bot.Telegram.Messages(MainChat)).Text);
    }

    [Theory]
    [InlineData("/Bot/SendMessage", MainChat)]
    [InlineData("/Bot/SendMessage?test=true", TestChat)]
    public async Task Long_message_is_sent_as_it_is(string url, long chatId)
    {
        await StartAsync();

        Assert.Equal(HttpStatusCode.OK, await PostTextAsync(url, "перший \"рядок\"\nдругий"));

        Assert.Equal("перший \"рядок\"\nдругий", Assert.Single(Bot.Telegram.Messages(chatId)).Text);
    }

    [Theory]
    [InlineData(1, HttpStatusCode.OK)]
    [InlineData(4096, HttpStatusCode.OK)]
    [InlineData(4097, HttpStatusCode.BadRequest)]
    public async Task Length_of_a_message_is_limited(int length, HttpStatusCode expected)
    {
        await StartAsync();

        Assert.Equal(expected, await PostTextAsync("/Bot/SendMessage", new string('x', length)));
    }

    [Fact]
    public async Task Notification_goes_through_the_second_bot()
    {
        await StartAsync();

        using var content = new StringContent("""{ "message": "hello" }""", Encoding.UTF8, "application/json");
        using var response = await Bot.Client.PostAsync("/api/Notifications", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var request = Assert.Single(Bot.Telegram.Requests("sendMessage"));
        Assert.Equal((FakeTelegram.SecondToken, NotificationsChat, "hello"), (request.Token, request.ChatId, request.Text));
    }

    private async Task<HttpStatusCode> PostTextAsync(string url, string text)
    {
        using var content = new StringContent(text, Encoding.UTF8, "text/plain");
        using var response = await Bot.Client.PostAsync(url, content, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}

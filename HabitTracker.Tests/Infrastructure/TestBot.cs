using System.Net;
using System.Text;
using HabitTracker.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Newtonsoft.Json.Linq;
using Npgsql;

namespace HabitTracker.Tests.Infrastructure;

public sealed record TestUser(long Id, string? Username);

/// <summary>A message of a chat member.</summary>
public sealed record UserMessage(int Id, JObject Json);

/// <summary>Everything a test needs to talk to the bot from outside: as a chat member, as Telegram and as the database.</summary>
public sealed class TestBot : IAsyncDisposable
{
    /// <summary>The bot saves clicks and updates the leaderboard after this time without changes.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);

    private readonly string _connectionString;
    private BotApplication? _application;
    private HttpClient? _client;
    private int _updateId;
    private int _markers;

    private TestBot(string connectionString, DateTimeOffset now)
    {
        _connectionString = connectionString;
        Clock = new TestClock(now);
        Telegram = new FakeTelegram(Clock);
        // EF Core looks for the table of applied migrations before it creates it
        Errors.Expect("FROM \"__EFMigrationsHistory\"");
    }

    public TestClock Clock { get; }

    public FakeTelegram Telegram { get; }

    public ErrorLog Errors { get; } = new();

    public ReadCounter Reads { get; } = new();

    public HttpClient Client => _client ?? throw new InvalidOperationException("The bot is not running.");

    public IServiceProvider Services => _application!.Services;

    public static async Task<TestBot> CreateAsync(PostgresFixture postgres, DateTimeOffset now) => new(await postgres.CreateDatabaseAsync(), now);

    /// <summary>Creates the tables as they were after the given migration. The next start applies the newer ones.</summary>
    public async Task MigrateAsync(string migration)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(_connectionString).Options;
        await using var context = new ApplicationDbContext(options);
        await context.GetService<IMigrator>().MigrateAsync(migration);
    }

    public async Task StartAsync()
    {
        _application = new BotApplication(_connectionString, Telegram, Clock, Errors, Reads);
        _client = _application.CreateClient();
        // The monthly summary looks for a missed month first and then waits for the next one
        await Clock.WaitForAnyTimerAsync();
    }

    public async Task StopAsync()
    {
        if (_application != null)
        {
            var application = _application;
            _application = null;
            await application.StopAsync();
            _client = null;
        }
    }

    /// <summary>
    /// Starts a new instance while the current one still runs, as a deploy does. The messages go to the new one.
    /// </summary>
    /// <returns>The old instance. The test must stop it.</returns>
    public async Task<BotApplication> StartNewInstanceAsync()
    {
        var old = _application!;
        await StartAsync();
        return old;
    }

    /// <summary>
    /// Leaves the database as if the bot was killed while it processed the held message. A test cannot kill the app in
    /// its own process, so it hides the waiting messages from the app, lets it stop and puts the saved messages back.
    /// </summary>
    public async Task CrashAsync(FakeTelegram.Hold hold)
    {
        await hold.Reached;
        await ExecuteAsync("""
                           CREATE TABLE "Crash" AS TABLE "PendingMessages";
                           DELETE FROM "PendingMessages" WHERE "Attempts" = 0;
                           """);
        hold.Release();
        await StopAsync();
        await ExecuteAsync("""
                           INSERT INTO "PendingMessages" TABLE "Crash";
                           DROP TABLE "Crash";
                           """);
    }

    public Task<long> CountPendingAsync() => QueryAsync<long>("""SELECT count(*) FROM "PendingMessages" """);

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        NpgsqlConnection.ClearPool(new NpgsqlConnection(_connectionString));
        Assert.True(Errors.Unexpected.Length == 0, "The bot logged errors:\n" + string.Join("\n\n", Errors.Unexpected));
    }

    /// <summary>Sends a text message and waits until the bot has processed it.</summary>
    public async Task<UserMessage> SendAsync(TestUser user, string text, UserMessage? replyTo = null, DateTimeOffset? at = null, long chatId = BotTest.Chat)
    {
        var message = CreateMessage(user, new JObject { ["text"] = text }, replyTo?.Json, at, chatId);
        await SendAsync(message);
        return message;
    }

    public async Task SendAsync(UserMessage message)
    {
        Assert.Equal(HttpStatusCode.OK, await PostAsync(message));
        await WaitForQueueAsync();
    }

    public UserMessage CreateMessage(TestUser user, JObject content, JObject? replyTo = null, DateTimeOffset? at = null, long chatId = BotTest.Chat)
    {
        var json = new JObject(content)
        {
            ["message_id"] = Telegram.TakeMessageId(),
            ["from"] = ToJson(user),
            ["chat"] = new JObject { ["id"] = chatId, ["type"] = "supergroup", ["title"] = "Test" },
            ["date"] = (at ?? Clock.Now).ToUnixTimeSeconds(),
        };
        if (replyTo != null)
        {
            json["reply_to_message"] = replyTo;
        }

        return new UserMessage((int)json["message_id"]!, json);
    }

    /// <summary>Sends a message and does not wait for the bot to process it.</summary>
    public Task<HttpStatusCode> PostAsync(UserMessage message) => PostUpdateAsync("message", message.Json);

    /// <summary>
    /// The bot processes messages one by one, so when it answers a marker in another chat, all earlier messages are done.
    /// </summary>
    public async Task WaitForQueueAsync()
    {
        var marker = CreateMessage(new TestUser(999, "marker"), new JObject { ["text"] = "/rules" }, chatId: FakeTelegram.MarkerChat);
        Assert.Equal(HttpStatusCode.OK, await PostAsync(marker));
        _markers++;
        await Wait.ForAsync(_markers, () => Telegram.Messages(FakeTelegram.MarkerChat).Length);
    }

    /// <summary>Clicks a button that the message shows and returns the popup.</summary>
    public async Task<(string? Text, bool IsAlert)> ClickAsync(TestUser user, BotMessage message, string button)
    {
        message = Telegram.Message(message.Id);
        var data = message.Buttons.Single(x => x.Text == button).Data;
        return await ClickDataAsync(user, message, data);
    }

    public async Task<(string? Text, bool IsAlert)> ClickDataAsync(TestUser user, BotMessage message, string data)
    {
        var id = Guid.NewGuid().ToString();
        var status = await PostUpdateAsync("callback_query", new JObject
        {
            ["id"] = id,
            ["from"] = ToJson(user),
            ["message"] = new JObject
            {
                ["message_id"] = message.Id,
                ["chat"] = new JObject { ["id"] = message.ChatId },
                ["date"] = message.Date.ToUnixTimeSeconds(),
            },
            ["data"] = data,
        });
        Assert.Equal(HttpStatusCode.OK, status);
        var answer = Telegram.Requests("answerCallbackQuery").Single(x => (string?)x.Body["callback_query_id"] == id);
        return (answer.Text, (bool?)answer.Body["show_alert"] ?? false);
    }

    /// <summary>The bot's replies to the message, as they look now.</summary>
    public BotMessage[] Replies(UserMessage message, long chatId = BotTest.Chat) =>
        Telegram.Messages(chatId).Where(x => x.ReplyTo == message.Id).ToArray();

    public BotMessage Reply(UserMessage message) => Assert.Single(Replies(message));

    /// <summary>Moves the clock to the delayed update and waits for the pinned message.</summary>
    public async Task AssertLeaderboardAsync(string expected, long chatId = BotTest.Chat)
    {
        Clock.Advance(Delay);
        await WaitForLeaderboardAsync(expected, chatId);
    }

    public Task WaitForLeaderboardAsync(string expected, long chatId = BotTest.Chat) =>
        Wait.ForAsync(expected, () => Telegram.Pinned(chatId).LastOrDefault()?.Text);

    public Task<long> CountRecordsAsync(UserMessage message) =>
        QueryAsync<long>($"""SELECT count(*) FROM "Records" WHERE "MessageId" = {message.Id}""");

    public Task<long> CountRecordsAsync() => QueryAsync<long>("""SELECT count(*) FROM "Records" """);

    public async Task<T> QueryAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<HttpStatusCode> PostUpdateAsync(string type, JObject content)
    {
        var update = new JObject { ["update_id"] = Interlocked.Increment(ref _updateId), [type] = content };
        using var response = await Client.PostAsync("/Bot/webHook", new StringContent(update.ToString(), Encoding.UTF8, "application/json"));
        return response.StatusCode;
    }

    private static JObject ToJson(TestUser user)
    {
        var json = new JObject { ["id"] = user.Id, ["is_bot"] = false, ["first_name"] = "Test" };
        if (user.Username != null)
        {
            json["username"] = user.Username;
        }

        return json;
    }
}

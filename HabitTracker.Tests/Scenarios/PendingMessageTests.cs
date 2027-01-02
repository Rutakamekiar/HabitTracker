using System.Net;
using HabitTracker.Tests.Infrastructure;
using Newtonsoft.Json.Linq;

namespace HabitTracker.Tests.Scenarios;

/// <summary>Messages are saved before Telegram gets its answer, so that a crash does not lose them.</summary>
public class PendingMessageTests(PostgresFixture postgres) : BotTest(postgres)
{
    private const int MaxAttempts = 3;

    [Fact]
    public async Task Messages_left_by_a_crash_are_processed_in_order_before_new_ones()
    {
        await StartAsync("⚽");
        var hold = Bot.Telegram.HoldNext("sendMessage");
        var stats = await PostAsync(Alice, "/stats");
        UserMessage[] waiting = [await PostAsync(Alice, "⚽"), await PostAsync(Bob, "⚽ 2"), await PostAsync(Bob, "/top"), await PostAsync(Carol, "⚽ 50")];
        await Bot.CrashAsync(hold);
        Assert.Equal(0, await Bot.CountRecordsAsync());

        await Bot.StartAsync();
        var added = await Bot.SendAsync(Dave, "⚽ 4");

        Assert.Equal(1, await Bot.CountRecordsAsync(waiting[0]));
        Assert.Equal(2, await Bot.CountRecordsAsync(waiting[1]));
        Assert.Equal(7, await Bot.CountRecordsAsync());
        // The bot was killed after it answered /stats and before it deleted the row, so this command is answered twice
        int?[] expected = [stats.Id, stats.Id, .. waiting.Select(x => x.Id), added.Id];
        Assert.Equal(expected, RepliedIds().TakeLast(expected.Length));
        await AssertNothingPendingAsync();
    }

    [Fact]
    public async Task Emoji_message_that_was_counted_before_the_crash_is_not_counted_again()
    {
        await StartAsync("⚽");
        var hold = Bot.Telegram.HoldNext("sendMessage");
        var message = await PostAsync(Alice, "⚽ 2");
        await Bot.CrashAsync(hold);

        await Bot.StartAsync();
        await Bot.WaitForQueueAsync();

        Assert.Equal(2, await Bot.CountRecordsAsync(message));
        Assert.Single(Bot.Replies(message));
        await AssertNothingPendingAsync();
    }

    [Fact]
    public async Task Everything_that_processing_needs_survives_a_crash()
    {
        await StartAsync("⚽", "🎲");
        var counted = await Bot.SendAsync(Alice, "⚽ 3");
        var missed = Bot.CreateMessage(Bob, Text("⚽ 2"), at: KyivSummer(2026, 5, 10, 12));
        var hold = Bot.Telegram.HoldNext("sendMessage");
        await PostAsync(Alice, "/rules");
        var cancel = await PostAsync(Alice, "/cancel", counted);
        await PostAsync(Carol, "/redo", missed);
        var sticker = await PostAsync(Bot.CreateMessage(Alice, new JObject { ["sticker"] = new JObject { ["emoji"] = "⚽" } }));
        var dice = await PostAsync(Bot.CreateMessage(Carol, new JObject { ["dice"] = new JObject { ["emoji"] = "🎲", ["value"] = 3 } }));
        var stats = await PostAsync(Alice, $"/stats@{FakeTelegram.BotUsername}", missed);
        var add = await PostAsync(Dave, "/add_category ❤️‍🔥");
        await Bot.CrashAsync(hold);

        await Bot.StartAsync();
        await Bot.WaitForQueueAsync();

        Assert.Equal("Все, видалив, не зайобуй більше", Bot.Reply(cancel).Text);
        Assert.Equal(0, await Bot.CountRecordsAsync(counted));
        Assert.Equal(2, await Bot.QueryAsync<long>($"""
                                                    SELECT count(*) FROM "Records"
                                                    WHERE "MessageId" = {missed.Id} AND "TelegramUserId" = '{Bob.Id}' AND "CreationDate" = '2026-05-10 09:00:00Z'
                                                    """));
        Assert.Equal(1, await Bot.CountRecordsAsync(sticker));
        Assert.Equal(1, await Bot.CountRecordsAsync(dice));
        Assert.StartsWith("📊 bob, Червень 2026", Bot.Reply(stats).Text);
        Assert.Single(Bot.Replies(add));
        Assert.Equal(1, await Bot.QueryAsync<long>($"""SELECT count(*) FROM "Categories" WHERE "Icon" = '❤️‍🔥' AND "OwnerId" = '{Dave.Id}'"""));
    }

    [Fact]
    public async Task Ordinary_text_is_not_saved()
    {
        await StartAsync("⚽");
        var secret = Bot.CreateMessage(Carol, Text("таємниця"));
        var hold = Bot.Telegram.HoldNext("sendMessage");
        var rules = await PostAsync(Alice, "/rules");
        await hold.Reached;
        await PostAsync(Bob, "таємниця");
        await PostAsync(Bob, "Default");
        await PostAsync(Bob, "/unknown таємниця");
        await PostAsync(Bob, "таємниця 5");
        UserMessage[] saved =
        [
            rules,
            await PostAsync(Alice, "⚽", secret),
            await PostAsync(Alice, "/redo", secret),
            await PostAsync(Alice, "/cancel", secret),
            await PostAsync(Alice, "/stats", secret),
        ];

        var ids = await Bot.QueryAsync<string>("""SELECT string_agg("MessageId"::text, ',' ORDER BY "Number") FROM "PendingMessages" """);
        var contents = await Bot.QueryAsync<string>("""SELECT string_agg("Content", ' ') FROM "PendingMessages" """);
        hold.Release();
        await Bot.WaitForQueueAsync();

        Assert.Equal(string.Join(',', saved.Select(x => x.Id)), ids);
        Assert.DoesNotContain("таємниця", contents);
        Assert.Equal(1, await Bot.QueryAsync<long>($"""SELECT count(*) FROM "TelegramUsers" WHERE "Id" = '{Bob.Id}'"""));
    }

    [Fact]
    public async Task Repeated_update_is_processed_once_while_the_first_one_waits()
    {
        await StartAsync("⚽");
        var hold = Bot.Telegram.HoldNext("sendMessage");
        await PostAsync(Alice, "/rules");
        var stats = await PostAsync(Alice, "/stats");
        var message = await PostAsync(Alice, "⚽");
        await PostAsync(stats);
        await PostAsync(message);
        await hold.Reached;
        Assert.Equal(3, await Bot.CountPendingAsync());

        hold.Release();
        await Bot.WaitForQueueAsync();

        Assert.Single(Bot.Replies(stats));
        Assert.Single(Bot.Replies(message));
        Assert.Equal(1, await Bot.CountRecordsAsync(message));
    }

    [Theory]
    [InlineData("⚽")]
    [InlineData("/stats")]
    public async Task Message_that_cannot_be_saved_is_refused_and_works_when_Telegram_repeats_it(string text)
    {
        Bot.Errors.Expect("PendingMessages");
        await StartAsync("⚽");
        await AssertNothingPendingAsync();
        await Bot.ExecuteAsync("""ALTER TABLE "PendingMessages" RENAME TO "Broken" """);
        var message = Bot.CreateMessage(Alice, Text(text));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, await Bot.PostAsync(message));
        Assert.True(Bot.Errors.Contains("Cannot save message"));

        await Bot.ExecuteAsync("""ALTER TABLE "Broken" RENAME TO "PendingMessages" """);
        await Bot.SendAsync(message);
        Assert.Single(Bot.Replies(message));
    }

    [Fact]
    public async Task Message_that_crashes_the_bot_is_given_up()
    {
        await StartAsync("⚽");
        var hold = Bot.Telegram.HoldNext("sendMessage");
        var poison = await PostAsync(Alice, "/stats");
        var next = await PostAsync(Alice, "⚽");
        for (var attempt = 1; attempt < MaxAttempts; attempt++)
        {
            await Bot.CrashAsync(hold);
            hold = Bot.Telegram.HoldNext("sendMessage");
            await Bot.StartAsync();
        }

        await Bot.CrashAsync(hold);
        Assert.Equal(MaxAttempts, Bot.Replies(poison).Length);
        Assert.Empty(Bot.Replies(next));

        Bot.Errors.Expect("Gave up message");
        await Bot.StartAsync();
        await Bot.WaitForQueueAsync();

        Assert.Equal(MaxAttempts, Bot.Replies(poison).Length);
        Assert.True(Bot.Errors.Contains($"Gave up message {poison.Id}"));
        Assert.Single(Bot.Replies(next));
        await AssertNothingPendingAsync();
    }

    [Fact]
    public async Task Failed_message_is_not_repeated_after_a_restart()
    {
        Bot.Errors.Expect("Cannot process message");
        await StartAsync();
        Bot.Telegram.FailNext("sendMessage", HttpStatusCode.InternalServerError, "Internal Server Error");
        var message = await Bot.SendAsync(Alice, "/rules");
        await AssertNothingPendingAsync();

        await RestartAsync();
        await Bot.WaitForQueueAsync();

        Assert.Equal("ойойой що ж це коїться", Assert.Single(Bot.Telegram.Messages(Chat)).Text);
        Assert.Equal(message.Id, Bot.Telegram.Messages(Chat)[0].ReplyTo);
    }

    [Fact]
    public async Task Two_instances_do_not_process_the_same_message()
    {
        await StartAsync("⚽");
        var hold = Bot.Telegram.HoldNext("sendMessage");
        List<UserMessage> messages = [await PostAsync(Alice, "/stats"), await PostAsync(Alice, "⚽"), await PostAsync(Bob, "/top"), await PostAsync(Bob, "⚽ 2")];
        await hold.Reached;

        var old = await Bot.StartNewInstanceAsync();
        try
        {
            messages.Add(await PostAsync(Carol, "/stats"));
            // The new instance has read the rows and waits for the old one to finish the first message
            await Wait.ForAsync(1L, () => Bot.QueryAsync<long>("""
                                                               SELECT count(*) FROM pg_stat_activity
                                                               WHERE datname = current_database() AND wait_event_type = 'Lock'
                                                               """));
            Assert.Empty(Bot.Replies(messages[0]));
        }
        finally
        {
            hold.Release();
            await old.StopAsync();
        }

        await Bot.WaitForQueueAsync();
        Assert.Equal(messages.Select(x => (int?)x.Id), RepliedIds().TakeLast(messages.Count));
        Assert.All(messages, x => Assert.Single(Bot.Replies(x)));
        Assert.Equal(3, await Bot.CountRecordsAsync());
        await AssertNothingPendingAsync();
    }

    // The bot deletes the row right after its reply, so the test can be faster
    private Task AssertNothingPendingAsync() => Wait.ForAsync(0L, Bot.CountPendingAsync);

    // The leaderboard is not a reply
    private int?[] RepliedIds() => Bot.Telegram.Messages(Chat).Select(x => x.ReplyTo).Where(x => x != null).ToArray();

    private Task<UserMessage> PostAsync(TestUser user, string text, UserMessage? replyTo = null) =>
        PostAsync(Bot.CreateMessage(user, Text(text), replyTo?.Json));

    private async Task<UserMessage> PostAsync(UserMessage message)
    {
        Assert.Equal(HttpStatusCode.OK, await Bot.PostAsync(message));
        return message;
    }

    private static JObject Text(string text) => new() { ["text"] = text };
}

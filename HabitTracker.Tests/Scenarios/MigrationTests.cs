using HabitTracker.Tests.Infrastructure;

namespace HabitTracker.Tests.Scenarios;

public class MigrationTests(PostgresFixture postgres) : BotTest(postgres)
{
    [Fact]
    public async Task Dropping_the_icon_of_records_keeps_the_records_and_their_counts()
    {
        await Bot.MigrateAsync("20270102131729_AddPendingMessages");
        // One icon differs from the category's, as after a repaired emoji, and one record has no message
        await Bot.ExecuteAsync($"""
                                INSERT INTO "TelegramUsers" ("Id", "Username") VALUES ('{Alice.Id}', 'alice'), ('{Bob.Id}', 'bob');
                                INSERT INTO "Categories" ("Id", "ChatId", "Icon", "OwnerId", "IsDeleted") VALUES
                                    ('ball', '{Chat}', '⚽', '{Alice.Id}', false),
                                    ('beer', '{Chat}', '🍺', NULL, false),
                                    ('old', '{Chat}', '📚', '{Alice.Id}', true),
                                    ('other', '{OtherChat}', '⚽', '{Bob.Id}', false);
                                INSERT INTO "Records" ("Id", "ChatId", "CategoryId", "CategoryIcon", "TelegramUserId", "CreationDate", "MessageId") VALUES
                                    ('1', '{Chat}', 'ball', '⚽', '{Alice.Id}', '2026-06-01 10:00Z', 1),
                                    ('2', '{Chat}', 'ball', '⚽', '{Alice.Id}', '2026-06-01 10:00Z', 1),
                                    ('3', '{Chat}', 'ball', 'x', '{Bob.Id}', '2026-06-02 10:00Z', NULL),
                                    ('4', '{Chat}', 'beer', '🍺', '{Bob.Id}', '2026-06-03 10:00Z', 2),
                                    ('5', '{Chat}', 'old', '📚', '{Bob.Id}', '2026-06-04 10:00Z', 3),
                                    ('6', '{Chat}', 'ball', '⚽', '{Alice.Id}', '2025-06-01 10:00Z', 4),
                                    ('7', '{OtherChat}', 'other', '⚽', '{Bob.Id}', '2026-06-05 10:00Z', 1);
                                """);
        var records = await ReadRecordsAsync();
        var categories = await ReadCategoriesAsync();

        await StartAsync();

        Assert.Equal(0L, await Bot.QueryAsync<long>("""
                                                    SELECT count(*) FROM information_schema.columns
                                                    WHERE table_name = 'Records' AND column_name = 'CategoryIcon'
                                                    """));
        Assert.Equal(7, records.Split('\n').Length);
        Assert.Equal(records, await ReadRecordsAsync());
        Assert.Equal(categories, await ReadCategoriesAsync());

        var top = Bot.Reply(await Bot.SendAsync(Alice, "/top 2026"));
        Assert.Equal("🏆 2026\n\n⚽\nalice: 2\nbob: 1\n\n🍺\nbob: 1", top.Text);
        await Bot.SendAsync(Bob, "⚽ 3");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nbob: 4\nalice: 2\n\n🍺\nbob: 1");
        await Bot.SendAsync(Alice, "/add_category 📚");
        await Bot.AssertLeaderboardAsync("🏆 2026\n\n⚽\nbob: 4\nalice: 2\n\n🍺\nbob: 1\n\n📚\nbob: 1");
    }

    private Task<string> ReadRecordsAsync() => Bot.QueryAsync<string>(
        """
        SELECT string_agg(concat_ws('|', "Id", "ChatId", "CategoryId", "TelegramUserId", "CreationDate", coalesce("MessageId"::text, 'none')), E'\n' ORDER BY "Id")
        FROM "Records"
        """);

    private Task<string> ReadCategoriesAsync() => Bot.QueryAsync<string>(
        """SELECT string_agg(concat_ws('|', "Id", "ChatId", "Icon", "OwnerId", "IsDeleted"), E'\n' ORDER BY "Id") FROM "Categories" """);
}

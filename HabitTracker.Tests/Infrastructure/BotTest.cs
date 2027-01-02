namespace HabitTracker.Tests.Infrastructure;

/// <summary>The base of the end-to-end tests. Each test has its own bot, database, chat and clock.</summary>
public abstract class BotTest(PostgresFixture postgres) : IAsyncLifetime
{
    public const long Chat = -100500;
    protected const long OtherChat = -100600;

    protected static readonly TestUser Alice = new(11, "alice");
    protected static readonly TestUser Bob = new(12, "bob");
    protected static readonly TestUser Carol = new(13, "carol");
    protected static readonly TestUser Dave = new(14, "dave");

    protected static readonly DateTimeOffset DefaultNow = KyivSummer(2026, 6, 15, 12);

    protected TestBot Bot { get; private set; } = null!;

    public async ValueTask InitializeAsync() => Bot = await TestBot.CreateAsync(postgres, KyivWinter(2026, 1, 1));

    public ValueTask DisposeAsync() => Bot.DisposeAsync();

    // The offsets are written out on purpose, so that the tests do not trust the code they check
    protected static DateTimeOffset KyivWinter(int year, int month, int day, int hour = 0, int minute = 0, int second = 0) =>
        new(year, month, day, hour, minute, second, TimeSpan.FromHours(2));

    protected static DateTimeOffset KyivSummer(int year, int month, int day, int hour = 0, int minute = 0, int second = 0) =>
        new(year, month, day, hour, minute, second, TimeSpan.FromHours(3));

    /// <summary>Starts the bot at the given time, in 2026 or later, with categories that belong to Alice.</summary>
    protected async Task StartAsync(DateTimeOffset now, params string[] icons)
    {
        Bot.Clock.AdvanceTo(now);
        await Bot.StartAsync();
        foreach (var icon in icons)
        {
            await Bot.SendAsync(Alice, $"/add_category {icon}");
        }
    }

    protected Task StartAsync(params string[] icons) => StartAsync(DefaultNow, icons);

    protected async Task RestartAsync()
    {
        await Bot.StopAsync();
        await Bot.StartAsync();
    }

    /// <summary>Splits a statistics text into its title and categories. The order of the categories is not defined.</summary>
    protected static void AssertBlocks(string actual, string title, params string[] categories)
    {
        var blocks = actual.Split("\n\n");
        Assert.Equal(title, blocks[0]);
        Assert.Equal(categories.Order(StringComparer.Ordinal), blocks[1..].Order(StringComparer.Ordinal));
    }
}

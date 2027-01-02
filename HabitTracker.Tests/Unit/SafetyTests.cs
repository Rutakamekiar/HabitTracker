using HabitTracker.Infrastructure;
using HabitTracker.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Tests.Unit;

/// <summary>The tests must never reach the real Telegram or a real database.</summary>
public class SafetyTests
{
    [Fact]
    public void Foreign_database_stops_the_app()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=db.test;Database=real");

        Assert.Throws<InvalidOperationException>(() => BotApplication.EnsureTestDatabase(options, "Host=localhost;Database=test"));
        BotApplication.EnsureTestDatabase(options, "Host=db.test;Database=real");
    }

    [Fact]
    public async Task Foreign_token_is_refused()
    {
        using var client = new HttpClient(new FakeTelegram(TimeProvider.System));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.GetAsync("https://api.telegram.org/bot42:another/getMe", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Unexpected_clients_cannot_reach_the_internet() =>
        Assert.Equal(new Uri("http://127.0.0.1:1"), HttpClient.DefaultProxy.GetProxy(new Uri("https://api.telegram.org/")));
}

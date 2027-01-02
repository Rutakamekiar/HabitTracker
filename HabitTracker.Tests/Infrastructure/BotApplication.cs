using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;

namespace HabitTracker.Tests.Infrastructure;

/// <summary>The real app in memory, with a test database, a fake Telegram and a clock that the test moves.</summary>
public sealed class BotApplication(string connectionString, FakeTelegram telegram, TestClock clock, ErrorLog errors, ReadCounter reads) : WebApplicationFactory<Program>
{
    /// <summary>
    /// Stops the app as SIGTERM does: the waiting work is finished first. The app must stop itself. If the test stopped
    /// the host, <c>app.Run()</c> would stop it a second time and dispose it before the work is finished.
    /// </summary>
    public async Task StopAsync()
    {
        var lifetime = Services.GetRequiredService<IHostApplicationLifetime>();
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = lifetime.ApplicationStopped.Register(stopped.SetResult);
        lifetime.StopApplication();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(40));
        await DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            // appsettings.json and the environment variables can hold real tokens and a real database
            configuration.Sources.Clear();
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = connectionString,
                ["TelegramToken"] = FakeTelegram.Token,
                ["ZvychajnaTelegramToken"] = FakeTelegram.SecondToken,
            });
        });
        builder.ConfigureLogging(logging => logging.ClearProviders().AddProvider(errors));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(clock);
            services.AddKeyedSingleton<HttpMessageHandler>(HabitTrackerTelegramClientWrapper.HttpHandlerKey, telegram);
            services.AddScoped(_ => new ZvychajnaTelegramClientWrapper(
                                   new TelegramBotClient(FakeTelegram.SecondToken, new HttpClient(telegram, disposeHandler: false))));
            services.ConfigureDbContext<ApplicationDbContext>(options =>
            {
                EnsureTestDatabase(options, connectionString);
                options.AddInterceptors(reads);
            });
        });
    }

    /// <summary>Runs before the first connection, so migrations cannot reach another database.</summary>
    public static void EnsureTestDatabase(DbContextOptionsBuilder options, string connectionString)
    {
        if (RelationalOptionsExtension.Extract(options.Options).ConnectionString != connectionString)
        {
            throw new InvalidOperationException("The app would use a database that does not belong to the tests.");
        }
    }
}

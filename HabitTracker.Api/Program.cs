using System.Globalization;
using HabitTracker.Api.Background;
using HabitTracker.Api.CommandActions;
using HabitTracker.Api.Constants;
using HabitTracker.Api.Formatters;
using HabitTracker.Api.TelegramWrappers;
using HabitTracker.Application.Services.Records;
using HabitTracker.Application.Services.TelegramUsers;
using HabitTracker.Infrastructure;
using HabitTracker.Infrastructure.UnitOfWork;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")))
    .AddScoped<IUnitOfWork, UnitOfWork>();

builder.Services.AddScoped<ITelegramUserService, TelegramUserService>();
builder.Services.AddScoped<IRecordService, RecordService>();
builder.Services.AddLogging();

builder.Services.AddLocalization();

builder.Services
    .AddScoped<ICommand, DefaultCommand>()
    .AddScoped<ICommand, StartCommand>()
    .AddScoped<ICommand, HelpCommand>()
    .AddScoped<ICommand, RulesCommand>()
    .AddScoped<ICommand, CancelCommand>()
    .AddScoped<ICommand, AddCategoryCommand>()
    .AddScoped<ICommand, DeleteCategoryCommand>()
    .AddScoped<ICommand, StatisticsCommand>()
    .AddSingleton<PinnedStatistics>()
    .AddSingleton<CountButtons>()
    .AddSingleton(TimeProvider.System)
    .AddScoped<CommandProcessor>();

builder.Services.AddHostedService<CommandMenuRegistrar>();
builder.Services.AddHostedService<WebhookUpdater>();
builder.Services.AddHostedService<MonthlySummary>();

// Services stop in reverse order: the queue first, then the updates that its last messages scheduled
builder.Services
    .AddSingleton<Debouncer>()
    .AddHostedService(x => x.GetRequiredService<Debouncer>())
    .AddSingleton<MessageQueue>()
    .AddHostedService(x => x.GetRequiredService<MessageQueue>());

// Registered separately so that the tests can replace it and never reach the real Telegram
builder.Services.AddKeyedSingleton<HttpMessageHandler>(HabitTrackerTelegramClientWrapper.HttpHandlerKey,
                                                       (_, _) => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });

builder.Services.AddSingleton<HabitTrackerTelegramClientWrapper>(services =>
{
    var token = builder.Configuration["TelegramToken"] ?? throw new ArgumentException("Telegram token is not set");
    var handler = new RateLimitHandler(services.GetRequiredKeyedService<HttpMessageHandler>(HabitTrackerTelegramClientWrapper.HttpHandlerKey),
                                       services.GetRequiredService<TimeProvider>(),
                                       services.GetRequiredService<ILogger<RateLimitHandler>>());
    // The timeout includes the time spent waiting for Telegram's limit
    var telegramBotClient = new TelegramBotClient(token, new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(5) });
    return new HabitTrackerTelegramClientWrapper(telegramBotClient);
});

builder.Services.AddScoped<ZvychajnaTelegramClientWrapper>(_ =>
{
    var token = builder.Configuration["ZvychajnaTelegramToken"] ?? throw new ArgumentException("Telegram token is not set");
    var telegramBotClient = new TelegramBotClient(token);
    return new ZvychajnaTelegramClientWrapper(telegramBotClient);
});

builder.Services.AddControllers(options => options.InputFormatters.Add(new PlainTextInputFormatter())).AddNewtonsoftJson();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    db.Database.Migrate();
}

// Configure the HTTP request pipeline.
app.MapOpenApi();

app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "HabitTracker.Api v1");
});

var supportedCultures = new[] { new CultureInfo("en"), new CultureInfo(Cultures.Default) };
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(Cultures.Default),
    SupportedCultures = supportedCultures,
    SupportedUICultures = supportedCultures
});

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
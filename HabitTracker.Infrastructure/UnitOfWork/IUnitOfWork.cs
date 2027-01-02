using HabitTracker.Infrastructure.Repositories.Categories;
using HabitTracker.Infrastructure.Repositories.LeaderboardMessages;
using HabitTracker.Infrastructure.Repositories.MonthlySummaries;
using HabitTracker.Infrastructure.Repositories.PendingMessages;
using HabitTracker.Infrastructure.Repositories.Records;
using HabitTracker.Infrastructure.Repositories.TelegramUsers;

namespace HabitTracker.Infrastructure.UnitOfWork;

public interface IUnitOfWork : IDisposable
{
    IRecordRepository Records { get; }
    ITelegramUserRepository TelegramUsers { get; }
    ICategoryRepository Categories { get; }
    ILeaderboardMessageRepository LeaderboardMessages { get; }
    IMonthlySummaryRepository MonthlySummaries { get; }
    IPendingMessageRepository PendingMessages { get; }

    Task<int> CompleteAsync();
}
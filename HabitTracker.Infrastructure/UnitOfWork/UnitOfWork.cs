using HabitTracker.Infrastructure.Repositories.Categories;
using HabitTracker.Infrastructure.Repositories.LeaderboardMessages;
using HabitTracker.Infrastructure.Repositories.MonthlySummaries;
using HabitTracker.Infrastructure.Repositories.PendingMessages;
using HabitTracker.Infrastructure.Repositories.Records;
using HabitTracker.Infrastructure.Repositories.TelegramUsers;

namespace HabitTracker.Infrastructure.UnitOfWork;

public class UnitOfWork : IUnitOfWork
{
    private readonly ApplicationDbContext _context;

    private IRecordRepository? _records;
    private ITelegramUserRepository? _telegramUsers;
    private ICategoryRepository? _categoryRepository;
    private ILeaderboardMessageRepository? _leaderboardMessages;
    private IMonthlySummaryRepository? _monthlySummaries;
    private IPendingMessageRepository? _pendingMessages;

    public UnitOfWork(ApplicationDbContext context)
    {
        _context = context;
    }

    public IRecordRepository Records
    {
        get
        {
            return _records ??= new RecordRepository(_context);
        }
    }

    public ITelegramUserRepository TelegramUsers
    {
        get
        {
            return _telegramUsers ??= new TelegramUserRepository(_context);
        }
    }
    
    public ICategoryRepository Categories
    {
        get
        {
            return _categoryRepository ??= new CategoryRepository(_context);
        }
    }

    public ILeaderboardMessageRepository LeaderboardMessages
    {
        get
        {
            return _leaderboardMessages ??= new LeaderboardMessageRepository(_context);
        }
    }

    public IMonthlySummaryRepository MonthlySummaries
    {
        get
        {
            return _monthlySummaries ??= new MonthlySummaryRepository(_context);
        }
    }

    public IPendingMessageRepository PendingMessages
    {
        get
        {
            return _pendingMessages ??= new PendingMessageRepository(_context);
        }
    }

    public async Task<int> CompleteAsync()
    {
        return await _context.SaveChangesAsync();
    }

    public void Dispose()
    {
        _context.Dispose();
    }
}
using HabitTracker.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Infrastructure;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<RecordEntity> Records { get; set; }
    
    public DbSet<TelegramUserEntity> TelegramUsers { get; set; }
    
    public DbSet<CategoryEntity> Categories { get; set; }

    public DbSet<LeaderboardMessageEntity> LeaderboardMessages { get; set; }

    public DbSet<MonthlySummaryEntity> MonthlySummaries { get; set; }

    public DbSet<PendingMessageEntity> PendingMessages { get; set; }
}
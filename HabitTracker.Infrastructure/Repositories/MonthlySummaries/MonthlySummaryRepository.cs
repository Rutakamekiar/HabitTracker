using HabitTracker.Infrastructure.Entities;

namespace HabitTracker.Infrastructure.Repositories.MonthlySummaries;

public class MonthlySummaryRepository : Repository<MonthlySummaryEntity>, IMonthlySummaryRepository
{
    public MonthlySummaryRepository(ApplicationDbContext context) : base(context)
    {
    }
}

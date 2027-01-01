using HabitTracker.Infrastructure.Entities;

namespace HabitTracker.Infrastructure.Repositories.LeaderboardMessages;

public class LeaderboardMessageRepository : Repository<LeaderboardMessageEntity>, ILeaderboardMessageRepository
{
    public LeaderboardMessageRepository(ApplicationDbContext context) : base(context)
    {
    }
}

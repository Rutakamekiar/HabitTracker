using HabitTracker.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Infrastructure.Repositories.Records;

public class RecordRepository: Repository<RecordEntity>, IRecordRepository
{
    public RecordRepository(ApplicationDbContext context) : base(context)
    {
    }

    public Task<RecordEntity?> GetByMessageIdAsync(string chatId, int messageId)
    {
        return Context.Records.Include(x => x.TelegramUser).Include(x => x.Category)
            .FirstOrDefaultAsync(x => x.ChatId == chatId && x.MessageId == messageId);
    }
}
using HabitTracker.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Infrastructure.Repositories.PendingMessages;

public class PendingMessageRepository : IPendingMessageRepository
{
    private readonly ApplicationDbContext _context;

    public PendingMessageRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task SaveAsync(long chatId, int messageId, string content)
    {
        return _context.Database.ExecuteSqlAsync($"""
                                                  INSERT INTO "PendingMessages" ("ChatId", "MessageId", "Content", "Attempts")
                                                  VALUES ({chatId}, {messageId}, {content}, 0)
                                                  ON CONFLICT DO NOTHING
                                                  """);
    }

    public async Task<List<(long ChatId, int MessageId)>> GetKeysAsync()
    {
        var keys = await _context.PendingMessages.OrderBy(x => x.Number).Select(x => new { x.ChatId, x.MessageId }).ToListAsync();
        return keys.Select(x => (x.ChatId, x.MessageId)).ToList();
    }

    public async Task<PendingMessageEntity?> TakeAsync(long chatId, int messageId)
    {
        // Saved before the lock: a crash during the processing must not roll it back
        var updated = await _context.PendingMessages.Where(x => x.ChatId == chatId && x.MessageId == messageId)
                                    .ExecuteUpdateAsync(x => x.SetProperty(message => message.Attempts, message => message.Attempts + 1));
        if (updated == 0)
        {
            return null;
        }

        await _context.Database.BeginTransactionAsync();
        var messages = await _context.PendingMessages.FromSql($"""
                                                               SELECT * FROM "PendingMessages"
                                                               WHERE "ChatId" = {chatId} AND "MessageId" = {messageId}
                                                               FOR UPDATE
                                                               """).ToListAsync();
        return messages.SingleOrDefault();
    }

    public async Task DeleteTakenAsync(PendingMessageEntity message)
    {
        _context.PendingMessages.Remove(message);
        await _context.SaveChangesAsync();
        await _context.Database.CommitTransactionAsync();
    }
}

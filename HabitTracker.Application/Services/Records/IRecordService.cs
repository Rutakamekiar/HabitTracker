using HabitTracker.Domain.Models;

namespace HabitTracker.Application.Services.Records;

public interface IRecordService
{
    Task CreateAsync(Category category, TelegramUser user, HookMessage message, int count);
    /// <summary>Counts the records from the start up to, but not including, the end: of one user, or of everyone.</summary>
    Task<List<StatisticResult>> GetStatisticsByChatIdAsync(string chatId, DateTime startUtc, DateTime endUtc, string? userId = null);

    /// <summary>Finds the chats that have records from the start up to, but not including, the end.</summary>
    Task<List<string>> GetChatIdsAsync(DateTime startUtc, DateTime endUtc);

    Task<IEnumerable<Record>> GetHistory(string chatId,
        DateTime? startDate,
        DateTime? endDate,
        string? userName,
        string? categoryId);
    Task<Record?> GetByIdAsync(string id);
    Task DeleteAsync(string id);
    Task<Record?> GetLastAsync(string chatId, string userId, string categoryId);

    Task<Record?> GetByMessageIdAsync(string chatId, int messageId);

    /// <summary>Counts the records of one message. A message with a number, such as "⚽ 5", has several.</summary>
    Task<int> CountByMessageIdAsync(string chatId, int messageId);

    /// <summary>Adds or deletes records of a message until there are <paramref name="count"/>. Does nothing if it has none.</summary>
    Task SetCountAsync(string chatId, int messageId, int count);
}
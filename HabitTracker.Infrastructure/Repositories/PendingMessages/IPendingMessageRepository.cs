using HabitTracker.Infrastructure.Entities;

namespace HabitTracker.Infrastructure.Repositories.PendingMessages;

public interface IPendingMessageRepository
{
    /// <summary>Saves the message at once. Does nothing if it is already saved.</summary>
    Task SaveAsync(long chatId, int messageId, string content);

    /// <summary>The saved messages, oldest first.</summary>
    Task<List<(long ChatId, int MessageId)>> GetKeysAsync();

    /// <summary>
    /// Counts an attempt and locks the message until <see cref="DeleteTakenAsync"/> or the end of the scope. While another
    /// instance of the app holds the lock, this method waits. The database releases the lock of a killed app.
    /// </summary>
    /// <returns>Null if the message is already processed.</returns>
    Task<PendingMessageEntity?> TakeAsync(long chatId, int messageId);

    Task DeleteTakenAsync(PendingMessageEntity message);
}

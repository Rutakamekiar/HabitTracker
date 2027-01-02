using HabitTracker.Domain.Models;
using HabitTracker.Infrastructure.Entities;
using HabitTracker.Infrastructure.UnitOfWork;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application.Services.Records;

public class RecordService : IRecordService
{
    private readonly IUnitOfWork _unitOfWork;

    public RecordService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task CreateAsync(Category category, TelegramUser user, HookMessage message, int count)
    {
        for (var i = 0; i < count; i++)
        {
            await _unitOfWork.Records.AddAsync(new RecordEntity
            {
                Id = Guid.NewGuid().ToString(),
                ChatId = message.Chat!.Id.ToString(),
                CategoryId = category.Id,
                TelegramUserId = user.Id,
                CreationDate = message.GetDate(),
                MessageId = message.Id,
            });
        }

        await _unitOfWork.CompleteAsync();
    }
    
    public async Task<Record?> GetByMessageIdAsync(string chatId, int messageId)
    {
        var entity = await _unitOfWork.Records.GetByMessageIdAsync(chatId, messageId);
        return entity?.ToModel();
    }

    public Task<int> CountByMessageIdAsync(string chatId, int messageId)
    {
        return _unitOfWork.Records.AsQueryable(x => x.ChatId == chatId && x.MessageId == messageId).CountAsync();
    }

    public async Task SetCountAsync(string chatId, int messageId, int count)
    {
        var records = await _unitOfWork.Records.AsQueryable(x => x.ChatId == chatId && x.MessageId == messageId).ToListAsync();
        if (records.Count == 0)
        {
            return;
        }

        foreach (var record in records.Skip(count))
        {
            _unitOfWork.Records.Delete(record);
        }

        var sample = records[0];
        for (var i = records.Count; i < count; i++)
        {
            await _unitOfWork.Records.AddAsync(new RecordEntity
            {
                Id = Guid.NewGuid().ToString(),
                ChatId = sample.ChatId,
                CategoryId = sample.CategoryId,
                TelegramUserId = sample.TelegramUserId,
                CreationDate = sample.CreationDate,
                MessageId = sample.MessageId,
            });
        }

        await _unitOfWork.CompleteAsync();
    }

    public Task<List<StatisticResult>> GetStatisticsByChatIdAsync(string chatId, DateTime startUtc, DateTime endUtc, string? userId = null)
    {
        return _unitOfWork.Records.AsQueryable(x => x.ChatId == chatId
                                                 && !x.Category.IsDeleted
                                                 && x.CreationDate >= startUtc
                                                 && x.CreationDate < endUtc
                                                 && (userId == null || x.TelegramUserId == userId))
                          .GroupBy(x => new { x.TelegramUserId, x.TelegramUser.Username, x.CategoryId, x.Category.Icon })
                          // The ids only make the order of records from the same second stable
                          .OrderBy(x => x.Min(record => record.CreationDate))
                          .ThenBy(x => x.Key.CategoryId)
                          .ThenBy(x => x.Key.TelegramUserId)
                          .Select(x => new StatisticResult
                          {
                              UserId = x.Key.TelegramUserId,
                              Username = x.Key.Username,
                              CategoryIcon = x.Key.Icon,
                              Count = x.Count(),
                          })
                          .ToListAsync();
    }

    public Task<List<string>> GetChatIdsAsync(DateTime startUtc, DateTime endUtc)
    {
        return _unitOfWork.Records.AsQueryable(x => !x.Category.IsDeleted && x.CreationDate >= startUtc && x.CreationDate < endUtc)
                          .Select(x => x.ChatId)
                          .Distinct()
                          .ToListAsync();
    }
}
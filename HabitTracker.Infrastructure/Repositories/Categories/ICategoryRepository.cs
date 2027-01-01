using HabitTracker.Infrastructure.Entities;

namespace HabitTracker.Infrastructure.Repositories.Categories;

public interface ICategoryRepository: IRepository<CategoryEntity>
{
    /// <summary>Returns the chat's categories that are not deleted.</summary>
    Task<IEnumerable<CategoryEntity>> GetActiveAsync(string chatId);

    /// <summary>Finds the chat's category by its emoji, ignoring invisible emoji characters on both sides.</summary>
    Task<CategoryEntity?> FindByIconAsync(string chatId, string icon, bool includeDeleted = false);
}
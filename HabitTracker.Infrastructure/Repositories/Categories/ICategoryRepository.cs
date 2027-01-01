using HabitTracker.Infrastructure.Entities;

namespace HabitTracker.Infrastructure.Repositories.Categories;

public interface ICategoryRepository: IRepository<CategoryEntity>
{
    /// <summary>Finds the chat's category by its emoji, ignoring invisible emoji characters on both sides.</summary>
    Task<CategoryEntity?> FindByIconAsync(string chatId, string icon);
}
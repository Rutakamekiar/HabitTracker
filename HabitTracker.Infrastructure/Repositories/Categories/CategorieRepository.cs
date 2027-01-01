using HabitTracker.Domain.Models;
using HabitTracker.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Infrastructure.Repositories.Categories;

public class CategoryRepository: Repository<CategoryEntity>, ICategoryRepository
{
    public CategoryRepository(ApplicationDbContext context) : base(context)
    {
    }

    public async Task<CategoryEntity?> FindByIconAsync(string chatId, string icon)
    {
        // A chat has few categories, so they are compared in memory
        var categories = await GetAsync(x => x.ChatId == chatId);
        var normalizedIcon = Emoji.Normalize(icon);
        return categories.FirstOrDefault(x => Emoji.Normalize(x.Icon) == normalizedIcon);
    }
}
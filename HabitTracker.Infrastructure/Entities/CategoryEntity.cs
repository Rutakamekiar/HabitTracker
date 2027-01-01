using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HabitTracker.Domain.Models;

namespace HabitTracker.Infrastructure.Entities;

public class CategoryEntity
{
    [Key]
    public required string Id { get; set; }

    public required string ChatId { get; set; }
    
    public required string Icon { get; set; }

    /// <summary>The Telegram id of the user who added the category. Only this user can delete it.</summary>
    public string? OwnerId { get; set; }

    /// <summary>A deleted category is hidden. The row stays, because deleting it would also delete its records.</summary>
    public bool IsDeleted { get; set; }

    public Category ToModel()
    {
        return new Category
        {
            Id = Id,
            Icon = Icon
        };
    }
}
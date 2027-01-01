using System.ComponentModel.DataAnnotations;

namespace HabitTracker.Infrastructure.Entities;

/// <summary>The message that shows the chat's leaderboard.</summary>
public class LeaderboardMessageEntity
{
    [Key]
    public required string ChatId { get; set; }

    public int MessageId { get; set; }
}

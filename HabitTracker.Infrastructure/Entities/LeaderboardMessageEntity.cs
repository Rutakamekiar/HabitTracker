using System.ComponentModel.DataAnnotations;

namespace HabitTracker.Infrastructure.Entities;

/// <summary>The message that shows the chat's current leaderboard.</summary>
public class LeaderboardMessageEntity
{
    [Key]
    public required string ChatId { get; set; }

    public int MessageId { get; set; }

    /// <summary>The calendar year that the message shows. A new year gets a new message.</summary>
    public int Year { get; set; }
}

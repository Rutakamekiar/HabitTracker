using System.ComponentModel.DataAnnotations;

namespace HabitTracker.Infrastructure.Entities;

/// <summary>Remembers the chat's last monthly summary, so that a restart does not post it again.</summary>
public class MonthlySummaryEntity
{
    [Key]
    public required string ChatId { get; set; }

    /// <summary>The month that the last summary was about, as year and month: 202701.</summary>
    public int Month { get; set; }
}

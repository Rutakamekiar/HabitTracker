using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Infrastructure.Entities;

/// <summary>A command or a category emoji that is not processed yet, so that a crash does not lose it.</summary>
[PrimaryKey(nameof(ChatId), nameof(MessageId))]
public class PendingMessageEntity
{
    public long ChatId { get; set; }

    public int MessageId { get; set; }

    /// <summary>Grows with every saved message, to process them in the order of arrival.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Number { get; set; }

    /// <summary>The message as JSON, only with the data that processing needs.</summary>
    public required string Content { get; set; }

    /// <summary>How many times the processing has started.</summary>
    public int Attempts { get; set; }
}

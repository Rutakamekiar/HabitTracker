namespace HabitTracker.Domain.Models;

public static class Emoji
{
    /// <summary>
    /// Removes the invisible characters that devices add to the same emoji differently. Use the result only to compare:
    /// without them a compound emoji falls apart on the screen.
    /// </summary>
    public static string Normalize(string text) =>
        text.Replace("\uFE0F", "")
            .Replace("\u200D", "")
            .Trim();
}

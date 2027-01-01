namespace HabitTracker.Api.CommandActions;

public static class CommandText
{
    /// <summary>Splits a message into the command and its arguments.</summary>
    public static string[] Split(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}

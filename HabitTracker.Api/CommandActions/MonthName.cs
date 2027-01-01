using System.Globalization;

namespace HabitTracker.Api.CommandActions;

public static class MonthName
{
    /// <summary>Returns the month in the current language, for example "Січень 2027".</summary>
    public static string Get(int year, int month)
    {
        var name = new DateTime(year, month, 1).ToString("MMMM yyyy", CultureInfo.CurrentUICulture);
        return char.ToUpper(name[0], CultureInfo.CurrentUICulture) + name[1..];
    }
}

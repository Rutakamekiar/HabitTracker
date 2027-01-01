namespace HabitTracker.Domain;

/// <summary>Leaderboards use calendar years in Kyiv time.</summary>
public static class KyivTime
{
    private static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    public static int GetYear(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZone).Year;

    public static DateTime GetYearStartUtc(int year) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), TimeZone);
}

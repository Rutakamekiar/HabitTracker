namespace HabitTracker.Domain;

/// <summary>Statistics use calendar months and years in Kyiv time.</summary>
public static class KyivTime
{
    private static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    public static DateTime FromUtc(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZone);

    public static DateTime ToUtc(DateTime kyivTime) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(kyivTime, DateTimeKind.Unspecified), TimeZone);

    public static int GetYear(DateTime utc) => FromUtc(utc).Year;

    /// <summary>Returns the UTC start of the year and of the next one.</summary>
    public static (DateTime StartUtc, DateTime EndUtc) GetYearPeriod(int year) => (GetMonthStartUtc(year, 1), GetMonthStartUtc(year + 1, 1));

    /// <summary>Returns the UTC start of the month and of the next one.</summary>
    public static (DateTime StartUtc, DateTime EndUtc) GetMonthPeriod(int year, int month) =>
        (GetMonthStartUtc(year, month), month == 12 ? GetMonthStartUtc(year + 1, 1) : GetMonthStartUtc(year, month + 1));

    private static DateTime GetMonthStartUtc(int year, int month) => ToUtc(new DateTime(year, month, 1));
}

using HabitTracker.Domain;

namespace HabitTracker.Tests.Unit;

public class KyivTimeTests
{
    [Theory]
    [InlineData("2026-12-31T21:59:59Z", 2026)]
    [InlineData("2026-12-31T22:00:00Z", 2027)]
    public void Year_starts_at_midnight_in_Kyiv(string utc, int year) => Assert.Equal(year, KyivTime.GetYear(Utc(utc)));

    [Theory]
    // Winter, summer, the months in which the clocks change, and December
    [InlineData(2026, 1, "2025-12-31T22:00:00Z", "2026-01-31T22:00:00Z")]
    [InlineData(2026, 7, "2026-06-30T21:00:00Z", "2026-07-31T21:00:00Z")]
    [InlineData(2026, 3, "2026-02-28T22:00:00Z", "2026-03-31T21:00:00Z")]
    [InlineData(2026, 10, "2026-09-30T21:00:00Z", "2026-10-31T22:00:00Z")]
    [InlineData(2026, 12, "2026-11-30T22:00:00Z", "2026-12-31T22:00:00Z")]
    public void Month_period_is_in_Kyiv_time(int year, int month, string start, string end) =>
        Assert.Equal((Utc(start), Utc(end)), KyivTime.GetMonthPeriod(year, month));

    [Fact]
    public void Year_period_is_in_Kyiv_time() =>
        Assert.Equal((Utc("2025-12-31T22:00:00Z"), Utc("2026-12-31T22:00:00Z")), KyivTime.GetYearPeriod(2026));

    [Theory]
    [InlineData("2026-01-15T08:00:00Z")]
    [InlineData("2026-07-15T07:00:00Z")]
    public void Ten_o_clock_depends_on_the_season(string utc)
    {
        var kyivTime = KyivTime.FromUtc(Utc(utc));

        Assert.Equal(10, kyivTime.Hour);
        Assert.Equal(Utc(utc), KyivTime.ToUtc(kyivTime));
    }

    private static DateTime Utc(string text) => DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture).UtcDateTime;
}

using System.Globalization;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.UnitTests.Scheduling;

public class DealershipCalendarTests
{
    private const string Manchester = "Europe/London";
    private const string NewYork = "America/New_York";
    private const string Sydney = "Australia/Sydney";

    // Open 08:00-17:00 local time. The offset changes on the daylight-saving date itself.
    [Theory]
    [InlineData(Manchester, "2027-03-27", "2027-03-27T08:00Z", "2027-03-27T17:00Z")]
    [InlineData(Manchester, "2027-03-28", "2027-03-28T07:00Z", "2027-03-28T16:00Z")] // clocks go forward
    [InlineData(Manchester, "2027-10-31", "2027-10-31T08:00Z", "2027-10-31T17:00Z")] // clocks go back
    [InlineData(NewYork, "2027-03-13", "2027-03-13T13:00Z", "2027-03-13T22:00Z")]
    [InlineData(NewYork, "2027-03-14", "2027-03-14T12:00Z", "2027-03-14T21:00Z")]    // clocks go forward
    [InlineData(NewYork, "2027-11-07", "2027-11-07T13:00Z", "2027-11-07T22:00Z")]    // clocks go back
    [InlineData(Sydney, "2027-04-03", "2027-04-02T21:00Z", "2027-04-03T06:00Z")]
    [InlineData(Sydney, "2027-04-04", "2027-04-03T22:00Z", "2027-04-04T07:00Z")]     // clocks go back
    [InlineData(Sydney, "2027-10-03", "2027-10-02T21:00Z", "2027-10-03T06:00Z")]     // clocks go forward
    public void Converts_opening_hours_to_utc(string zone, string date, string opens, string closes)
    {
        var window = Calendar(zone, "08:00", "17:00").OpeningWindow(Date(date));

        Assert.Equal(new TimeRange(Utc(opens), Utc(closes)), window);
    }

    [Theory]
    [InlineData("2027-03-27", 23)]
    [InlineData("2027-03-28", 22)] // one hour does not exist
    [InlineData("2027-10-31", 24)] // one hour happens twice
    public void Window_length_follows_the_clock_change(string date, int expectedHours)
    {
        var window = Calendar(Manchester, "00:00", "23:00").OpeningWindow(Date(date));

        Assert.Equal(TimeSpan.FromHours(expectedHours), window!.Duration);
    }

    [Fact]
    public void Opening_time_that_does_not_exist_moves_past_the_gap()
    {
        // 01:30 does not exist in Manchester on 28 March 2027; the clock goes from 01:00 to 02:00.
        var window = Calendar(Manchester, "01:30", "17:00").OpeningWindow(Date("2027-03-28"));

        Assert.Equal(Utc("2027-03-28T01:30Z"), window!.Start);
        Assert.Equal(new TimeOnly(2, 30), TimeOnly.FromDateTime(Calendar(Manchester, "01:30", "17:00").ToLocal(window.Start).DateTime));
    }

    [Fact]
    public void Is_closed_when_the_whole_window_disappears_in_the_gap()
    {
        // 01:30 becomes 02:30, which is after 02:00 closing.
        Assert.Null(Calendar(Manchester, "01:30", "02:00").OpeningWindow(Date("2027-03-28")));
    }

    // Local midnight to the next local midnight, whatever the opening hours.
    [Theory]
    [InlineData(Manchester, "2027-01-04", "2027-01-04T00:00Z", "2027-01-05T00:00Z")]
    [InlineData(Manchester, "2027-03-28", "2027-03-28T00:00Z", "2027-03-28T23:00Z")] // 23 hours
    [InlineData(Manchester, "2027-10-31", "2027-10-30T23:00Z", "2027-11-01T00:00Z")] // 25 hours
    [InlineData(Sydney, "2027-01-04", "2027-01-03T13:00Z", "2027-01-04T13:00Z")]
    [InlineData(Sydney, "2027-04-04", "2027-04-03T13:00Z", "2027-04-04T14:00Z")]     // 25 hours
    [InlineData(NewYork, "2027-01-10", "2027-01-10T05:00Z", "2027-01-11T05:00Z")]    // Sunday: closed, still a day
    public void Whole_local_day_follows_the_clock_change(string zone, string date, string start, string end) =>
        Assert.Equal(new TimeRange(Utc(start), Utc(end)), Calendar(zone, "08:00", "17:00").Day(Date(date)));

    [Theory]
    [InlineData(Sydney)]
    [InlineData(NewYork)]
    public void Whole_day_at_the_limits_of_the_calendar_is_unknown(string zone)
    {
        var calendar = Calendar(zone, "08:00", "17:00");

        Assert.Null(calendar.Day(DateOnly.MinValue));
        Assert.Null(calendar.Day(DateOnly.MaxValue));
    }

    [Fact]
    public void Is_closed_on_a_weekday_without_hours()
    {
        var mondayOnly = new Dictionary<DayOfWeek, OpeningHours>
        {
            [DayOfWeek.Monday] = new(new TimeOnly(8, 0), new TimeOnly(17, 0)),
        };
        var calendar = new DealershipCalendar(TimeZoneInfo.FindSystemTimeZoneById(Manchester), mondayOnly);

        Assert.NotNull(calendar.OpeningWindow(Date("2027-01-04")));
        Assert.Null(calendar.OpeningWindow(Date("2027-01-05")));
    }

    [Theory]
    [InlineData(Manchester, "2027-01-04T23:30Z", "2027-01-04")]
    [InlineData(Sydney, "2027-01-04T23:30Z", "2027-01-05")]
    [InlineData(NewYork, "2027-01-04T02:30Z", "2027-01-03")]
    public void Local_date_can_differ_from_the_utc_date(string zone, string instant, string expected) =>
        Assert.Equal(Date(expected), Calendar(zone, "08:00", "17:00").LocalDate(Utc(instant)));

    [Theory]
    [InlineData("17:00", "08:00")]
    [InlineData("08:00", "08:00")]
    public void Rejects_hours_that_do_not_close_after_opening(string opens, string closes) =>
        Assert.Throws<ArgumentException>(() => new OpeningHours(TimeOnly.Parse(opens), TimeOnly.Parse(closes)));

    private static DealershipCalendar Calendar(string zone, string opens, string closes) => new(
        TimeZoneInfo.FindSystemTimeZoneById(zone),
        Enum.GetValues<DayOfWeek>().ToDictionary(
            day => day, _ => new OpeningHours(TimeOnly.Parse(opens), TimeOnly.Parse(closes))));

    private static DateOnly Date(string value) => DateOnly.Parse(value, CultureInfo.InvariantCulture);

    private static DateTimeOffset Utc(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);
}

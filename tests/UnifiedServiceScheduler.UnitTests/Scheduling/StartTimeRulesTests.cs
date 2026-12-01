using System.Globalization;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.UnitTests.Scheduling;

public class StartTimeRulesTests
{
    // Monday 4 January 2027, Manchester (UTC in winter), open Monday to Saturday 08:00-17:00.
    private static readonly DateTimeOffset Now = Utc("2027-01-04T09:00Z");
    private static readonly TimeSpan OneHour = TimeSpan.FromMinutes(60);
    private static readonly StartTimeRules Rules = RulesFor("Europe/London");

    [Theory]
    [InlineData("2027-01-04T09:15Z", null)]
    [InlineData("2027-01-04T09:00Z", StartTimeError.InPast)]              // exactly now
    [InlineData("2027-01-04T08:45Z", StartTimeError.InPast)]
    [InlineData("2027-01-04T09:20Z", StartTimeError.NotOnGrid)]
    [InlineData("2027-01-04T09:15:30Z", StartTimeError.NotOnGrid)]
    [InlineData("2027-01-05T08:00Z", null)]                               // exactly at opening
    [InlineData("2027-01-05T07:45Z", StartTimeError.OutsideOpeningHours)]
    [InlineData("2027-01-05T16:00Z", null)]                               // ends exactly at closing
    [InlineData("2027-01-05T16:15Z", StartTimeError.OutsideOpeningHours)] // would end after closing
    [InlineData("2027-01-10T10:00Z", StartTimeError.OutsideOpeningHours)] // closed on Sunday
    public void Checks_a_requested_start(string start, StartTimeError? expected) =>
        Assert.Equal(expected, Rules.Check(Utc(start), OneHour, Now));

    [Theory]
    [InlineData("2027-04-03T09:00Z", null)]                       // day 89, Saturday
    [InlineData("2027-04-05T09:00Z", StartTimeError.TooFarAhead)] // day 91, Monday
    public void Limits_how_far_ahead_can_be_booked(string start, StartTimeError? expected) =>
        Assert.Equal(expected, Rules.Check(Utc(start), OneHour, Now));

    [Fact]
    public void Last_bookable_day_is_included()
    {
        var friday = Utc("2027-01-01T09:00Z"); // 90 days later is Thursday 1 April.

        Assert.Null(Rules.Check(Utc("2027-04-01T09:00Z"), OneHour, friday));
        Assert.Equal(StartTimeError.TooFarAhead, Rules.Check(Utc("2027-04-02T09:00Z"), OneHour, friday));
        Assert.NotEmpty(Rules.AllowedOn(new DateOnly(2027, 4, 1), OneHour, friday));
        Assert.Empty(Rules.AllowedOn(new DateOnly(2027, 4, 2), OneHour, friday));
    }

    [Theory]
    [InlineData("Europe/London")]
    [InlineData("America/New_York")]
    [InlineData("Australia/Sydney")]
    public void Handles_the_extremes_of_the_calendar(string zone)
    {
        var rules = RulesFor(zone, opensAt: TimeOnly.MinValue, closesAt: TimeOnly.MaxValue);

        Assert.Equal(StartTimeError.InPast, rules.Check(DateTimeOffset.MinValue, OneHour, Now));
        Assert.Equal(StartTimeError.TooFarAhead, rules.Check(DateTimeOffset.MaxValue, OneHour, Now));
        Assert.Empty(rules.AllowedOn(DateOnly.MinValue, OneHour, Now));
        Assert.Empty(rules.AllowedOn(DateOnly.MaxValue, OneHour, Now));
    }

    [Fact]
    public void Compares_the_instant_and_ignores_how_it_is_written()
    {
        var sameAs0915Utc = new DateTimeOffset(2027, 1, 4, 16, 15, 0, TimeSpan.FromHours(7));

        Assert.Null(Rules.Check(sameAs0915Utc, OneHour, Now));
    }

    [Fact]
    public void Lists_every_15_minutes_until_the_service_no_longer_fits()
    {
        var allowed = Rules.AllowedOn(new DateOnly(2027, 1, 5), OneHour, Now);

        Assert.Equal(33, allowed.Count); // 08:00 to 16:00
        Assert.Equal(new TimeRange(Utc("2027-01-05T08:00Z"), Utc("2027-01-05T09:00Z")), allowed[0]);
        Assert.Equal(new TimeRange(Utc("2027-01-05T08:15Z"), Utc("2027-01-05T09:15Z")), allowed[1]);
        Assert.Equal(new TimeRange(Utc("2027-01-05T16:00Z"), Utc("2027-01-05T17:00Z")), allowed[^1]);
    }

    [Fact]
    public void Duration_does_not_have_to_match_the_grid()
    {
        var allowed = Rules.AllowedOn(new DateOnly(2027, 1, 5), TimeSpan.FromMinutes(50), Now);

        Assert.Equal(Utc("2027-01-05T16:00Z"), allowed[^1].Start); // 16:15 would end at 17:05
        Assert.Equal(Utc("2027-01-05T16:50Z"), allowed[^1].End);
    }

    [Fact]
    public void Does_not_list_times_that_have_passed_today()
    {
        var allowed = Rules.AllowedOn(new DateOnly(2027, 1, 4), OneHour, Now);

        Assert.Equal(Utc("2027-01-04T09:15Z"), allowed[0].Start);
    }

    [Theory]
    [InlineData("2027-01-03")] // past
    [InlineData("2027-01-10")] // closed
    [InlineData("2027-04-05")] // too far ahead
    public void Lists_nothing_on_a_date_that_cannot_be_booked(string date) =>
        Assert.Empty(Rules.AllowedOn(DateOnly.Parse(date, CultureInfo.InvariantCulture), OneHour, Now));

    [Fact]
    public void Lists_nothing_when_the_service_is_longer_than_the_day() =>
        Assert.Empty(Rules.AllowedOn(new DateOnly(2027, 1, 5), TimeSpan.FromHours(10), Now));

    [Fact]
    public void First_listed_start_is_rounded_up_to_the_grid()
    {
        var rules = RulesFor("Europe/London", opensAt: new TimeOnly(8, 10));

        Assert.Equal(Utc("2027-01-05T08:15Z"), rules.AllowedOn(new DateOnly(2027, 1, 5), OneHour, Now)[0].Start);
    }

    [Theory]
    [InlineData("Europe/London")]
    [InlineData("America/New_York")]
    [InlineData("Australia/Sydney")]
    [InlineData("Asia/Kathmandu")] // UTC+05:45
    public void Every_listed_time_also_passes_the_check(string zone)
    {
        var rules = RulesFor(zone);

        for (var date = new DateOnly(2027, 1, 4); date < new DateOnly(2027, 4, 12); date = date.AddDays(1))
        {
            Assert.All(
                rules.AllowedOn(date, OneHour, Now),
                period => Assert.Null(rules.Check(period.Start, OneHour, Now)));
        }
    }

    private static StartTimeRules RulesFor(string zone, TimeOnly? opensAt = null, TimeOnly? closesAt = null)
    {
        var hours = new OpeningHours(opensAt ?? new TimeOnly(8, 0), closesAt ?? new TimeOnly(17, 0));
        var week = Enum.GetValues<DayOfWeek>()
            .Where(day => day != DayOfWeek.Sunday)
            .ToDictionary(day => day, _ => hours);

        return new StartTimeRules(
            new DealershipCalendar(TimeZoneInfo.FindSystemTimeZoneById(zone), week), BookingPolicy.Default);
    }

    private static DateTimeOffset Utc(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);
}

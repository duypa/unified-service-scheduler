using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.UnitTests.Scheduling;

public class TimeRangeTests
{
    // All compared with 10:00-11:00.
    [Theory]
    [InlineData("08:00", "09:00", false)] // before
    [InlineData("09:00", "10:00", false)] // touches the start
    [InlineData("09:30", "10:30", true)]  // overlaps the start
    [InlineData("10:00", "11:00", true)]  // identical
    [InlineData("10:15", "10:45", true)]  // inside
    [InlineData("09:00", "12:00", true)]  // around
    [InlineData("10:30", "11:30", true)]  // overlaps the end
    [InlineData("11:00", "12:00", false)] // touches the end
    [InlineData("12:00", "13:00", false)] // after
    public void Overlaps_only_when_time_is_shared(string start, string end, bool expected)
    {
        var tenToEleven = Range("10:00", "11:00");
        var other = Range(start, end);

        Assert.Equal(expected, tenToEleven.Overlaps(other));
        Assert.Equal(expected, other.Overlaps(tenToEleven));
    }

    [Theory]
    [InlineData("10:00", "11:00", true)]
    [InlineData("10:15", "10:45", true)]
    [InlineData("09:59", "10:30", false)]
    [InlineData("10:30", "11:01", false)]
    public void Contains_only_periods_that_fit_completely(string start, string end, bool expected) =>
        Assert.Equal(expected, Range("10:00", "11:00").Contains(Range(start, end)));

    [Theory]
    [InlineData("10:00", "10:00")]
    [InlineData("10:00", "09:00")]
    public void Rejects_an_end_that_is_not_after_the_start(string start, string end) =>
        Assert.Throws<ArgumentException>(() => Range(start, end));

    [Fact]
    public void Compares_instants_written_with_different_offsets()
    {
        var utc = Range("10:00", "11:00");
        var sydney = new TimeRange(
            new DateTimeOffset(2027, 1, 4, 21, 30, 0, TimeSpan.FromHours(11)),
            new DateTimeOffset(2027, 1, 4, 22, 30, 0, TimeSpan.FromHours(11)));

        Assert.True(utc.Overlaps(sydney));
        Assert.Equal(TimeSpan.Zero, sydney.Start.Offset);
        Assert.Equal(TimeSpan.Zero, sydney.End.Offset);
    }

    private static TimeRange Range(string start, string end) => new(At(start), At(end));

    private static DateTimeOffset At(string time) =>
        new(new DateOnly(2027, 1, 4), TimeOnly.Parse(time), TimeSpan.Zero);
}

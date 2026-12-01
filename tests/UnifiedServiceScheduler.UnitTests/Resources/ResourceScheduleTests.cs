using UnifiedServiceScheduler.Domain.Resources;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.UnitTests.Resources;

public class ResourceScheduleTests
{
    private static readonly Guid Oil = Id(901);
    private static readonly Guid Brakes = Id(902);
    private static readonly Guid Ev = Id(903);

    private static readonly Technician Sarah = new(Id(1), new HashSet<Guid> { Oil });
    private static readonly Technician Oliver = new(Id(2), new HashSet<Guid> { Oil });
    private static readonly Technician James = new(Id(3), new HashSet<Guid> { Brakes });
    private static readonly Technician Emily = new(Id(4), new HashSet<Guid> { Oil, Brakes, Ev });

    private static readonly ServiceBay Bay1 = new(Id(11), "Bay 1");
    private static readonly ServiceBay Bay2 = new(Id(12), "Bay 2");
    private static readonly ServiceBay Bay3 = new(Id(13), "Bay 3");

    private static readonly TimeRange Nine = Range("09:00", "10:00");

    [Fact]
    public void Assigns_a_qualified_technician_and_a_bay() =>
        Assert.Equal(new Assignment(Sarah.Id, Bay1.Id), Schedule([James, Sarah], [Bay1]).Assign(Nine, Oil));

    [Fact]
    public void Refuses_when_no_technician_is_qualified() =>
        Assert.Null(Schedule([James], [Bay1]).Assign(Nine, Oil));

    [Fact]
    public void Refuses_when_the_only_qualified_technician_is_busy() =>
        Assert.Null(Schedule([Sarah, James], [Bay1, Bay2], new Booking(Sarah.Id, Bay1.Id, Nine)).Assign(Nine, Oil));

    [Fact]
    public void Refuses_when_a_technician_is_free_but_no_bay_is() =>
        Assert.Null(Schedule([Sarah, James], [Bay1], new Booking(James.Id, Bay1.Id, Nine)).Assign(Nine, Oil));

    [Fact]
    public void Refuses_when_a_bay_is_free_but_no_technician_is() =>
        Assert.Null(Schedule([Sarah], [Bay1, Bay2], new Booking(Sarah.Id, Bay1.Id, Nine)).Assign(Nine, Oil));

    [Theory]
    [InlineData("08:30", "09:15")] // busy at the beginning
    [InlineData("09:15", "09:45")] // busy in the middle
    [InlineData("09:45", "10:30")] // busy at the end
    public void Refuses_when_a_resource_is_free_for_only_part_of_the_period(string start, string end)
    {
        var busy = Range(start, end);

        Assert.Null(Schedule([Sarah, James], [Bay1, Bay2], new Booking(Sarah.Id, Bay2.Id, busy)).Assign(Nine, Oil));
        Assert.Null(Schedule([Sarah, James], [Bay1], new Booking(James.Id, Bay1.Id, busy)).Assign(Nine, Oil));
    }

    [Fact]
    public void Allows_bookings_that_touch()
    {
        var schedule = Schedule(
            [Sarah], [Bay1],
            new Booking(Sarah.Id, Bay1.Id, Range("08:00", "09:00")),
            new Booking(Sarah.Id, Bay1.Id, Range("10:00", "11:00")));

        Assert.Equal(new Assignment(Sarah.Id, Bay1.Id), schedule.Assign(Nine, Oil));
    }

    [Fact]
    public void Technician_and_bay_are_chosen_independently()
    {
        // Sarah is free but was in Bay 1, which James now uses; Oliver is busy in Bay 2.
        var schedule = Schedule(
            [Sarah, Oliver, James], [Bay1, Bay2, Bay3],
            new Booking(James.Id, Bay1.Id, Nine),
            new Booking(Oliver.Id, Bay2.Id, Nine));

        Assert.Equal(new Assignment(Sarah.Id, Bay3.Id), schedule.Assign(Nine, Oil));
    }

    [Fact]
    public void Prefers_the_technician_with_fewest_skills_even_if_busier()
    {
        var schedule = Schedule(
            [Emily, Sarah], [Bay1], new Booking(Sarah.Id, Bay1.Id, Range("14:00", "16:00")));

        Assert.Equal(Sarah.Id, schedule.Assign(Nine, Oil)!.TechnicianId);
    }

    [Fact]
    public void Uses_the_specialist_when_nobody_else_is_free()
    {
        var schedule = Schedule([Emily, Sarah], [Bay1, Bay2], new Booking(Sarah.Id, Bay1.Id, Nine));

        Assert.Equal(Emily.Id, schedule.Assign(Nine, Oil)!.TechnicianId);
    }

    [Fact]
    public void Then_prefers_the_least_booked_time_not_the_fewest_bookings()
    {
        // Sarah: one booking of 180 minutes. Oliver: two bookings, 60 minutes in total.
        var schedule = Schedule(
            [Sarah, Oliver], [Bay1, Bay2],
            new Booking(Sarah.Id, Bay1.Id, Range("13:00", "16:00")),
            new Booking(Oliver.Id, Bay2.Id, Range("13:00", "13:30")),
            new Booking(Oliver.Id, Bay2.Id, Range("14:00", "14:30")));

        Assert.Equal(Oliver.Id, schedule.Assign(Nine, Oil)!.TechnicianId);
    }

    [Fact]
    public void Breaks_ties_the_same_way_whatever_the_input_order()
    {
        Assert.Equal(new Assignment(Sarah.Id, Bay1.Id), Schedule([Sarah, Oliver], [Bay1, Bay2]).Assign(Nine, Oil));
        Assert.Equal(new Assignment(Sarah.Id, Bay1.Id), Schedule([Oliver, Sarah], [Bay2, Bay1]).Assign(Nine, Oil));
    }

    [Fact]
    public void Chooses_the_bay_by_name_before_id()
    {
        var firstByName = new ServiceBay(Id(99), "Bay 0");

        Assert.Equal(firstByName.Id, Schedule([Sarah], [Bay1, firstByName]).Assign(Nine, Oil)!.ServiceBayId);
    }

    [Fact]
    public void Chooses_the_bay_by_id_when_names_are_equal()
    {
        var sameName = new ServiceBay(Id(10), "Bay 1");

        Assert.Equal(sameName.Id, Schedule([Sarah], [Bay1, sameName]).Assign(Nine, Oil)!.ServiceBayId);
    }

    [Fact]
    public void Refuses_when_there_are_no_resources()
    {
        Assert.Null(Schedule([], [Bay1]).Assign(Nine, Oil));
        Assert.Null(Schedule([Sarah], []).Assign(Nine, Oil));
    }

    [Fact]
    public void Three_technicians_and_two_bays_can_serve_two_customers()
    {
        // The Manchester example: the third technician is free, but there is nowhere to put the car.
        var schedule = Schedule(
            [Sarah, Oliver, Emily], [Bay1, Bay2],
            new Booking(Sarah.Id, Bay1.Id, Nine),
            new Booking(Oliver.Id, Bay2.Id, Nine));

        Assert.Null(schedule.Assign(Nine, Oil));
    }

    private static ResourceSchedule Schedule(Technician[] technicians, ServiceBay[] bays, params Booking[] bookings) =>
        new(technicians, bays, bookings);

    private static TimeRange Range(string start, string end) => new(At(start), At(end));

    private static DateTimeOffset At(string time) =>
        new(new DateOnly(2027, 1, 4), TimeOnly.Parse(time), TimeSpan.Zero);

    private static Guid Id(int number) => new($"00000000-0000-0000-0000-{number:D12}");
}

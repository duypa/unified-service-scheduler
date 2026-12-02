using Microsoft.Extensions.Logging.Abstractions;
using UnifiedServiceScheduler.Application.Appointments;
using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Domain.Resources;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.UnitTests.Appointments;

public class BookAppointmentTests
{
    private static readonly Guid DealershipId = Guid.NewGuid();
    private static readonly Guid ServiceTypeId = Guid.NewGuid();
    private static readonly Guid VehicleId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid Skill = Guid.NewGuid();
    private static readonly Technician Technician = new(Guid.NewGuid(), new HashSet<Guid> { Skill });
    private static readonly ServiceBay Bay = new(Guid.NewGuid(), "Bay 1");

    // Friday 1 January 2027; the booking is on Monday 4 January, in London, which is on UTC in winter.
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NineOClock = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeSessions _sessions = new();

    [Fact]
    public async Task Books_a_free_technician_and_bay_in_one_attempt()
    {
        var result = await BookAsync();

        Assert.NotNull(result.Appointment);
        Assert.Equal((Technician.Id, Bay.Id), (result.Appointment.TechnicianId, result.Appointment.ServiceBayId));
        Assert.Equal(new TimeRange(NineOClock, NineOClock.AddHours(1)), result.Appointment.Period);
        Assert.Equal(CustomerId, result.Appointment.CustomerId);
        Assert.Equal(1, _sessions.Started);
        Assert.Single(_sessions.Saved);
    }

    [Fact]
    public async Task Takes_the_lock_for_the_local_date_of_the_start()
    {
        await BookAsync();

        Assert.Equal((DealershipId, new DateOnly(2027, 1, 4)), _sessions.Locks.Single());
    }

    [Fact]
    public async Task Chooses_from_the_data_read_inside_the_lock()
    {
        var other = new Technician(Guid.NewGuid(), new HashSet<Guid> { Skill });
        _sessions.Schedule = new ResourceSchedule([Technician, other], [Bay], []);
        _sessions.ScheduleInsideLock = new ResourceSchedule(
            [Technician, other], [Bay], [new Booking(Technician.Id, Guid.NewGuid(), new TimeRange(NineOClock, NineOClock.AddHours(1)))]);

        var result = await BookAsync();

        Assert.Equal(other.Id, result.Appointment!.TechnicianId);
    }

    [Fact]
    public async Task Refuses_when_no_technician_and_bay_are_free_and_saves_nothing()
    {
        _sessions.ScheduleInsideLock = new ResourceSchedule([Technician], [], []);

        var result = await BookAsync();

        Assert.Equal(BookingError.NoCapacity, result.Error);
        Assert.Empty(_sessions.Saved);
        Assert.Equal(1, _sessions.Started);
    }

    [Fact]
    public async Task Retries_a_deadlock_in_a_new_session_up_to_three_attempts()
    {
        _sessions.Failures.Enqueue(StorageFailure.Transient);
        _sessions.Failures.Enqueue(StorageFailure.Transient);

        var result = await BookAsync();

        Assert.NotNull(result.Appointment);
        Assert.Equal(3, _sessions.Started);
        Assert.Equal(3, _sessions.Disposed);
    }

    [Fact]
    public async Task Gives_up_as_busy_after_three_deadlocks()
    {
        for (var i = 0; i < 3; i++)
        {
            _sessions.Failures.Enqueue(StorageFailure.Transient);
        }

        var result = await BookAsync();

        Assert.Equal(BookingError.Busy, result.Error);
        Assert.Equal(3, _sessions.Started);
    }

    [Theory]
    [InlineData(StorageFailure.TechnicianTaken)]
    [InlineData(StorageFailure.ServiceBayTaken)]
    public async Task Retries_once_from_the_start_after_a_technician_or_bay_conflict(StorageFailure failure)
    {
        _sessions.Failures.Enqueue(failure);

        var result = await BookAsync();

        Assert.NotNull(result.Appointment);
        Assert.Equal(2, _sessions.Started);
    }

    [Fact]
    public async Task Gives_up_as_busy_after_a_second_conflict()
    {
        _sessions.Failures.Enqueue(StorageFailure.TechnicianTaken);
        _sessions.Failures.Enqueue(StorageFailure.ServiceBayTaken);

        var result = await BookAsync();

        Assert.Equal(BookingError.Busy, result.Error);
        Assert.Equal(2, _sessions.Started);
    }

    [Fact]
    public async Task Never_makes_more_than_three_attempts_in_total()
    {
        _sessions.Failures.Enqueue(StorageFailure.Transient);
        _sessions.Failures.Enqueue(StorageFailure.Transient);
        _sessions.Failures.Enqueue(StorageFailure.TechnicianTaken);

        var result = await BookAsync();

        Assert.Equal(BookingError.Busy, result.Error);
        Assert.Equal(3, _sessions.Started);
    }

    [Fact]
    public async Task Never_retries_a_vehicle_conflict()
    {
        _sessions.Failures.Enqueue(StorageFailure.VehicleTaken);

        var result = await BookAsync();

        Assert.Equal(BookingError.VehicleAlreadyBooked, result.Error);
        Assert.Equal(1, _sessions.Started);
    }

    [Fact]
    public async Task Lock_timeout_is_busy_without_retry()
    {
        _sessions.Failures.Enqueue(StorageFailure.LockTimeout);

        var result = await BookAsync();

        Assert.Equal(BookingError.Busy, result.Error);
        Assert.Equal(1, _sessions.Started);
    }

    [Fact]
    public async Task Lost_connection_is_never_retried_or_hidden()
    {
        // During commit the booking may already be saved, so a retry could book twice.
        _sessions.Failures.Enqueue(StorageFailure.Unavailable);

        var error = await Assert.ThrowsAsync<StorageException>(() => BookAsync());

        Assert.Equal(StorageFailure.Unavailable, error.Failure);
        Assert.Equal(1, _sessions.Started);
    }

    [Theory]
    [InlineData("2026-12-31T09:00:00Z", BookingError.StartInPast)]
    [InlineData("2027-06-01T09:00:00Z", BookingError.StartTooFarAhead)]
    [InlineData("2027-01-04T09:10:00Z", BookingError.StartNotOnGrid)]
    [InlineData("2027-01-04T16:30:00Z", BookingError.OutsideOpeningHours)]
    [InlineData("2027-01-03T09:00:00Z", BookingError.OutsideOpeningHours)] // Sunday
    public async Task Refuses_a_start_that_breaks_the_rules_without_taking_the_lock(string start, BookingError expected)
    {
        var result = await BookAsync(startTime: DateTimeOffset.Parse(start, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(expected, result.Error);
        Assert.Equal(0, _sessions.Started);
    }

    [Theory]
    [InlineData("dealership")]
    [InlineData("service type")]
    [InlineData("vehicle")]
    public async Task Refuses_an_unknown_reference_without_taking_the_lock(string unknown)
    {
        var result = await BookAsync(
            dealershipId: unknown == "dealership" ? Guid.NewGuid() : DealershipId,
            serviceTypeId: unknown == "service type" ? Guid.NewGuid() : ServiceTypeId,
            vehicleId: unknown == "vehicle" ? Guid.NewGuid() : VehicleId);

        Assert.Equal(BookingError.UnknownReference, result.Error);
        Assert.Equal(0, _sessions.Started);
    }

    private Task<BookingResult> BookAsync(
        Guid? dealershipId = null, Guid? serviceTypeId = null, Guid? vehicleId = null, DateTimeOffset? startTime = null)
    {
        var useCase = new BookAppointment(new FakeQueries(_sessions), _sessions, new FixedTime(Now), NullLogger<BookAppointment>.Instance);
        return useCase.ExecuteAsync(
            new BookingRequest(dealershipId ?? DealershipId, vehicleId ?? VehicleId, serviceTypeId ?? ServiceTypeId, startTime ?? NineOClock),
            TestContext.Current.CancellationToken);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeQueries(FakeSessions sessions) : ISchedulerQueries
    {
        private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

        public Task<DealershipSchedule?> GetDealershipAsync(Guid dealershipId, CancellationToken cancellationToken)
        {
            var hours = new OpeningHours(new TimeOnly(8, 0), new TimeOnly(17, 0));
            var week = Enum.GetValues<DayOfWeek>().Where(day => day != DayOfWeek.Sunday).ToDictionary(day => day, _ => hours);
            return Task.FromResult(dealershipId == DealershipId
                ? new DealershipSchedule(DealershipId, London, new DealershipCalendar(London, week))
                : null);
        }

        public Task<ServiceTypeDetails?> GetServiceTypeAsync(
            Guid dealershipId, Guid serviceTypeId, CancellationToken cancellationToken) =>
            Task.FromResult(dealershipId == DealershipId && serviceTypeId == ServiceTypeId
                ? new ServiceTypeDetails(ServiceTypeId, "Oil change", 60, Skill)
                : null);

        public Task<Guid?> GetVehicleOwnerAsync(Guid vehicleId, CancellationToken cancellationToken) =>
            Task.FromResult(vehicleId == VehicleId ? CustomerId : (Guid?)null);

        public Task<ResourceSchedule> GetResourcesAsync(Guid dealershipId, TimeRange day, CancellationToken cancellationToken) =>
            Task.FromResult(sessions.Schedule);

        public Task<IReadOnlyList<DealershipSummary>> GetDealershipsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ServiceTypeDetails>> GetServiceTypesAsync(Guid dealershipId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AppointmentDetails?> GetAppointmentAsync(Guid appointmentId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AppointmentDetails>> GetAppointmentsAsync(
            DealershipSchedule dealership, TimeRange period, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    /// <summary>Each attempt takes the next failure from the queue: lock timeouts at the lock, the rest at save.</summary>
    private sealed class FakeSessions : IBookingSessionFactory
    {
        public ResourceSchedule Schedule { get; set; } = new([Technician], [Bay], []);

        public ResourceSchedule? ScheduleInsideLock { get; set; }

        public Queue<StorageFailure> Failures { get; } = new();

        public List<(Guid DealershipId, DateOnly LocalDate)> Locks { get; } = [];

        public List<AppointmentDetails> Saved { get; } = [];

        public int Started { get; private set; }

        public int Disposed { get; private set; }

        public Task<IBookingSession> BeginAsync(CancellationToken cancellationToken)
        {
            Started++;
            return Task.FromResult<IBookingSession>(
                new FakeSession(this, Failures.TryDequeue(out var failure) ? failure : null));
        }

        private sealed class FakeSession(FakeSessions owner, StorageFailure? failure) : IBookingSession
        {
            public Task<ResourceSchedule> LockAndLoadAsync(
                Guid dealershipId, DateOnly localDate, TimeRange day, CancellationToken cancellationToken)
            {
                owner.Locks.Add((dealershipId, localDate));
                return failure == StorageFailure.LockTimeout
                    ? throw new StorageException(failure.Value, new TimeoutException())
                    : Task.FromResult(owner.ScheduleInsideLock ?? owner.Schedule);
            }

            public Task SaveAsync(AppointmentDetails appointment, CancellationToken cancellationToken)
            {
                if (failure is { } saveFailure)
                {
                    throw new StorageException(saveFailure, new InvalidOperationException());
                }

                owner.Saved.Add(appointment);
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync()
            {
                owner.Disposed++;
                return ValueTask.CompletedTask;
            }
        }
    }
}

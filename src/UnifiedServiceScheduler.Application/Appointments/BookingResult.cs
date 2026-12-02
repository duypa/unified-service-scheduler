namespace UnifiedServiceScheduler.Application.Appointments;

/// <summary>Either the booked appointment or the reason for refusal.</summary>
public sealed record BookingResult
{
    private BookingResult(AppointmentDetails? appointment, BookingError? error)
    {
        Appointment = appointment;
        Error = error;
    }

    public AppointmentDetails? Appointment { get; }

    public BookingError? Error { get; }

    public static BookingResult Booked(AppointmentDetails appointment) => new(appointment, null);

    public static BookingResult Refused(BookingError error) => new(null, error);
}

namespace UnifiedServiceScheduler.Application.Storage;

public interface IBookingSessionFactory
{
    /// <summary>Starts a new transaction with a new database context, as every attempt needs.</summary>
    Task<IBookingSession> BeginAsync(CancellationToken cancellationToken);
}

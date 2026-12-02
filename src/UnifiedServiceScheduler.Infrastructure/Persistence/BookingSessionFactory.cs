using Microsoft.EntityFrameworkCore;
using UnifiedServiceScheduler.Application.Storage;

namespace UnifiedServiceScheduler.Infrastructure.Persistence;

internal sealed class BookingSessionFactory(IDbContextFactory<SchedulerDbContext> contextFactory) : IBookingSessionFactory
{
    public async Task<IBookingSession> BeginAsync(CancellationToken cancellationToken) =>
        await BookingSession.BeginAsync(contextFactory, cancellationToken);
}

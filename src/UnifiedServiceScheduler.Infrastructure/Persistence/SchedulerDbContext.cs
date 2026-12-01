using Microsoft.EntityFrameworkCore;

namespace UnifiedServiceScheduler.Infrastructure.Persistence;

public sealed class SchedulerDbContext(DbContextOptions<SchedulerDbContext> options) : DbContext(options);

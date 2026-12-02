using Microsoft.EntityFrameworkCore;
using UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

namespace UnifiedServiceScheduler.Infrastructure.Persistence;

public sealed class SchedulerDbContext(DbContextOptions<SchedulerDbContext> options) : DbContext(options)
{
    public DbSet<DealershipEntity> Dealerships => Set<DealershipEntity>();

    public DbSet<OpeningHoursEntity> OpeningHours => Set<OpeningHoursEntity>();

    public DbSet<SkillEntity> Skills => Set<SkillEntity>();

    public DbSet<ServiceTypeEntity> ServiceTypes => Set<ServiceTypeEntity>();

    public DbSet<TechnicianEntity> Technicians => Set<TechnicianEntity>();

    public DbSet<TechnicianSkillEntity> TechnicianSkills => Set<TechnicianSkillEntity>();

    public DbSet<ServiceBayEntity> ServiceBays => Set<ServiceBayEntity>();

    public DbSet<CustomerEntity> Customers => Set<CustomerEntity>();

    public DbSet<VehicleEntity> Vehicles => Set<VehicleEntity>();

    public DbSet<AppointmentEntity> Appointments => Set<AppointmentEntity>();

    // Exclusion, check and composite foreign key constraints are raw SQL in the BookingConstraints migration.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OpeningHoursEntity>(entity =>
        {
            entity.HasKey(hours => new { hours.DealershipId, hours.DayOfWeek });
            entity.HasOne<DealershipEntity>().WithMany().HasForeignKey(hours => hours.DealershipId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(hours => hours.DayOfWeek).HasConversion<short>();
        });

        modelBuilder.Entity<SkillEntity>().HasIndex(skill => skill.Code).IsUnique();

        modelBuilder.Entity<ServiceTypeEntity>(entity =>
        {
            entity.HasOne<DealershipEntity>().WithMany().HasForeignKey(type => type.DealershipId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SkillEntity>().WithMany().HasForeignKey(type => type.RequiredSkillId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TechnicianEntity>()
            .HasOne<DealershipEntity>().WithMany().HasForeignKey(technician => technician.DealershipId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<TechnicianSkillEntity>(entity =>
        {
            entity.HasKey(link => new { link.TechnicianId, link.SkillId });
            entity.HasOne<TechnicianEntity>().WithMany().HasForeignKey(link => link.TechnicianId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SkillEntity>().WithMany().HasForeignKey(link => link.SkillId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ServiceBayEntity>()
            .HasOne<DealershipEntity>().WithMany().HasForeignKey(bay => bay.DealershipId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<VehicleEntity>(entity =>
        {
            entity.HasOne<CustomerEntity>().WithMany().HasForeignKey(vehicle => vehicle.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(vehicle => vehicle.Vin).HasColumnType("character(17)");
            entity.HasIndex(vehicle => vehicle.Vin).IsUnique();
        });

        modelBuilder.Entity<AppointmentEntity>(entity =>
        {
            entity.HasOne<DealershipEntity>().WithMany().HasForeignKey(appointment => appointment.DealershipId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CustomerEntity>().WithMany().HasForeignKey(appointment => appointment.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<VehicleEntity>().WithMany().HasForeignKey(appointment => appointment.VehicleId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(appointment => appointment.Status).HasConversion<string>();
            entity.HasIndex(appointment => new { appointment.DealershipId, appointment.StartUtc })
                .HasDatabaseName("ix_appointments_dealership_start")
                .HasFilter("status = 'Confirmed'");
        });

        modelBuilder.UseSnakeCaseNames();
    }
}

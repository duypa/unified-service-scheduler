using UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

namespace UnifiedServiceScheduler.Infrastructure.Persistence.Seeding;

/// <summary>Invented sample data. Ids are fixed, so that samples work on every machine.</summary>
internal static class SeedData
{
    private static readonly Guid Oil = new("10000000-0000-7000-8000-000000000001");
    private static readonly Guid Brakes = new("10000000-0000-7000-8000-000000000002");
    private static readonly Guid Ev = new("10000000-0000-7000-8000-000000000003");

    private static readonly Guid Manchester = new("20000000-0000-7000-8000-000000000001");
    private static readonly Guid NewYork = new("20000000-0000-7000-8000-000000000002");
    private static readonly Guid Sydney = new("20000000-0000-7000-8000-000000000003");

    public static void AddTo(SchedulerDbContext db)
    {
        db.Skills.AddRange(
            new SkillEntity { Id = Oil, Code = "Oil" },
            new SkillEntity { Id = Brakes, Code = "Brakes" },
            new SkillEntity { Id = Ev, Code = "EV" });

        AddDealership(db, Manchester, "Manchester", "Europe/London");
        AddServiceType(db, Manchester, "30000000-0000-7000-8000-000000000101", "Oil change", 30, Oil);
        AddServiceType(db, Manchester, "30000000-0000-7000-8000-000000000102", "Brake replacement", 90, Brakes);
        AddServiceType(db, Manchester, "30000000-0000-7000-8000-000000000103", "EV diagnostics", 50, Ev);
        AddTechnician(db, Manchester, "40000000-0000-7000-8000-000000000101", "Sarah Collins", Oil);
        AddTechnician(db, Manchester, "40000000-0000-7000-8000-000000000102", "Oliver Bennett", Oil, Brakes);
        AddTechnician(db, Manchester, "40000000-0000-7000-8000-000000000103", "Emily Parker", Oil, Brakes, Ev);
        AddServiceBay(db, Manchester, "50000000-0000-7000-8000-000000000101", "Bay 1");
        AddServiceBay(db, Manchester, "50000000-0000-7000-8000-000000000102", "Bay 2");

        AddDealership(db, NewYork, "New York", "America/New_York");
        AddServiceType(db, NewYork, "30000000-0000-7000-8000-000000000201", "Oil change", 30, Oil);
        AddServiceType(db, NewYork, "30000000-0000-7000-8000-000000000202", "Brake replacement", 90, Brakes);
        AddServiceType(db, NewYork, "30000000-0000-7000-8000-000000000203", "EV diagnostics", 50, Ev);
        AddTechnician(db, NewYork, "40000000-0000-7000-8000-000000000201", "Michael Reed", Oil, Brakes);
        AddTechnician(db, NewYork, "40000000-0000-7000-8000-000000000202", "Jessica Moore", Oil, Ev);
        AddServiceBay(db, NewYork, "50000000-0000-7000-8000-000000000201", "Bay 1");
        AddServiceBay(db, NewYork, "50000000-0000-7000-8000-000000000202", "Bay 2");
        AddServiceBay(db, NewYork, "50000000-0000-7000-8000-000000000203", "Bay 3");

        AddDealership(db, Sydney, "Sydney", "Australia/Sydney");
        AddServiceType(db, Sydney, "30000000-0000-7000-8000-000000000301", "Oil change", 30, Oil);
        AddServiceType(db, Sydney, "30000000-0000-7000-8000-000000000302", "Brake replacement", 90, Brakes);
        AddServiceType(db, Sydney, "30000000-0000-7000-8000-000000000303", "EV diagnostics", 50, Ev);
        AddTechnician(db, Sydney, "40000000-0000-7000-8000-000000000301", "Lucas Wright", Oil, Brakes);
        AddTechnician(db, Sydney, "40000000-0000-7000-8000-000000000302", "Chloe Adams", Oil, Brakes, Ev);
        AddServiceBay(db, Sydney, "50000000-0000-7000-8000-000000000301", "Bay 1");
        AddServiceBay(db, Sydney, "50000000-0000-7000-8000-000000000302", "Bay 2");

        // One vehicle more than any dealership can serve at once, so that a refusal can be shown.
        AddOwner(db, "60000000-0000-7000-8000-000000000001", "Emma Wilson", "70000000-0000-7000-8000-000000000001", "SAMPLEVEH00000001");
        AddOwner(db, "60000000-0000-7000-8000-000000000002", "Jack Thompson", "70000000-0000-7000-8000-000000000002", "SAMPLEVEH00000002");
        AddOwner(db, "60000000-0000-7000-8000-000000000003", "Grace Mitchell", "70000000-0000-7000-8000-000000000003", "SAMPLEVEH00000003");
    }

    private static void AddDealership(SchedulerDbContext db, Guid id, string name, string timeZone)
    {
        db.Dealerships.Add(new DealershipEntity { Id = id, Name = name, TimeZone = timeZone });
        db.OpeningHours.AddRange(Enum.GetValues<DayOfWeek>()
            .Where(day => day != DayOfWeek.Sunday)
            .Select(day => new OpeningHoursEntity
            {
                DealershipId = id,
                DayOfWeek = day,
                OpensAt = new TimeOnly(8, 0),
                ClosesAt = new TimeOnly(17, 0),
            }));
    }

    private static void AddServiceType(
        SchedulerDbContext db, Guid dealershipId, string id, string name, int minutes, Guid skillId) =>
        db.ServiceTypes.Add(new ServiceTypeEntity
        {
            Id = new Guid(id),
            DealershipId = dealershipId,
            Name = name,
            DurationMinutes = minutes,
            RequiredSkillId = skillId,
        });

    private static void AddTechnician(
        SchedulerDbContext db, Guid dealershipId, string id, string name, params Guid[] skillIds)
    {
        var technicianId = new Guid(id);
        db.Technicians.Add(new TechnicianEntity
        {
            Id = technicianId,
            DealershipId = dealershipId,
            Name = name,
            IsActive = true,
        });
        db.TechnicianSkills.AddRange(skillIds.Select(
            skillId => new TechnicianSkillEntity { TechnicianId = technicianId, SkillId = skillId }));
    }

    private static void AddServiceBay(SchedulerDbContext db, Guid dealershipId, string id, string name) =>
        db.ServiceBays.Add(new ServiceBayEntity
        {
            Id = new Guid(id),
            DealershipId = dealershipId,
            Name = name,
            IsActive = true,
        });

    private static void AddOwner(SchedulerDbContext db, string customerId, string name, string vehicleId, string vin)
    {
        db.Customers.Add(new CustomerEntity { Id = new Guid(customerId), Name = name });
        db.Vehicles.Add(new VehicleEntity { Id = new Guid(vehicleId), CustomerId = new Guid(customerId), Vin = vin });
    }
}

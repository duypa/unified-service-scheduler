using Npgsql;

namespace UnifiedServiceScheduler.IntegrationTests.Fixtures;

/// <summary>Ids of a new dealership, with two of everything. Each test uses its own, so tests never collide.</summary>
public sealed record TestDealership(
    Guid Id, Guid SkillId, Guid ServiceTypeId, Guid Technician1, Guid Technician2, Guid ServiceBay1, Guid ServiceBay2,
    Guid CustomerId, Guid Vehicle1, Guid Vehicle2)
{
    public static async Task<TestDealership> CreateAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var dealership = new TestDealership(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await using var command = new NpgsqlCommand(
            """
            WITH d  AS (INSERT INTO dealerships VALUES (@id, 'Test', 'Europe/London')),
                 s  AS (INSERT INTO skills VALUES (@skill, @skill::text)),
                 st AS (INSERT INTO service_types VALUES (@type, @id, 'Test service', 60, @skill)),
                 t  AS (INSERT INTO technicians VALUES (@tech1, @id, 'T1', true), (@tech2, @id, 'T2', true)),
                 b  AS (INSERT INTO service_bays VALUES (@bay1, @id, 'B1', true), (@bay2, @id, 'B2', true)),
                 c  AS (INSERT INTO customers VALUES (@customer, 'Test customer'))
            INSERT INTO vehicles VALUES
                (@vehicle1, @customer, left(replace(@vehicle1::text, '-', ''), 17)),
                (@vehicle2, @customer, left(replace(@vehicle2::text, '-', ''), 17))
            """,
            connection)
        {
            Parameters =
            {
                new("id", dealership.Id),
                new("skill", dealership.SkillId),
                new("type", dealership.ServiceTypeId),
                new("tech1", dealership.Technician1),
                new("tech2", dealership.Technician2),
                new("bay1", dealership.ServiceBay1),
                new("bay2", dealership.ServiceBay2),
                new("customer", dealership.CustomerId),
                new("vehicle1", dealership.Vehicle1),
                new("vehicle2", dealership.Vehicle2),
            },
        };
        await command.ExecuteNonQueryAsync(cancellationToken);

        return dealership;
    }
}

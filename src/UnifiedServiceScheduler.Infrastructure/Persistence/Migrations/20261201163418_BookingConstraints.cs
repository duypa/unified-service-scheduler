using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedServiceScheduler.Infrastructure.Persistence.Migrations
{
    /// <summary>The rules that the database enforces, whatever the application does. Raw SQL, and tested by name.</summary>
    public partial class BookingConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Lets a GiST index compare a uuid with "=" beside a range with "&&".
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");

            // No double booking. Half-open ranges, so back-to-back appointments are accepted.
            migrationBuilder.Sql(
                """
                ALTER TABLE appointments
                  ADD CONSTRAINT ex_appointments_technician EXCLUDE USING gist (
                    technician_id WITH =, tstzrange(start_utc, end_utc, '[)') WITH &&) WHERE (status = 'Confirmed'),
                  ADD CONSTRAINT ex_appointments_service_bay EXCLUDE USING gist (
                    service_bay_id WITH =, tstzrange(start_utc, end_utc, '[)') WITH &&) WHERE (status = 'Confirmed'),
                  ADD CONSTRAINT ex_appointments_vehicle EXCLUDE USING gist (
                    vehicle_id WITH =, tstzrange(start_utc, end_utc, '[)') WITH &&) WHERE (status = 'Confirmed');
                """);

            // An appointment cannot mix dealerships. The unique constraints are what the foreign keys refer to.
            migrationBuilder.Sql(
                """
                ALTER TABLE service_types ADD CONSTRAINT uq_service_types_id_dealership UNIQUE (id, dealership_id);
                ALTER TABLE technicians   ADD CONSTRAINT uq_technicians_id_dealership   UNIQUE (id, dealership_id);
                ALTER TABLE service_bays  ADD CONSTRAINT uq_service_bays_id_dealership  UNIQUE (id, dealership_id);

                ALTER TABLE appointments
                  ADD CONSTRAINT fk_appointments_service_type
                    FOREIGN KEY (service_type_id, dealership_id) REFERENCES service_types (id, dealership_id),
                  ADD CONSTRAINT fk_appointments_technician
                    FOREIGN KEY (technician_id, dealership_id) REFERENCES technicians (id, dealership_id),
                  ADD CONSTRAINT fk_appointments_service_bay
                    FOREIGN KEY (service_bay_id, dealership_id) REFERENCES service_bays (id, dealership_id);
                """);

            // An empty range overlaps nothing, so without the time order check it would avoid the rules above.
            migrationBuilder.Sql(
                """
                ALTER TABLE appointments
                  ADD CONSTRAINT ck_appointments_time_order CHECK (end_utc > start_utc),
                  ADD CONSTRAINT ck_appointments_status     CHECK (status IN ('Confirmed', 'Cancelled')),
                  ADD CONSTRAINT ck_appointments_cancelled  CHECK ((status = 'Cancelled') = (cancelled_utc IS NOT NULL));

                ALTER TABLE service_types
                  ADD CONSTRAINT ck_service_types_duration CHECK (duration_minutes > 0);

                ALTER TABLE opening_hours
                  ADD CONSTRAINT ck_opening_hours_day_of_week CHECK (day_of_week BETWEEN 0 AND 6),
                  ADD CONSTRAINT ck_opening_hours_time_order  CHECK (closes_at > opens_at);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new System.NotSupportedException("Removing these constraints would allow double booking.");
    }
}

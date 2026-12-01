-- Target schema for docs/system-design.md sections 6 and 7, executed as-is to prove it is valid.
\set ON_ERROR_STOP 1
CREATE EXTENSION IF NOT EXISTS btree_gist;

CREATE TABLE dealerships (
  id        uuid PRIMARY KEY DEFAULT uuidv7(),
  name      text NOT NULL,
  time_zone text NOT NULL
);

CREATE TABLE opening_hours (
  dealership_id uuid     NOT NULL REFERENCES dealerships,
  day_of_week   smallint NOT NULL CHECK (day_of_week BETWEEN 0 AND 6),
  opens_at      time     NOT NULL,
  closes_at     time     NOT NULL,
  PRIMARY KEY (dealership_id, day_of_week),
  CHECK (closes_at > opens_at)
);

CREATE TABLE skills (
  id   uuid PRIMARY KEY DEFAULT uuidv7(),
  code text NOT NULL UNIQUE
);

CREATE TABLE service_types (
  id                uuid PRIMARY KEY DEFAULT uuidv7(),
  dealership_id     uuid NOT NULL REFERENCES dealerships,
  name              text NOT NULL,
  duration_minutes  int  NOT NULL CHECK (duration_minutes > 0),
  required_skill_id uuid NOT NULL REFERENCES skills,
  UNIQUE (id, dealership_id)
);

CREATE TABLE technicians (
  id            uuid    PRIMARY KEY DEFAULT uuidv7(),
  dealership_id uuid    NOT NULL REFERENCES dealerships,
  name          text    NOT NULL,
  is_active     boolean NOT NULL DEFAULT true,
  UNIQUE (id, dealership_id)
);

CREATE TABLE technician_skills (
  technician_id uuid REFERENCES technicians,
  skill_id      uuid REFERENCES skills,
  PRIMARY KEY (technician_id, skill_id)
);

CREATE TABLE service_bays (
  id            uuid    PRIMARY KEY DEFAULT uuidv7(),
  dealership_id uuid    NOT NULL REFERENCES dealerships,
  name          text    NOT NULL,
  is_active     boolean NOT NULL DEFAULT true,
  UNIQUE (id, dealership_id)
);

CREATE TABLE customers (
  id   uuid PRIMARY KEY DEFAULT uuidv7(),
  name text NOT NULL
);

CREATE TABLE vehicles (
  id          uuid     PRIMARY KEY DEFAULT uuidv7(),
  customer_id uuid     NOT NULL REFERENCES customers,
  vin         char(17) NOT NULL UNIQUE
);

CREATE TABLE appointments (
  id              uuid        PRIMARY KEY DEFAULT uuidv7(),
  dealership_id   uuid        NOT NULL REFERENCES dealerships,
  customer_id     uuid        NOT NULL REFERENCES customers,
  vehicle_id      uuid        NOT NULL REFERENCES vehicles,
  service_type_id uuid        NOT NULL,
  technician_id   uuid        NOT NULL,
  service_bay_id  uuid        NOT NULL,
  start_utc       timestamptz NOT NULL,
  end_utc         timestamptz NOT NULL,
  status          text        NOT NULL,
  created_utc     timestamptz NOT NULL,
  cancelled_utc   timestamptz,
  CONSTRAINT fk_appointments_service_type FOREIGN KEY (service_type_id, dealership_id) REFERENCES service_types (id, dealership_id),
  CONSTRAINT fk_appointments_technician   FOREIGN KEY (technician_id, dealership_id)   REFERENCES technicians (id, dealership_id),
  CONSTRAINT fk_appointments_service_bay  FOREIGN KEY (service_bay_id, dealership_id)  REFERENCES service_bays (id, dealership_id),
  CONSTRAINT ck_appointments_time_order CHECK (end_utc > start_utc),
  CONSTRAINT ck_appointments_status     CHECK (status IN ('Confirmed', 'Cancelled')),
  CONSTRAINT ck_appointments_cancelled  CHECK ((status = 'Cancelled') = (cancelled_utc IS NOT NULL)),
  CONSTRAINT ex_appointments_technician  EXCLUDE USING gist (technician_id WITH =,  tstzrange(start_utc, end_utc, '[)') WITH &&) WHERE (status = 'Confirmed'),
  CONSTRAINT ex_appointments_service_bay EXCLUDE USING gist (service_bay_id WITH =, tstzrange(start_utc, end_utc, '[)') WITH &&) WHERE (status = 'Confirmed'),
  CONSTRAINT ex_appointments_vehicle     EXCLUDE USING gist (vehicle_id WITH =,     tstzrange(start_utc, end_utc, '[)') WITH &&) WHERE (status = 'Confirmed')
);

CREATE INDEX ix_appointments_dealership_start ON appointments (dealership_id, start_utc) WHERE status = 'Confirmed';

CREATE TABLE idempotency_keys (
  key            text        PRIMARY KEY CHECK (length(key) BETWEEN 1 AND 255),
  request_hash   bytea       NOT NULL,
  appointment_id uuid        NOT NULL REFERENCES appointments,
  created_utc    timestamptz NOT NULL
);

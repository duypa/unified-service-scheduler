# System Design — Unified Service Scheduler

**Scenario:** A — The Unified Service Scheduler (Domain: Ownership)
**Implemented layer:** Backend (REST API + PostgreSQL). Client is stubbed via OpenAPI / Swagger UI, `requests.http` and cURL.
**Status:** Draft v0.1 — to be refined during implementation.

---

## 1. Problem statement

Dealerships book service appointments manually, which leads to double-booked bays, technicians
assigned to jobs they are not qualified for, and no single source of truth. The scheduler must let
a user book an appointment for a vehicle, service type and dealership at a desired time, and only
confirm it if **a service bay and a qualified technician are both free for the entire duration**.

The hard part is not CRUD; it is **correctness under concurrency**. Two advisors booking the last
free slot at the same moment must never both succeed.

## 2. Architecture overview

```mermaid
flowchart LR
    subgraph Clients
        UI["Booking UI (stubbed)<br/>Swagger UI · requests.http · cURL"]
    end

    subgraph API["UnifiedServiceScheduler.Api (ASP.NET Core, .NET 10)"]
        EP["Minimal API endpoints<br/>validation · ProblemDetails · idempotency"]
        SVC["Booking & Availability services"]
        DOM["Domain scheduling logic<br/>(pure: slots, overlap, resource selection)"]
        EP --> SVC --> DOM
    end

    subgraph Data
        PG[("PostgreSQL 17<br/>exclusion constraints<br/>(btree_gist)")]
    end

    subgraph Observability
        OTEL["OpenTelemetry SDK<br/>traces · metrics · logs"]
        DASH["Aspire Dashboard<br/>(OTLP receiver + UI)"]
    end

    UI -- "HTTPS / JSON" --> EP
    SVC -- "EF Core / Npgsql" --> PG
    API -. "OTLP" .-> DASH
    OTEL -.- API
```

A single deployable service (modular monolith) is the right size for this problem. Module
boundaries (Domain / Infrastructure / Api) are kept clean so that scheduling could later be split
out or scaled independently without rewriting the logic.

## 3. Components

| Component | Responsibility |
|---|---|
| **Api** | HTTP surface: routing, request validation, ProblemDetails error mapping, `Idempotency-Key` handling, OpenAPI document, health checks, telemetry setup. Endpoints are thin. |
| **Booking service** | Orchestrates a booking: load reference data, compute availability for the requested window, select resources, persist in a transaction, retry on constraint conflict, return 201 / 409. |
| **Availability service** | Computes open start times for a dealership, service type and date. |
| **Domain** | Entities and pure scheduling functions: half-open interval overlap, slot generation within opening hours, technician qualification, resource selection policy. No framework dependencies; fully unit-tested. |
| **Infrastructure** | EF Core `DbContext`, entity configurations, migrations (including raw-SQL exclusion constraints), seed data, mapping of PostgreSQL error `23P01` to a domain conflict. |
| **PostgreSQL** | System of record. Exclusion constraints guarantee no overlapping confirmed appointments per technician and per bay, even under concurrent writes. |
| **Aspire Dashboard** | Local UI for traces, metrics and structured logs received over OTLP. |

## 4. Data model

```mermaid
erDiagram
    DEALERSHIP ||--o{ SERVICE_BAY : has
    DEALERSHIP ||--o{ TECHNICIAN : employs
    DEALERSHIP ||--o{ SERVICE_TYPE : offers
    TECHNICIAN }o--o{ SKILL : "qualified in"
    SERVICE_TYPE }o--|| SKILL : requires
    CUSTOMER ||--o{ VEHICLE : owns
    APPOINTMENT }o--|| DEALERSHIP : at
    APPOINTMENT }o--|| CUSTOMER : for
    APPOINTMENT }o--|| VEHICLE : services
    APPOINTMENT }o--|| SERVICE_TYPE : of
    APPOINTMENT }o--|| TECHNICIAN : "assigned to"
    APPOINTMENT }o--|| SERVICE_BAY : "uses"

    DEALERSHIP { uuid id string name string time_zone time opens_at time closes_at }
    SERVICE_TYPE { uuid id string name int duration_minutes uuid required_skill_id }
    APPOINTMENT { uuid id timestamptz start_utc timestamptz end_utc string status string idempotency_key timestamptz created_utc }
```

Key constraints on `appointments`:

```sql
CREATE EXTENSION IF NOT EXISTS btree_gist;

ALTER TABLE appointments ADD CONSTRAINT ex_appointments_technician_no_overlap
  EXCLUDE USING gist (technician_id WITH =, tstzrange(start_utc, end_utc, '[)') WITH &&)
  WHERE (status = 'Confirmed');

ALTER TABLE appointments ADD CONSTRAINT ex_appointments_bay_no_overlap
  EXCLUDE USING gist (service_bay_id WITH =, tstzrange(start_utc, end_utc, '[)') WITH &&)
  WHERE (status = 'Confirmed');

CREATE UNIQUE INDEX ux_appointments_idempotency_key ON appointments (idempotency_key)
  WHERE idempotency_key IS NOT NULL;
```

Half-open ranges (`[)`) mean a 09:00–10:00 job and a 10:00–11:00 job do not conflict.
Cancelled appointments are excluded from the constraint, so their time is released.

## 5. API

| Method & path | Purpose | Success | Errors |
|---|---|---|---|
| `GET /api/dealerships` | List dealerships | 200 | — |
| `GET /api/dealerships/{id}/service-types` | Service types offered | 200 | 404 |
| `GET /api/dealerships/{id}/availability?serviceTypeId=&date=` | Open start times for a day | 200 | 400, 404 |
| `POST /api/appointments` | Book an appointment | 201 (+ `Location`), 200 on idempotent replay | 400, 404, 409, 422 |
| `GET /api/appointments/{id}` | Appointment details | 200 | 404 |
| `POST /api/appointments/{id}/cancel` | Cancel and release resources | 200 | 404, 409 (already cancelled) |

Example booking request:

```json
POST /api/appointments
Idempotency-Key: 6f1c2a7e-...
{
  "dealershipId": "…",
  "customerId": "…",
  "vehicleId": "…",
  "serviceTypeId": "…",
  "startTime": "2026-12-03T09:00:00+07:00"
}
```

409 response (ProblemDetails) includes `alternativeStartTimes` with up to 3 nearby open slots, so
a client can recover without another round trip.

## 6. Data flow — booking

```mermaid
sequenceDiagram
    autonumber
    participant C as Client
    participant A as API endpoint
    participant B as BookingService
    participant D as Domain logic
    participant DB as PostgreSQL

    C->>A: POST /api/appointments (Idempotency-Key)
    A->>A: Validate payload
    A->>B: Book(request)
    B->>DB: Idempotency key seen? 
    alt key already used
        DB-->>B: existing appointment
        B-->>C: 200 OK (original appointment)
    end
    B->>DB: Load dealership, service type, vehicle, technicians, bays,<br/>confirmed appointments overlapping [start, end)
    B->>D: Select free bay + free qualified technician
    alt no candidate pair
        D-->>B: none
        B-->>C: 409 Conflict + alternative start times
    else candidate found
        B->>DB: BEGIN; INSERT appointment; COMMIT
        alt exclusion_violation (23P01) — someone booked first
            DB-->>B: conflict
            B->>D: next candidate pair (max 3 attempts)
        else success
            DB-->>B: committed
            B-->>C: 201 Created
        end
    end
```

Availability (`GET …/availability`) follows the same read path: one query loads the day's
confirmed appointments for the dealership; slot generation runs in memory in the Domain layer.

## 7. Concurrency and consistency strategy

| Option considered | Verdict |
|---|---|
| Check-then-insert in application code only | **Rejected** — race condition; two requests can both see the slot as free. |
| `SERIALIZABLE` transaction isolation | Works, but causes broad serialization failures under load and needs retry everywhere. |
| Pessimistic row locks (`SELECT … FOR UPDATE` on technician/bay rows) | Works, but serialises all bookings for a resource and is easy to get wrong. |
| **PostgreSQL exclusion constraints** | **Chosen.** The invariant "no overlapping confirmed bookings per resource" is declared once and enforced by the database atomically. The app does a fast pre-check for good UX and retries with another candidate on `23P01`. |

## 8. Technology choices

| Technology | Why |
|---|---|
| **.NET 10 / ASP.NET Core Minimal APIs** | Current LTS release; high performance; minimal ceremony; strong typing; my primary stack, so time goes into design and quality rather than syntax. |
| **PostgreSQL 17** | Exclusion constraints and range types solve double booking declaratively; mature, open source, runs anywhere in Docker; available as a managed service on every major cloud. |
| **EF Core 10 + Npgsql** | Productive mapping and migrations; raw SQL where EF has no abstraction (exclusion constraints). |
| **Docker / docker-compose** | Reviewers run the whole system with one command and no local SDK or database. |
| **OpenTelemetry + Aspire Dashboard** | Vendor-neutral telemetry; the same instrumentation exports to Azure Monitor, Grafana, Datadog etc. in production. |
| **Serilog** | Structured logging with enrichment; JSON output for log pipelines. |
| **xUnit + Testcontainers** | Fast unit tests for pure logic; integration tests against real PostgreSQL so constraint behaviour is actually tested, not mocked. |

## 9. Observability

- **Logs:** structured JSON (Serilog), enriched with trace id, span id, dealership id and appointment id. Booking outcomes logged at Information; conflicts at Warning with reason; unexpected errors at Error with exception.
- **Traces:** OpenTelemetry spans for incoming HTTP requests and database calls, plus a custom `BookAppointment` span with attributes (dealership, service type, attempt count, outcome).
- **Metrics** (custom `Meter` "UnifiedServiceScheduler"):
  - `scheduler.appointments.booked` (counter, by dealership and service type)
  - `scheduler.appointments.conflicts` (counter, by reason: `no_capacity`, `concurrent_conflict`)
  - `scheduler.booking.duration` (histogram, ms)
  - `scheduler.availability.duration` (histogram, ms)
  - plus built-in ASP.NET Core and runtime metrics.
- **Health:** `/health/live` (process up) and `/health/ready` (database reachable) for container orchestrators.
- **Local:** everything visible in the Aspire Dashboard (`http://localhost:18888`).
- **Production alerting ideas:** p95 booking latency SLO, conflict rate spike, readiness failures.

## 10. Scalability, performance and reliability

- **Stateless API** — scales horizontally behind a load balancer; correctness does not depend on in-process locks.
- **Indexes** — `(dealership_id, start_utc)` for day queries; GiST indexes created by the exclusion constraints serve overlap lookups.
- **Partitioning** — all scheduling is per dealership, a natural partition / shard key if volume grows.
- **Read scaling** — availability queries can move to read replicas or a short-TTL cache invalidated on booking.
- **Idempotency** — safe client retries on network failures without double bookings.
- **Graceful conflict handling** — bounded retries, then a 409 with alternatives.
- **Future event-driven extension** — publish `AppointmentConfirmed` / `AppointmentCancelled` via a transactional outbox for notifications, DMS and CRM integration.

## 11. Assumptions

1. Service duration is defined by the service type (e.g. oil change 60 min).
2. A technician is qualified if they hold the skill required by the service type.
3. Any bay at the dealership can host any service (bay types are a future extension).
4. Each dealership has one daily opening window and an IANA time zone; appointments must start and end inside it. Slot granularity is 15 minutes.
5. Technicians are available during all opening hours (no shifts, breaks or leave in v1).
6. Customers and vehicles already exist (seeded); a vehicle must belong to the customer making the booking.
7. Bookings in the past are rejected; the system clock comes from `TimeProvider`.
8. The system assigns the technician and bay; the customer does not choose them (v1).
9. Authentication / authorisation are out of scope; noted as future work.

## 12. Out of scope / future work

Authentication and roles, technician shifts and leave, bay types and equipment, multi-job
appointments, rescheduling, notifications, frontend UI, multi-region deployment.

## 13. How GenAI was used in the design phase

*(Draft — to be completed by the developer.)*

- Used Claude (chat) as a design partner to analyse the brief against the four scenarios and
  choose Scenario A for its concurrency challenge.
- Asked the AI to propose an architecture, then challenged it on: reviewer setup friction
  (Docker vs local database), the concurrency strategy (compared check-then-insert,
  serializable isolation, row locks and exclusion constraints), and runtime version.
- Verified the AI's claims (e.g. PostgreSQL exclusion-constraint syntax, .NET support
  lifecycle) against official documentation before accepting them.
- Captured the agreed decisions in `CLAUDE.md` so the coding agent works within the design
  instead of inventing its own.

See `docs/ai-log.md` for the detailed log.

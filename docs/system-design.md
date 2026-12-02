# System Design: Unified Service Scheduler

**Scenario A** (domain: Ownership). The whole system is designed and the **backend is implemented**. The
web app is designed only: the OpenAPI contract, Swagger UI and step-by-step test scenarios take its place.

## 1. Overview

An online booking system that replaces manual booking of service appointments at dealerships. A car
owner, or a service advisor on their behalf, chooses a vehicle, dealership and service type, sees the
times that can be booked, and picks one. The system confirms only if **a service bay and a qualified
technician are both free for the entire service**, then assigns them.

**The main problem is concurrency:** several users may try to book the last free technician or bay at the
same moment. Section 6 explains the solution.

## 2. Requirements and assumptions

**Acceptance criteria.** The brief's three core requirements for Scenario A, all met by the backend.

| ID | Acceptance criterion (brief) | How it is met | Evidence |
|---|---|---|---|
| AC-1 | **Resource-constrained booking:** a user requests a service appointment for a specific vehicle, service type and dealership at a desired time | `POST /api/v1/appointments` with `vehicleId`, `serviceTypeId`, `dealershipId` and `startTime` | [Scenarios](../TEST-SCENARIOS.md) B1–B6; booking tests |
| AC-2 | **Real-time availability check:** before confirming, both a service bay and a qualified technician are available for the entire service duration | Checked in the booking transaction, after the dealership-and-day lock, on current data; exclusion constraints in PostgreSQL enforce it again (section 6) | Scenarios B4, F1–F3; concurrency and constraint tests |
| AC-3 | **Confirmed appointment record:** on success, a persistent appointment record associates the customer, vehicle, technician and service bay | A row in PostgreSQL holding all four, returned with `201` and by `GET /api/v1/appointments/{id}` | Scenarios B1–B2; booking tests |

**Functional requirements**

| ID | Requirement | Source | Status |
|---|---|---|---|
| FR-1 | List dealerships, their service types, and the times that can be booked | Assumption: to choose a desired time | Built |
| FR-2 | Request an appointment for a vehicle, service type, dealership and time | AC-1 | Built |
| FR-3 | Before confirming, check that a bay **and** a qualified technician are free for the entire duration | AC-2 | Built |
| FR-4 | Save an appointment linking customer, vehicle, technician and bay | AC-3 | Built |
| FR-5 | Never double-book a technician or bay, even with simultaneous requests | AC-2, for many users | Built |
| FR-6 | Never book one vehicle for overlapping appointments | Assumption | Built |
| FR-7 | View an appointment | Assumption | Built |
| FR-8 | Cancel an appointment; retry a request safely | Assumption | Designed only |
| FR-9 | Web app | Brief: the other service layer | Designed only. As the brief allows, the OpenAPI contract, Swagger UI and [test scenarios](../TEST-SCENARIOS.md) take its place |
| FR-10 | Account and sign-in, "my appointments", email or SMS confirmation | Assumption | Designed only |
| FR-11 | List a dealership's upcoming appointments, or one local date's, with technician and bay: a service advisor's view | Assumption: also shows that a booking was saved | Built |

**Non-functional** (numbers are assumed design targets, not measurements)

- **Correctness:** no double booking, and no refusal while a suitable pair is free.
- **Capacity:** 5,000 dealerships × 60 bookings a day: about 8 bookings/s, **42/s at peak**, 830 reads/s.
- **Performance:** p95 below 300 ms for booking and 200 ms for listing times.
- **Reliability:** 99.9% availability; a confirmed booking survives the loss of one server.
- **Global:** a time zone per dealership, daylight saving, Unicode names.

**Assumptions**

1. Users need an account before booking. Accounts, customers and vehicles are managed outside the scheduler, which keeps a local copy (seeded here). A vehicle has one owner, who is the customer.
2. One appointment uses one technician and one bay for its full duration.
3. Each service type has its own duration and one required skill, whatever the car. The end time is saved on the appointment, so a later change of duration does not affect it.
4. Technicians and bays are independent: any technician can work in any bay at their dealership, so either can run out first.
5. Technicians work all opening hours. Shifts, leave and public holidays are future work.
6. The system assigns the technician and bay; the user does not choose them.
7. Appointments start every 15 minutes, in the future, within 90 days, and fit within one day's opening hours.
8. Seeing a time does not reserve it. There is no payment step, so a temporary hold is unnecessary.

## 3. Architecture

```mermaid
flowchart LR
    User(["Car owner or<br/>service advisor"]) --> Web["Web app<br/>React"]
    Web -- "HTTPS, JSON" --> Api
    subgraph Backend["Scheduler API (.NET 10)"]
        Api["Api"] --> App["Application"] --> Dom["Domain"]
        Inf["Infrastructure"] -. "implements ports" .-> App
    end
    Inf -- "SQL" --> Pg[("PostgreSQL 18")]
    Dms["DMS / CRM"] -. "customers, vehicles" .-> Backend
    Idp["Identity provider"] -. "tokens" .-> Backend
    Backend -. "events" .-> Notify["Notifications"]
    Backend -. "telemetry" .-> Mon["Monitoring"]
    classDef built fill:#d9f2e3,stroke:#1b7f4b,color:#10291c
    class Api,App,Dom,Inf,Pg built
```

Green parts are built. One deployable service is enough for this load, and booking needs all of its data
in one transaction.

## 4. Components

| Component | Role | Status |
|---|---|---|
| **Web app** | Booking screens. On "time taken", reloads the list and keeps the user's choices. Shows times in the dealership's zone | Designed only |
| **Api** | HTTP, request validation, error responses, OpenAPI, telemetry setup. No business rules | Built |
| **Application** | One use case per class; controls the booking transaction | Built |
| **Domain** | Pure scheduling rules: overlap, opening hours, qualification, selection | Built |
| **Infrastructure** | EF Core, locking, constraint errors, migrations, seed data | Built |
| **PostgreSQL** | System of record; final authority on double booking | Built |
| **DMS / CRM** | Source of customers and vehicles (dealer management system) | Seed data |
| **Identity provider** | Accounts, sign-in and roles | Designed only |
| **Notifications** | Email or SMS, sent after the booking commits | Designed only |
| **Monitoring** | Stores logs, metrics and traces | Console output |

## 5. Data flow

1. The user chooses a vehicle, dealership, service type and date.
2. `GET availability` returns times when at least one qualified technician and one bay are free. It takes
   no lock, so it may be slightly out of date.
3. The user picks a time and the web app sends `POST appointments`, which **checks again**:

```mermaid
sequenceDiagram
    autonumber
    participant C as Client
    participant A as API
    participant P as PostgreSQL
    C->>A: POST /api/v1/appointments
    A->>A: Validate request and business rules
    A->>P: BEGIN, lock dealership and day
    Note over A,P: Other bookings for this dealership and day wait here
    A->>P: Read qualified technicians, bays and existing appointments
    A->>A: Select a free technician and bay
    alt none free
        A->>P: ROLLBACK
        A-->>C: 409 Conflict
    else pair found
        A->>P: INSERT appointment, COMMIT
        A-->>C: 201 Created
    end
```

4. On 409 the client reloads the list and the user chooses another time.

## 6. Key problem: concurrent booking

**Problem.** Emma and Jack both see 09:00 as free, and only one technician and bay are left. Checking and
then inserting is unsafe, because both checks can pass before either insert.

**Solution: two layers.**

| Layer | What it does | Why it is not enough alone |
|---|---|---|
| **1. Lock on dealership and day** (`pg_advisory_xact_lock`) | Bookings for the same dealership and day take turns, so each reads current data | Works only if every writer uses it, and does not cover one vehicle at two dealerships |
| **2. Exclusion constraints** | PostgreSQL rejects overlapping bookings for a technician, bay or vehicle | Safe, but users who pick the same pair collide and are refused while others are free |

```sql
CONSTRAINT ex_appointments_technician EXCLUDE USING gist (
  technician_id WITH =,                              -- same technician
  tstzrange(start_utc, end_utc, '[)') WITH &&        -- overlapping time; end is excluded
) WHERE (status = 'Confirmed')                       -- cancelled bookings release their time
-- and the same for service_bay_id and vehicle_id
```

The lock makes booking **fair and predictable**; the constraints make double booking **impossible**.

**Why dealership and day?** Bookings that could take the same technician or bay must share a lock.
Service type is too narrow, because services share technicians and bays. Start time is too narrow, because
09:00–10:00 and 09:30–10:30 overlap. Locking every 15-minute slot is also correct, but needs several locks
taken in order. An appointment never crosses days (assumption 7), so one lock per dealership and day is
enough. Only confirming takes the lock; viewing times does not. Tests:
[`spikes/booking-concurrency`](spikes/booking-concurrency/).

**Related decisions**

| Topic | Decision |
|---|---|
| Selection | Technician with the fewest skills, then least busy that day, then id, so specialists stay free. Bay by name, then id |
| Isolation | READ COMMITTED, with reads after the lock as separate statements so that they see the latest data |
| Failures | Lock wait over 2 s: 503. Deadlock: retry in a new transaction, 3 attempts at most. Vehicle conflict: 409, never retried |
| Safe retry (designed only) | Optional `Idempotency-Key`, stored with a request hash in the booking transaction. Same key and body: original appointment. Different body: 422 |
| Integrity | Composite foreign keys stop an appointment from mixing dealerships; `CHECK (end_utc > start_utc)` stops empty ranges, which would avoid the overlap rule |
| Time | Stored in UTC; opening hours in local time with an IANA zone; a request without a time offset is rejected |

## 7. Data model and API

```mermaid
erDiagram
    DEALERSHIP ||--o{ OPENING_HOURS : has
    DEALERSHIP ||--o{ SERVICE_BAY : has
    DEALERSHIP ||--o{ TECHNICIAN : employs
    DEALERSHIP ||--o{ SERVICE_TYPE : offers
    TECHNICIAN }o--o{ SKILL : holds
    SERVICE_TYPE }o--|| SKILL : requires
    CUSTOMER ||--o{ VEHICLE : owns
    APPOINTMENT }o--|| CUSTOMER : for
    APPOINTMENT }o--|| VEHICLE : services
    APPOINTMENT }o--|| SERVICE_TYPE : "is of"
    APPOINTMENT }o--|| TECHNICIAN : "assigned to"
    APPOINTMENT }o--|| SERVICE_BAY : uses
    APPOINTMENT ||--o| IDEMPOTENCY_KEY : "created with"
```

Base path `/api/v1`. Errors are Problem Details (RFC 9457) with a stable `code` and a `traceId`.

| Endpoint | Success | Errors |
|---|---|---|
| `GET /dealerships` | 200 | |
| `GET /dealerships/{id}/service-types` | 200 | 404 |
| `GET /dealerships/{id}/availability?serviceTypeId=&date=` | 200 | 400, 404, 422 |
| `POST /appointments` with `dealershipId`, `vehicleId`, `serviceTypeId`, `startTime` | 201 | 400, 409, 422, 503 |
| `GET /appointments/{id}` | 200 | 404 |
| `GET /dealerships/{id}/appointments`, optional `?date=` | 200 | 400, 404 |
| `POST /appointments/{id}/cancel` (designed only) | 200, also if already cancelled | 404, 409 |

| Status | Codes |
|---|---|
| 400 | `invalid_request` |
| 404 | `not_found` (id in the path) |
| 409 | `no_capacity`, `vehicle_already_booked`; designed only: `appointment_already_started` |
| 422 | `unknown_reference` (id in the body or query), `start_in_past`, `start_too_far_ahead`, `start_not_on_grid`, `outside_opening_hours`; designed only: `idempotency_key_reused` |
| 503 | `booking_busy`, `database_unavailable` |

## 8. Technology choices

| Technology | Why |
|---|---|
| **PostgreSQL 18** | Exclusion constraints on time ranges reject an overlapping booking of a technician, bay or vehicle on the appointment row itself, so the database has the final word even if application code is wrong. Advisory locks provide the dealership-and-day lock without a lock table. Mature, open source, and offered as a managed service by every major cloud |
| **.NET 10, ASP.NET Core Minimal APIs** | Long-term support until November 2028; fast, and runs in a small Linux container. Endpoints only translate HTTP to use cases, which Minimal APIs do with little code; typed results are checked by the compiler and describe each response in OpenAPI |
| **EF Core 10 with Npgsql** | Typed queries and versioned migrations, with raw SQL where precision matters: the lock and the constraints |
| **React, TypeScript** (designed only) | Widely used for responsive web apps; client types generated from the OpenAPI contract |
| **OpenAPI, Swagger UI** | The contract is generated from the code, so it cannot drift; Swagger UI lets anyone try the API without a client |
| **OpenTelemetry, `ILogger`** | Vendor-neutral standard for logs, traces and metrics, built into .NET; exported to any monitoring backend by configuration |
| **xUnit, Testcontainers** | Tests run on real PostgreSQL 18, where the constraints and locks live |
| **Docker Compose** | One command creates the database, adds sample data and starts the API |

## 9. Observability

- **Logs:** structured JSON with trace id, dealership id and outcome. No names, contact details or VINs.
- **Traces:** HTTP and database spans, plus a `BookAppointment` span with outcome, attempts and lock wait,
  so any failed booking can be explained from its trace id.
- **Metrics:** `scheduler.bookings` (by outcome), `scheduler.booking.duration`,
  `scheduler.booking.lock_wait`, `scheduler.booking.retries`, `scheduler.constraint_violations`.
- **Health:** `/health/live` (process) and `/health/ready` (database).
- **Alerts:** booking error rate; p95 above target; lock wait above 500 ms; and **any technician or bay
  constraint violation**, which means something is writing without the lock.
- **Demo and production:** console output locally; OTLP export to a monitoring backend by configuration.

## 10. Build for the future

| Quality | Approach |
|---|---|
| **Scalability** | Stateless API behind a load balancer. Then read replicas for availability, archiving of old rows, and one database per region |
| **Performance** | One query per availability request; partial index on confirmed appointments; nothing slow inside the lock |
| **Reliability** | Synchronous standby and point-in-time backups; migrations run as a separate step before rollout; notifications use an outbox so they can neither delay nor lose a booking |
| **Maintainability** | Pure Domain, unit-tested without a database. Shifts or leave can be added as extra busy intervals. Tests cover each requirement, including 20 requests for 1 place (1 succeeds) and 10 requests for 10 places (all succeed) |
| **Security** | Not built, so the service must not be exposed publicly. Planned: OIDC sign-in; owners reach only their own vehicles and appointments, advisors only their dealership; rate limits; least-privilege database role |

## 11. How GenAI was used, and how quality is ensured

Claude Code reviewed a first AI draft, ran experiments and wrote this version, while the owner directed,
questioned and decided.

### Way of working

The owner directs and approves; the AI proposes, implements and proves.

```mermaid
flowchart LR
    R["Agree requirements<br/>and design"] --> P["Approve phased plan"] --> I["AI implements<br/>one phase"]
    I --> E["AI runs exit check,<br/>shows evidence"] --> V{"Owner reviews"}
    V -- "changes" --> I
    V -- "approved" --> C["Log, commit"] --> N["Next phase"]
```

| Control | How it protects quality |
|---|---|
| **Instructions** ([`CLAUDE.md`](../CLAUDE.md)) | Rules that must not be broken, so the AI works within the design |
| **Phased plan** ([`implementation-plan.md`](implementation-plan.md)) | Small steps, each with tests and an exit check; nothing starts before the last phase is approved |
| **Evidence, not claims** | The AI reports commands, results and what it did not verify |
| **Tests that can fail** | Protections are removed on purpose to prove that the tests notice |
| **Owner review** | The owner questions, tests by hand, and commits only what is approved |
| **AI log** ([`ai-log.md`](ai-log.md)) | Records AI mistakes, who found them, and what changed |

### What this found in the design phase

| What happened | Found by | Result |
|---|---|---|
| The first design could refuse valid bookings, and its planned test could not detect it | Claude Code, proved by experiment | 40 of 150 booked became 150 of 150 |
| The AI expected random retries to fail | Experiment | It was wrong: they work, with slow outliers |
| The AI left the frontend out of the design | Owner | The design covers the whole system |
| The AI's refusal flow returned alternative times | Owner's user journey (show only times that can be booked) | Feature became redundant and was removed |
| The AI claimed SQL Server could not declare the overlap rule | Owner's questions | Wrong: slot rows can. Corrected before PostgreSQL was chosen |
| The AI locked the whole dealership | Owner questioned it; alternatives were tested | Narrowed to dealership and day. Locking service type or start time refused half of valid bookings in the cases where they fail |
| Guest booking or accounts | Owner | Accounts, for a simpler booking flow |
| The AI's design was too long | Owner | Cut to the brief's requirements and the main problem |

**How output was verified:** the schema and strategies were run on PostgreSQL 18.7, with deliberate
attempts to break the rules; version, locking and HTTP facts were checked against official documentation.

**Lesson:** the first AI design was well written and wrong in a way its own test could not detect. Asking
for evidence found the problem.

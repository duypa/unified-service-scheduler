# CLAUDE.md — Unified Service Scheduler

This file is the working agreement between the developer (Duy Pham) and the AI coding agent.
Read it fully at the start of every session. `docs/system-design.md` is the source of truth for
architecture and design decisions; if code and design disagree, stop and ask.

## 1. What we are building

A backend service for **Scenario A: The Unified Service Scheduler** (technical assessment,
automotive dealership domain). It replaces manual booking of vehicle service appointments.

### Acceptance criteria (must all be met)
1. **Resource-constrained booking** — a user requests a service appointment for a specific
   vehicle, service type and dealership at a desired time.
2. **Real-time availability check** — before confirming, verify that BOTH a ServiceBay AND a
   qualified Technician are free for the ENTIRE service duration.
3. **Confirmed appointment record** — on success, persist an Appointment linking customer,
   vehicle, technician and service bay.

### Scope decision
- We implement the **backend** fully: RESTful API + persistent database (PostgreSQL).
- The client side is stubbed: OpenAPI document + Swagger UI, a `requests.http` file and cURL
  examples in the README. **No frontend.**
- Design must consider scalability, performance, reliability, maintainability, observability.

### Deliverables (the whole repo is reviewed)
- `docs/system-design.md` — system design document (architecture diagram, components, data flow,
  technology choices with justifications, observability strategy, GenAI-in-design section).
- Working code + `README.md` with build / run / test instructions and an
  **"AI Collaboration Narrative"** section (strategy for guiding AI, how output was verified and
  refined, how final quality was ensured).
- A test suite that validates the core business logic.
- (Outside the repo) a 5–10 minute video walkthrough.

Reviewers will clone the repo and follow the README. The only prerequisite we allow is
**Docker** (plus the .NET SDK if they want to run outside containers).

## 2. Tech stack (decided — do not change without asking)

| Concern | Choice |
|---|---|
| Runtime | .NET 10 (LTS), C# latest, nullable enabled, warnings as errors in src projects |
| API | ASP.NET Core Minimal APIs, endpoint groups per feature |
| API docs | `Microsoft.AspNetCore.OpenApi` (built-in doc at `/openapi/v1.json`) + Swagger UI at `/swagger` |
| Persistence | PostgreSQL 17, EF Core 10 with Npgsql provider, code-first migrations |
| Double-booking guarantee | PostgreSQL **exclusion constraints** (`btree_gist`) on technician and bay time ranges |
| Errors | RFC 7807 ProblemDetails everywhere |
| Time | Inject `TimeProvider`; store all instants as UTC `timestamptz`; dealership has an IANA time zone |
| Logging | Serilog, structured JSON to console, correlation via trace id |
| Tracing / metrics | OpenTelemetry (ASP.NET Core, HttpClient, Npgsql instrumentation) exported via OTLP |
| Local telemetry UI | .NET Aspire Dashboard container in docker-compose |
| Health | `/health/live` (process) and `/health/ready` (database) |
| Unit tests | xUnit + built-in `Assert` (no FluentAssertions — licence) |
| Integration tests | xUnit + `WebApplicationFactory` + Testcontainers.PostgreSql; skip cleanly when Docker is unavailable |
| Containers | Multi-stage Dockerfile for the API; `docker-compose.yml` with `db`, `api`, `aspire-dashboard` |
| CI (stretch) | GitHub Actions: restore, build, run all tests |

Do not add other NuGet packages without asking first. Prefer the framework's built-in features.

## 3. Solution structure and naming

```
unified-service-scheduler/
├── CLAUDE.md
├── README.md
├── docker-compose.yml
├── requests.http
├── UnifiedServiceScheduler.sln
├── docs/
│   ├── system-design.md
│   └── ai-log.md
├── src/
│   ├── UnifiedServiceScheduler.Domain/          # entities, value objects, scheduling logic (NO EF, NO ASP.NET)
│   ├── UnifiedServiceScheduler.Infrastructure/  # EF Core DbContext, configurations, migrations, seeding, repositories
│   └── UnifiedServiceScheduler.Api/             # Minimal API endpoints, DI, validation, ProblemDetails, telemetry, Dockerfile
└── tests/
    ├── UnifiedServiceScheduler.UnitTests/        # pure domain logic, fast, no Docker
    └── UnifiedServiceScheduler.IntegrationTests/ # API + real PostgreSQL via Testcontainers
```

- Dependencies point inward: Api → Infrastructure → Domain. Domain references nothing.
- Namespaces match folder paths. One public type per file.
- Database naming: snake_case tables and columns.

## 4. Core design rules (the parts that matter most)

1. **Scheduling logic is pure and lives in Domain.** Slot generation, overlap detection
   (half-open intervals `[start, end)`), and resource selection are pure functions that take
   data in and return results. They are unit-tested exhaustively.
2. **The database is the final authority on double booking.** The availability check in code is
   an optimisation and gives good error messages, but correctness under concurrency comes from
   the exclusion constraints:
   - `EXCLUDE USING gist (technician_id WITH =, tstzrange(start_utc, end_utc, '[)') WITH &&) WHERE (status = 'Confirmed')`
   - same for `service_bay_id`.
   EF Core cannot model these; add them with `migrationBuilder.Sql(...)` (plus
   `CREATE EXTENSION IF NOT EXISTS btree_gist`).
3. **Booking flow** (`POST /api/appointments`):
   validate → compute end time from ServiceType duration → load the dealership's confirmed
   appointments overlapping the window → pick a free bay and a free qualified technician
   (technician with the fewest booked minutes that day; ties by id; bay by lowest id) → insert
   in a transaction → on PostgreSQL error `23P01` (exclusion_violation) retry with the next
   candidate pair, max 3 attempts → otherwise return **409 Conflict** ProblemDetails that
   includes up to 3 alternative available start times.
4. **Idempotency**: `POST /api/appointments` accepts an optional `Idempotency-Key` header,
   stored with a unique index. Repeating a request with the same key returns the original
   appointment (200) instead of creating a second one.
5. **Never** check availability outside the transaction and assume it still holds.
6. Validation errors → 400; unknown dealership / vehicle / service type → 404 or 400 (see design
   doc); booking in the past, outside opening hours, or vehicle not owned by customer → 400/422.
7. Keep endpoints thin: endpoint → application service (in Api or Infrastructure) → Domain logic.

## 5. API (target contract — see design doc for details)

- `GET  /api/dealerships`
- `GET  /api/dealerships/{dealershipId}/service-types`
- `GET  /api/dealerships/{dealershipId}/availability?serviceTypeId={id}&date=YYYY-MM-DD`
- `POST /api/appointments`  (header `Idempotency-Key` optional)
- `GET  /api/appointments/{appointmentId}`
- `POST /api/appointments/{appointmentId}/cancel`

## 6. Working agreement for the AI agent

- **Plan before code.** For each phase below, first present a short plan (files to create or
  change, key decisions, tests to write). Wait for approval before editing.
- **Tests first for domain logic.** Write failing unit tests, then the implementation.
- **Small steps.** Each phase ends with: build passes, all tests pass, then propose a commit
  message in Conventional Commits style (`feat:`, `fix:`, `test:`, `docs:`, `chore:`).
  Do not commit unless asked.
- **Never weaken, skip or delete a test to make it pass.** If a test seems wrong, explain why
  and ask.
- **Explain non-obvious code** in your reply, not with noisy comments. XML docs only on public
  API surface where helpful.
- **Flag uncertainty.** If a requirement is ambiguous, propose an assumption and ask; record
  accepted assumptions in `docs/system-design.md` (Assumptions section).
- **Keep `docs/ai-log.md` useful.** At the end of each phase, suggest a short entry: what was
  asked, what you produced, what the developer changed or rejected and why.
- Do not invent package versions — check with `dotnet add package` / `dotnet list package`.
- Run commands with PowerShell syntax (developer is on Windows).

## 7. Delivery plan and status

Update the checkboxes as phases complete.

- [x] Phase 0 — Repository created, `CLAUDE.md`, `docs/system-design.md`, `docs/ai-log.md` added
- [ ] Phase 1 — Scaffold solution and projects, `Directory.Build.props`, `.editorconfig`,
      docker-compose (db + aspire-dashboard), empty API with health checks running
- [ ] Phase 2 — Domain model + scheduling logic (slot generation, overlap, resource selection)
      with unit tests (test-first)
- [ ] Phase 3 — Persistence: DbContext, configurations, migration with exclusion constraints,
      seed data, applied on startup in Development
- [ ] Phase 4 — API endpoints, validation, ProblemDetails, idempotency, OpenAPI + Swagger UI,
      `requests.http`
- [ ] Phase 5 — Integration tests incl. **concurrent booking test** (20 parallel requests for the
      same slot → exactly 1 succeeds when only 1 resource pair exists)
- [ ] Phase 6 — Observability: Serilog, OpenTelemetry traces + custom metrics, Aspire Dashboard;
      API container added to docker-compose
- [ ] Phase 7 — Developer review pass (read every file, fix issues, log findings)
- [ ] Phase 8 — README (run / test / API examples / AI Collaboration Narrative), finalise design doc
- [ ] Phase 9 (stretch) — GitHub Actions CI

**Next step:** Phase 1.

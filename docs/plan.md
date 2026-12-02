# Implementation plan

Submission: 2 December 2026, morning. Requirements and design: [system-design.md](system-design.md).
Coding rules: [CLAUDE.md](../CLAUDE.md).

## How we work

1. The AI implements one phase from this approved plan, and asks before departing from it.
2. The AI runs the exit check and reports the results, including what was not verified.
3. The owner reviews, asks questions, and approves or requests changes.
4. After approval: `ai-log.md` entry, tick the box, commit on `develop`. **Only then does the next phase start.**

Merge to `main` after the owner's review in Phase 8. Push only when the owner asks.

| Done | Phase | Requirements | Priority |
|---|---|---|---|
| [x] | 0. Design | | Must |
| [x] | 1. Scaffold | | Must |
| [x] | 2. Domain rules | FR-1, FR-3 | Must |
| [x] | 3. Database | FR-4, FR-5, FR-6 | Must |
| [x] | 4. Booking API | FR-1 to FR-7 | Must |
| Cut | 5. Cancellation and safe retry | FR-8 | Should |
| [x] | 6. Observability | | Must |
| [x] | 7. README and samples | FR-9 | Must |
| [ ] | 8. Owner review | | Must |
| [ ] | 9. Video and submission | | Must |

**If time runs short, cut in this order:** safe retry, cancellation, custom metrics. Anything cut becomes
*Designed only* in section 2 of the design. **Never cut:** booking, concurrency tests, README.

## Phase 1. Scaffold

- Solution `UnifiedServiceScheduler.slnx`: Domain, Application, Infrastructure, Api, UnitTests, IntegrationTests.
- `global.json`, `Directory.Build.props`, central package versions, `.editorconfig`, `.gitignore`, `.gitattributes`.
- API image (non-root, with time-zone data) and `docker-compose.yml`: `docker compose up --build` starts PostgreSQL 18
  and the API, with no other tools needed.
- API with `/health/live` and `/health/ready`.

**Tests:** Domain has no framework references; live returns 200; ready returns 200, and 503 without a database.
**Exit:** build has no warnings, tests pass.

## Phase 2. Domain rules (tests first)

| Rule | Cases to test |
|---|---|
| Time range overlap | Before, after, touching, partial, inside, identical |
| Opening hours to UTC | Manchester, New York, Sydney; both daylight-saving changes; closed day |
| Start times | 15-minute steps; last start fits before closing; past times removed |
| Request rules | Past, more than 90 days ahead, off grid, outside opening hours |
| Selection | Unqualified, busy for part of the time, no bay, no technician; fewest skills, then least busy, then id |

**Exit:** unit tests pass without Docker.

## Phase 3. Database

- Entities, EF Core mapping, and a migration with raw SQL for exclusion, check and composite foreign key constraints.
- Dealership-and-day lock; translation of PostgreSQL errors by SQLSTATE and constraint name.
- Seed data.
- A `migrate` command that creates the tables and adds the seed data once; Compose runs it before the API starts.

**Tests (real PostgreSQL, direct SQL):** each constraint exists by name and rejects a bad row; back-to-back
bookings and rebooking a cancelled time are accepted; the lock waits, times out, and ignores other days.
**Exit:** `docker compose up --build` on an empty database creates tables and seed data, and running it again changes nothing; all tests pass.

## Phase 4. Booking API (core)

- `GET` dealerships, service types, availability; `POST` appointments; `GET` appointment.
- Booking transaction: lock, read, select, insert, with the retry rules in `CLAUDE.md`.
- Problem Details with error codes; OpenAPI and Swagger UI at `/swagger`.

| Concurrency test | Expected |
|---|---|
| 20 requests, capacity 1 | Exactly 1 booked |
| 10 requests, capacity 10 | All 10 booked |
| 20 requests, capacity 10 | Exactly 10 booked |
| Different service types sharing technicians, same time | All booked up to capacity |
| Overlapping start times (09:00 and 09:30) | All booked up to capacity |
| Same vehicle at two dealerships | Exactly 1 booked |

**Also tested:** each error code; refusal when only the bay, only the technician, or only the
qualification is missing.
**Exit:** all tests pass; the concurrency tests that depend on the lock are seen to fail with it removed; the owner has booked an
appointment in Swagger after a single `docker compose up --build`.

## Phase 5. Cancellation and safe retry

**Cut on 2 December by the owner, to keep time for the Must phases.** FR-8 is *Designed only* in the design.

- `POST` cancel: releases the time; repeating it returns 200; refused after the start.
- `Idempotency-Key`: same body returns the original; different body returns 422.

**Tests:** rebooking a cancelled time; 10 simultaneous requests with one key create 1 appointment; same
key at two dealerships.
**Exit:** all tests pass.

## Phase 6. Observability

- JSON logs with trace ids, `BookAppointment` span, metrics from section 9 of the design; console output, OTLP by configuration.

**Tests:** logs for a booking contain no name, email or VIN.
**Exit:** a booking can be followed by its trace id.

## Phase 7. README and samples

- `README.md`: build, run, test, **AI Collaboration Narrative**.
- `TEST-SCENARIOS.md`: steps for Swagger with input to copy and expected results, covering the main journey,
  conflicts, validation errors and simultaneous bookings.

**Exit:** README followed on a clean clone, using only its instructions.

## Phase 8. Owner review

- The owner reads every file and can explain it; findings go into `ai-log.md`.
- Documents match the code; no unused code or packages; no secrets or personal files.

**Exit:** no open findings; `develop` merged to `main`.

## Phase 9. Video and submission (outside the repository)

| Part | Content |
|---|---|
| Introduction | Owner and scenario |
| Design | Architecture and concurrency (section 6) |
| Implementation | Booking transaction and constraints |
| Demo | Available times, booking, conflict, concurrency test |
| AI story (1–2 min) | First design was wrong; experiment; owner's corrections |
| Learning | Challenges and what comes next |

**Exit:** 5–10 minutes long; links work from another account or a private window.

## Seed data

English names, global locations, fixed ids so that samples work on every machine.

| Dealership | Time zone | Technicians | Bays | Shows |
|---|---|---|---|---|
| Manchester | Europe/London | 3 | 2 | Bays run out first |
| New York | America/New_York | 2 | 3 | Technicians run out first |
| Sydney | Australia/Sydney | 2 | 2 | Southern-hemisphere daylight saving |

| Service type | Duration | Skill |
|---|---|---|
| Oil change | 30 min | Oil |
| Brake replacement | 90 min | Brakes |
| EV diagnostics | 50 min | EV |

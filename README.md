# Unified Service Scheduler

Backend for booking vehicle service appointments across dealerships. A booking is confirmed only if **a
qualified technician and a service bay are both free for the whole service**, and simultaneous requests
can never double-book a technician, bay or vehicle. REST API on .NET 10 with PostgreSQL 18.

Keyloop technical assessment, Scenario A. The design is in [docs/system-design.md](docs/system-design.md).

## Prerequisites

- [Docker Desktop](https://www.docker.com/products/docker-desktop/), running, to run the application and the tests.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), to build and test.

## Run

```bash
git clone https://github.com/duypa/unified-service-scheduler.git
cd unified-service-scheduler
docker compose up --build
```

This starts PostgreSQL, creates the tables, adds sample data, and starts the API. The first run downloads
images and takes a few minutes. Then open **http://localhost:8080/swagger**.

**To try it, follow [TEST-SCENARIOS.md](TEST-SCENARIOS.md):** step-by-step checks with input to copy and
the expected result, including simultaneous bookings.

Stop with `docker compose down`, or `docker compose down -v` to delete the data as well.

## Build and test

```bash
dotnet build
dotnet test
```

237 tests. Integration tests start a real PostgreSQL in Docker and **fail, rather than skip, if Docker is
not running**. They prove the core booking rules:

| Area | What the tests prove |
|---|---|
| Booking | A qualified technician and a bay must be free for the whole service; refused when either, or the qualification, is missing |
| Concurrency | 20 simultaneous requests for 1 place book exactly 1; 10 for 10 book all; 20 for 10 book exactly 10; one vehicle at two dealerships books once |
| Database | Each constraint exists and refuses bad data inserted directly with SQL; back-to-back and cancelled times can be booked |
| Lock | Bookings for one dealership and day wait for each other, give up after 2 seconds, and do not block other days |
| Time | Opening hours across daylight-saving changes in both hemispheres; 15-minute starts; no more than 90 days ahead |
| Retries | Deadlocks retried up to 3 attempts, in a new transaction; a vehicle conflict or lost connection never retried |
| API | Every error code; times in the dealership's local time; no names or VINs in logs |

## AI Collaboration Narrative

I used Claude (chat) for a first draft of the design, then Claude Code as a coding agent for review,
experiments, implementation and tests. I directed, questioned and decided; the AI proposed, built and had
to prove its work.

**Strategy: guide the AI with a design, rules and gates.**

- **One source of truth.** A short [system design](docs/system-design.md) was agreed before any code. If
  code and design disagreed, the agent had to stop and ask.
- **Rules that must not be broken**, in [CLAUDE.md](CLAUDE.md): take the lock before reading, never weaken
  a database constraint, never skip or weaken a test, and report what was not verified.
- **One phase at a time.** The agent built one phase of the [plan](docs/plan.md), ran its exit check,
  showed the evidence and stopped. I reviewed and approved before anything was committed or the next phase
  started.

**Verification: evidence, not claims.**

- **Experiments before decisions.** The first AI design could refuse valid bookings, and its own planned
  test could not show it. An experiment did: 40 of 150 valid requests booked. The final design booked all
  150. When I questioned the AI's lock on a whole dealership, measurements showed that the narrower locks I
  suggested refused about half of valid bookings, so dealership and day was chosen.
- **Tests seen to fail.** Rules and constraints were tested before they existed, and the tests failed.
- **Breaking the code on purpose,** more than 90 times, to check that a test noticed. This found real gaps,
  such as cancelled appointments still blocking a time and inactive bays being used. With the lock removed,
  5 of the 6 concurrency tests fail.

**Where the AI was wrong, and who found it.**

| What | Found by |
|---|---|
| First design could refuse valid bookings, undetected by its own test | Claude Code review, then experiment |
| Claimed SQL Server could not enforce the overlap rule | My questions |
| Locked a whole dealership | My question, then measurement |
| Listing times for the year 9999 would have crashed | Claude Code, testing extremes |
| Reported a phase ready without running its exit check | My question |

**Final quality.** Warnings are errors; 237 tests run on real PostgreSQL; every phase was reviewed and
approved by me before it was committed; and I cut scope (CI, cancellation, safe retry) rather than
quality when time was short. Each phase is recorded in the [AI log](docs/ai-log.md).

## More

[Implementation plan](docs/plan.md) · [AI log](docs/ai-log.md) · [Agent instructions](CLAUDE.md).
Not built: sign-in (designed only, so **do not expose this service publicly**), cancellation and safe
retry (designed only), and the web app (designed only; Swagger UI and the test scenarios take its place).

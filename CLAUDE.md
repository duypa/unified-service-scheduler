# CLAUDE.md

Working agreement between the owner (Duy Pham) and the AI coding agent.

## Read first

1. `docs/system-design.md`: **source of truth** for requirements, contract and design. Do not copy it here.
2. `docs/implementation-plan.md`: phases, exit checks and what to cut first.
3. `docs/ai-log.md`: what has already been tried, and where the AI was wrong.

If code, tests and design disagree, **stop and ask**. Never change the design to match the code without
approval.

## Project

Backend for booking vehicle service appointments: REST API and PostgreSQL. A booking is confirmed only
if a service bay and a qualified technician are free for the whole duration. The web app is designed but
not built. The whole repository, including this file, will be reviewed.

## Stack

.NET 10, C#, ASP.NET Core Minimal APIs, EF Core 10 with Npgsql, PostgreSQL 18, OpenTelemetry with
`ILogger`, xUnit, Testcontainers, Docker Compose.

Ask before adding any NuGet package beyond those this stack needs. Never guess a version: use
`dotnet add package` and check the result. Do not add Serilog, MediatR, AutoMapper or FluentAssertions.

## Structure

```
src/UnifiedServiceScheduler.Domain/          pure rules; references nothing
src/UnifiedServiceScheduler.Application/     use cases and ports; references Domain
src/UnifiedServiceScheduler.Infrastructure/  EF Core, SQL, migrations, seed; references Application
src/UnifiedServiceScheduler.Api/             HTTP and composition root; references Application, Infrastructure
tests/UnifiedServiceScheduler.UnitTests/         no Docker
tests/UnifiedServiceScheduler.IntegrationTests/  real PostgreSQL through Testcontainers
```

Nullable enabled, warnings as errors, one public type per file, snake_case in the database.

## Rules that must not be broken

1. **Lock first.** In a READ COMMITTED transaction, set `SET LOCAL lock_timeout = '2s'`, then take
   `pg_advisory_xact_lock(hashtextextended('<dealershipId>|<local date>', 0))` *before* reading anything
   that decides the outcome. Use separate statements. The date is the dealership's local date of the
   start time. Build the key in one place. A hash collision only causes an unnecessary wait.
2. **The database has the final word.** Never remove or weaken an exclusion, check or composite foreign
   key constraint. They are raw SQL in migrations; tests assert that each exists by name.
3. **Nothing slow inside the lock:** no HTTP calls, publishing or delays.
4. **Each retry uses a new transaction and a new `DbContext`.** Retry only deadlocks (`40P01`)
   and serialization failures (`40001`), at most 3 attempts. After a technician or bay violation or a
   duplicate idempotency key (not built), retry once from the start. Never retry a vehicle conflict, or a lost
   connection during commit. Map errors by SQLSTATE **and constraint name**.
5. **Domain is pure:** no I/O, EF Core, ASP.NET Core or system clock. Use `TimeProvider`.
6. **Time:** UTC `timestamptz` in storage, half-open intervals `[start, end)`, IANA zone per dealership.
   Convert to UTC before saving (Npgsql accepts only offset zero).
7. **Endpoints are thin.** Errors are RFC 9457 Problem Details using the codes in section 7.
8. **No personal data** (names, contact details, VINs) in logs, traces or metrics.

## Tests

- Domain: write the failing test first.
- Never skip, weaken or delete a test to get a green run. If a test looks wrong, explain and ask.
- Integration tests use real PostgreSQL and **fail** if Docker is missing.
- Every built requirement in section 2 has a test. Test names say the behaviour.
- Required concurrency tests: 20 requests for capacity 1 (exactly 1 succeeds); 10 for capacity 10 (all
  succeed); 20 for capacity 10 (exactly 10); same vehicle at two dealerships (exactly 1); same
  idempotency key (1 appointment), if safe retry is built.
- Test every constraint with direct SQL, and daylight-saving dates in both hemispheres.
- A concurrency test must be seen to **fail without the protection** it covers (for example, with the
  lock removed) before it counts.

## Working agreement

- **One phase at a time.** Implement a phase from `docs/implementation-plan.md`, run its exit check, then stop and ask
  for review. Start the next phase only after approval. Ask before departing from the plan.
- **Small steps.** Explain non-obvious choices in the reply; comment only what code cannot say.
- **Show evidence.** Report commands run and their results. Say what was not verified.
- **State uncertainty.** Propose an assumption and ask; accepted ones go into section 2.
- **Log it.** End each phase by proposing an `ai-log.md` entry, including AI mistakes.
- **Scope.** Build only the requirements marked Built in section 2. Suggest extras; do not add them.
- **Git.** Work on `develop`. Commit only after the owner approves; push only when asked. Conventional Commits.
- **Data.** English names and global locations in examples and seed data.
- **Shell.** The developer uses Windows PowerShell; commands in the README must also work in Bash.

## Definition of done

`dotnet build` has no warnings, `dotnet test` passes with Docker running, the exit check in
`docs/implementation-plan.md` has been run, and documents match the code.

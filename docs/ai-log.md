# AI collaboration log

What was asked, what the AI produced, what was wrong, and what changed. One short entry per phase or
significant finding. The README narrative is written from this log.

## Phase 0: Design (1 December 2026)

Tools: Claude chat for the first draft; Claude Code for review, experiments and documents.

| # | What happened | Found by | Result |
|---|---|---|---|
| 1 | Claude chat drafted the design and instructions, v0.1 | | Starting point; replaced by the current versions |
| 2 | v0.1 retried a deterministic choice 3 times, so it could refuse valid bookings. Its planned test used capacity 1 and could not detect this | Claude Code | [Experiment](spikes/booking-concurrency/): v0.1 booked 40 of 150 valid requests. Replaced with a dealership lock and constraints, which booked 150 |
| 3 | v0.1 did not handle deadlocks between concurrent inserts | Claude Code | Confirmed in PostgreSQL source and in the experiment |
| 4 | v0.1 allowed one vehicle in two bays, mixed dealerships, and zero-length bookings | Claude Code | Added constraints; each tested by trying to break it |
| 5 | Claude Code expected random choice with more retries to fail | Experiment | Expectation was wrong: 10 tries booked everything, with p95 about 1 s against 0.09 s for the lock. The design says so |
| 6 | AI draft treated the frontend as out of scope | Owner | Design now covers the whole system, with a Built / Stubbed / Designed only status |
| 7 | User journey clarified: show only times that can be booked | Owner | Alternative times after a refusal became redundant and were removed |
| 8 | AI draft required `customerId`, although it already assumed that the customer is the vehicle's owner | Claude Code | Field removed |
| 9 | AI draft said SQL Server could not declare the overlap rule | Owner's question | Wrong: slot rows with unique indexes can. Technology comparison rewritten |
| 10 | AI said slot rows need 12 rows per hour booked | Owner's question | Wrong: 4 rows and 12 index entries. Corrected |
| 11 | v0.1 instructions ticked Phase 0 as complete although `docs/` did not exist, and told tests to skip without Docker | Claude Code | Instructions rewritten. Tests fail without Docker |
| 12 | AI design grew to about 790 lines | Owner | Rewritten around the brief's six items and the concurrency problem |
| 13 | Guest booking with email and VIN was considered | Owner | Accounts chosen for a simpler flow; sign-in designed only |
| 14 | AI design locked the whole dealership; owner suggested service type or time slot | Owner's question, then experiment | Locking service type (75 of 150) and start time (76 of 150) refused valid bookings. Dealership and day chosen: 15 ms median across days against 64 ms |
| 15 | First run of the lock-scope test failed because of an error in the AI's script | Claude Code | Script fixed and rerun before using any result |

**Verification used:** running the schema and strategies on PostgreSQL 18.7, reading official
documentation, and checking that diagrams parse.
**Not verified:** production performance (no load test), and SQL Server behaviour (not run).

## Phase 1: Scaffold (1 December 2026)

| # | What happened | Found by | Result |
|---|---|---|---|
| 1 | Test setup used a platform that xUnit v3 no longer supports on .NET 10 | Test run | Enabled Microsoft.Testing.Platform; removed two packages |
| 2 | A passing unit test started to fail. The AI traced it to Windows Smart App Control blocking new builds, and left the security setting to the owner | Repeated test run | Owner turned it off; all tests pass |
| 3 | The AI's "Docker missing" check passed wrongly, because Testcontainers found Docker another way | Claude Code | Check redone with an unreachable endpoint: tests fail as required |
| 4 | Owner wanted to review each phase with one command | Owner | API container moved from Phase 6 to Phase 1 |
| 5 | AI added a CI workflow, which the brief does not ask for | Owner | Removed, to focus on the requirements. Tests run locally; the Phase 7 clean-clone check stays |

**Verified:** 6 tests; mutations of the Domain reference rule and readiness check are caught; one-command
start from an empty database; readiness follows the database. **Not verified:** a clean clone (checked in Phase 7).

## Phase 2: Domain rules (1 December 2026)

| # | What happened | Found by | Result |
|---|---|---|---|
| 1 | Tests were written before the logic | Test run | 74 of 80 failed first, as expected |
| 2 | AI code crashed when listing times for year 1 or 9999 | Claude Code | Dates outside the bookable range now return an empty list; test added |
| 3 | Tests missed 3 of 24 deliberate breakages: bay order, last bookable day, UTC storage | Mutation check | Tests added; all 24 caught |
| 4 | AI reported the phase ready without running its "without Docker" check | Owner's question | Check run with Docker unreachable: 85 of 85 pass |

**Verified:** 89 tests (85 unit, 4 integration); build has no warnings. **Not verified:** a clean clone.

## Phase 3: Database (1 December 2026)

| # | What happened | Found by | Result |
|---|---|---|---|
| 1 | Tests ran before the constraints existed | Test run | 44 of 73 failed first, as expected |
| 2 | Protections broken on purpose, 36 ways | Mutation check | All caught without the tests that check constraints by name |
| 3 | First start logged a `fail:` line and a missing-library error, both harmless but misleading | Claude Code, reading container logs | Both removed |
| 4 | AI's "empty database" recheck was not empty, because its cleanup command failed | Claude Code | Repeated from a removed volume |

**Verified:** 158 tests; one-command start from empty; second start changes nothing. **Not verified:** a clean clone, concurrent `migrate` runs.

## Phase 4: Booking API (2 December 2026)

| # | What happened | Found by | Result |
|---|---|---|---|
| 1 | All new tests passed on the first run, so passing proved little | Mutation check | 3 of 24 breakages not caught: cancelled appointments, inactive resources, other dealerships' resources. 5 tests added; all caught |
| 2 | Lock removed on purpose | Mutation check | 5 of 6 concurrency tests fail; the constraints alone still allow one winner for one place |
| 3 | AI's fake session treated "technician taken" as "no failure" | Claude Code | Fake rewritten before relying on results |
| 4 | Expected booking conflicts were logged as errors with stack traces | Claude Code, in container logs | Logged at debug level; unexpected errors still logged |
| 5 | Technology section justified .NET by the author's experience and listed alternatives | Owner | Rewritten to explain each choice for this problem |
| 6 | Owner asked whether a second technician or bay conflict can happen under the lock | Owner's question | No: bookings that could clash share a lock key. The retry and 503 only protect against writes that bypass the lock |

**Verified:** 235 tests; one-command start from empty; booking and conflict through the running API. **Not verified:** a clean clone; a client cancelling mid-booking.

## Phase 5: Cancellation and safe retry (2 December 2026)

Cut by the owner to keep time for the Must phases. FR-8 is *Designed only*.

## Phase 6: Observability (2 December 2026)

| # | What happened | Found by | Result |
|---|---|---|---|
| 1 | Telemetry test broken on purpose, 4 ways | Mutation check | All caught |
| 2 | AI test setup used positional parameters across two SQL statements | Test run | Rewritten as one statement |
| 3 | Log timestamps ended with a space | Claude Code, reading container logs | Format fixed |

**Verified:** 237 tests; a booking followed by its trace id in the container; no names or VINs in logs. **Not verified:** OTLP export to a collector; alerts.

## Phase 7: README and test scenarios (2 December 2026)

| # | What happened | Found by | Result |
|---|---|---|---|
| 1 | AI's README covered much more than the brief asks for | Owner | Cut to build, run, test and the AI narrative; details stay in the design |
| 2 | Owner wanted reviewers to test without typing ids and times | Owner | `TEST-SCENARIOS.md` with JSON to copy and expected results; `requests.http` removed |
| 3 | A sample request meant to show a vehicle conflict fell outside New York's opening hours | Claude Code, checking times | Rewritten for a time when both dealerships are open |

**Verified:** every scenario on a fresh database, run as written; simultaneous bookings with curl in Bash and Windows PowerShell; a clean clone with 237 tests.

## Phase 8: Owner review (2 December 2026, in progress)

| # | What happened | Found by | Result |
|---|---|---|---|
| 1 | Overview opened with the problem instead of what the system is | Owner | Reworded |
| 2 | Requirements did not show the brief's acceptance criteria | Owner | Acceptance criteria table, each with how it is met and its evidence |
| 3 | Design said the web app was stubbed, but nothing stands in for it | Owner | *Designed only*; the OpenAPI contract, Swagger UI and test scenarios take its place, as the brief allows |
| 4 | Reviewers had to remember generated ids to see a booking | Owner | FR-11: a dealership's appointments for a local date |
| 5 | A date such as "4 January" was read as 1 January 2004, on availability too | New test | Dates accepted only as `yyyy-MM-dd` |
| 6 | Tests missed the end of the day and the order of the list; one AI test passed only by luck | Mutation check, repeated runs | Deterministic test added; the lucky test fixed |
| 7 | Superseded v0.1 drafts were kept in the repository | Owner | Removed; the README and this log tell that story |

**Verified:** 257 tests; every test scenario on a fresh database.

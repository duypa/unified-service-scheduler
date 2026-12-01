# Spike: booking concurrency

Evidence for [system design](../../system-design.md) sections 6 and 7. Not production code.

| File | Purpose |
|---|---|
| `strategies.sql`, `run-strategies.sh` | Compare booking strategies when 10 or 20 clients request the same slot and capacity is 10 |
| `schema.sql`, `schema-checks.sql` | Create the target schema and try to break each rule |
| `lock-scope.sql`, `run-lock-scope.sh` | Compare what to lock. Led to the dealership-and-day lock |
| `lock-checks.sh` | Compare `FOR NO KEY UPDATE` with `FOR UPDATE` on the dealership row (the earlier choice) |

Run from this folder (Bash; on Windows use Git Bash with `export MSYS_NO_PATHCONV=1`). The strategy
comparison takes several minutes because the first strategies wait on deadlocks.

```bash
docker run -d --rm --name uss-spike -e POSTGRES_HOST_AUTH_METHOD=trust postgres:18
docker cp . uss-spike:/s
docker exec uss-spike bash -c "sed -i 's/\r$//' /s/*.sh"
# wait until this prints "accepting connections"
docker exec uss-spike pg_isready -U postgres

docker exec uss-spike psql -qU postgres -c "CREATE DATABASE final"
docker exec uss-spike psql -qU postgres -d final -f /s/schema.sql
docker exec uss-spike psql -qU postgres -d final -f /s/schema-checks.sql
docker exec uss-spike bash /s/lock-checks.sh
docker exec uss-spike bash /s/run-strategies.sh 15
docker stop uss-spike
```

Timings vary by machine. The comparison between strategies is what matters.

To compare lock scopes: `docker exec uss-spike bash /s/run-lock-scope.sh 15` (before `docker stop`).

## Results

PostgreSQL 18.7, one developer machine, 10 technicians and 10 bays, 15 rounds, 5 ms simulated delay
between read and insert. Clients arrive at the same moment, which is the worst case. No run double-booked
anything, because the constraints were always on; "refused" means refused **while capacity was free**.

### 1. Which strategy? (10 clients, same slot)

| Strategy | Booked | Refused | p50 | p95 |
|---|---|---|---|---|
| Constraints only, lowest-id pair, 3 tries (first design) | 40 of 150 | 110 | 35 ms | 26,046 ms |
| Constraints only, random pair, 3 tries | 142 of 150 | 8 | 19 ms | 2,024 ms |
| Constraints only, random pair, 10 tries | 150 of 150 | 0 | 20 ms | 1,037 ms |
| Dealership lock and constraints, 1 try | 150 of 150 | 0 | 55 ms | 93 ms |
| Same, 20 clients for 10 places | 150 of 300 | 0 (150 correct) | 97 ms | 128 ms |

Constraints alone are slow because concurrent inserts can deadlock, which PostgreSQL resolves after
`deadlock_timeout` (1 s by default).

### 2. What should be locked? (10 clients, 1 try, p50 in ms)

| Lock | A: same time, 2 service types | B: 09:00 and 09:30 overlap | C: same day, no overlap | D: different days |
|---|---|---|---|---|
| Service type | **75 refused** | 57 | 57 | 57 |
| Start time only | 58 | **76 refused** | 15 | 14 |
| Dealership | 58 | 63 | 70 | 64 |
| Dealership and day | 58 | 59 | 58 | 15 |
| Every 15-minute slot | 59 | 59 | 15 | 13 |

Service type fails because different services share technicians and bays. Start time fails because
overlapping bookings can start at different times.

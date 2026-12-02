# Test scenarios

Step-by-step checks of the running application, each with input to copy and the expected result.
Allow about 15 minutes. Follow the steps in order: later steps depend on earlier bookings.

## Before you start

1. Start from an empty database, in the repository folder:

   ```bash
   docker compose down -v
   docker compose up --build
   ```

2. Open Swagger UI at **http://localhost:8080/swagger**.
   - **GET** steps give a link: open it in the browser, or use Swagger.
   - **POST** steps: in Swagger, open **POST /api/v1/appointments**, select **Try it out**, replace the
     request body with the JSON given, and select **Execute**.

All bookings are on **Monday 11 January 2027**, which can be booked until 10 January 2027 (the limit is
90 days ahead). After that, replace `2027-01-11` and `2027-01-10` with a later Monday and Sunday.

Sample data used below. Ids end in readable numbers, so results are easy to compare.

| Item | Id |
|---|---|
| Manchester (Europe/London, UTC in January) | `20000000-0000-7000-8000-000000000001` |
| New York (America/New_York, UTC−5 in January) | `20000000-0000-7000-8000-000000000002` |
| Sydney (Australia/Sydney, UTC+11 in January) | `20000000-0000-7000-8000-000000000003` |
| Oil change, 30 minutes: Manchester, New York, Sydney | `30000000-0000-7000-8000-000000000101`, `...0201`, `...0301` |
| Manchester technicians: Sarah (oil only), Oliver (oil, brakes), Emily (all three skills) | `40000000-...-000000000101`, `...0102`, `...0103` |
| Manchester bays: Bay 1, Bay 2 | `50000000-...-000000000101`, `...0102` |
| Vehicles of Emma, Jack and Grace | `70000000-0000-7000-8000-000000000001`, `...0002`, `...0003` |

---

## A. Find a time

### A1. List dealerships

**Open:** http://localhost:8080/api/v1/dealerships

**Expected:** `200`. Manchester, New York and Sydney, each with its time zone.

### A2. List Manchester's service types

**Open:** http://localhost:8080/api/v1/dealerships/20000000-0000-7000-8000-000000000001/service-types

**Expected:** `200`. Brake replacement (90 min), EV diagnostics (50 min) and Oil change (30 min).

### A3. List times for an oil change in Manchester

**Open:** http://localhost:8080/api/v1/dealerships/20000000-0000-7000-8000-000000000001/availability?serviceTypeId=30000000-0000-7000-8000-000000000101&date=2027-01-11

**Expected:** `200`. 35 times, every 15 minutes from `08:00` to `16:30`, so that the last service ends by
17:00 closing. Times show the dealership's offset, `+00:00`.

---

## B. Book, and see technicians and bays assigned

### B1. Book 09:00 for Emma's car

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000001",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-01-11T09:00:00Z"
}
```

**Expected:** `201`. `technicianId` ends in `0101` (Sarah) and `serviceBayId` in `0101` (Bay 1). Copy
the `id` for B2.

**Why Sarah:** the technician with the fewest skills is chosen first, so that specialists such as Emily
stay free for work only they can do.

### B2. View the appointment

**Open:** http://localhost:8080/api/v1/appointments/{id from B1}

**Expected:** `200`, with the same appointment as B1.

### B3. Book 09:00 for Jack's car

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000002",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-01-11T09:00:00Z"
}
```

**Expected:** `201`. Technician `0102` (Oliver) and bay `0102` (Bay 2): Sarah and Bay 1 are taken.

### B4. Book 09:00 for Grace's car: refused

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000003",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-01-11T09:00:00Z"
}
```

**Expected:** `409`, code `no_capacity`.

**Why:** Emily is free, but both bays are taken. A booking needs a qualified technician **and** a bay for
the whole service.

### B5. List times again

**Open:** http://localhost:8080/api/v1/dealerships/20000000-0000-7000-8000-000000000001/availability?serviceTypeId=30000000-0000-7000-8000-000000000101&date=2027-01-11

**Expected:** `200`. 32 times: `08:45`, `09:00` and `09:15` are gone, because they would overlap the
two bookings. `08:30` and `09:30` remain: a service may end exactly when another starts.

### B6. Book 09:30 for Grace's car: back to back

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000003",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-01-11T09:30:00Z"
}
```

**Expected:** `201`, with Sarah (`0101`) and Bay 1 (`0101`) again, straight after Emma's service. Times
are half-open, `[start, end)`, so 09:00–09:30 and 09:30–10:00 do not overlap.

### B7. See the bookings

A service advisor's view of every upcoming appointment, which also shows what was saved. Add
`?date=2027-01-11` to the link to see one day only.

**Open:** http://localhost:8080/api/v1/dealerships/20000000-0000-7000-8000-000000000001/appointments

**Expected:** `200`. Three appointments, earliest first: Emma at 09:00 with Sarah and Bay 1, Jack at 09:00
with Oliver and Bay 2, and Grace at 09:30 with Sarah and Bay 1. Grace's refused 09:00 request is not
there. Open this link again after C1 and F1 to see their bookings.

---

## C. One vehicle cannot be in two places

### C1. Book 14:00 UTC in Manchester for Emma's car

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000001",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-01-11T14:00:00Z"
}
```

**Expected:** `201`.

### C2. Book the same car in New York at the same moment

09:00 in New York is 14:00 UTC.

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000002",
  "vehicleId": "70000000-0000-7000-8000-000000000001",
  "serviceTypeId": "30000000-0000-7000-8000-000000000201",
  "startTime": "2027-01-11T09:00:00-05:00"
}
```

**Expected:** `409`, code `vehicle_already_booked`. New York has free technicians and bays; the car is
the problem.

---

## D. Requests that break the rules

Each is refused before any technician or bay is considered.

### D1. Not on the 15-minute grid

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000003",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-01-11T10:10:00Z"
}
```

**Expected:** `422`, code `start_not_on_grid`.

### D2. Would finish after closing

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000003",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-01-11T16:45:00Z"
}
```

**Expected:** `422`, code `outside_opening_hours`: a 30-minute service at 16:45 ends at 17:15.

### D3. Sunday, when the dealership is closed

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000003",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-01-10T10:00:00Z"
}
```

**Expected:** `422`, code `outside_opening_hours`.

### D4. In the past

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000003",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2026-11-30T10:00:00Z"
}
```

**Expected:** `422`, code `start_in_past`.

### D5. More than 90 days ahead

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000003",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-06-07T10:00:00Z"
}
```

**Expected:** `422`, code `start_too_far_ahead`.

### D6. Time without an offset

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000003",
  "serviceTypeId": "30000000-0000-7000-8000-000000000101",
  "startTime": "2027-01-11T10:00:00"
}
```

**Expected:** `400`, code `invalid_request`. Without `Z` or an offset such as `+11:00`, the server would
have to guess the time zone and could book the wrong hour.

### D7. Service type of another dealership

**Swagger:** `POST /api/v1/appointments`

```json
{
  "dealershipId": "20000000-0000-7000-8000-000000000001",
  "vehicleId": "70000000-0000-7000-8000-000000000003",
  "serviceTypeId": "30000000-0000-7000-8000-000000000301",
  "startTime": "2027-01-11T10:00:00Z"
}
```

**Expected:** `422`, code `unknown_reference`: that oil change is Sydney's.

Every error is RFC 9457 Problem Details with a `code` and a `traceId`. The `traceId` finds the request in
the API's logs: `docker compose logs api`.

---

## E. Local time around the world

### E1. Sydney

**Open:** http://localhost:8080/api/v1/dealerships/20000000-0000-7000-8000-000000000003/availability?serviceTypeId=30000000-0000-7000-8000-000000000301&date=2027-01-11

**Expected:** `200`. The first time is `2027-01-11T08:00:00+11:00`: 08:00 in Sydney, during its summer
time.

### E2. New York

**Open:** http://localhost:8080/api/v1/dealerships/20000000-0000-7000-8000-000000000002/availability?serviceTypeId=30000000-0000-7000-8000-000000000201&date=2027-01-11

**Expected:** `200`. The first time is `2027-01-11T08:00:00-05:00`.

---

## F. Simultaneous bookings and double booking

### F1. Three bookings at the same moment for two places

Run in a second terminal, in the repository folder.

**Windows PowerShell** (type `curl.exe`: plain `curl` there is PowerShell's `Invoke-WebRequest`, which fails):

```powershell
curl.exe --parallel --parallel-immediate --config test-scenarios/simultaneous-bookings.txt
```

**Bash** (macOS, Linux, Git Bash):

```bash
curl --parallel --parallel-immediate --config test-scenarios/simultaneous-bookings.txt
```

[The file](test-scenarios/simultaneous-bookings.txt) sends three bookings for Manchester at 11:00 at once.

**Expected:** two appointments and one `409 no_capacity`. Which car loses changes from run to run. Run it
only once: a second run is refused because the cars are already booked.

**Check:** open the list from B7. At 11:00 there are exactly two appointments, with different
technicians and different bays.

**Why:** bookings for the same dealership and day take turns behind a database lock, so each one sees the
bookings committed before it.

### F2. The database itself refuses a double booking

This bypasses the API and inserts two overlapping appointments for Sarah directly in PostgreSQL:

```bash
docker compose exec -T db psql -U scheduler -d scheduler -c "insert into appointments select uuidv7(), '20000000-0000-7000-8000-000000000001', '60000000-0000-7000-8000-000000000001', v::uuid, '30000000-0000-7000-8000-000000000101', '40000000-0000-7000-8000-000000000101', b::uuid, s::timestamptz, s::timestamptz + interval '30 min', 'Confirmed', now(), null from (values ('70000000-0000-7000-8000-000000000001', '50000000-0000-7000-8000-000000000101', '2027-01-12 09:00Z'), ('70000000-0000-7000-8000-000000000002', '50000000-0000-7000-8000-000000000102', '2027-01-12 09:15Z')) x(v, b, s)"
```

**Expected:** `ERROR: conflicting key value violates exclusion constraint "ex_appointments_technician"`,
and neither row is saved: the list for 12 January stays empty.

**Open:** http://localhost:8080/api/v1/dealerships/20000000-0000-7000-8000-000000000001/appointments?date=2027-01-12

**Why:** even if application code had a bug, PostgreSQL rejects overlapping confirmed appointments for a
technician, a bay or a vehicle.

### F3. Automated concurrency tests

Needs the .NET 10 SDK and Docker.

```bash
dotnet test --project tests/UnifiedServiceScheduler.IntegrationTests --filter-class "*ConcurrencyTests"
```

**Expected:** 6 tests pass, each sending simultaneous requests through the real API to a real PostgreSQL:

| Test | Result |
|---|---|
| 20 requests for 1 place | exactly 1 booked |
| 10 requests for 10 places | all 10 booked |
| 20 requests for 10 places | exactly 10 booked |
| Two service types sharing technicians | booked up to capacity |
| Overlapping start times, 09:00 and 09:30 | booked up to capacity |
| One vehicle at two dealerships | exactly 1 booked |

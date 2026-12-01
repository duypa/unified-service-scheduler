#!/usr/bin/env bash
# Usage inside a postgres:18 container: bash run-lock-scope.sh [rounds]
# 10 clients at once, one attempt each, capacity 10: every request should be booked.
ROUNDS=${1:-15}
DIR=$(dirname "$0")
psql -qU postgres -c "DROP DATABASE IF EXISTS spike" -c "CREATE DATABASE spike"
psql -qU postgres -d spike -f "$DIR/strategies.sql" -f "$DIR/lock-scope.sql"

run() { # scenario mode day quarter service
  psql -qU postgres -d spike -c "TRUNCATE appt"
  cat > /tmp/scope.pgb <<EOF
\\set d $3
\\set q $4
\\set svc $5
SELECT extract(epoch from clock_timestamp()) * 1000 AS t0 \\gset
SELECT book('$2', :d, :q, :svc, 0.005) AS o \\gset
INSERT INTO scope_res VALUES ('$1', '$2', :o, extract(epoch from clock_timestamp()) * 1000 - :t0);
EOF
  for r in $(seq 1 "$ROUNDS"); do
    timeout 120 pgbench -U postgres -n -c 10 -j 10 -t 1 -D r="$r" -f /tmp/scope.pgb spike >/dev/null 2>>/tmp/scope-errors
  done
}

: > /tmp/scope-errors
for m in "dealership" "service type" "start time" "dealership+day" "every slot"; do
  run "A same time, 2 service types"    "$m" ":r * 10"              "36"                          ":client_id % 2"
  run "B overlapping 09:00 and 09:30"   "$m" ":r * 10"              "36 + 2 * (:client_id % 2)"   "0"
  run "C same day, 10 different times"  "$m" ":r * 10"              "4 * :client_id"              "0"
  run "D 10 different days"             "$m" ":r * 20 + :client_id" "36"                          "0"
done
psql -U postgres -d spike -c "
SELECT scenario, mode, count(*) AS requests,
  count(*) FILTER (WHERE outcome = 0) AS booked,
  count(*) FILTER (WHERE outcome <> 0) AS refused,
  round(percentile_cont(0.5)  WITHIN GROUP (ORDER BY ms)::numeric) AS p50_ms,
  round(percentile_cont(0.95) WITHIN GROUP (ORDER BY ms)::numeric) AS p95_ms
FROM scope_res GROUP BY 1, 2 ORDER BY 1, 2"
echo "pgbench errors: $(wc -l < /tmp/scope-errors)"

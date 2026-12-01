#!/usr/bin/env bash
# Usage inside a postgres:18 container: bash run-strategies.sh [rounds]
# Each round: N clients request the same slot at once. Capacity is 10.
ROUNDS=${1:-15}
DIR=$(dirname "$0")
psql -qU postgres -c "DROP DATABASE IF EXISTS spike" -c "CREATE DATABASE spike"
psql -qU postgres -d spike -f "$DIR/strategies.sql"

script() { # mode attempts label
  echo "SELECT extract(epoch from clock_timestamp()) * 1000 AS t0 \\gset"
  echo "SELECT attempt('$1', :r, :think) AS o \\gset"
  for _ in $(seq 2 "$2"); do
    printf '\\if :o = 1 or :o = 3\nSELECT attempt('"'%s'"', :r, :think) AS o \\gset\n\\endif\n' "$1"
  done
  echo "INSERT INTO res VALUES ('$3', :r, :o, extract(epoch from clock_timestamp()) * 1000 - :t0);"
}

run() { # label mode attempts clients
  psql -qU postgres -d spike -c "TRUNCATE appt"
  script "$2" "$3" "$1" > /tmp/script.pgb
  for r in $(seq 1 "$ROUNDS"); do
    timeout 120 pgbench -U postgres -n -c "$4" -j "$4" -t 1 -D r="$r" -D think=0.005 -f /tmp/script.pgb spike >/dev/null 2>>/tmp/errors
  done
}

: > /tmp/errors
run "1 draft, 3 tries, 10 requests"   draft  3  10
run "2 random, 3 tries, 10 requests"  random 3  10
run "3 random, 10 tries, 10 requests" random 10 10
run "4 lock, 1 try, 10 requests"      lock   1  10
run "5 lock, 1 try, 20 requests"      lock   1  20

psql -U postgres -d spike -c "
SELECT variant, count(*) AS requests,
  count(*) FILTER (WHERE outcome = 0) AS booked,
  count(*) FILTER (WHERE outcome = 2) AS full_409,
  count(*) FILTER (WHERE outcome = 1) AS gave_up_conflict,
  count(*) FILTER (WHERE outcome = 3) AS gave_up_deadlock,
  round(percentile_cont(0.5)  WITHIN GROUP (ORDER BY ms)::numeric) AS p50_ms,
  round(percentile_cont(0.95) WITHIN GROUP (ORDER BY ms)::numeric) AS p95_ms,
  round(max(ms)) AS max_ms
FROM res GROUP BY variant ORDER BY variant"
echo "pgbench errors: $(wc -l < /tmp/errors)"

#!/usr/bin/env bash
# Compares row-lock strengths on the dealership row. Run after schema-checks.sql (database: final).
D=00000000-0000-0000-0000-000000000001
q() { psql -U postgres -d final -At "$@" 2>&1 | grep -m1 -E "ERROR|INSERT|^1$"; }
hold() { psql -qU postgres -d final -c "BEGIN" -c "SELECT 1 FROM dealerships WHERE id = '$D' $1" -c "SELECT pg_sleep(4)" -c "COMMIT" >/dev/null & sleep 1; }
fk_insert() { q -c "SET lock_timeout = '1s'" -c "INSERT INTO service_bays (dealership_id, name) VALUES ('$D', 'x')"; }

hold "FOR NO KEY UPDATE"
echo "FOR NO KEY UPDATE held, unrelated FK insert : $(fk_insert)"
echo "FOR NO KEY UPDATE held, second booking lock : $(q -c "SET lock_timeout = '1s'" -c "SELECT 1 FROM dealerships WHERE id = '$D' FOR NO KEY UPDATE")"
wait
hold "FOR UPDATE"
echo "FOR UPDATE held, unrelated FK insert        : $(fk_insert)"
wait

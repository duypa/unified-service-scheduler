-- Proves each database invariant by trying to break it. Run after schema.sql.
\set VERBOSITY terse
\pset format unaligned
\pset tuples_only on

INSERT INTO dealerships   SELECT ('00000000-0000-0000-0000-00000000000' || n)::uuid, 'D' || n, 'Europe/London' FROM generate_series(1, 2) n;
INSERT INTO skills        VALUES ('00000000-0000-0000-0000-0000000000aa', 'OIL');
INSERT INTO service_types SELECT ('00000000-0000-0000-0001-00000000000' || n)::uuid, ('00000000-0000-0000-0000-00000000000' || n)::uuid, 'Oil', 60, '00000000-0000-0000-0000-0000000000aa' FROM generate_series(1, 2) n;
INSERT INTO technicians   SELECT ('00000000-0000-0000-0002-00000000000' || n)::uuid, ('00000000-0000-0000-0000-00000000000' || n)::uuid, 'T' FROM generate_series(1, 2) n;
INSERT INTO service_bays  SELECT ('00000000-0000-0000-0003-00000000000' || n)::uuid, ('00000000-0000-0000-0000-00000000000' || n)::uuid, 'B' FROM generate_series(1, 2) n;
INSERT INTO customers     VALUES ('00000000-0000-0000-0004-000000000001', 'C');
INSERT INTO vehicles      SELECT ('00000000-0000-0000-0005-00000000000' || n)::uuid, '00000000-0000-0000-0004-000000000001', lpad(n::text, 17, '0') FROM generate_series(1, 2) n;

-- bk(dealership, technician, bay, vehicle, start, end)
CREATE FUNCTION bk(d int, t int, b int, v int, s text, e text) RETURNS text LANGUAGE plpgsql AS $$
DECLARE c text;
BEGIN
  INSERT INTO appointments (dealership_id, customer_id, vehicle_id, service_type_id, technician_id, service_bay_id, start_utc, end_utc, status, created_utc)
  VALUES (('00000000-0000-0000-0000-00000000000' || d)::uuid, '00000000-0000-0000-0004-000000000001',
          ('00000000-0000-0000-0005-00000000000' || v)::uuid, ('00000000-0000-0000-0001-00000000000' || d)::uuid,
          ('00000000-0000-0000-0002-00000000000' || t)::uuid, ('00000000-0000-0000-0003-00000000000' || b)::uuid,
          ('2027-01-04 ' || s || '+00')::timestamptz, ('2027-01-04 ' || e || '+00')::timestamptz, 'Confirmed', now());
  RETURN 'ACCEPTED';
EXCEPTION WHEN OTHERS THEN
  GET STACKED DIAGNOSTICS c = CONSTRAINT_NAME;
  RETURN 'rejected ' || SQLSTATE || ' ' || c;
END $$;

SELECT '1 baseline booking           : ' || bk(1, 1, 1, 1, '09:00', '10:00');
SELECT '2 back-to-back booking       : ' || bk(1, 1, 1, 1, '10:00', '11:00');
SELECT '3 same technician overlap    : ' || bk(1, 1, 1, 2, '09:30', '10:30');
SELECT '4 same vehicle, 2 dealerships: ' || bk(2, 2, 2, 1, '09:30', '10:30');
SELECT '5 other dealership technician: ' || bk(1, 2, 1, 2, '13:00', '14:00');
SELECT '6 other dealership bay       : ' || bk(1, 1, 2, 2, '13:00', '14:00');
SELECT '7 zero-length booking        : ' || bk(1, 1, 1, 2, '09:30', '09:30');
UPDATE appointments SET status = 'Cancelled', cancelled_utc = now() WHERE start_utc = '2027-01-04 09:00+00';
SELECT '8 rebook after cancellation  : ' || bk(1, 1, 1, 2, '09:00', '10:00');

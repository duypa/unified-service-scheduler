-- What should a booking lock? Run in the "spike" database after strategies.sql.
-- 10 technicians, 10 bays, all qualified. Bookings last 60 minutes (4 quarters).
CREATE TABLE scope_res (scenario text, mode text, outcome int, ms numeric);

CREATE FUNCTION at_q(d int, q int) RETURNS timestamptz LANGUAGE sql IMMUTABLE AS
$$ SELECT timestamptz '2027-01-01 00:00+00' + d * interval '1 day' + q * interval '15 minutes' $$;

-- d = day, q = start quarter, svc = service type. Returns 0 booked, 1 conflict, 2 full, 3 deadlock.
CREATE FUNCTION book(mode text, d int, q int, svc int, think float) RETURNS int LANGUAGE plpgsql AS $$
DECLARE t int; b int; i int; v_s timestamptz := at_q(d, q); v_e timestamptz := at_q(d, q + 4);
BEGIN
  IF mode = 'dealership' THEN PERFORM 1 FROM dealership WHERE id = 1 FOR NO KEY UPDATE;
  ELSIF mode = 'service type' THEN PERFORM pg_advisory_xact_lock(1, svc);
  ELSIF mode = 'start time' THEN PERFORM pg_advisory_xact_lock(2, d * 100 + q);
  ELSIF mode = 'dealership+day' THEN PERFORM pg_advisory_xact_lock(3, d);
  ELSIF mode = 'every slot' THEN
    FOR i IN q .. q + 3 LOOP PERFORM pg_advisory_xact_lock(4, d * 100 + i); END LOOP;
  END IF;
  SELECT id INTO t FROM tech WHERE NOT EXISTS (SELECT 1 FROM appt a WHERE a.tech_id = tech.id
    AND tstzrange(a.s, a.e, '[)') && tstzrange(v_s, v_e, '[)')) ORDER BY id LIMIT 1;
  SELECT id INTO b FROM bay WHERE NOT EXISTS (SELECT 1 FROM appt a WHERE a.bay_id = bay.id
    AND tstzrange(a.s, a.e, '[)') && tstzrange(v_s, v_e, '[)')) ORDER BY id LIMIT 1;
  IF t IS NULL OR b IS NULL THEN RETURN 2; END IF;
  IF think > 0 THEN PERFORM pg_sleep(think); END IF;
  INSERT INTO appt (dealership_id, tech_id, bay_id, s, e) VALUES (1, t, b, v_s, v_e);
  RETURN 0;
EXCEPTION
  WHEN exclusion_violation THEN RETURN 1;
  WHEN deadlock_detected THEN RETURN 3;
END $$;

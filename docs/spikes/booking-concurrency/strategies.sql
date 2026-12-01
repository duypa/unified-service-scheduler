-- Booking strategies under test. 10 technicians x 10 bays, so 10 simultaneous requests should all succeed.
CREATE EXTENSION IF NOT EXISTS btree_gist;
CREATE TABLE dealership (id int PRIMARY KEY);
INSERT INTO dealership VALUES (1);
CREATE TABLE tech (id int PRIMARY KEY);
INSERT INTO tech SELECT generate_series(1, 10);
CREATE TABLE bay (id int PRIMARY KEY);
INSERT INTO bay SELECT generate_series(1, 10);
CREATE TABLE appt (
  id bigserial PRIMARY KEY,
  dealership_id int NOT NULL REFERENCES dealership,
  tech_id int NOT NULL REFERENCES tech,
  bay_id int NOT NULL REFERENCES bay,
  s timestamptz NOT NULL,
  e timestamptz NOT NULL,
  EXCLUDE USING gist (tech_id WITH =, tstzrange(s, e, '[)') WITH &&),
  EXCLUDE USING gist (bay_id WITH =, tstzrange(s, e, '[)') WITH &&)
);
CREATE TABLE res (variant text, round int, outcome int, ms numeric);

CREATE FUNCTION slot_s(r int) RETURNS timestamptz LANGUAGE sql IMMUTABLE AS
$$ SELECT timestamptz '2027-01-01 00:00+00' + r * interval '1 hour' $$;

-- One call = one attempt = one transaction. Returns 0 booked, 1 exclusion conflict, 2 full, 3 deadlock.
-- mode: 'draft'  = lowest-id free pair, constraints only
--       'random' = random free pair, constraints only
--       'lock'   = lock dealership row first, then lowest-id free pair
-- think: simulated application round trip between read and insert.
CREATE FUNCTION attempt(mode text, r int, think float) RETURNS int LANGUAGE plpgsql AS $$
DECLARE t int; b int;
BEGIN
  IF mode = 'lock' THEN PERFORM 1 FROM dealership WHERE id = 1 FOR NO KEY UPDATE; END IF;
  SELECT id INTO t FROM tech WHERE NOT EXISTS (SELECT 1 FROM appt a WHERE a.tech_id = tech.id
    AND tstzrange(a.s, a.e, '[)') && tstzrange(slot_s(r), slot_s(r + 1), '[)'))
    ORDER BY CASE WHEN mode = 'random' THEN random() ELSE id END LIMIT 1;
  SELECT id INTO b FROM bay WHERE NOT EXISTS (SELECT 1 FROM appt a WHERE a.bay_id = bay.id
    AND tstzrange(a.s, a.e, '[)') && tstzrange(slot_s(r), slot_s(r + 1), '[)'))
    ORDER BY CASE WHEN mode = 'random' THEN random() ELSE id END LIMIT 1;
  IF t IS NULL OR b IS NULL THEN RETURN 2; END IF;
  IF think > 0 THEN PERFORM pg_sleep(think); END IF;
  INSERT INTO appt (dealership_id, tech_id, bay_id, s, e) VALUES (1, t, b, slot_s(r), slot_s(r + 1));
  RETURN 0;
EXCEPTION
  WHEN exclusion_violation THEN RETURN 1;
  WHEN deadlock_detected THEN RETURN 3;
END $$;

-- IoT Platform database schema
-- Postgres 16 — run automatically on first container boot via /docker-entrypoint-initdb.d/

CREATE TABLE IF NOT EXISTS devices (
    device_id  TEXT        PRIMARY KEY,
    first_seen TIMESTAMPTZ NOT NULL DEFAULT now(),
    last_seen  TIMESTAMPTZ NOT NULL DEFAULT now(),
    metadata   JSONB
);

-- Telemetry is partitioned by week so each partition stays small and queries
-- against recent data only touch a couple of files.
CREATE TABLE IF NOT EXISTS telemetry (
    id          BIGSERIAL,
    device_id   TEXT             NOT NULL,
    sensor_type TEXT             NOT NULL,
    value       DOUBLE PRECISION NOT NULL,
    ts          TIMESTAMPTZ      NOT NULL,
    received_at TIMESTAMPTZ      NOT NULL DEFAULT now()
) PARTITION BY RANGE (ts);

CREATE INDEX IF NOT EXISTS telemetry_device_ts  ON telemetry (device_id,   ts DESC);
CREATE INDEX IF NOT EXISTS telemetry_sensor_ts  ON telemetry (sensor_type, ts DESC);

-- Pre-create 16 weekly partitions: 8 weeks back + 8 weeks forward from deploy date.
-- Extend by adding more CREATE TABLE ... PARTITION OF rows as needed.
DO $$
DECLARE
    week_start DATE;
    week_end   DATE;
    tbl_name   TEXT;
BEGIN
    FOR i IN -8 .. 8 LOOP
        week_start := date_trunc('week', CURRENT_DATE) + (i     * INTERVAL '1 week');
        week_end   := date_trunc('week', CURRENT_DATE) + ((i+1) * INTERVAL '1 week');
        tbl_name   := 'telemetry_' || to_char(week_start, 'IYYY_IW');

        IF NOT EXISTS (
            SELECT 1 FROM pg_class WHERE relname = tbl_name
        ) THEN
            EXECUTE format(
                'CREATE TABLE %I PARTITION OF telemetry FOR VALUES FROM (%L) TO (%L)',
                tbl_name, week_start::TIMESTAMPTZ, week_end::TIMESTAMPTZ
            );
        END IF;
    END LOOP;
END;
$$;

CREATE TABLE IF NOT EXISTS anomalies (
    id           BIGSERIAL    PRIMARY KEY,
    device_id    TEXT         NOT NULL,
    sensor_type  TEXT         NOT NULL,
    value        DOUBLE PRECISION,
    ts           TIMESTAMPTZ  NOT NULL,
    anomaly_kind TEXT         NOT NULL,
    details      JSONB,
    detected_at  TIMESTAMPTZ  NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS anomalies_device_ts ON anomalies (device_id, ts DESC);

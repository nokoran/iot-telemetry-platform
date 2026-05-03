# IoT Telemetry Platform

On-premise .NET microservice platform for collecting and analysing IoT telemetry.

## Architecture

```
IoT devices  →  MQTT :1883  →  Ingress (MQTTnet)  →  RabbitMQ
                                    ↓ filter / drop junk
                               telemetry.valid exchange
                                 ↙              ↘
                          Persistence         Analyzer
                        (bulk COPY)         (EWMA z-score)
                              ↓                  ↓
                           PostgreSQL         PostgreSQL
                              ↑
                          API :8081 (read-side)
```

## Prerequisites

- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- .NET 8 SDK (for local builds / tests only)

> **Google Drive users**: pause Drive sync on this folder while running `docker compose build`
> or `dotnet build` to avoid file-lock errors on `bin/` output.

## Quick start

```bash
# 1. Start the full stack
cd IoTPlatform
docker compose up -d --build

# 2. Check health
curl http://localhost:8080/healthz   # ingress
curl http://localhost:8081/healthz   # api

# 3. Swagger UI
open http://localhost:8081/swagger
```

## Smoke test (single message)

```bash
docker run --rm --network iotplatform_iotnet eclipse-mosquitto \
  mosquitto_pub -h ingress -t devices/dev-1/telemetry/temp \
    -m '{"deviceId":"dev-1","sensorType":"temp","value":22.5,"timestamp":"2026-04-22T10:00:00Z"}'

curl "http://localhost:8081/api/devices/dev-1/telemetry?sensor=temp"
```

## Unit tests

```bash
dotnet test tests/IoTPlatform.Shared.Tests/
```

## Load tests

Requires Docker (k6 image builds with xk6-mqtt inside the container):

```bash
# 1. Baseline — 1 000 devices × 1 msg/s for 3 min
docker compose --profile loadtest run --rm k6 run /scenarios/baseline.js

# 2. Peak spike — ramp to 10 000 devices
docker compose --profile loadtest run --rm k6 run /scenarios/peak-spike.js

# 3. Junk-payload filter correctness
docker compose --profile loadtest run --rm k6 run /scenarios/junk-payloads.js
# After: GET http://localhost:8080/metrics and check mqtt_messages_received_total

# 4. DB-outage / fault tolerance
docker compose --profile loadtest run -d --rm k6 run /scenarios/db-outage.js
docker compose stop postgres     # pause DB mid-run
docker compose start postgres    # resume after 30–60 s
# Wait for queue to drain, then:
docker compose exec postgres psql -U iot -d iot \
  -c "SELECT count(*) FROM telemetry WHERE device_id LIKE 'outage-%'"
# Result must equal k6 valid_published counter → zero packet loss
```

## Pass criteria (thesis results)

| Test | Metric | Expected |
|---|---|---|
| Filtering | `mqtt_messages_received_total{result="rejected_*"}` == junk sent | ✓ |
| Throughput | `written_total` == `ingested_total` at steady state | ✓ |
| Fault tolerance | row count == k6 `valid_published` after DB outage recovery | ✓ |
| Scalability | `docker compose up -d --scale persistence=3` drains queue faster | ✓ |

## Observability

| Endpoint | Description |
|---|---|
| `http://localhost:8080/metrics` | Prometheus metrics (ingress) |
| `http://localhost:8081/metrics` | Prometheus metrics (api) |
| `http://localhost:15672` | RabbitMQ management UI (guest/guest) |
| `http://localhost:8081/swagger` | API Swagger UI |

## Extending partitions

The schema pre-creates weekly telemetry partitions for ±8 weeks. To add more:

```sql
CREATE TABLE telemetry_2026_30 PARTITION OF telemetry
  FOR VALUES FROM ('2026-07-20') TO ('2026-07-27');
```

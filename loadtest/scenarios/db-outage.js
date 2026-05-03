/**
 * DB-outage scenario: publish continuously for 5 min while the test operator
 * manually stops and starts the postgres container mid-run.
 *
 * Run this in the background, then:
 *   docker compose stop postgres    # mid-run
 *   docker compose start postgres   # resume
 *
 * After the run completes:
 *   docker compose exec postgres psql -U iot -d iot -c "SELECT count(*) FROM telemetry"
 *
 * The count must equal the "published" counter in the k6 summary (zero data loss).
 */
import { check, sleep } from "k6";
import { Counter } from "k6/metrics";

const mqtt = require("k6/x/mqtt");

const BROKER_HOST = __ENV.BROKER_HOST || "ingress";
const BROKER_PORT = parseInt(__ENV.BROKER_PORT || "1883");

export const options = {
  scenarios: {
    outage: {
      executor: "constant-vus",
      vus: 200,
      duration: "5m",
    },
  },
};

const published = new Counter("valid_published");

let rnd = Math.random() * 2000;
const deviceId = `outage-${rnd}-${__VU}`;
const client = new mqtt.Client(
    [`${BROKER_HOST}:${BROKER_PORT}`],
    "",
    "",
    true, // clean session
    deviceId,
    10000 // connect timeout
);

let connectErr;
try {
    client.connect();
} catch (error) {
    connectErr = error;
}

if (connectErr !== undefined) {
    console.error("connect error:", connectErr);
}

export default function () {
  const sensorType = "pressure";
  const value      = 1000 + Math.random() * 20;  // 1000–1020 hPa, within range

  const payload = JSON.stringify({
    deviceId,
    sensorType,
    value,
    timestamp: new Date().toISOString(),
  });

  check(client, {
    "is connected": c => c.isConnected()
  });

  let publishErr;
  try {
      client.publish(
          `devices/${deviceId}/telemetry/${sensorType}`,
          1,
          payload,
          false,
          10000 // publish timeout
      );
  } catch (error) {
      publishErr = error;
      if (error) console.log("publish error:", error);
  }

  if (check(publishErr, { "published": (v) => v === undefined })) {
    published.add(1);
  }

  sleep(1);
}

export function teardown() {
    client.close(2000);
}

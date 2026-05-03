/**
 * Junk-payload scenario: mix of valid, malformed, oversized, and out-of-range messages.
 * Success criteria:
 *   - `rejected_format_total` == malformed count
 *   - `rejected_size_total`   == oversized count
 *   - `rejected_range_total`  == out-of-range count
 *   - Only valid messages reach the DB.
 */
import { check, sleep } from "k6";

const mqtt = require("k6/x/mqtt");

const BROKER_HOST = __ENV.BROKER_HOST || "ingress";
const BROKER_PORT = parseInt(__ENV.BROKER_PORT || "1883");

export const options = {
  scenarios: {
    junk: {
      executor: "per-vu-iterations",
      vus: 50,
      iterations: 100,
    },
  },
};

const CASES = [
  // valid
  (id) => JSON.stringify({ deviceId: id, sensorType: "temp",
                          value: 22.5, timestamp: new Date().toISOString() }),
  // malformed JSON
  () => "{ not valid json {{",
  // missing deviceId
  () => JSON.stringify({ sensorType: "temp", value: 22.5, timestamp: new Date().toISOString() }),
  // oversized (5 KB > 4 KB limit)
  () => "x".repeat(5120),
  // out-of-range temperature
  (id) => JSON.stringify({ deviceId: id, sensorType: "temp",
                          value: 999.0, timestamp: new Date().toISOString() }),
];

let rnd = Math.random() * 2000;
const deviceId = `junk-${rnd}-${__VU}`;
const client = new mqtt.Client(
    [`${BROKER_HOST}:${BROKER_PORT}`],
    "",
    "",
    true, // clean session
    deviceId,
    5000 // connect timeout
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
  const payloadFn = CASES[__ITER % CASES.length];
  const payload   = payloadFn(deviceId);

  check(client, {
    "is connected": c => c.isConnected()
  });

  let publishErr;
  try {
      client.publish(
          `devices/${deviceId}/telemetry/temp`,
          1,
          payload,
          false,
          5000 // publish timeout
      );
  } catch (error) {
      publishErr = error;
      if (error) console.log("publish error:", error);
  }

  check(publishErr, { "published": (v) => v === undefined });
  sleep(1);
}

export function teardown() {
    client.close(2000);
}

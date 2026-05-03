/**
 * Peak-spike scenario: ramp from 1k to 10k devices over 2 min, hold 1 min, ramp down.
 * Validates: RabbitMQ queue absorbs the spike; ingress doesn't disconnect.
 */
import { check, sleep } from "k6";

const mqtt = require("k6/x/mqtt");

const BROKER_HOST = __ENV.BROKER_HOST || "ingress";
const BROKER_PORT = parseInt(__ENV.BROKER_PORT || "1883");

export const options = {
  scenarios: {
    spike: {
      executor: "ramping-vus",
      startVUs: 1000,
      stages: [
        { duration: "2m", target: 10000 },
        { duration: "1m", target: 10000 },
        { duration: "1m", target: 0     },
      ],
    },
  },
};

let rnd = Math.random() * 2000;
const deviceId = `spike-${rnd}-${__VU}`;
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
  const sensorType = "humidity";
  const value      = 40 + Math.random() * 30;  // 40–70 %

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

  check(publishErr, { "published": (v) => v === undefined });
  sleep(1);
}

export function teardown() {
    client.close(2000);
}

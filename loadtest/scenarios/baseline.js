/**
 * Baseline scenario: 1 000 virtual devices, each publishing 1 msg/s for 3 minutes.
 * Expected: zero message loss, ingress metrics show ~1000 accepted/s.
 */
import { check, sleep } from "k6";

const mqtt = require("k6/x/mqtt");

const BROKER_HOST = __ENV.BROKER_HOST || "ingress";
const BROKER_PORT = parseInt(__ENV.BROKER_PORT || "1883");
const DEVICES     = parseInt(__ENV.DEVICES || "1000");
const RATE_HZ     = parseFloat(__ENV.RATE_HZ || "1");

export const options = {
  scenarios: {
    devices: {
      executor: "per-vu-iterations",
      vus: DEVICES,
      iterations: 180,   // 3 minutes at 1 msg/s
      maxDuration: "4m",
    },
  },
};

// create random number to create a new topic at each run
let rnd = Math.random() * 2000;

// Connect IDs one connection per VU
const deviceId = `dev-${rnd}-${__VU}`;
const client = new mqtt.Client(
    [`${BROKER_HOST}:${BROKER_PORT}`],
    "",
    "",
    false,
    deviceId,
    2000 // connect timeout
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
  const sensorType = "temp";
  const value     = 20 + Math.random() * 10;   // 20–30 °C, within range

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
          2000 // publish timeout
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

using Prometheus;

namespace IoTPlatform.Ingress;

public static class IngressMetrics
{
    public static readonly Counter MessagesReceived = Metrics
        .CreateCounter("mqtt_messages_received_total", "Total MQTT messages received",
            labelNames: ["result"]);
}

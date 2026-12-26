namespace mqttMultimeter.Services.Scripting;

public sealed record ScriptTemplate(
    string Name,
    string Description,
    ScriptHookType HookType,
    string TopicFilter,
    string SampleTopic,
    string SamplePayload,
    bool SampleIsHex,
    string Code);

public static class ScriptTemplateLibrary
{
    public static IReadOnlyList<ScriptTemplate> All { get; } =
    [
        new ScriptTemplate(
            Name: "Client Automation: Request / Response Smoke Test",
            Description: "Connects by saved profile name, subscribes, sends a command, and awaits the matching reply.",
            HookType: ScriptHookType.Workflow,
            TopicFilter: string.Empty,
            SampleTopic: string.Empty,
            SamplePayload: string.Empty,
            SampleIsHex: false,
            Code: """
                // Connect using a saved Connection profile (or the currently selected connection when omitted).
                if (!client.isConnected) {
                    const profiles = client.connections();
                    console.log("Available connection profiles:", profiles);
                    await client.connect(profiles[0]);
                }

                console.log("Connected to:", client.activeConnectionName);

                // Subscribe to the reply topic and register the waiter BEFORE publishing so fast local replies are never missed.
                await client.subscribe("devices/demo/reply", 1);
                const replyPromise = client.waitForMessage("devices/demo/reply", 5000);

                const requestId = `req-${state.increment("requestCounter")}`;
                await client.publish(
                    "devices/demo/cmd",
                    { command: "ping", requestId, sentAt: new Date().toISOString() },
                    { qos: 1, responseTopic: "devices/demo/reply", correlationData: requestId }
                );

                console.log("Command published, awaiting response...");
                const reply = await replyPromise;
                console.log("Received reply on", reply.topic, "->", reply.payload);
                return reply.json();
                """),

        new ScriptTemplate(
            Name: "Payload Decoder: Binary Environmental Sensor",
            Description: "Decodes a 6-byte binary sensor frame (Int16 temp, Uint16 humidity, battery %, status flags) into JSON.",
            HookType: ScriptHookType.PayloadDecoder,
            TopicFilter: "sensors/+/raw",
            SampleTopic: "sensors/greenhouse-01/raw",
            SamplePayload: "9C0894115A03",
            SampleIsHex: true,
            Code: """
                // Expected 6-byte little-endian binary frame:
                // [0..1] Int16  temperature * 100 (°C)
                // [2..3] Uint16 humidity * 100 (%RH)
                // [4]    Uint8  battery (%)
                // [5]    Uint8  status bitmask (bit 0 = online, bit 1 = heaterActive)
                if (message.bytes.length < 6) {
                    return null; // Pass through to built-in format detection
                }

                const view = new DataView(message.bytes.buffer);
                const temperatureC = view.getInt16(0, true) / 100;
                const humidityPct = view.getUint16(2, true) / 100;
                const batteryPct = view.getUint8(4);
                const flags = view.getUint8(5);

                return {
                    deviceTopic: message.topic,
                    temperatureC,
                    humidityPct,
                    batteryPct,
                    online: (flags & 0x01) !== 0,
                    heaterActive: (flags & 0x02) !== 0
                };
                """),

        new ScriptTemplate(
            Name: "Publish Pre-Processor: Sequence & Timestamp Enricher",
            Description: "Automatically enriches outgoing JSON telemetry with a monotonic sequence counter and MQTT 5 user properties.",
            HookType: ScriptHookType.PublishPreProcessor,
            TopicFilter: "telemetry/#",
            SampleTopic: "telemetry/device-01",
            SamplePayload: """{"temperature": 21.5}""",
            SampleIsHex: false,
            Code: """
                const seq = state.increment("publishSequence");
                const nowIso = new Date().toISOString();

                let body;
                try {
                    body = message.json() ?? {};
                } catch {
                    body = { value: message.payload };
                }

                body.seq = seq;
                body.timestamp = nowIso;

                message.payload = JSON.stringify(body);
                message.contentType = "application/json";
                message.userProperties["x-sequence"] = String(seq);
                message.userProperties["x-enriched-by"] = "mqttMultimeter";
                """),

        new ScriptTemplate(
            Name: "Auto-Responder: Stateful Smart Switch Mock Device",
            Description: "Simulates an IoT smart switch with persistent ON/OFF/TOGGLE state and MQTT 5 Request/Response support.",
            HookType: ScriptHookType.AutoResponder,
            TopicFilter: "devices/+/cmd",
            SampleTopic: "devices/switch-01/cmd",
            SamplePayload: """{"action": "TOGGLE"}""",
            SampleIsHex: false,
            Code: """
                const parts = message.topic.split("/");
                const deviceId = parts.length > 1 ? parts[1] : "default";
                const stateKey = `switch:${deviceId}:on`;

                let action = message.payload.trim().toUpperCase();
                try {
                    const parsed = message.json();
                    if (parsed && typeof parsed.action === "string") {
                        action = parsed.action.toUpperCase();
                    }
                } catch {
                    // Plain-text command
                }

                let isOn = Boolean(state.get(stateKey, false));
                if (action === "ON") {
                    isOn = true;
                } else if (action === "OFF") {
                    isOn = false;
                } else if (action === "TOGGLE") {
                    isOn = !isOn;
                }

                state.set(stateKey, isOn);
                const transitions = state.increment(`switch:${deviceId}:count`);

                const replyTopic = message.responseTopic || `devices/${deviceId}/state`;
                console.log(`[${deviceId}] ${action} -> power=${isOn} (replying to ${replyTopic})`);

                return {
                    topic: replyTopic,
                    qos: 1,
                    payload: {
                        deviceId,
                        power: isOn ? "ON" : "OFF",
                        transitions,
                        updatedAt: new Date().toISOString()
                    }
                };
                """),

        new ScriptTemplate(
            Name: "Client Automation: Periodic Sensor Simulator",
            Description: "Publishes a smooth sine-wave telemetry burst over N iterations with configurable delay.",
            HookType: ScriptHookType.Workflow,
            TopicFilter: string.Empty,
            SampleTopic: string.Empty,
            SamplePayload: string.Empty,
            SampleIsHex: false,
            Code: """
                if (!client.isConnected) {
                    await client.connect();
                }

                const samples = 5;
                for (let i = 0; i < samples; i++) {
                    const temp = Number((22.0 + Math.sin(i * 0.6) * 2.5).toFixed(2));
                    await client.publish(
                        "sensors/simulated/temperature",
                        { sample: i + 1, temperatureC: temp, timestamp: new Date().toISOString() },
                        { qos: 0 }
                    );
                    console.log(`Published sample ${i + 1}/${samples}: ${temp} °C`);

                    if (i + 1 < samples) {
                        await delay(500);
                    }
                }

                return { publishedSamples: samples };
                """)
    ];
}

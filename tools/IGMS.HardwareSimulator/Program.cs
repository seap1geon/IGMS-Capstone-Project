using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MQTTnet;
using MQTTnet.Client;

namespace IGMS.HardwareSimulator;

/// <summary>
/// ESP32 Hardware Simulator - generates synthetic ginseng microclimate telemetry
/// and responds to irrigation actuator commands with ACK messages.
/// </summary>
class Program
{
    private static readonly Random _random = new();
    private static IMqttClient? _mqttClient;

    // Simulated device config
    private static readonly string DeviceId = Environment.GetEnvironmentVariable("IGMS_DEVICE_ID") ?? "ESP32_ZONE_A_02";
    private static readonly int GardenId = ReadIntSetting("IGMS_GARDEN_ID", 1);
    private static readonly string BrokerHost = Environment.GetEnvironmentVariable("IGMS_MQTT_HOST") ?? "localhost";
    private static readonly int BrokerPort = ReadIntSetting("IGMS_MQTT_PORT", 1883);
    private static readonly int TelemetryIntervalMs = ReadIntSetting("IGMS_TELEMETRY_INTERVAL_MS", 5000);

    static async Task Main(string[] args)
    {
        Console.WriteLine("==============================================");
        Console.WriteLine("  IGMS Hardware Simulator (ESP32 Emulator)");
        Console.WriteLine("==============================================");
        Console.WriteLine($"  Device ID : {DeviceId}");
        Console.WriteLine($"  Garden ID : {GardenId}");
        Console.WriteLine($"  Broker    : {BrokerHost}:{BrokerPort}");
        Console.WriteLine($"  Interval  : {TelemetryIntervalMs}ms");
        Console.WriteLine("==============================================\n");

        var mqttFactory = new MqttFactory();
        _mqttClient = mqttFactory.CreateMqttClient();

        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(BrokerHost, BrokerPort)
            .WithClientId($"IGMS-Simulator-{DeviceId}")
            .WithCleanSession()
            .Build();

        // Handle incoming actuator commands
        _mqttClient.ApplicationMessageReceivedAsync += HandleCommandAsync;

        // Connect with retry
        while (true)
        {
            try
            {
                if (!_mqttClient.IsConnected)
                {
                    await _mqttClient.ConnectAsync(options);
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] ✅ Connected to MQTT broker at {BrokerHost}:{BrokerPort}");

                    // Subscribe to actuator commands for this garden
                    await _mqttClient.SubscribeAsync(new MqttTopicFilterBuilder()
                        .WithTopic($"igms/actuator/{GardenId}/{DeviceId}/command")
                        .Build());

                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] 📡 Subscribed to: igms/actuator/{GardenId}/{DeviceId}/command\n");
                }

                // Generate and publish telemetry
                await PublishTelemetryAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] ❌ Error: {ex.Message}. Retrying in 5s...");
            }

            await Task.Delay(TelemetryIntervalMs);
        }
    }

    /// <summary>
    /// Generates synthetic ginseng microclimate telemetry within realistic ranges.
    /// </summary>
    private static async Task PublishTelemetryAsync()
    {
        var telemetry = new
        {
            data_source = "Simulator",
            device_id = DeviceId,
            garden_id = GardenId,
            timestamp = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            soil_moisture = Math.Round(RandomDouble(55.0, 80.0), 1),
            air_temp = Math.Round(RandomDouble(16.0, 21.0), 1),
            air_humidity = Math.Round(RandomDouble(80.0, 95.0), 1),
            light_lux = Math.Round(RandomDouble(1500.0, 3000.0), 1),
            battery_pct = _random.Next(90, 101),
            rssi_dbm = _random.Next(-70, -59)
        };

        var payload = JsonSerializer.Serialize(telemetry);
        var topic = $"igms/telemetry/{GardenId}/{DeviceId}";

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(Encoding.UTF8.GetBytes(payload))
            .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();

        await _mqttClient!.PublishAsync(message);

        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] 📤 Telemetry | " +
            $"Soil: {telemetry.soil_moisture}% | " +
            $"Temp: {telemetry.air_temp}°C | " +
            $"Humidity: {telemetry.air_humidity}% | " +
            $"Light: {telemetry.light_lux} Lux | " +
            $"Battery: {telemetry.battery_pct}% | " +
            $"RSSI: {telemetry.rssi_dbm} dBm");
    }

    /// <summary>
    /// Handles incoming actuator commands and responds with an ACK after 1 second.
    /// </summary>
    private static async Task HandleCommandAsync(MqttApplicationMessageReceivedEventArgs e)
    {
        var topic = e.ApplicationMessage.Topic;
        var expectedTopic = $"igms/actuator/{GardenId}/{DeviceId}/command";
        if (!string.Equals(topic, expectedTopic, StringComparison.Ordinal)) return;
        var payload = Encoding.UTF8.GetString(e.ApplicationMessage.PayloadSegment);

        Console.WriteLine($"\n[{DateTime.Now:HH:mm:ss}] 📥 COMMAND received on topic: {topic}");
        Console.WriteLine($"    Payload: {payload}");

        try
        {
            var command = JsonSerializer.Deserialize<ActuatorCommand>(payload);
            if (command == null) return;

            Console.WriteLine($"    Command ID: {command.CommandId} | Relay: {command.RelayId} | Action: {command.Action} | Duration: {command.DurationSec}s");
            Console.WriteLine($"    ⏳ Executing command (simulating 1s delay)...");

            // Simulate actuator execution delay
            await Task.Delay(1000);

            // Reply only for the configured simulated device.
            var gardenId = GardenId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var deviceId = DeviceId;

            // Build and publish ACK
            var ack = new
            {
                command_id = command.CommandId,
                status = "SUCCESS",
                relay_id = command.RelayId,
                executed_at = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
            };

            var ackPayload = JsonSerializer.Serialize(ack);
            var ackTopic = $"igms/actuator/{gardenId}/{deviceId}/ack";

            var ackMessage = new MqttApplicationMessageBuilder()
                .WithTopic(ackTopic)
                .WithPayload(Encoding.UTF8.GetBytes(ackPayload))
                .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
                .Build();

            await _mqttClient!.PublishAsync(ackMessage);

            Console.WriteLine($"    ✅ ACK sent to {ackTopic}: {ackPayload}\n");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"    ❌ Error processing command: {ex.Message}\n");
        }
    }

    private static double RandomDouble(double min, double max)
    {
        return min + (_random.NextDouble() * (max - min));
    }

    private static int ReadIntSetting(string name, int defaultValue) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out var value) && value > 0
            ? value
            : defaultValue;
}

/// <summary>
/// Deserialization model for incoming actuator commands.
/// </summary>
class ActuatorCommand
{
    [JsonPropertyName("command_id")]
    public string CommandId { get; set; } = string.Empty;

    [JsonPropertyName("relay_id")]
    public int RelayId { get; set; }

    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty;

    [JsonPropertyName("duration_sec")]
    public int DurationSec { get; set; }
}

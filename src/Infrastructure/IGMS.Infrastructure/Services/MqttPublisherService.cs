using System.Text;
using System.Text.Json;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MQTTnet;
using MQTTnet.Client;

namespace IGMS.Infrastructure.Services;

/// <summary>
/// MQTT publisher service for sending irrigation commands to ESP32 actuators.
/// </summary>
public class MqttPublisherService : IMqttService
{
    private readonly ILogger<MqttPublisherService> _logger;
    private readonly IConfiguration _configuration;
    private IMqttClient? _mqttClient;
    private readonly SemaphoreSlim _connectionGate = new(1, 1);

    public MqttPublisherService(ILogger<MqttPublisherService> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        await _connectionGate.WaitAsync(cancellationToken);
        try { await ConnectAsync(cancellationToken); }
        finally { _connectionGate.Release(); }
    }

    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        if (_mqttClient?.IsConnected == true) return;

        var mqttFactory = new MqttFactory();
        _mqttClient?.Dispose();
        _mqttClient = mqttFactory.CreateMqttClient();

        var brokerHost = _configuration.GetValue<string>("Mqtt:Host") ?? "localhost";
        var options = MqttConnectionOptionsFactory.Create(_configuration, $"IGMS-Publisher-{Guid.NewGuid():N}");

        await _mqttClient.ConnectAsync(options, cancellationToken);
        _logger.LogInformation("MQTT Publisher connected to {Host}", brokerHost);
    }

    public async Task PublishIrrigationCommandAsync(int gardenId, string deviceId, IrrigationCommandDto command, CancellationToken cancellationToken = default)
    {
        if (DemoDevice.IsDemo(deviceId))
            throw new InvalidOperationException("A demonstration device cannot receive irrigation commands.");

        await EnsureConnectedAsync(cancellationToken);

        var topic = $"igms/actuator/{gardenId}/{deviceId}/command";
        var payload = JsonSerializer.Serialize(command);

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(Encoding.UTF8.GetBytes(payload))
            .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(false)
            .Build();

        await _mqttClient!.PublishAsync(message, cancellationToken);

        _logger.LogInformation("Published irrigation command {CommandId} to topic {Topic}",
            command.CommandId, topic);
    }

    public async Task PublishDeviceConfigAsync(int gardenId, string deviceId, object config, CancellationToken cancellationToken = default)
    {
        if (DemoDevice.IsDemo(deviceId)) return;

        await EnsureConnectedAsync(cancellationToken);

        var topic = $"igms/actuator/{gardenId}/{deviceId}/config";
        var payload = JsonSerializer.Serialize(config, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = false
        });

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(Encoding.UTF8.GetBytes(payload))
            .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(true) // Retain so reconnecting ESP32 gets the config immediately!
            .Build();

        await _mqttClient!.PublishAsync(message, cancellationToken);

        _logger.LogInformation("Published device configuration to topic {Topic}: {Payload}",
            topic, payload);
    }
}

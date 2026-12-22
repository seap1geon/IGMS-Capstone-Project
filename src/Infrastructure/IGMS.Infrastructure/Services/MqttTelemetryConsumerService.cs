using System.Text;
using System.Text.Json;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Infrastructure.Hubs;
using IGMS.Persistence;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MQTTnet;
using MQTTnet.Client;

namespace IGMS.Infrastructure.Services;

/// <summary>
/// Background service that connects to EMQX MQTT broker, subscribes to telemetry
/// and actuator ACK topics, persists data to DB, and broadcasts to SignalR clients.
/// </summary>
public class MqttTelemetryConsumerService : BackgroundService
{
    private readonly ILogger<MqttTelemetryConsumerService> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHubContext<TelemetryHub> _hubContext;
    private readonly IConfiguration _configuration;
    private readonly TelemetrySubscriptions _subscriptions;
    private IMqttClient? _mqttClient;

    public MqttTelemetryConsumerService(
        ILogger<MqttTelemetryConsumerService> logger,
        IServiceScopeFactory scopeFactory,
        IHubContext<TelemetryHub> hubContext,
        IConfiguration configuration, TelemetrySubscriptions subscriptions)
    {
        _logger = logger;
        _scopeFactory = scopeFactory;
        _hubContext = hubContext;
        _configuration = configuration;
        _subscriptions = subscriptions;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var mqttFactory = new MqttFactory();
        _mqttClient = mqttFactory.CreateMqttClient();

        var brokerHost = _configuration.GetValue<string>("Mqtt:Host") ?? "localhost";
        var options = MqttConnectionOptionsFactory.Create(_configuration, $"IGMS-Backend-{Guid.NewGuid():N}");

        _mqttClient.ApplicationMessageReceivedAsync += HandleMessageAsync;

        // Retry connection loop
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!_mqttClient.IsConnected)
                {
                    await _mqttClient.ConnectAsync(options, stoppingToken);
                    _logger.LogInformation("Connected to MQTT broker at {Host}", brokerHost);

                    // Subscribe to telemetry and ACK topics
                    await _mqttClient.SubscribeAsync(new MqttTopicFilterBuilder()
                        .WithTopic("igms/telemetry/+/+")
                        .Build(), stoppingToken);

                    await _mqttClient.SubscribeAsync(new MqttTopicFilterBuilder()
                        .WithTopic("igms/actuator/+/+/ack")
                        .Build(), stoppingToken);

                    _logger.LogInformation("Subscribed to MQTT topics: igms/telemetry/+/+ and igms/actuator/+/+/ack");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to connect to MQTT broker. Retrying in 5 seconds...");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task HandleMessageAsync(MqttApplicationMessageReceivedEventArgs e)
    {
        var topic = e.ApplicationMessage.Topic;
        var payload = Encoding.UTF8.GetString(e.ApplicationMessage.PayloadSegment);

        _logger.LogDebug("Received MQTT message on topic: {Topic}", topic);

        try
        {
            if (topic.StartsWith("igms/telemetry/"))
            {
                if (!e.ApplicationMessage.Retain) await HandleTelemetryAsync(payload, topic);
            }
            else if (topic.EndsWith("/ack"))
            {
                if (!e.ApplicationMessage.Retain) await HandleCommandAckAsync(payload, topic);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing MQTT message from topic: {Topic}", topic);
        }
    }

    private async Task HandleTelemetryAsync(string payload, string topic)
    {
        using var document = JsonDocument.Parse(payload);
        var requiredFields = new[] { "device_id", "garden_id", "timestamp", "soil_moisture", "air_temp", "air_humidity", "light_lux", "battery_pct", "rssi_dbm" };
        if (requiredFields.Any(field => !document.RootElement.TryGetProperty(field, out _)))
        {
            _logger.LogWarning("Rejected incomplete telemetry on topic {Topic}", topic);
            return;
        }
        var telemetryDto = JsonSerializer.Deserialize<TelemetryDto>(payload);
        if (telemetryDto == null) return;

        var isSimulatorTelemetry = string.Equals(telemetryDto.DataSource, DemoDevice.DataSource, StringComparison.OrdinalIgnoreCase);
        var isDeviceTelemetry = string.Equals(telemetryDto.DataSource, "Device", StringComparison.OrdinalIgnoreCase);
        if (DemoDevice.IsDemo(telemetryDto.DeviceId) ||
            (!isDeviceTelemetry && !isSimulatorTelemetry) ||
            topic != $"igms/telemetry/{telemetryDto.GardenId}/{telemetryDto.DeviceId}" ||
            telemetryDto.Timestamp.Kind != DateTimeKind.Utc ||
            !double.IsFinite(telemetryDto.SoilMoisture) || !double.IsFinite(telemetryDto.AirTemp) ||
            !double.IsFinite(telemetryDto.AirHumidity) || !double.IsFinite(telemetryDto.LightLux) ||
            string.IsNullOrWhiteSpace(telemetryDto.DeviceId) ||
            telemetryDto.Timestamp < new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc) ||
            telemetryDto.Timestamp > DateTime.UtcNow.AddMinutes(5) ||
            telemetryDto.SoilMoisture is < 0 or > 100 ||
            telemetryDto.AirHumidity is < 0 or > 100 ||
            telemetryDto.AirTemp is < -80 or > 80 ||
            telemetryDto.LightLux < 0 ||
            telemetryDto.BatteryPct is < 0 or > 100 ||
            telemetryDto.RssiDbm is < -150 or > 0)
        {
            _logger.LogWarning("Rejected invalid telemetry payload for device {DeviceId}", telemetryDto.DeviceId);
            return;
        }

        // Persist to database via scoped service
        using var scope = _scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITelemetryRepository>();
        var dbContext = scope.ServiceProvider.GetRequiredService<IGMS.Persistence.IGMSDbContext>();

        var registeredDevice = await dbContext.Devices
            .Include(d => d.IrrigationRule)
            .FirstOrDefaultAsync(
                d => d.DeviceCode == telemetryDto.DeviceId && d.GardenId == telemetryDto.GardenId && !d.IsDeleted && !d.Garden.IsDeleted && d.Status != "Disabled");
        if (registeredDevice == null)
        {
            _logger.LogWarning("Rejected telemetry from unregistered device {DeviceId} for garden {GardenId}",
                telemetryDto.DeviceId, telemetryDto.GardenId);
            return;
        }

        // Fallback to real UTC time if device clock has not synchronized via NTP (fallback date: 2026-11-04)
        var utcNow = DateTime.UtcNow;
        var switchMode = MonitoringRules.NormalizeSwitchMode(telemetryDto.SwitchMode);
        var lightStatus = MonitoringRules.NormalizeRelayStatus(telemetryDto.LightStatus);
        var pumpStatus = MonitoringRules.NormalizeRelayStatus(telemetryDto.PumpStatus);
        if (switchMode != null) telemetryDto.SwitchMode = switchMode;
        if (lightStatus != null) telemetryDto.LightStatus = lightStatus;
        if (pumpStatus != null) telemetryDto.PumpStatus = pumpStatus;
        if (pumpStatus == "ON")
        {
            if ((!telemetryDto.DurationSec.HasValue || telemetryDto.DurationSec.Value <= 0) &&
                registeredDevice.IrrigationRule is { IsDeleted: false, IsEnabled: true, PumpDurationSeconds: > 0 } activeRule)
            {
                telemetryDto.DurationSec = activeRule.PumpDurationSeconds;
            }
        }
        else if (pumpStatus == "OFF")
        {
            telemetryDto.DurationSec = null;
        }

        var deviceChanged = false;
        if (registeredDevice.Status == "Pending")
        {
            registeredDevice.Status = "Active";
            registeredDevice.UpdatedAt = utcNow;
            deviceChanged = true;
        }
        if (switchMode != null && !string.Equals(registeredDevice.HardwareSwitchMode, switchMode, StringComparison.Ordinal))
        {
            registeredDevice.HardwareSwitchMode = switchMode;
            deviceChanged = true;
        }
        if (lightStatus != null && !string.Equals(registeredDevice.HardwareLightStatus, lightStatus, StringComparison.Ordinal))
        {
            registeredDevice.HardwareLightStatus = lightStatus;
            deviceChanged = true;
        }
        if (pumpStatus != null && !string.Equals(registeredDevice.HardwarePumpStatus, pumpStatus, StringComparison.Ordinal))
        {
            registeredDevice.HardwarePumpStatus = pumpStatus;
            deviceChanged = true;
        }
        var shouldRefreshHardwareStamp = (switchMode != null || lightStatus != null || pumpStatus != null) &&
            (!registeredDevice.HardwareStateUpdatedAt.HasValue || (utcNow - registeredDevice.HardwareStateUpdatedAt.Value) >= TimeSpan.FromSeconds(15));
        if (deviceChanged || shouldRefreshHardwareStamp)
        {
            registeredDevice.HardwareStateUpdatedAt = utcNow;
            await dbContext.SaveChangesAsync();
        }
        var useReceiptTime = telemetryDto.Timestamp.Date == new DateTime(2026, 11, 4) ||
            Math.Abs((telemetryDto.Timestamp - utcNow).TotalMinutes) > 30;
        if (useReceiptTime)
        {
            telemetryDto.Timestamp = utcNow;
        }

        if (isDeviceTelemetry && _configuration.GetValue<bool>("AlertRules:UseParcelClimateProfiles") && registeredDevice.ParcelId is int parcelId)
        {
            var allowTrial = _configuration.GetValue<bool>("AlertRules:AllowTrialClimateProfiles");
            telemetryDto.ClimateProfileId = await dbContext.ParcelClimateProfiles.AsNoTracking()
                .Where(p => p.ParcelId == parcelId && p.Parcel.GardenId == telemetryDto.GardenId && !p.Parcel.IsDeleted &&
                    (p.Approved || allowTrial) && p.EffectiveAt <= telemetryDto.Timestamp)
                .OrderByDescending(p => p.EffectiveAt).ThenByDescending(p => p.Id)
                .Select(p => (int?)p.Id).FirstOrDefaultAsync();
        }

        var telemetryLog = new TelemetryLog
        {
            DeviceId = telemetryDto.DeviceId,
            GardenId = telemetryDto.GardenId,
            ParcelId = registeredDevice.ParcelId,
            Timestamp = telemetryDto.Timestamp,
            ClimateProfileId = telemetryDto.ClimateProfileId,
            AirTemperatureMeasured = telemetryDto.AirTemperatureMeasured,
            AirHumidityMeasured = telemetryDto.AirHumidityMeasured,
            SoilMoisture = (float)telemetryDto.SoilMoisture,
            AirTemp = (float)telemetryDto.AirTemp,
            AirHumidity = (float)telemetryDto.AirHumidity,
            LightLux = (float)telemetryDto.LightLux,
            BatteryPct = telemetryDto.BatteryPct,
            RssiDbm = telemetryDto.RssiDbm,
            DataSource = isSimulatorTelemetry ? DemoDevice.DataSource : "Device"
        };

        telemetryDto.DataSource = telemetryLog.DataSource;
        telemetryDto.ParcelId = registeredDevice.ParcelId;

        await repository.AddAsync(telemetryLog);

        var alertService = scope.ServiceProvider.GetRequiredService<IAlertService>();
        try
        {
            await alertService.EvaluateAndAlertAsync(telemetryDto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Alert evaluation failed for {DeviceId} in garden {GardenId}",
                telemetryDto.DeviceId, telemetryDto.GardenId);
        }

        var connections = await _subscriptions.GetRecipientsAsync(dbContext, telemetryDto.GardenId, telemetryDto.ParcelId);
        if (connections.Count > 0)
            await _hubContext.Clients.Clients(connections).SendAsync("ReceiveTelemetry", telemetryDto);

        _logger.LogInformation("Telemetry persisted and broadcast for device {DeviceId} in garden {GardenId}",
            telemetryDto.DeviceId, telemetryDto.GardenId);
    }

    private async Task HandleCommandAckAsync(string payload, string topic)
    {
        var ackDto = JsonSerializer.Deserialize<CommandAckDto>(payload);
        if (ackDto == null || string.IsNullOrWhiteSpace(ackDto.CommandId)) return;
        using var scope = _scopeFactory.CreateScope();
        var accepted = await scope.ServiceProvider.GetRequiredService<IIrrigationCommandService>().HandleAckAsync(topic, ackDto);
        if (!accepted)
            _logger.LogWarning("Ignored unmatched, invalid, duplicate or late command ACK");
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_mqttClient?.IsConnected == true)
        {
            await _mqttClient.DisconnectAsync();
            _logger.LogInformation("Disconnected from MQTT broker");
        }

        await base.StopAsync(cancellationToken);
    }
}

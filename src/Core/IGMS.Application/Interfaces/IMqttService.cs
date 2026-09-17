using IGMS.Application.DTOs;

namespace IGMS.Application.Interfaces;

/// <summary>
/// Service interface for MQTT message publishing (commands to actuators).
/// </summary>
public interface IMqttService
{
    /// <summary>
    /// Publishes an irrigation command to the specified device.
    /// Topic: igms/actuator/{gardenId}/{deviceId}/command
    /// </summary>
    Task PublishIrrigationCommandAsync(int gardenId, string deviceId, IrrigationCommandDto command, CancellationToken cancellationToken = default);
}

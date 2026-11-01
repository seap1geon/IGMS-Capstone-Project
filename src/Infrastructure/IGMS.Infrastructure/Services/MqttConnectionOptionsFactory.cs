using Microsoft.Extensions.Configuration;
using MQTTnet.Client;

namespace IGMS.Infrastructure.Services;

/// <summary>Shared connection policy for the telemetry consumer and command publisher.</summary>
public static class MqttConnectionOptionsFactory
{
    public static MqttClientOptions Create(IConfiguration configuration, string clientId)
    {
        var host = configuration["Mqtt:Host"] ?? "localhost";
        if (string.IsNullOrWhiteSpace(host) || host.Contains('/') || host.Contains(':'))
            throw new InvalidOperationException("Mqtt:Host must be a DNS name or IPv4 address without a scheme or port.");

        var useTls = configuration.GetValue<bool>("Mqtt:UseTls");
        var port = configuration.GetValue<int?>("Mqtt:Port") ?? (useTls ? 8883 : 1883);
        if (port is < 1 or > 65535)
            throw new InvalidOperationException("Mqtt:Port must be between 1 and 65535.");

        var username = configuration["Mqtt:Username"];
        var password = configuration["Mqtt:Password"];
        if (!string.IsNullOrEmpty(password) && string.IsNullOrWhiteSpace(username))
            throw new InvalidOperationException("Mqtt:Username is required when Mqtt:Password is set.");

        var builder = new MqttClientOptionsBuilder()
            .WithTcpServer(host, port)
            .WithClientId(clientId)
            .WithCleanSession();

        if (!string.IsNullOrWhiteSpace(username))
            builder.WithCredentials(username, password);

        // Keep the platform certificate-chain and hostname validation. Never bypass it.
        if (useTls)
            builder.WithTlsOptions(tls => tls.UseTls());

        return builder.Build();
    }
}

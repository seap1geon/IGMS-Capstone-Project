using IGMS.Infrastructure.Services;
using IGMS.WebApi.Configuration;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Configuration;
using MQTTnet.Client;
using System.Net;

var count = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new Exception(label);
    count++;
}
IConfiguration Config(params (string Key, string Value)[] values) =>
    new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();
void Reject(Action action, string label)
{
    try { action(); }
    catch (InvalidOperationException) { count++; return; }
    throw new Exception(label);
}

var local = MqttConnectionOptionsFactory.Create(Config(), "local-check");
var localTcp = (MqttClientTcpOptions)local.ChannelOptions;
Check(localTcp.RemoteEndpoint is DnsEndPoint { Host: "localhost", Port: 1883 }, "Local broker compatibility");
Check(local.Credentials == null, "Local anonymous compatibility");
Check(localTcp.TlsOptions?.UseTls != true, "Local TCP compatibility");

// Ephemeral fixtures: never store broker credentials, even fake ones, in source.
var fixtureUsername = Guid.NewGuid().ToString("N");
var fixturePassword = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
var cloud = MqttConnectionOptionsFactory.Create(Config(("Mqtt:Host", "broker.example.com"),
    ("Mqtt:UseTls", "true"), ("Mqtt:Username", fixtureUsername), ("Mqtt:Password", fixturePassword)), "cloud-check");
var cloudTcp = (MqttClientTcpOptions)cloud.ChannelOptions;
Check(cloudTcp.RemoteEndpoint is DnsEndPoint { Port: 8883 } && cloudTcp.TlsOptions.UseTls, "Cloud defaults to TLS port");
Check(cloud.Credentials != null, "Broker credentials enabled");
Check(!cloudTcp.TlsOptions.AllowUntrustedCertificates && !cloudTcp.TlsOptions.IgnoreCertificateChainErrors &&
      !cloudTcp.TlsOptions.IgnoreCertificateRevocationErrors && cloudTcp.TlsOptions.CertificateValidationHandler == null,
      "Certificate validation stays enabled");
var explicitPort = MqttConnectionOptionsFactory.Create(Config(("Mqtt:UseTls", "true"), ("Mqtt:Port", "8884")), "custom");
Check(((MqttClientTcpOptions)explicitPort.ChannelOptions).RemoteEndpoint is DnsEndPoint { Port: 8884 }, "Custom TLS port supported");
foreach (var host in new[] { "", "mqtts://broker.example.com", "broker.example.com:8883" })
    Reject(() => MqttConnectionOptionsFactory.Create(Config(("Mqtt:Host", host)), "invalid"), "Invalid host accepted");
foreach (var port in new[] { "0", "65536", "-1" })
    Reject(() => MqttConnectionOptionsFactory.Create(Config(("Mqtt:Port", port)), "invalid"), "Invalid port accepted");
Reject(() => MqttConnectionOptionsFactory.Create(Config(("Mqtt:Password", fixturePassword)), "invalid"), "Password without username accepted");

Check(CorsSettings.GetAllowedOrigins(Config(), true).Contains("http://localhost:5197"), "Local CORS preserved");
Check(CorsSettings.GetAllowedOrigins(Config(), false).Length == 0, "No production wildcard or local fallback");
var origins = CorsSettings.GetAllowedOrigins(Config(("Cors:AllowedOrigins:0", "https://igms-webadmin.onrender.com/")), false);
var policy = new CorsPolicyBuilder().WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials().Build();
Check(policy.IsOriginAllowed("https://igms-webadmin.onrender.com") && policy.SupportsCredentials, "Render origin allowed with credentials");
Check(!policy.IsOriginAllowed("https://unrelated.example.com"), "Unlisted origin denied");
Check(!policy.IsOriginAllowed("https://igms-webadmin.onrender.com.attacker.example"), "Similar domain denied");
var userInfoOrigin = new UriBuilder("https://example.com") { UserName = fixtureUsername, Password = fixturePassword }.Uri.AbsoluteUri;
foreach (var origin in new[] { "*", "https://*.onrender.com", "https://example.com/path", "https://example.com?x=1",
    "https://example.com#fragment", userInfoOrigin, "http://example.com" })
    Reject(() => CorsSettings.GetAllowedOrigins(Config(("Cors:AllowedOrigins:0", origin)), false), "Invalid production origin accepted");
Console.WriteLine($"PASS: {count} cloud configuration checks. No DB, broker or hardware connections were made.");

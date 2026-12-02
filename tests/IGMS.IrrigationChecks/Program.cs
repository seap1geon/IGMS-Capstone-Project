using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Infrastructure.Services;
using IGMS.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

if (args.Contains("--sqlserver"))
{
    await SqlServerChecks.RunAsync();
    return;
}

var checks = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new Exception("FAIL: " + label);
    checks++;
    Console.WriteLine("PASS: " + label);
}
await using var connection = new SqliteConnection("Data Source=:memory:");
await connection.OpenAsync();
await using var db = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options);
await db.Database.EnsureCreatedAsync();
var clock = new TestClock();
var broker = new RecordingMqtt();
var config = new IrrigationOptions();
var service = new IrrigationCommandService(db, broker, Options.Create(config), clock, NullLogger<IrrigationCommandService>.Instance);
var stamp = Guid.NewGuid().ToString("N");
foreach (var role in new[] { "Farmer", "FarmManager", "SystemAdmin" })
{
    var existingRole = await db.Roles.SingleAsync(r => r.Name == role);
    db.Users.Add(new ApplicationUser { Id = role, UserName = role, NormalizedUserName = role.ToUpperInvariant(), IsActive = true,
        AssignedGardenId = 4, SecurityStamp = stamp });
    db.UserRoles.Add(new IdentityUserRole<string> { UserId = role, RoleId = existingRole.Id });
}
db.Gardens.AddRange(new Garden { Id = 4, Name = "QA garden", CreatedBy = "FarmManager" },
    new Garden { Id = 7, Name = "Other garden", CreatedBy = "other" });
db.Devices.AddRange(new Device { GardenId = 4, DeviceCode = "QA_NODE", Status = "Active", DeviceType = "Actuator" },
    new Device { GardenId = 7, DeviceCode = "OTHER_NODE", Status = "Active", DeviceType = "Actuator" },
    new Device { GardenId = 4, DeviceCode = "DISABLED", Status = "Disabled" });
await db.SaveChangesAsync();
ClaimsPrincipal Actor(string role, string? securityStamp = null) => new(new ClaimsIdentity(new[]
{
    new Claim(ClaimTypes.NameIdentifier, role), new Claim(ClaimTypes.Role, role),
    new Claim("garden_id", "7"), // Deliberately stale/forged; DB assignment wins.
    new Claim("security_stamp", securityStamp ?? stamp)
}, "qa"));
var farmer = Actor("Farmer");
var manager = Actor("FarmManager");
var admin = Actor("SystemAdmin");
var on = new IrrigationRequest(4, "QA_NODE", 1, "ON", 10);
var off = on with { Action = "OFF", DurationSec = 0 };
async Task<IrrigationCommandLog> Row(string id) => await db.IrrigationCommandLogs.AsNoTracking().SingleAsync(c => c.CommandId == id);
CommandAckDto Ack(string id) => new() { CommandId = id, RelayId = 1, Status = "SUCCESS", ExecutedAt = clock.GetUtcNow().UtcDateTime };
const string topic = "igms/actuator/4/QA_NODE/ack";

Check((await service.SubmitAsync(new ClaimsPrincipal(), on, null)).StatusCode == 401, "Anonymous rejected");
Check((await service.SubmitAsync(Actor("Farmer", "stale"), on, null)).StatusCode == 401, "Stale session rejected");
Check((await service.SubmitAsync(farmer, on with { GardenId = 7, DeviceId = "OTHER_NODE" }, null)).StatusCode == 403, "Forged garden claim cannot cross DB assignment");
Check((await service.SubmitAsync(manager, on with { GardenId = 7, DeviceId = "OTHER_NODE" }, null)).StatusCode == 403, "Manager cannot control unowned garden");
Check((await service.SubmitAsync(farmer, on with { DeviceId = "OTHER_NODE" }, null)).StatusCode == 404, "Device must belong to selected garden");
Check((await service.SubmitAsync(farmer, on with { DeviceId = "DISABLED" }, null)).StatusCode == 404, "Disabled device rejected");
foreach (var request in new[] { on with { RelayId = 2 }, on with { Action = "INVALID" }, on with { DurationSec = 0 },
    on with { DurationSec = 121 }, on with { DeviceId = "device/other" } })
    Check((await service.SubmitAsync(farmer, request, null)).StatusCode == 400, "Invalid command rejected");
Check((await service.SubmitAsync(farmer, on, "not-a-uuid")).StatusCode == 400, "Invalid idempotency key rejected");
Check((await service.SubmitAsync(farmer, on, null)).StatusCode == 503 && broker.Commands.Count == 0, "ON blocked until firmware readiness enabled");
var stopped = await service.SubmitAsync(farmer, off, null);
Check(stopped.StatusCode == 202 && broker.Commands.Single().Action == "OFF", "OFF available while starts locked");
Check((await Row(stopped.Command!.CommandId)).DurationSec == 1, "OFF ignores irrelevant duration");
Check(await service.HandleAckAsync(topic, Ack(stopped.Command.CommandId)), "Matching OFF ACK accepted");
config.AllowStartCommands = true;
var key = Guid.NewGuid().ToString();
var started = await service.SubmitAsync(manager, on, key);
var id = started.Command!.CommandId;
var published = broker.Commands.Count;
Check(started.StatusCode == 202 && started.Command.Status == "Pending", "ON reserved and published pending ACK");
Check((await service.SubmitAsync(manager, on, key)).Command!.CommandId == id && broker.Commands.Count == published, "Same idempotency key never republishes");
Check((await service.SubmitAsync(manager, on with { DurationSec = 11 }, key)).StatusCode == 409, "Reused key with different payload conflicts");
Check((await service.SubmitAsync(manager, on, null)).StatusCode == 409, "Second pending ON conflicts");
Check(!await service.HandleAckAsync("igms/actuator/7/OTHER_NODE/ack", Ack(id)), "Wrong device/garden ACK ignored");
var ack = Ack(id); ack.RelayId = 2;
Check(!await service.HandleAckAsync(topic, ack), "Wrong relay ACK ignored");
ack = Ack(id); ack.Status = "COMPLETED";
Check(!await service.HandleAckAsync(topic, ack), "Unsupported completion claim ignored");
ack = Ack(id); ack.ExecutedAt = DateTime.SpecifyKind(ack.ExecutedAt, DateTimeKind.Unspecified);
Check(!await service.HandleAckAsync(topic, ack), "Non-UTC ACK ignored");
Check(!await service.HandleAckAsync("igms/actuator/bad/QA_NODE/ack", Ack(id)), "Malformed topic ignored without fallback garden");
Check(!await service.HandleAckAsync(topic, Ack("AUTO-unknown")), "Malformed edge command ID rejected");
var auto = Ack("AUTO-1234");
Check(await service.HandleAckAsync(topic, auto) && (await Row(auto.CommandId)).CommandSource == "Automatic",
    "Valid edge event is recorded independently of manual commands");
auto.Status = "COMPLETED";
Check(await service.HandleAckAsync(topic, auto) && (await Row(auto.CommandId)).Status == "COMPLETED",
    "Edge completion updates its own event");
Check(await service.HandleAckAsync(topic, Ack(id)), "Matching ON ACK accepted");
Check((await Row(id)).Status == "Acknowledged", "SUCCESS means acknowledged, not watering completed");
Check(!await service.HandleAckAsync(topic, Ack(id)), "Duplicate ACK is a no-op");
Check((await service.GetAsync(farmer, id)).Command!.CompletionConfirmed == false, "Status never invents completion");
Check((await service.GetAsync(Actor("Farmer", "stale"), id)).StatusCode == 401, "Status protects stale session");
Check((await service.SubmitAsync(manager, on, null)).StatusCode == 409, "ON overlap blocked after ACK within expected run window");
var overlapMsg = (await service.SubmitAsync(manager, on, null)).Message;
Check(overlapMsg.Contains("còn") && (overlapMsg.Contains("giây") || overlapMsg.Contains("phút")), "Overlap 409 message tells user exact remaining duration");
Check((await service.SubmitAsync(manager, off, null)).StatusCode == 202, "OFF bypasses pending/active ON gate");
clock.Advance(41);
Check(await service.ExpireAsync() >= 1, "Unacknowledged commands expire");
Check((await Row(id)).Status == "Acknowledged", "Sweep cannot overwrite acknowledged command");
Check(!await service.HandleAckAsync(topic, Ack(stopped.Command.CommandId)), "Old terminal ACK cannot mutate command");
var timed = await service.SubmitAsync(manager, on, null);
Check(timed.StatusCode == 202, "New ON allowed after conservative previous-run window");
clock.Advance(31);
Check((await service.GetAsync(manager, timed.Command!.CommandId)).Command!.Status == "TIMEOUT", "Status read expires lost ACK even without worker");
var timeoutOverlapMsg = (await service.SubmitAsync(manager, on, null)).Message;
Check(timeoutOverlapMsg.Contains("còn"), "Timeout overlap 409 message tells user remaining wait time");
await db.Devices.Where(d => d.DeviceCode == "QA_NODE").ExecuteUpdateAsync(s => s
    .SetProperty(d => d.HardwareSwitchMode, "OFF")
    .SetProperty(d => d.HardwareStateUpdatedAt, clock.GetUtcNow().UtcDateTime));
var beforeSwitchOffCount = await db.IrrigationCommandLogs.CountAsync();
var switchOffBlocked = await service.SubmitAsync(manager, on, null);
Check(switchOffBlocked.StatusCode == 409 && switchOffBlocked.Message.Contains("TẮT") && await db.IrrigationCommandLogs.CountAsync() == beforeSwitchOffCount,
    "Switch OFF blocks remote ON immediately without creating Pending row");
await db.Devices.Where(d => d.DeviceCode == "QA_NODE").ExecuteUpdateAsync(s => s
    .SetProperty(d => d.HardwareSwitchMode, "MANUAL")
    .SetProperty(d => d.HardwareStateUpdatedAt, clock.GetUtcNow().UtcDateTime));
var switchManualBlocked = await service.SubmitAsync(manager, on, null);
Check(switchManualBlocked.StatusCode == 409 && switchManualBlocked.Message.Contains("THỦ CÔNG") && await db.IrrigationCommandLogs.CountAsync() == beforeSwitchOffCount,
    "Switch MANUAL blocks remote ON immediately without creating Pending row");
await db.Devices.Where(d => d.DeviceCode == "QA_NODE").ExecuteUpdateAsync(s => s
    .SetProperty(d => d.HardwareSwitchMode, "AUTO")
    .SetProperty(d => d.HardwarePumpStatus, "OFF")
    .SetProperty(d => d.HardwareStateUpdatedAt, clock.GetUtcNow().UtcDateTime));
var resolvedAfterTimeout = await service.SubmitAsync(manager, on, null);
Check(resolvedAfterTimeout.StatusCode == 202, "TIMEOUT lock clears once fresher online telemetry confirms pump OFF in AUTO mode");
await db.Devices.Where(d => d.DeviceCode == "QA_NODE").ExecuteUpdateAsync(s => s
    .SetProperty(d => d.HardwareSwitchMode, (string?)null)
    .SetProperty(d => d.HardwarePumpStatus, (string?)null)
    .SetProperty(d => d.HardwareStateUpdatedAt, (DateTime?)null));
clock.Advance(41);
await service.ExpireAsync();
Check(!await service.HandleAckAsync(topic, Ack(timed.Command.CommandId)), "Late ACK cannot replace timeout");
broker.Fail = true;
var uncertain = await service.SubmitAsync(manager, off, key = Guid.NewGuid().ToString());
Check(uncertain.StatusCode == 503 && uncertain.Command!.Status == "DeliveryUnknown", "Publish failure records uncertain delivery");
broker.Fail = false;
published = broker.Commands.Count;
Check((await service.SubmitAsync(manager, off, key)).StatusCode == 200 && broker.Commands.Count == published, "Uncertain command never automatically republished");
Check(await service.HandleAckAsync(topic, Ack(uncertain.Command!.CommandId)), "Timely ACK can resolve uncertain delivery");
var lot = new Parcel { GardenId = 4, Name = "QA parcel" };
db.Parcels.Add(lot);
await db.SaveChangesAsync();
await db.Devices.Where(d => d.DeviceCode == "QA_NODE").ExecuteUpdateAsync(set => set.SetProperty(d => d.ParcelId, lot.Id));
db.ParcelAssignments.Add(new ParcelAssignment { ParcelId = lot.Id, FarmerId = "Farmer", AssignedByUserId = "FarmManager", StartedAt = clock.GetUtcNow().UtcDateTime });
await db.SaveChangesAsync();
var parcelConfig = new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?> { ["ParcelAssignments:EnforceAccess"] = "true" }).Build();
await using (var parcelDb = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options, parcelConfig))
{
    var parcelService = new IrrigationCommandService(parcelDb, broker, Options.Create(config), clock, NullLogger<IrrigationCommandService>.Instance);
    var parcelKey = Guid.NewGuid().ToString();
    var parcelCommand = await parcelService.SubmitAsync(farmer, off, parcelKey);
    Check(parcelCommand.StatusCode == 202 && (await Row(parcelCommand.Command!.CommandId)).ParcelId == lot.Id,
        "Farmer command keeps originating parcel");
    Check((await parcelService.GetTargetsAsync(farmer)).Devices.Any(d => d.DeviceId == "QA_NODE") &&
        (await parcelService.GetAsync(farmer, parcelCommand.Command!.CommandId)).StatusCode == 200,
        "Farmer can list actuators and view commands in the assigned parcel");
    await db.ParcelAssignments.Where(a => a.ParcelId == lot.Id)
        .ExecuteUpdateAsync(set => set.SetProperty(a => a.EndedAt, clock.GetUtcNow().UtcDateTime));
    Check((await parcelService.GetTargetsAsync(farmer)).Devices.Count == 0 &&
        (await parcelService.GetAsync(farmer, parcelCommand.Command!.CommandId)).StatusCode == 404 &&
        (await parcelService.SubmitAsync(farmer, off, parcelKey)).StatusCode == 404,
        "Revocation removes actuator, command history and replay access");
}
db.ChangeTracker.Clear();
await db.Users.Where(u => u.Id == "Farmer").ExecuteUpdateAsync(s => s.SetProperty(u => u.AssignedGardenId, 7));
Check((await service.GetAsync(farmer, id)).StatusCode == 404, "Reassignment removes status access immediately");
Check((await service.SubmitAsync(farmer, off, null)).StatusCode == 403, "Reassignment removes command access immediately");
await db.Users.Where(u => u.Id == "Farmer").ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
Check((await service.SubmitAsync(farmer, off, null)).StatusCode == 401, "Disabled account rejected");
await db.UserRoles.Where(r => r.UserId == "FarmManager").ExecuteDeleteAsync();
Check((await service.SubmitAsync(manager, off, null)).StatusCode == 403, "Removed DB role overrides stale role claim");
Check((await service.SubmitAsync(admin, on with { GardenId = 7, DeviceId = "OTHER_NODE" }, null)).StatusCode == 202, "Admin can access another active garden");
Check(await db.AdminAuditLogs.CountAsync(a => a.Action == "IRRIGATION") >= 5, "Direct API service operations are audited");
Console.WriteLine($"PASS: {checks} relational command checks; SQLite in-memory and recording MQTT only. No production DB or devices contacted.");
await HttpChecks.RunAsync(connection, stamp, args.Contains("--capture-ui"));

var reportNow = DateTime.UtcNow;
var example = new IrrigationCommandLog { Action = "ON", Status = "Pending", CommandSentAt = reportNow, DurationSec = 60 };
Check(OperationalReporting.PumpStatus(example, reportNow) == "PENDING", "Pending ON is not watering");
example.Status = "Acknowledged";
Check(OperationalReporting.PumpStatus(example, reportNow.AddSeconds(10)) == "ON", "Acknowledged ON within expected duration");
Check(OperationalReporting.PumpStatus(example, reportNow.AddSeconds(61)) == "UNKNOWN", "Elapsed duration does not prove OFF");
example.Status = "COMPLETED";
Check(OperationalReporting.PumpStatus(example, reportNow) == "OFF", "Explicit completion indicates OFF");
Check(MonitoringRules.NormalizeSwitchMode(" tắt ") == "OFF" && MonitoringRules.NormalizeSwitchMode("THỦ CÔNG") == "MANUAL" && MonitoringRules.NormalizeSwitchMode("auto") == "AUTO", "Switch mode normalization matches hardware labels");
Check(MonitoringRules.NormalizeRelayStatus("bật") == "ON" && MonitoringRules.NormalizeRelayStatus("tắt") == "OFF", "Relay status normalization matches hardware labels");
var resolvedManualPump = OperationalReporting.ResolvePumpState(true, null, "ON", reportNow, reportNow);
Check(resolvedManualPump.IsIrrigating && resolvedManualPump.PumpStatus == "ON", "Hardware pump ON shows irrigating without web command");
var ackedCmd = new IrrigationCommandLog { RelayId = 1, Action = "ON", Status = "Acknowledged", CommandSentAt = reportNow.AddSeconds(-20), DurationSec = 600 };
var resolvedHwStopped = OperationalReporting.ResolvePumpState(true, ackedCmd, "OFF", reportNow, reportNow);
Check(!resolvedHwStopped.IsIrrigating && resolvedHwStopped.PumpStatus == "OFF", "Newer hardware OFF overrides stale active irrigation window");
Check(new[] { example, new IrrigationCommandLog { Action = "OFF", Status = "SUCCESS" }, new IrrigationCommandLog { Action = "ON", Status = "Pending" } }.AsQueryable().ConfirmedStarts().Count() == 1, "Report excludes OFF and pending commands but retains completed ON");
Check(await db.ClimateComplianceAsync(db.TelemetryLogs.Where(t => false), CancellationToken.None) == null, "Climate report returns unknown without eligible samples");
var profile = new ParcelClimateProfile { ParcelId = lot.Id, Approved = true, EffectiveAt = reportNow.AddDays(-1), HighTemperatureC = 20, LowHumidityRh = 80 };
db.ParcelClimateProfiles.Add(profile);
await db.SaveChangesAsync();
db.TelemetryLogs.AddRange(new TelemetryLog { GardenId = 4, ParcelId = lot.Id, ClimateProfileId = profile.Id, DeviceId = "QA_NODE", Timestamp = reportNow, DataSource = "Device", AirTemp = 20, AirHumidity = 80, AirTemperatureMeasured = true, AirHumidityMeasured = true },
    new TelemetryLog { GardenId = 4, ParcelId = lot.Id, ClimateProfileId = profile.Id, DeviceId = "QA_NODE", Timestamp = reportNow, DataSource = "Device", AirTemp = 21, AirHumidity = 80, AirTemperatureMeasured = true, AirHumidityMeasured = true },
    new TelemetryLog { GardenId = 4, ParcelId = lot.Id, ClimateProfileId = profile.Id, DeviceId = "QA_NODE", Timestamp = reportNow, DataSource = "Device", AirTemp = 0, AirHumidity = 0 });
await db.SaveChangesAsync();
Check(await db.ClimateComplianceAsync(db.TelemetryLogs.Where(t => t.ClimateProfileId == profile.Id), CancellationToken.None) == 50, "Historical profile evaluates measured samples and includes threshold equality");

sealed class TestClock : TimeProvider
{
    private DateTimeOffset now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(int seconds) => now = now.AddSeconds(seconds);
}
sealed class RecordingMqtt : IMqttService
{
    public bool Fail { get; set; }
    public List<IrrigationCommandDto> Commands { get; } = [];
    public Task PublishIrrigationCommandAsync(int gardenId, string deviceId, IrrigationCommandDto command, CancellationToken cancellationToken = default)
    {
        if (Fail) throw new IOException("QA transport unavailable");
        Commands.Add(command);
        return Task.CompletedTask;
    }
    public Task PublishDeviceConfigAsync(int gardenId, string deviceId, object config, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

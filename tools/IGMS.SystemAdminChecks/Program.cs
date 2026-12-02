using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.IO.Compression;
using IGMS.Persistence;
using IGMS.Domain.Entities;
using IGMS.WebAdmin.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MQTTnet;
using MQTTnet.Client;

var root = Environment.GetEnvironmentVariable("IGMS_QA_ROOT") ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
if (args.Contains("--browser")) { await BrowserChecks.Run(root, args.Contains("--navigation")); return; }
var adminDir = Path.Combine(root, "src/Presentation/IGMS.WebAdmin");
var apiDir = Path.Combine(root, "src/Presentation/IGMS.WebApi");
var config = new ConfigurationBuilder().SetBasePath(adminDir).AddJsonFile("appsettings.json").AddJsonFile("appsettings.Development.json", true).AddEnvironmentVariables().Build();
var databaseName = "IGMS_AdminChecks_" + Guid.NewGuid().ToString("N");
var connection = new SqlConnectionStringBuilder(config.GetConnectionString("IGMSDatabase")) { InitialCatalog = databaseName };
var services = new ServiceCollection().AddLogging(b => b.SetMinimumLevel(LogLevel.Warning)).AddSingleton<IConfiguration>(config);
services.AddPersistenceServices(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["ConnectionStrings:IGMSDatabase"] = connection.ConnectionString }).Build());
services.AddDataProtection();
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<IGMSDbContext>();
var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
Process? admin = null, api = null;
var checks = 0; var databaseCreated = false;
void Check(bool passed, string name) { if (!passed) throw new Exception("FAILED: " + name); checks++; Console.WriteLine("PASS: " + name); }
async Task<HttpResponseMessage> Post(HttpClient client, string path, Dictionary<string,string> values, string? formPath = null)
{
    var html = await client.GetStringAsync(formPath ?? path);
    var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
    if (!match.Success) throw new Exception("Missing antiforgery form: " + path);
    values["__RequestVerificationToken"] = WebUtility.HtmlDecode(match.Groups[1].Value);
    return await client.PostAsync(path, new FormUrlEncodedContent(values));
}
Process Start(string dir, int port)
{
    var output = Path.GetFileName(dir) == "IGMS.WebAdmin" ? Environment.GetEnvironmentVariable("IGMS_QA_ADMIN_OUTPUT") : null;
    var assembly = Path.Combine(output ?? Path.Combine(dir, "bin/Debug/net8.0"), Path.GetFileName(dir) + ".dll");
    var info = new ProcessStartInfo("dotnet", $"\"{assembly}\" --urls http://127.0.0.1:{port}") { WorkingDirectory = dir, CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    info.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
    info.Environment["ConnectionStrings__IGMSDatabase"] = connection.ConnectionString;
    info.Environment["DefaultAdmin__Password"] = "";
    info.Environment["WebApi__BaseUrl"] = "http://127.0.0.1:15333";
    info.Environment["Logging__LogLevel__Default"] = "Warning";
    var process = Process.Start(info)!;
    process.OutputDataReceived += (_, _) => {}; process.ErrorDataReceived += (_, _) => {};
    process.BeginOutputReadLine(); process.BeginErrorReadLine(); return process;
}
async Task Ready(HttpClient client, string path)
{
    for (var i = 0; i < 45; i++) { try { using var result = await client.GetAsync(path); if ((int)result.StatusCode < 500) return; } catch (HttpRequestException) {} await Task.Delay(1000); }
    throw new Exception("Application did not become ready: " + path);
}
var cookies = new Dictionary<int, CookieContainer>();
HttpClient Client(int port) { var jar = new CookieContainer(); cookies.TryAdd(port, jar); return new(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = jar }) { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(10) }; }
async Task Login(HttpClient client, string email, string password)
{
    using var response = await Post(client, "/Account/Login", new() { ["Email"] = email, ["Password"] = password });
    Check(response.StatusCode == HttpStatusCode.Redirect, "login " + email.Split('@')[0]);
}
try
{
    await db.Database.MigrateAsync(); databaseCreated = true;
    Check((await db.Database.GetPendingMigrationsAsync()).Count() == 0, "all SQL Server migrations apply to isolated database");
    var garden = new Garden { Name = "QA Garden", Location = "QA" }; var removed = new Garden { Name = "QA Removed", IsDeleted = true };
    db.Gardens.AddRange(garden, removed); await db.SaveChangesAsync();
    var names = new[] { "QA_PENDING", "QA_ONLINE", "QA_OFFLINE", "QA_SIMULATOR", "QA_DISABLED" };
    db.Devices.AddRange(names.Select(n => new Device { GardenId = garden.Id, DeviceCode = n, Status = n == "QA_DISABLED" ? "Disabled" : "Pending" }));
    db.Devices.Add(new Device { GardenId = garden.Id, DeviceCode = "QA_DELETED", IsDeleted = true });
    await db.SaveChangesAsync();
    db.TelemetryLogs.AddRange(new TelemetryLog { DeviceId = "QA_ONLINE", GardenId = garden.Id, Timestamp = DateTime.UtcNow, DataSource = "Device" }, new TelemetryLog { DeviceId = "QA_OFFLINE", GardenId = garden.Id, Timestamp = DateTime.UtcNow, CreatedAt = DateTime.UtcNow.AddHours(-1), DataSource = "Device" }, new TelemetryLog { DeviceId = "QA_SIMULATOR", GardenId = garden.Id, Timestamp = DateTime.UtcNow, DataSource = "Simulator" });
    await db.SaveChangesAsync();
    var password = "QaA1" + Guid.NewGuid().ToString("N");
    foreach (var role in new[] { "SystemAdmin", "FarmManager", "Farmer" }) { var u = new ApplicationUser { UserName = role + "@qa.local", Email = role + "@qa.local", EmailConfirmed = true, IsActive = true, FullName = role, AssignedGardenId = role == "SystemAdmin" ? null : garden.Id }; var result = await userManager.CreateAsync(u, password); if (!result.Succeeded) throw new Exception("Could not seed isolated test user"); await userManager.AddToRoleAsync(u, role); }
    var monitor = new AdminDeviceService(db, config); var list = await monitor.ListAsync();
    Check(list.Count == 5, "deleted devices excluded");
    foreach (var pair in new[] { ("QA_PENDING", "Pending"), ("QA_ONLINE", "Online"), ("QA_OFFLINE", "Offline"), ("QA_SIMULATOR", "Pending"), ("QA_DISABLED", "Disabled") }) Check(list.Single(x => x.DeviceCode == pair.Item1).Status == pair.Item2, "connection state " + pair.Item1);
    admin = Start(adminDir, 15197); api = Start(apiDir, 15333);
    using var client = Client(15197); using var farmer = Client(15197); using var apiClient = Client(15333);
    await Ready(client, "/Account/Login"); await Ready(apiClient, "/swagger/index.html");
    Check((await client.GetAsync("/Device")).StatusCode == HttpStatusCode.Redirect, "anonymous device access denied");
    await Login(client, "SystemAdmin@qa.local", password);
    foreach (var path in new[] { "/Dashboard", "/Device", "/Device/Create", "/AuditLogs", "/User", "/Profile", "/Garden" }) Check((await client.GetAsync(path)).StatusCode == HttpStatusCode.OK, "page renders " + path);
    var dashboard = await client.GetStringAsync("/Dashboard");
    Check(!dashboard.Contains("99.9%") && !dashboard.Contains("Kích hoạt Bơm") && !dashboard.Contains("+12%"), "dashboard has no fabricated health/growth or irrigation control");
    var filtered = await client.GetStringAsync("/Device?q=QA_OFFLINE&status=Offline");
    Check(filtered.Contains("QA_OFFLINE") && !filtered.Contains("QA_ONLINE"), "device text and state filters combine");
    using (var response = await client.PostAsync("/Device/Create", new FormUrlEncodedContent(new Dictionary<string,string>()))) Check(response.StatusCode == HttpStatusCode.BadRequest, "device mutation requires antiforgery token");
    using (var response = await Post(client, "/Device/Create", new() { ["DeviceCode"] = "QA_NEW", ["DeviceType"] = "SensorNode", ["AssignedGardenId"] = garden.Id.ToString(), ["Description"] = "Integration check" })) Check(response.StatusCode == HttpStatusCode.Redirect, "register device persists");
    var created = await db.Devices.AsNoTracking().SingleAsync(d => d.DeviceCode == "QA_NEW");
    Check(created.Status == "Pending" && created.GardenId == garden.Id, "new device awaits hardware");
    using (var response = await Post(client, "/Device/Create", new() { ["DeviceCode"] = "QA_NEW", ["DeviceType"] = "SensorNode", ["AssignedGardenId"] = garden.Id.ToString() })) Check(response.StatusCode == HttpStatusCode.OK && (await response.Content.ReadAsStringAsync()).Contains("validation-summary-errors"), "duplicate code returns validation");
    using (var response = await Post(client, "/Device/Create", new() { ["DeviceCode"] = "INVALID/+/CODE", ["DeviceType"] = "SensorNode", ["AssignedGardenId"] = garden.Id.ToString() })) Check(response.StatusCode == HttpStatusCode.OK && !await db.Devices.AnyAsync(d => d.DeviceCode == "INVALID/+/CODE"), "unsafe MQTT code rejected");
    using (var response = await Post(client, "/Device/Create", new() { ["DeviceCode"] = "QA_BADGARDEN", ["DeviceType"] = "SensorNode", ["AssignedGardenId"] = removed.Id.ToString() })) Check(response.StatusCode == HttpStatusCode.OK && !await db.Devices.AnyAsync(d => d.DeviceCode == "QA_BADGARDEN"), "deleted garden assignment rejected");
    using (var response = await Post(client, "/Device/Edit", new() { ["Id"] = created.Id.ToString(), ["DeviceCode"] = "QA_NEW", ["DeviceType"] = "Gateway", ["AssignedGardenId"] = garden.Id.ToString(), ["Disabled"] = "true" }, $"/Device/Edit/{created.Id}")) Check(response.StatusCode == HttpStatusCode.Redirect, "edit device persists");
    Check((await db.Devices.AsNoTracking().SingleAsync(d => d.Id == created.Id)).Status == "Disabled", "disabled state saved");
    Check(await db.AdminAuditLogs.AnyAsync(l => l.Action == "CREATE" && l.Description.Contains("QA_NEW")), "registration audit persisted");
    var logPage = await client.GetStringAsync("/AuditLogs?q=QA_NEW&actionFilter=CREATE");
    Check(logPage.Contains("QA_NEW") && !logPage.Contains("Đăng nhập thành công"), "audit action and text filters combine");
    Check(logPage.Contains("actionFilter=CREATE") && logPage.Contains("/AuditLogs/Export"), "audit export preserves filters without overriding route");
    foreach (var path in new[] { "/AuditLogs/Export?q=QA_NEW&actionFilter=CREATE", "/Dashboard/Report" }) { using var response = await client.GetAsync(path); Check(response.IsSuccessStatusCode, "export " + path); using var zip = new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync())); Check(zip.GetEntry("xl/worksheets/sheet1.xml") != null, "export is XLSX package"); }
    await Login(farmer, "Farmer@qa.local", password);
    foreach (var path in new[] { "/Device", "/AuditLogs", "/Dashboard/Report", "/Dashboard/Notifications" }) { using var response = await farmer.GetAsync(path); Check(response.StatusCode == HttpStatusCode.Redirect && response.Headers.Location!.ToString().Contains("AccessDenied"), "farmer denied " + path); }
    if (args.Contains("--full-ui")) {
        var sessions = new Dictionary<string, Cookie[]>();
        foreach (var role in new[] { "SystemAdmin", "FarmManager", "Farmer" }) {
            var jar = new CookieContainer();
            using var browserClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = jar }) { BaseAddress = new Uri("http://127.0.0.1:15197") };
            await Login(browserClient, role + "@qa.local", password);
            sessions[role] = jar.GetCookies(browserClient.BaseAddress).Cast<Cookie>().ToArray();
        }
        await FullUiChecks.Run(root, sessions, args.Contains("--quick"));
    }
    // Exercise the actual MQTT consumer through a local broker, only against the isolated QA database.
    using var mqtt = new MqttFactory().CreateMqttClient();
    await mqtt.ConnectAsync(new MqttClientOptionsBuilder().WithTcpServer(config["Mqtt:Host"] ?? "localhost", config.GetValue<int?>("Mqtt:Port") ?? 1883).WithClientId("IGMS-QA-" + Guid.NewGuid().ToString("N")).Build());
    await Task.Delay(1500);
    string Payload(string id, string source = "Device") => JsonSerializer.Serialize(new { device_id = id, garden_id = garden.Id, timestamp = DateTime.UtcNow, soil_moisture = 70, air_temp = 20, air_humidity = 85, light_lux = 1000, battery_pct = 90, rssi_dbm = -60, data_source = source });
    async Task Publish(string id, string payload, string? topic = null) => await mqtt.PublishAsync(new MqttApplicationMessageBuilder().WithTopic(topic ?? $"igms/telemetry/{garden.Id}/{id}").WithPayload(payload).Build());
    var before = await db.TelemetryLogs.CountAsync();
    await Publish("QA_DISABLED", Payload("QA_DISABLED")); await Publish("QA_UNKNOWN", Payload("QA_UNKNOWN")); await Publish("QA_PENDING", "{}"); await Publish("QA_PENDING", Payload("QA_PENDING", "Unknown")); await Publish("QA_PENDING", Payload("QA_PENDING"), $"igms/telemetry/{garden.Id}/WRONG_TOPIC");
    await Task.Delay(1500); Check(await db.TelemetryLogs.CountAsync() == before, "MQTT rejects disabled, unknown, incomplete, invalid source and topic mismatch payloads");
    await Publish("QA_SIMULATOR", Payload("QA_SIMULATOR", "Simulator")); await Task.Delay(1000);
    Check((await monitor.ListAsync()).Single(d => d.DeviceCode == "QA_SIMULATOR").Status == "Pending", "MQTT simulator does not mark hardware online");
    await Publish("QA_PENDING", Payload("QA_PENDING"));
    for (var i = 0; i < 20 && (await monitor.ListAsync()).Single(d => d.DeviceCode == "QA_PENDING").Status != "Online"; i++) await Task.Delay(250);
    Check((await monitor.ListAsync()).Single(d => d.DeviceCode == "QA_PENDING").Status == "Online", "MQTT valid device payload updates hardware state");
    await mqtt.DisconnectAsync();
    admin.Kill(true); await admin.WaitForExitAsync(); admin = Start(adminDir, 15197); await Ready(client, "/Account/Login");
    Check((await client.GetStringAsync("/Device")).Contains("QA_NEW"), "registered device survives application restart");
    Check(WebUtility.HtmlDecode(await client.GetStringAsync("/AuditLogs?q=QA_NEW")).Contains("Đăng ký thiết bị QA_NEW"), "persistent audit survives application restart");
    if (args.Contains("--preview")) {
        var artifacts = Path.Combine(root, "artifacts/admin-qa"); Directory.CreateDirectory(artifacts);
        File.Delete(Path.Combine(artifacts, "stop-preview"));
        var cookiePath = Path.Combine(artifacts, "cookies.json");
        await File.WriteAllTextAsync(cookiePath, JsonSerializer.Serialize(cookies[15197].GetCookies(new Uri("http://127.0.0.1:15197")).Cast<Cookie>().Select(c => new { name = c.Name, value = c.Value, domain = c.Domain, path = c.Path, httpOnly = c.HttpOnly, secure = c.Secure })));
        Console.WriteLine("QA preview ready at http://127.0.0.1:15197; isolated database only.");
        for (var i = 0; i < 600 && !File.Exists(Path.Combine(artifacts, "stop-preview")); i++) await Task.Delay(1000);
        File.Delete(cookiePath);
    }
    Console.WriteLine($"RESULT: {checks} checks passed; isolated QA data only.");
}
finally
{
    if (admin != null && !admin.HasExited) admin.Kill(true);
    if (api != null && !api.HasExited) api.Kill(true);
    if (!databaseName.StartsWith("IGMS_AdminChecks_") || new SqlConnectionStringBuilder(db.Database.GetConnectionString()).InitialCatalog != databaseName) throw new Exception("Cleanup database identity mismatch");
    if (databaseCreated) await db.Database.EnsureDeletedAsync();
}

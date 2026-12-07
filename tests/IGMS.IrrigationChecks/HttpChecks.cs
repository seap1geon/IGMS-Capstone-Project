using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Infrastructure.Hubs;
using IGMS.Infrastructure.Services;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

static class HttpChecks
{
    public static async Task RunAsync(SqliteConnection connection, string stamp, bool captureUi)
    {
        var count = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new Exception("FAIL HTTP: " + label);
            count++;
        }
        // Restore identities after state-transition tests; this DB exists only in memory.
        await using (var seed = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options))
        {
            await seed.Users.Where(u => u.Id == "Farmer").ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, true).SetProperty(u => u.AssignedGardenId, 4));
            var roleId = await seed.Roles.Where(r => r.Name == "FarmManager").Select(r => r.Id).SingleAsync();
            seed.UserRoles.Add(new IdentityUserRole<string> { UserId = "FarmManager", RoleId = roleId });
            await seed.SaveChangesAsync();
        }
        var config = new IrrigationOptions();
        var broker = new RecordingMqtt();
        var apiBuilder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(IGMS.WebApi.Controllers.IrrigationController).Assembly.GetName().Name,
            EnvironmentName = "Development"
        });
        apiBuilder.Logging.ClearProviders();
        apiBuilder.WebHost.UseTestServer();
        apiBuilder.Services.AddDbContext<IGMSDbContext>(o => o.UseSqlite(connection));
        apiBuilder.Services.AddSignalR();
        apiBuilder.Services.AddSingleton<IMqttService>(broker);
        apiBuilder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        apiBuilder.Services.AddSingleton<IOptions<IrrigationOptions>>(Options.Create(config));
        apiBuilder.Services.AddScoped<IIrrigationCommandService, IrrigationCommandService>();
        apiBuilder.Services.AddScoped<IManagerReportService, ManagerReportService>();
        apiBuilder.Services.AddAuthentication("qa").AddScheme<AuthenticationSchemeOptions, QaAuth>("qa", _ => { });
        apiBuilder.Services.AddAuthorization();
        apiBuilder.Services.AddSingleton(new QaIdentity(stamp, false));
        apiBuilder.Services.AddControllers().ConfigureApplicationPartManager(m => m.ApplicationParts.Clear())
            .AddApplicationPart(typeof(IGMS.WebApi.Controllers.IrrigationController).Assembly);
        await using var api = apiBuilder.Build();
        api.UseAuthentication(); api.UseAuthorization(); api.MapControllers();
        await api.StartAsync();
        using var client = api.GetTestClient();
        Check((await client.GetAsync("/api/irrigation/targets")).StatusCode == HttpStatusCode.Unauthorized, "Anonymous HTTP denied");
        client.DefaultRequestHeaders.Add("X-QA-Role", "Viewer");
        Check((await client.GetAsync("/api/irrigation/targets")).StatusCode == HttpStatusCode.Forbidden, "Wrong-role HTTP denied");
        client.DefaultRequestHeaders.Remove("X-QA-Role"); client.DefaultRequestHeaders.Add("X-QA-Role", "Farmer");
        Check((await client.PostAsJsonAsync("/api/irrigation/trigger", new IrrigationRequest(4, "QA_NODE", 1, "OFF", 1))).StatusCode == HttpStatusCode.Forbidden,
            "Farmer cannot use manager trigger route");
        var off = new IrrigationRequest(null, "QA_NODE", 1, "OFF", 1);
        var requestKey = Guid.NewGuid().ToString();
        client.DefaultRequestHeaders.Add("Idempotency-Key", requestKey);
        var sent = await client.PostAsJsonAsync("/api/farmer/irrigation", off);
        Check(sent.StatusCode == HttpStatusCode.Accepted && sent.Headers.Location is not null, "Farmer HTTP returns accepted and status location");
        Check((await client.GetAsync(sent.Headers.Location)).StatusCode == HttpStatusCode.OK, "Returned status location exists");
        var published = broker.Commands.Count;
        Check((await client.PostAsJsonAsync("/api/farmer/irrigation", off)).StatusCode == HttpStatusCode.OK && broker.Commands.Count == published,
            "HTTP idempotency does not republish");
        client.DefaultRequestHeaders.Remove("Idempotency-Key");
        Check((await client.PostAsJsonAsync("/api/farmer/irrigation", off with { Action = "ON", DurationSec = 10 })).StatusCode == HttpStatusCode.ServiceUnavailable,
            "HTTP start readiness gate enforced");
        Check((await client.GetAsync("/api/irrigation/targets")).StatusCode == HttpStatusCode.OK, "Authorized targets navigation works");

        var portalBuilder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(IGMS.WebAdmin.Controllers.IrrigationController).Assembly.GetName().Name,
            EnvironmentName = "Development",
            WebRootPath = Path.GetFullPath("src/Presentation/IGMS.WebAdmin/wwwroot")
        });
        portalBuilder.Logging.ClearProviders();
        portalBuilder.WebHost.UseTestServer();
        portalBuilder.Services.AddSingleton(new QaIdentity(stamp, false));
        portalBuilder.Services.AddAuthentication("qa").AddScheme<AuthenticationSchemeOptions, QaAuth>("qa", _ => { });
        portalBuilder.Services.AddAuthorization();
        portalBuilder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        portalBuilder.Services.AddHttpContextAccessor();
        portalBuilder.Services.AddDbContext<IGMSDbContext>(o => o.UseSqlite(connection));
        portalBuilder.Services.AddSingleton<IMqttService>(broker);
        portalBuilder.Services.AddScoped<IManagerReportService, ManagerReportService>();
        portalBuilder.Services.AddHttpClient("IGMS.WebApi", (services, http) =>
        {
            http.BaseAddress = new Uri("http://localhost");
            var role = services.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext?.User.FindFirstValue(ClaimTypes.Role);
            if (role is not null) http.DefaultRequestHeaders.Add("X-QA-Role", role);
        }).ConfigurePrimaryHttpMessageHandler(() => api.GetTestServer().CreateHandler());
        portalBuilder.Services.AddControllersWithViews().ConfigureApplicationPartManager(m => m.ApplicationParts.Clear())
            .AddApplicationPart(typeof(IGMS.WebAdmin.Controllers.IrrigationController).Assembly);
        await using var portal = portalBuilder.Build();
        portal.UseStaticFiles(); portal.UseAuthentication(); portal.UseAuthorization();
        portal.MapControllerRoute("default", "{controller=Irrigation}/{action=Index}/{id?}");
        await portal.StartAsync();
        using var browser = portal.GetTestClient();
        Check((await browser.GetAsync("/Irrigation")).StatusCode == HttpStatusCode.Unauthorized, "Portal anonymous denied");
        browser.DefaultRequestHeaders.Add("X-QA-Role", "Farmer");
        var page = await browser.GetAsync("/Irrigation");
        var html = await page.Content.ReadAsStringAsync();
        Check(page.StatusCode == HttpStatusCode.OK && html.Contains("irrigation-on"), "Real Razor page renders");
        Check(html.Contains("start-lock"), "Disabled start explains firmware readiness");
        Check((await browser.PostAsJsonAsync("/Irrigation/Send", off)).StatusCode == HttpStatusCode.BadRequest, "Portal POST without antiforgery denied");
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Check(!string.IsNullOrEmpty(token), "Razor emits antiforgery token");
        var farmerCookie = string.Join("; ", page.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]));
        browser.DefaultRequestHeaders.Add("Cookie", farmerCookie);
        browser.DefaultRequestHeaders.Add("RequestVerificationToken", token);
        browser.DefaultRequestHeaders.Add("Idempotency-Key", requestKey = Guid.NewGuid().ToString());
        var portalSent = await browser.PostAsJsonAsync("/Irrigation/Send", off with { GardenId = 4 });
        Check(portalSent.StatusCode == HttpStatusCode.Accepted, "Portal antiforgery-protected OFF forwards correctly");
        published = broker.Commands.Count;
        Check((await browser.PostAsJsonAsync("/Irrigation/Send", off with { GardenId = 4 })).StatusCode == HttpStatusCode.OK && broker.Commands.Count == published,
            "Portal preserves idempotency header");
        browser.DefaultRequestHeaders.Remove("X-QA-Role");
        browser.DefaultRequestHeaders.Add("X-QA-Role", "FarmManager");
        browser.DefaultRequestHeaders.Remove("Cookie");
        browser.DefaultRequestHeaders.Remove("RequestVerificationToken");
        var mgrPage = await browser.GetAsync("/Irrigation");
        var mgrToken = Regex.Match(await mgrPage.Content.ReadAsStringAsync(), "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var mgrCookie = string.Join("; ", mgrPage.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]));
        browser.DefaultRequestHeaders.Add("Cookie", mgrCookie);
        browser.DefaultRequestHeaders.Add("RequestVerificationToken", mgrToken);
        Check((await browser.PostAsJsonAsync("/Irrigation/UpdateLightThreshold", new LightThresholdRequest("QA_NODE", 200, 500, true, 4))).StatusCode == HttpStatusCode.OK,
            "FarmManager can update light threshold via shared portal route");
        Check((await browser.PostAsJsonAsync("/Irrigation/UpdateLightThreshold", new LightThresholdRequest("QA_NODE", 180, 420, true, 4))).StatusCode == HttpStatusCode.OK,
            "FarmManager custom light threshold sync succeeds");
        await using (var thresholdDb = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options))
        {
            var dev = await thresholdDb.Devices.SingleAsync(d => d.DeviceCode == "QA_NODE");
            Check(dev.LightThresholdLow == 180 && dev.LightThresholdHigh == 420 && dev.IsAutoLightEnabled,
                "Updated light thresholds persist in Device table");
        }
        var savedRoleApi = client.DefaultRequestHeaders.GetValues("X-QA-Role").FirstOrDefault();
        client.DefaultRequestHeaders.Remove("X-QA-Role");
        client.DefaultRequestHeaders.Add("X-QA-Role", "Farmer");
        var persistedFarmer = await client.GetFromJsonAsync<IGMS.WebApi.Controllers.FarmerDashboardDto>("/api/farmer/dashboard");
        var qaDevice = persistedFarmer?.Devices.FirstOrDefault(d => d.DeviceCode == "QA_NODE");
        Check(qaDevice is { LightThresholdLow: 180, LightThresholdHigh: 420, IsAutoLightEnabled: true },
            "Farmer dashboard restores saved light thresholds across reloads");
        await using (var ledDb = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options))
        {
            var dev = await ledDb.Devices.SingleAsync(d => d.DeviceCode == "QA_NODE");
            dev.HardwareSwitchMode = "AUTO";
            dev.HardwareLightStatus = "ON";
            dev.HardwareStateUpdatedAt = DateTime.UtcNow;
            ledDb.TelemetryLogs.Add(new TelemetryLog
            {
                GardenId = 4, ParcelId = dev.ParcelId, DeviceId = "QA_NODE",
                Timestamp = DateTime.UtcNow, SoilMoisture = 70, AirTemp = 26, AirHumidity = 80, LightLux = 27, DataSource = "Device"
            });
            await ledDb.SaveChangesAsync();
        }
        var prevAllowStart = config.AllowStartCommands;
        config.AllowStartCommands = true;
        try
        {
            var cmdCountBeforeLedGuard = broker.Commands.Count;
            var blockedLedRes = await client.PostAsJsonAsync("/api/farmer/irrigation", new IGMS.WebApi.Controllers.FarmerIrrigationRequest("QA_NODE", 3, "ON", 30));
            var blockedLedBody = await blockedLedRes.Content.ReadAsStringAsync();
            Check(blockedLedRes.StatusCode == HttpStatusCode.Conflict && blockedLedBody.Contains("180") && broker.Commands.Count == cmdCountBeforeLedGuard,
                $"Manual LED ON rejected with 409 when auto-light already active below threshold (got {(int)blockedLedRes.StatusCode}: {blockedLedBody})");
            var blockedMgrLedRes = await browser.PostAsJsonAsync("/Irrigation/Send", new IrrigationRequest(4, "QA_NODE", 3, "ON", 30));
            Check(blockedMgrLedRes.StatusCode == HttpStatusCode.Conflict && broker.Commands.Count == cmdCountBeforeLedGuard,
                $"FarmManager manual LED ON also rejected with 409 while LED is already ON (got {(int)blockedMgrLedRes.StatusCode})");
        }
        finally
        {
            config.AllowStartCommands = prevAllowStart;
        }
        var ledOffRes = await client.PostAsJsonAsync("/api/farmer/irrigation", new IGMS.WebApi.Controllers.FarmerIrrigationRequest("QA_NODE", 3, "OFF", 1));
        Check(ledOffRes.StatusCode == HttpStatusCode.Accepted, "Manual LED OFF remains allowed while LED is ON");
        await using (var ledResetDb = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options))
        {
            var dev = await ledResetDb.Devices.SingleAsync(d => d.DeviceCode == "QA_NODE");
            dev.HardwareLightStatus = "OFF";
            await ledResetDb.SaveChangesAsync();
        }
        await using (var advisorDb = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options))
        {
            const int advisorParcelId = 404;
            var rule = new IrrigationRule
            {
                OwnerUserId = "FarmManager", RuleName = "QA irrigation advisor", IsEnabled = true,
                DryThreshold = 55, WetThreshold = 70, PumpDurationSeconds = 15, CooldownSeconds = 60,
                TargetActuatorTypeName = "QA actuator", TargetActuator = "QA actuator"
            };
            advisorDb.Parcels.Add(new Parcel { Id = advisorParcelId, GardenId = 4, Name = "QA advisor parcel" });
            advisorDb.IrrigationRules.Add(rule);
            await advisorDb.SaveChangesAsync();
            advisorDb.Devices.Add(new Device
            {
                GardenId = 4, ParcelId = advisorParcelId, IrrigationRuleId = rule.Id,
                DeviceCode = "QA_ADVISOR_NODE", DeviceType = "Sensor", Status = "Active"
            });
            advisorDb.TelemetryLogs.Add(new TelemetryLog
            {
                GardenId = 4, ParcelId = advisorParcelId, DeviceId = "QA_ADVISOR_NODE",
                Timestamp = DateTime.UtcNow, SoilMoisture = 48, AirTemp = 20, AirHumidity = 70,
                LightLux = 1000, DataSource = "Simulator"
            });
            await advisorDb.SaveChangesAsync();
        }
        var advisorPage = await browser.GetAsync("/FarmManager/AutoIrrigation");
        var advisorHtml = await advisorPage.Content.ReadAsStringAsync();
        var decodedAdvisorHtml = WebUtility.HtmlDecode(advisorHtml);
        Check(advisorPage.StatusCode == HttpStatusCode.OK && decodedAdvisorHtml.Contains("Cố vấn tưới theo dữ liệu") &&
              decodedAdvisorHtml.Contains("Cân nhắc tưới") && decodedAdvisorHtml.Contains("48%") && decodedAdvisorHtml.Contains("Mô phỏng"),
            "FarmManager irrigation page renders an evidence-based read-only recommendation for fresh dry-soil telemetry");
        await using (var advisorCleanupDb = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options))
        {
            advisorCleanupDb.TelemetryLogs.RemoveRange(await advisorCleanupDb.TelemetryLogs.Where(item => item.DeviceId == "QA_ADVISOR_NODE").ToListAsync());
            advisorCleanupDb.Devices.RemoveRange(await advisorCleanupDb.Devices.Where(item => item.DeviceCode == "QA_ADVISOR_NODE").ToListAsync());
            advisorCleanupDb.IrrigationRules.RemoveRange(await advisorCleanupDb.IrrigationRules.Where(item => item.RuleName == "QA irrigation advisor").ToListAsync());
            advisorCleanupDb.Parcels.RemoveRange(await advisorCleanupDb.Parcels.Where(item => item.Id == 404).ToListAsync());
            await advisorCleanupDb.SaveChangesAsync();
        }
        client.DefaultRequestHeaders.Remove("X-QA-Role");
        if (savedRoleApi is not null) client.DefaultRequestHeaders.Add("X-QA-Role", savedRoleApi);
        Check((await browser.PostAsJsonAsync("/Irrigation/UpdateLightThreshold", new LightThresholdRequest("QA_NODE", 600, 500, true, 4))).StatusCode == HttpStatusCode.BadRequest,
            "Light threshold rejects invalid low >= high range");
        Check((await browser.PostAsJsonAsync("/Irrigation/UpdateLightThreshold", new LightThresholdRequest("OTHER_NODE", 200, 500, true, 7))).StatusCode == HttpStatusCode.Forbidden,
            "FarmManager light threshold enforces garden scope");
        browser.DefaultRequestHeaders.Remove("X-QA-Role");
        browser.DefaultRequestHeaders.Add("X-QA-Role", "Farmer");
        browser.DefaultRequestHeaders.Remove("Cookie");
        browser.DefaultRequestHeaders.Remove("RequestVerificationToken");
        browser.DefaultRequestHeaders.Add("Cookie", farmerCookie);
        browser.DefaultRequestHeaders.Add("RequestVerificationToken", token);
        if (captureUi)
        {
            Directory.CreateDirectory("artifacts/b2-browser");
            foreach (var role in new[] { "Farmer", "FarmManager", "SystemAdmin" })
            {
                browser.DefaultRequestHeaders.Remove("X-QA-Role");
                browser.DefaultRequestHeaders.Add("X-QA-Role", role);
                var capture = await browser.GetAsync("/Irrigation");
                Check(capture.IsSuccessStatusCode, "Capture Razor layout for " + role);
                await File.WriteAllTextAsync($"artifacts/b2-browser/{role}.html", await capture.Content.ReadAsStringAsync());
            }
        }
        Console.WriteLine($"PASS: {count} HTTP/Identity/Razor/antiforgery checks; no real SQL/MQTT/firmware.");
        await RunOperationalChecksAsync(connection, client, browser);
        await RunDemoTelemetryChecksAsync(connection, api.Services, client);
    }

    private static async Task RunDemoTelemetryChecksAsync(SqliteConnection connection, IServiceProvider services, HttpClient api)
    {
        await using var db = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options);
        var selected = new Parcel { GardenId = 4, Name = "QA demo parcel A" };
        var second = new Parcel { GardenId = 4, Name = "QA demo parcel B" };
        var unselected = new Parcel { GardenId = 4, Name = "QA unselected parcel" };
        db.Parcels.AddRange(selected, second, unselected);
        await db.SaveChangesAsync();
        var code = DemoDevice.Code(4, selected.Id);
        var secondCode = DemoDevice.Code(4, second.Id);
        var codes = new[] { code, secondCode };

        async Task RunWorkerAsync(bool enabled, int expectedCount)
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DemoTelemetry:Enabled"] = enabled.ToString(),
                ["DemoTelemetry:ParcelIds"] = $"{selected.Id},{second.Id},{selected.Id}"
            }).Build();
            using var worker = new DemoTelemetryService(services.GetRequiredService<IServiceScopeFactory>(), configuration,
                TimeProvider.System, new TelemetrySubscriptions(), services.GetRequiredService<IHubContext<TelemetryHub>>(),
                services.GetRequiredService<ILogger<DemoTelemetryService>>());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await worker.StartAsync(deadline.Token);
            try
            {
                if (!enabled) await worker.ExecuteTask!.WaitAsync(deadline.Token);
                while (await db.TelemetryLogs.CountAsync(t => codes.Contains(t.DeviceId), deadline.Token) < expectedCount)
                    await Task.Delay(50, deadline.Token);
            }
            finally
            {
                await worker.StopAsync(CancellationToken.None);
            }
        }

        void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL demo telemetry: " + label);
            Console.WriteLine("PASS demo telemetry: " + label);
        }

        await RunWorkerAsync(false, 0);
        Check(!await db.Devices.AnyAsync(d => codes.Contains(d.DeviceCode)), "disabled worker creates no devices");
        await RunWorkerAsync(true, 50);
        var readings = await db.TelemetryLogs.Where(t => codes.Contains(t.DeviceId)).ToListAsync();
        Check(readings.Count(t => t.DeviceId == code && t.ParcelId == selected.Id) == 25
            && readings.Count(t => t.DeviceId == secondCode && t.ParcelId == second.Id) == 25,
            "selected plots each receive 24 historical samples and one current sample");
        Check(readings.All(t => t.DataSource == DemoDevice.DataSource && t.ClimateProfileId == null)
            && !await db.Devices.AnyAsync(d => d.ParcelId == unselected.Id),
            "source is Simulator and unselected plots are untouched");

        api.DefaultRequestHeaders.Remove("X-QA-Role");
        api.DefaultRequestHeaders.Add("X-QA-Role", "Farmer");
        var dashboard = await api.GetFromJsonAsync<IGMS.WebApi.Controllers.FarmerDashboardDto>("/api/farmer/dashboard");
        Check(dashboard?.Devices.Count(d => codes.Contains(d.DeviceCode) && d.AirTemperature.HasValue) == 2
            && dashboard.Devices.Any(d => d.DeviceCode == "QA_NODE"), "Farmer dashboard returns real and simulated devices together");
        var targets = await api.GetFromJsonAsync<IrrigationTargets>("/api/irrigation/targets");
        Check(targets?.Devices.Any(d => d.DeviceId == "QA_NODE") == true
            && targets.Devices.All(d => !DemoDevice.IsDemo(d.DeviceId)), "irrigation target list reserves controls for actual hardware");
        await RunWorkerAsync(true, 52);
        Check(await db.TelemetryLogs.CountAsync(t => codes.Contains(t.DeviceId)) == 52
            && await db.Devices.CountAsync(d => codes.Contains(d.DeviceCode)) == 2,
            "restarting the worker does not recreate devices or seed history twice");
    }

    private static async Task RunOperationalChecksAsync(SqliteConnection connection, HttpClient api, HttpClient portal)
    {
        var checks = 0;
        void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL operations: " + label);
            Console.WriteLine("PASS operations: " + label);
            checks++;
        }
        await using var db = new IGMSDbContext(new DbContextOptionsBuilder<IGMSDbContext>().UseSqlite(connection).Options);
        var parcel = await db.Parcels.SingleAsync(p => p.GardenId == 4);
        var start = DateTime.UtcNow.Date.AddDays(-3).AddHours(8);
        var end = start.AddHours(1);
        var oldProfile = new ParcelClimateProfile { ParcelId = parcel.Id, Approved = true, EffectiveAt = start.AddDays(-2), HighTemperatureC = 20, LowHumidityRh = 80 };
        var newProfile = new ParcelClimateProfile { ParcelId = parcel.Id, Approved = true, EffectiveAt = start.AddMinutes(20), HighTemperatureC = 25, LowHumidityRh = 70 };
        db.ParcelClimateProfiles.AddRange(oldProfile, newProfile);
        await db.SaveChangesAsync();
        TelemetryLog Sample(int? profileId, int minute, float temperature, float humidity, bool measured = true) => new()
        {
            GardenId = 4, ParcelId = parcel.Id, DeviceId = "QA_NODE", Timestamp = start.AddMinutes(minute), ClimateProfileId = profileId,
            AirTemp = temperature, AirHumidity = humidity, AirTemperatureMeasured = measured, AirHumidityMeasured = measured,
            SoilMoisture = 70, DataSource = "Device"
        };
        // Same readings, different historical profile: first fails, second passes.
        db.TelemetryLogs.AddRange(Sample(oldProfile.Id, 5, 23, 75), Sample(newProfile.Id, 25, 23, 75),
            Sample(newProfile.Id, 35, 0, 0, false), Sample(null, 45, 23, 75));
        IrrigationCommandLog Command(string action, string status, int duration, int minute, string source = "Manual") => new()
        {
            GardenId = 4, ParcelId = parcel.Id, DeviceId = "QA_NODE", RelayId = 1, CommandId = Guid.NewGuid().ToString(),
            Action = action, Status = status, DurationSec = duration, CommandSentAt = start.AddMinutes(minute), CommandSource = source
        };
        db.IrrigationCommandLogs.AddRange(Command("ON", "Acknowledged", 60, 6), Command("ON", "COMPLETED", 120, 7, "Automatic"),
            Command("OFF", "SUCCESS", 60, 8), Command("ON", "Pending", 60, 9), Command("ON", "TIMEOUT", 60, 10));
        await db.SaveChangesAsync();
        string Range(DateTime from, DateTime to) => $"from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}&parcelId={parcel.Id}";
        var range = Range(start, end);
        void Role(HttpClient c, string role) { c.DefaultRequestHeaders.Remove("X-QA-Role"); c.DefaultRequestHeaders.Add("X-QA-Role", role); }
        Role(api, "Farmer"); Role(portal, "Farmer");
        var farmer = await api.GetFromJsonAsync<IGMS.WebApi.Controllers.FarmerReportSummaryDto>("/api/farmer/reports/summary?" + range);
        Check(farmer is { TotalIrrigationCount: 2, TotalIrrigationMinutes: 3, AutoIrrigationCount: 1, ManualIrrigationCount: 1 }, "Farmer summary counts only confirmed starts (3 requested minutes)");
        Check(farmer?.OptimalClimatePercentage == 50, "Farmer summary evaluates recorded profile revisions, excludes missing values");
        var empty = await api.GetFromJsonAsync<IGMS.WebApi.Controllers.FarmerReportSummaryDto>("/api/farmer/reports/summary?" + Range(start.AddDays(-1), end.AddDays(-1)));
        Check(empty is { OptimalClimatePercentage: null, TelemetryCount: 0 }, "Farmer summary returns null for missing measurements");
        var points = await api.GetFromJsonAsync<List<IGMS.WebApi.Controllers.EnvironmentReportPoint>>("/api/farmer/reports/environment?" + range);
        Check(points?.Sum(p => p.IrrigationMinutes) == 3, "Farmer chart reports only confirmed start minutes");
        var forwarded = await portal.GetFromJsonAsync<IGMS.WebApi.Controllers.FarmerReportSummaryDto>("/Farmer/ReportSummary?" + range);
        Check(forwarded?.TotalIrrigationCount == 2 && forwarded?.OptimalClimatePercentage == 50, "Portal Farmer proxy preserves report values");
        var html = await portal.GetStringAsync("/Farmer/Reports");
        Check(html.Contains("kpiOptimalClimate") && html.Contains("kpiIrrigationTotalMinutes"), "Actual Farmer report Razor page renders KPI markup");
        Role(api, "FarmManager"); Role(portal, "FarmManager");
        var manager = await api.GetFromJsonAsync<ManagerReportSummaryDto>("/api/manager/reports/summary?" + range);
        Check(manager is { TotalIrrigationCount: 2, TotalIrrigationMinutes: 3, OptimalClimatePercentage: 50 }, "Manager API summary matches Farmer for the same parcel");
        var series = await api.GetFromJsonAsync<ManagerReportSeriesDto>("/api/manager/reports/series?" + range);
        Check(series?.Points.Sum(p => p.IrrigationMinutes) == 3, "Manager chart reports only confirmed start minutes");
        var managerPortal = await portal.GetFromJsonAsync<ManagerReportSummaryDto>("/FarmManager/AnalyticsSummary?" + range);
        Check(managerPortal?.TotalIrrigationCount == 2 && managerPortal?.OptimalClimatePercentage == 50, "Manager portal summary matches API");
        Role(api, "Farmer");
        // Separate actuator avoids timestamps from the earlier advancing fake clock.
        db.Devices.Add(new Device { GardenId = 4, ParcelId = parcel.Id, DeviceCode = "QA_REPORT_PUMP", DeviceType = "Actuator", Status = "Active" });
        var pump = Command("ON", "Pending", 60, 0);
        pump.DeviceId = "QA_REPORT_PUMP";
        pump.CommandSentAt = DateTime.UtcNow;
        db.IrrigationCommandLogs.Add(pump);
        await db.SaveChangesAsync();
        async Task<string?> Status() => (await api.GetFromJsonAsync<IGMS.WebApi.Controllers.FarmerDashboardDto>("/api/farmer/dashboard"))?.Devices.Single(d => d.DeviceCode == "QA_REPORT_PUMP").PumpStatus;
        Check(await Status() == "PENDING", "Dashboard distinguishes pending start");
        pump.Status = "Acknowledged"; pump.ExecutedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Check(await Status() == "ON", "Dashboard displays acknowledged start in duration window");
        pump.ExecutedAt = DateTime.UtcNow.AddMinutes(-5);
        await db.SaveChangesAsync();
        Check(await Status() == "UNKNOWN", "Dashboard does not assert physical OFF after elapsed duration");
        pump.Status = "COMPLETED";
        await db.SaveChangesAsync();
        Check(await Status() == "OFF", "Dashboard displays explicit completion as OFF");
        Console.WriteLine($"PASS: {checks} operational HTTP/Razor checks using isolated SQLite fixtures.");
    }
}

sealed record QaIdentity(string Stamp, bool Preview);
sealed class QaAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, QaIdentity identity)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var role = Request.Headers["X-QA-Role"].FirstOrDefault() ?? (identity.Preview ? "SystemAdmin" : null);
        if (string.IsNullOrEmpty(role)) return Task.FromResult(AuthenticateResult.NoResult());
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, role),
            new Claim(ClaimTypes.Name, "QA " + role), new Claim(ClaimTypes.Role, role), new Claim("security_stamp", identity.Stamp) }, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}

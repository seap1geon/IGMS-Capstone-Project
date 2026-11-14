using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using IGMS.Application.Interfaces;
using IGMS.Infrastructure.Services;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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
        apiBuilder.Services.AddSingleton<IMqttService>(broker);
        apiBuilder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        apiBuilder.Services.AddSingleton<IOptions<IrrigationOptions>>(Options.Create(config));
        apiBuilder.Services.AddScoped<IIrrigationCommandService, IrrigationCommandService>();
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
        browser.DefaultRequestHeaders.Add("Cookie", string.Join("; ", page.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0])));
        browser.DefaultRequestHeaders.Add("RequestVerificationToken", token);
        browser.DefaultRequestHeaders.Add("Idempotency-Key", requestKey = Guid.NewGuid().ToString());
        var portalSent = await browser.PostAsJsonAsync("/Irrigation/Send", off with { GardenId = 4 });
        Check(portalSent.StatusCode == HttpStatusCode.Accepted, "Portal antiforgery-protected OFF forwards correctly");
        published = broker.Commands.Count;
        Check((await browser.PostAsJsonAsync("/Irrigation/Send", off with { GardenId = 4 })).StatusCode == HttpStatusCode.OK && broker.Commands.Count == published,
            "Portal preserves idempotency header");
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

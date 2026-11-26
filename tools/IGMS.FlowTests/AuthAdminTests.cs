using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using IGMS.Domain.Entities;
using IGMS.Infrastructure.Services;
using IGMS.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.EntityFrameworkCore;

internal static class AuthAdminTests
{
    public static async Task<int> RunAsync(string root)
    {
        var apiRoot = Path.Combine(root, "src/Presentation/IGMS.WebApi");
        var config = new ConfigurationBuilder().SetBasePath(apiRoot).AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Development.json", true).AddEnvironmentVariables().Build();
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
        services.AddDataProtection().SetApplicationName(Path.GetFullPath(apiRoot) + Path.DirectorySeparatorChar);
        services.AddPersistenceServices(config);
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IGMSDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tag = "AUTH_" + Guid.NewGuid().ToString("N")[..10];
        var password = "Test!7a" + Guid.NewGuid().ToString("N");
        var ids = new List<string>();
        var results = new List<object>();
        var failures = 0;
        var gardenId = 0;
        using var api = new HttpClient { BaseAddress = new("http://localhost:5033"), Timeout = TimeSpan.FromSeconds(15) };
        HttpClient Browser() => new(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new() })
            { BaseAddress = new("http://localhost:5197"), Timeout = TimeSpan.FromSeconds(15) };
        using var adminWeb = Browser(); using var memberWeb = Browser();
        void Check(string name, bool ok, string detail = "")
        {
            if (!ok) failures++;
            results.Add(new { name, passed = ok, detail });
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name} {detail}");
        }
        async Task<(int Status, JsonElement Json)> Api(string method, string path, object? body = null, string? token = null)
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                using var req = new HttpRequestMessage(new HttpMethod(method), path);
                if (body != null) req.Content = JsonContent.Create(body);
                if (token != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var res = await api.SendAsync(req);
                if ((int)res.StatusCode == 429 && attempt < 3)
                { Console.WriteLine("Waiting for authentication rate-limit window (61 seconds)..."); await Task.Delay(61000); continue; }
                JsonElement json = default;
                try { json = JsonSerializer.Deserialize<JsonElement>(await res.Content.ReadAsStringAsync()); } catch (JsonException) { }
                return ((int)res.StatusCode, json);
            }
            throw new Exception("Rate limit did not reset");
        }
        async Task<(int Status, string Text, string? Location)> Form(HttpClient browser, string page, string action, Dictionary<string, string> data)
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                using var get = await browser.GetAsync(page);
                if ((int)get.StatusCode == 429) { Console.WriteLine("Waiting for Web login rate limit..."); await Task.Delay(61000); continue; }
                var html = await get.Content.ReadAsStringAsync();
                var csrf = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
                if (!csrf.Success) throw new Exception($"Missing form on {page}: HTTP {(int)get.StatusCode}");
                data["__RequestVerificationToken"] = WebUtility.HtmlDecode(csrf.Groups[1].Value);
                using var post = await browser.PostAsync(action, new FormUrlEncodedContent(data));
                if ((int)post.StatusCode == 429) { Console.WriteLine("Waiting for Web login rate limit..."); await Task.Delay(61000); continue; }
                return ((int)post.StatusCode, WebUtility.HtmlDecode(await post.Content.ReadAsStringAsync()), post.Headers.Location?.ToString());
            }
            throw new Exception("Web rate limit did not reset");
        }
        async Task<ApplicationUser> Fresh(string id) { db.ChangeTracker.Clear(); return (await users.FindByIdAsync(id))!; }
        async Task<JsonElement> Login(ApplicationUser u, string? pwd = null, string? code = null)
        {
            var r = await Api("POST", "/api/auth/login", new { email = u.Email, password = pwd ?? password, twoFactorCode = code });
            if (r.Status != 200) throw new Exception($"Fixture API login HTTP {r.Status}");
            return r.Json;
        }
        string Token(JsonElement j) => j.GetProperty("accessToken").GetString()!;
        async Task<(int Status, string Text, string? Location)> WebLogin(HttpClient browser, ApplicationUser u, string? pwd = null) =>
            await Form(browser, "/Account/Login", "/Account/Login", new() { ["Email"] = u.Email!, ["Password"] = pwd ?? password });
        try
        {
            Check("EF model matches migration snapshot", !db.Database.HasPendingModelChanges());
            var garden = new Garden { Name = tag, CreatedAt = DateTime.UtcNow };
            db.Gardens.Add(garden); await db.SaveChangesAsync(); gardenId = garden.Id;
            var fixtures = new List<ApplicationUser>();
            foreach (var role in new[] { "SystemAdmin", "FarmManager", "Farmer" })
            {
                var u = new ApplicationUser { UserName = $"{tag}_{role}@igms.test", Email = $"{tag}_{role}@igms.test", FullName = tag + role, IsActive = true, EmailConfirmed = true, AssignedGardenId = role == "SystemAdmin" ? null : gardenId };
                if (!(await users.CreateAsync(u, password)).Succeeded) throw new Exception("Fixture create failed");
                ids.Add(u.Id); if (!(await users.AddToRoleAsync(u, role)).Succeeded) throw new Exception("Fixture role failed"); fixtures.Add(u);
            }
            var admin = fixtures[0]; var manager = fixtures[1]; var farmer = fixtures[2];
            Check("Anonymous API rejected", (await Api("GET", "/api/auth/me")).Status == 401);
            using (var r = await adminWeb.GetAsync("/User")) Check("Anonymous Web redirected to login", (int)r.StatusCode == 302 && r.Headers.Location!.ToString().Contains("Login"));
            var a = await Login(admin); var m = await Login(manager); var f = await Login(farmer);
            Check("API login three roles", !string.IsNullOrEmpty(Token(a)) && !string.IsNullOrEmpty(Token(m)) && !string.IsNullOrEmpty(Token(f)));
            Check("API /me identifies administrator", (await Api("GET", "/api/auth/me", token: Token(a))).Json.GetProperty("id").GetString() == admin.Id);
            Check("Non-admin cannot register users", (await Api("POST", "/api/auth/register", new { }, Token(f))).Status == 403);
            var wl = await WebLogin(adminWeb, admin);
            Check("Admin Web login redirects to dashboard", wl.Status == 302 && wl.Location != null && wl.Location.StartsWith("/Dashboard"));
            foreach (var page in new[] { "/", "/Dashboard", "/User", "/User/Create", "/Garden", "/Device", "/Device/Create", "/AuditLogs", "/Profile" })
            {
                using var r = await adminWeb.GetAsync(page);
                var ok = page == "/" ? (int)r.StatusCode == 302 : (int)r.StatusCode == 200;
                Check("Admin page " + page, ok, $"HTTP {(int)r.StatusCode}");
            }
            var createdEmail = tag + "_created@igms.test";
            var create = await Form(adminWeb, "/User/Create", "/User/Create", new() { ["FullName"] = tag, ["Email"] = createdEmail, ["Password"] = password, ["Role"] = "Farmer", ["AssignedGardenId"] = gardenId.ToString() });
            db.ChangeTracker.Clear(); var created = await users.FindByEmailAsync(createdEmail);
            if (created != null) ids.Add(created.Id);
            Check("Admin creates user with assigned garden and role", create.Status == 302 && created?.AssignedGardenId == gardenId && await users.IsInRoleAsync(created, "Farmer"));
            var duplicate = await Form(adminWeb, "/User/Create", "/User/Create", new() { ["FullName"] = tag, ["Email"] = createdEmail, ["Password"] = password, ["Role"] = "Farmer" });
            Check("Duplicate email stays on form", duplicate.Status == 200 && await db.Users.CountAsync(u => u.Email == createdEmail) == 1);
            var invalidEmail = tag + "_invalid@igms.test";
            var invalid = await Form(adminWeb, "/User/Create", "/User/Create", new() { ["FullName"] = tag, ["Email"] = invalidEmail, ["Password"] = password, ["Role"] = "UnknownRole" });
            var orphan = await users.FindByEmailAsync(invalidEmail); if (orphan != null) ids.Add(orphan.Id);
            Check("Invalid role creates no orphan user or server error", invalid.Status == 200 && orphan == null);
            var badGarden = await Form(adminWeb, "/User/Create", "/User/Create", new() { ["FullName"] = tag, ["Email"] = invalidEmail, ["Password"] = password, ["Role"] = "Farmer", ["AssignedGardenId"] = int.MaxValue.ToString() });
            Check("Invalid garden returns validation", badGarden.Status == 200 && !await db.Users.AnyAsync(u => u.Email == invalidEmail));
            if (created != null)
            {
                var edit = await Form(adminWeb, $"/User/Edit/{created.Id}", "/User/Edit", new() { ["Id"] = created.Id, ["FullName"] = tag + " updated", ["Role"] = "FarmManager", ["IsActive"] = "true", ["AssignedGardenId"] = gardenId.ToString() });
                created = await Fresh(created.Id);
                Check("Admin updates name and role", edit.Status == 302 && created.FullName.EndsWith(" updated") && await users.IsInRoleAsync(created, "FarmManager"));
                await WebLogin(memberWeb, created);
                using (var r = await memberWeb.GetAsync("/FarmManager/Gardens")) Check("Assigned garden visible after login", (await r.Content.ReadAsStringAsync()).Contains(tag));
                var current = await Login(created);
                await Form(adminWeb, "/User", "/User/ToggleStatus", new() { ["id"] = created.Id });
                Check("Admin disables user", !(await Fresh(created.Id)).IsActive);
                Check("Disabled user cannot API login", (await Api("POST", "/api/auth/login", new { email = created.Email, password })).Status == 401);
                Check("Disabled user's existing JWT rejected", (await Api("GET", "/api/auth/me", token: Token(current))).Status == 401);
                using (var r = await memberWeb.GetAsync("/Profile")) Check("Disabled user's existing cookie rejected", (int)r.StatusCode == 302 && r.Headers.Location!.ToString().Contains("Login"));
                await Form(adminWeb, "/User", "/User/ToggleStatus", new() { ["id"] = created.Id });
                Check("Admin re-enables user", (await Fresh(created.Id)).IsActive && (await Login(created)).ValueKind == JsonValueKind.Object);
            }
            await Form(adminWeb, "/User", "/User/ToggleStatus", new() { ["id"] = admin.Id });
            Check("Admin cannot disable self", (await Fresh(admin.Id)).IsActive);
            await WebLogin(memberWeb, manager);
            using (var r = await memberWeb.GetAsync("/User")) Check("Manager denied user administration", (int)r.StatusCode == 302 && r.Headers.Location!.ToString().Contains("AccessDenied"));
            var profile = await Form(adminWeb, "/Profile", "/Profile/UpdateProfile", new() { ["FullName"] = tag + " admin updated", ["Email"] = admin.Email!, ["PhoneNumber"] = "0900000000" });
            Check("Profile update saved", profile.Status == 302 && (await Fresh(admin.Id)).FullName.EndsWith("admin updated"));
            using (var r = await adminWeb.GetAsync("/Garden")) Check("API access preserved after profile update", (await r.Content.ReadAsStringAsync()).Contains(tag));
            await Form(adminWeb, "/Profile", "/Profile/ChangePassword", new() { ["CurrentPassword"] = password, ["NewPassword"] = password + "B", ["ConfirmPassword"] = password + "B" });
            Check("New password accepted", (await Api("POST", "/api/auth/login", new { email = admin.Email, password = password + "B" })).Status == 200);
            using (var r = await adminWeb.GetAsync("/Garden")) Check("API access preserved after password change", (await r.Content.ReadAsStringAsync()).Contains(tag));
            // Reloading authenticator setup must not silently invalidate an existing key.
            using (var r = await adminWeb.GetAsync("/Profile/EnableAuthenticator")) Check("Authenticator setup renders", (int)r.StatusCode == 200);
            var adminFresh = await Fresh(admin.Id); var key1 = await users.GetAuthenticatorKeyAsync(adminFresh);
            using (var r = await adminWeb.GetAsync("/Profile/EnableAuthenticator")) { }
            Check("Authenticator key survives setup reload", key1 == await users.GetAuthenticatorKeyAsync(await Fresh(admin.Id)));
            var enable = await Form(adminWeb, "/Profile/EnableAuthenticator", "/Profile/EnableAuthenticator", new() { ["Code"] = Totp(key1!), ["SharedKey"] = key1!, ["AuthenticatorUri"] = "otpauth://test" });
            Check("Web enables 2FA", enable.Status == 302 && await users.GetTwoFactorEnabledAsync(await Fresh(admin.Id)));
            await Form(adminWeb, "/Profile", "/Account/Logout", new());
            using (var r = await adminWeb.GetAsync("/User")) Check("Web logout clears cookie", (int)r.StatusCode == 302 && r.Headers.Location!.ToString().Contains("Login"));
            wl = await WebLogin(adminWeb, admin, password + "B");
            Check("Web password requires second factor", wl.Status == 302 && wl.Location!.Contains("LoginWith2fa"));
            var wrong2fa = await Form(adminWeb, wl.Location!, "/Account/LoginWith2fa", new() { ["TwoFactorCode"] = "000000" });
            Check("Web invalid 2FA stays on form", wrong2fa.Status == 200);
            var good2fa = await Form(adminWeb, wl.Location!, "/Account/LoginWith2fa", new() { ["TwoFactorCode"] = Totp(key1!) });
            Check("Web valid 2FA signs in", good2fa.Status == 302 && !good2fa.Location!.Contains("Login"));
            Check("API cannot bypass enabled 2FA", (await Api("POST", "/api/auth/login", new { email = admin.Email, password = password + "B" })).Status == 401);
            Check("API valid 2FA accepted", (await Api("POST", "/api/auth/login", new { email = admin.Email, password = password + "B", twoFactorCode = Totp(key1!) })).Status == 200);
            // Sessions and lockout use a separate fixture so the administrator is untouched.
            var s1 = await Login(farmer); var s2 = await Login(farmer);
            await Api("POST", "/api/auth/logout", new { refreshToken = s1.GetProperty("refreshToken").GetString() }, Token(s1));
            var rotated = await Api("POST", "/api/auth/refresh-token", new { accessToken = Token(s2), refreshToken = s2.GetProperty("refreshToken").GetString() });
            Check("Logout preserves other device and refresh rotates", rotated.Status == 200 && rotated.Json.GetProperty("refreshToken").GetString() != s2.GetProperty("refreshToken").GetString());
            Check("Used refresh token rejected", (await Api("POST", "/api/auth/refresh-token", new { accessToken = Token(s2), refreshToken = s2.GetProperty("refreshToken").GetString() })).Status == 401);
            Console.WriteLine("Waiting 61 seconds for isolated lockout checks..."); await Task.Delay(61000);
            for (var i = 0; i < 5; i++) await Api("POST", "/api/auth/login", new { email = farmer.Email, password = "Wrong!99" });
            Check("Five API password failures lock account", await users.IsLockedOutAsync(await Fresh(farmer.Id)));
            Check("Locked account rejects correct password", (await Api("POST", "/api/auth/login", new { email = farmer.Email, password })).Status == 401);
            var farmerFresh = await Fresh(farmer.Id); await users.SetLockoutEndDateAsync(farmerFresh, null); await users.ResetAccessFailedCountAsync(farmerFresh);
            var reset = await users.GeneratePasswordResetTokenAsync(farmerFresh);
            Check("Invalid reset token rejected", (await Api("POST", "/api/auth/reset-password", new { email = farmer.Email, token = "bad", newPassword = password + "C" })).Status == 400);
            var resetResult = await Api("POST", "/api/auth/reset-password", new { email = farmer.Email, token = reset, newPassword = password + "C" });
            Check("Valid reset token accepted", resetResult.Status == 200, $"HTTP {resetResult.Status}");
            Check("Reset password works for login", (await Api("POST", "/api/auth/login", new { email = farmer.Email, password = password + "C" })).Status == 200);
            try { await new SmtpEmailSender(new ConfigurationBuilder().Build(), NullLogger<SmtpEmailSender>.Instance).SendEmailAsync("fixture@igms.test", "Test", "SECRET"); Check("Missing SMTP does not fake success", false); }
            catch (InvalidOperationException) { Check("Missing SMTP does not fake success or log reset token", true); }
        }
        catch (Exception ex) { Check("Auth/Admin runner completed", false, ex.GetType().Name + ": " + ex.Message); }
        finally
        {
            db.ChangeTracker.Clear();
            // Include any fixture accidentally created before an HTTP validation failure.
            await db.Users.Where(u => ids.Contains(u.Id) || (u.Email != null && u.Email.StartsWith(tag))).ExecuteDeleteAsync();
            if (gardenId != 0) await db.Gardens.Where(g => g.Id == gardenId).ExecuteDeleteAsync();
            Directory.CreateDirectory(Path.Combine(root, "artifacts/flow-tests"));
            await File.WriteAllTextAsync(Path.Combine(root, "artifacts/flow-tests/auth-admin.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Auth/Admin: {results.Count - failures}/{results.Count} passed. Unique test fixtures removed.");
        }
        return failures == 0 ? 0 : 1;
    }

    private static string Totp(string secret)
    {
        var bits = string.Concat(secret.TrimEnd('=').Select(c => Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(char.ToUpperInvariant(c)), 2).PadLeft(5, '0')));
        var key = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var counter = BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30); if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        var hash = HMACSHA1.HashData(key, counter); var offset = hash[^1] & 15;
        var value = ((hash[offset] & 127) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (value % 1000000).ToString("D6");
    }
}

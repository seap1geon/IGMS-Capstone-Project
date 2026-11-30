using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

internal static class LoginRedirectTests
{
    public static async Task<int> RunAsync(string root)
    {
        var config = new ConfigurationBuilder().SetBasePath(Path.Combine(root, "src/Presentation/IGMS.WebAdmin"))
            .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Development.json", true).AddEnvironmentVariables().Build();
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.None)); services.AddPersistenceServices(config);
        await using var provider = services.BuildServiceProvider(); using var scope = provider.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<IGMSDbContext>();
        var tag = "REDIRECT_" + Guid.NewGuid().ToString("N")[..10];
        var password = "Test!7a" + Guid.NewGuid().ToString("N");
        var user = new ApplicationUser { UserName = tag + "@igms.test", Email = tag + "@igms.test", FullName = tag, IsActive = true, EmailConfirmed = true };
        var created = false; var failures = 0; var results = new List<object>();
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() };
        using var browser = new HttpClient(handler) { BaseAddress = new Uri(Environment.GetEnvironmentVariable("IGMS_TEST_WEB_URL") ?? "http://127.0.0.1:5299"), Timeout = TimeSpan.FromSeconds(15) };
        void Check(string name, bool pass, string detail = "")
        {
            if (!pass) failures++;
            Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name} {detail}"); results.Add(new { name, passed = pass, detail });
        }
        async Task<(int Status, string End, string Body, int Redirects)> Follow(string path)
        {
            for (var i = 0; i < 8; i++)
            {
                using var response = await browser.GetAsync(path);
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location != null)
                { path = response.Headers.Location.ToString(); continue; }
                return ((int)response.StatusCode, path, await response.Content.ReadAsStringAsync(), i);
            }
            return (0, path, "", 8);
        }
        async Task<HttpResponseMessage> Login(string pwd)
        {
            using var response = await browser.GetAsync("/Account/Login"); var html = await response.Content.ReadAsStringAsync();
            var csrf = WebUtility.HtmlDecode(Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
            var action = WebUtility.HtmlDecode(Regex.Match(html, "<form[^>]*action=\"([^\"]+)\"").Groups[1].Value);
            if (string.IsNullOrEmpty(csrf)) throw new Exception("Login form is unavailable");
            return await browser.PostAsync(string.IsNullOrEmpty(action) ? "/Account/Login" : action,
                new FormUrlEncodedContent(new Dictionary<string, string> { ["Email"] = user.Email!, ["Password"] = pwd, ["__RequestVerificationToken"] = csrf }));
        }
        try
        {
            if (!(await users.CreateAsync(user, password)).Succeeded) throw new Exception("Cannot create fixture"); created = true;
            if (!(await users.AddToRoleAsync(user, "SystemAdmin")).Succeeded) throw new Exception("Cannot assign fixture role");
            var anonymous = await Follow("/"); Check("Fresh browser reaches login", anonymous.Status == 200 && anonymous.Body.Contains("login-form"));
            using (var wrong = await Login("Wrong!99")) Check("Wrong password returns visible error", (int)wrong.StatusCode == 200 && (await wrong.Content.ReadAsStringAsync()).Contains("Email hoặc mật khẩu không đúng"));
            using (var login = await Login(password))
            {
                var location = login.Headers.Location?.ToString();
                Check("Admin login returns dashboard URL", (int)login.StatusCode == 302 && location != null && location.StartsWith("/Dashboard"), location ?? $"HTTP {(int)login.StatusCode}");
                var landing = await Follow(location ?? "/");
                Check("Follow successful login to dashboard", landing.Status == 200 && landing.End.StartsWith("/Dashboard"), $"HTTP {landing.Status}, redirects={landing.Redirects}, end={landing.End}");
            }
            var home = await Follow("/"); Check("Existing admin cookie opens root without loop", home.Status == 200 && home.End.StartsWith("/Dashboard"), $"HTTP {home.Status}, redirects={home.Redirects}");
            var signedInLogin = await Follow("/Account/Login"); Check("Existing cookie opens Login without loop", signedInLogin.Status == 200 && signedInLogin.End.StartsWith("/Dashboard"));
            var page = await Follow("/User"); Check("Admin user list remains accessible", page.Status == 200);
            await db.Users.Where(u => u.Id == user.Id).ExecuteDeleteAsync(); created = false;
            var stale = await Follow("/"); Check("Stale user cookie returns to login without loop", stale.Status == 200 && stale.Body.Contains("login-form"));
        }
        catch (Exception ex) { Check("Redirect test completed", false, ex.GetType().Name + ": " + ex.Message); }
        finally
        {
            if (created) await db.Users.Where(u => u.Id == user.Id).ExecuteDeleteAsync();
            var directory = Path.Combine(root, "artifacts/auth-redirect-check"); Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(Path.Combine(directory, "result.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Redirect checks: {results.Count - failures}/{results.Count} passed; fixture removed.");
        }
        return failures == 0 ? 0 : 1;
    }
}

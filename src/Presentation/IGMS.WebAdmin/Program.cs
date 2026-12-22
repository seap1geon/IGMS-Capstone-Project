using System.Threading.RateLimiting;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using IGMS.Application.Interfaces;
using IGMS.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// =============================================
// Service Registration
// =============================================

// Persistence Layer (DbContext + ASP.NET Core Identity)
builder.Services.AddPersistenceServices(builder.Configuration);
builder.Services.AddScoped<Microsoft.AspNetCore.Identity.IUserClaimsPrincipalFactory<IGMS.Domain.Entities.ApplicationUser>,
    IGMS.WebAdmin.Services.GardenClaimsPrincipalFactory>();
builder.Services.Configure<Microsoft.AspNetCore.Identity.SecurityStampValidatorOptions>(options =>
{
    options.OnRefreshingPrincipal = context =>
    {
        // Identity periodically rebuilds the cookie. Retain the API session claims
        // while the factory reloads roles and garden assignment from the database.
        if (context.NewPrincipal?.Identity is System.Security.Claims.ClaimsIdentity identity && context.CurrentPrincipal != null)
            foreach (var claim in context.CurrentPrincipal.Claims.Where(c => c.Type is "access_token" or "refresh_token"))
                identity.AddClaim(claim);
        return Task.CompletedTask;
    };
});
// The Web Admin owns farmer-initiated irrigation commands. The telemetry consumer
// remains hosted by WebApi, so only the MQTT publisher is registered here.
builder.Services.AddSingleton<IMqttService, MqttPublisherService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IAccountInvitationService, AccountInvitationService>();
builder.Services.AddScoped<IGMS.Application.Interfaces.IGardenStaffService, IGMS.Infrastructure.Services.GardenStaffService>();
builder.Services.AddScoped<IGMS.Application.Interfaces.IStaffNotificationService, IGMS.Infrastructure.Services.StaffNotificationService>();
builder.Services.AddScoped<IGMS.Application.Interfaces.IManagerReportService, IGMS.Infrastructure.Services.ManagerReportService>();
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
builder.Services.AddAuthorization();
builder.Services.AddScoped<IGMS.WebAdmin.Services.AdminDeviceService>();
// Chạy ngay chính sách tưới sâm khi quản lý đổi chế độ lô hoặc ghi nhận bệnh (tác vụ định kỳ chạy trong WebApi).
builder.Services.AddScoped<IGMS.Application.Interfaces.IGinsengIrrigationService, IGMS.Infrastructure.Services.GinsengIrrigationService>();
builder.Services.AddScoped<IGMS.Application.Interfaces.IParcelDiseaseService, IGMS.Infrastructure.Services.ParcelDiseaseService>();

// Rate Limiting (Brute-force protection for WebAdmin Login)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            "Bạn đã gửi quá nhiều yêu cầu. Vui lòng đợi 1 phút rồi thử lại.", cancellationToken);
    };

    options.AddPolicy("InvitationRateLimit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
            }));

    options.AddPolicy("AuthRateLimit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("IGMS.WebApi", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["WebApi:BaseUrl"] ?? "http://localhost:5033");
});
builder.Services.AddScoped<IGMS.WebAdmin.Services.RealtimeScopeNotifier>();
// Address lookup for the garden form (OpenStreetMap Nominatim; the policy requires an identifying User-Agent).
builder.Services.AddHttpClient<IGMS.WebAdmin.Services.GardenGeocodingService>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Geocoding:BaseUrl"] ?? "https://nominatim.openstreetmap.org/");
    client.Timeout = TimeSpan.FromSeconds(8);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(builder.Configuration["Geocoding:UserAgent"]
        ?? "IGMS-Capstone-Project/1.0 (+https://github.com/seap1geon/IGMS-Capstone-Project)");
});

// MVC with global [Authorize] filter — all pages require login by default
builder.Services.AddControllersWithViews(options =>
{
    var policy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
    options.Filters.Add(new AuthorizeFilter(policy));
});

// Configure cookie authentication paths
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.Name = "IGMS.WebAdmin.Auth";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Events.OnValidatePrincipal = async context =>
    {
        var signIn = context.HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Identity.SignInManager<IGMS.Domain.Entities.ApplicationUser>>();
        var user = await signIn.ValidateSecurityStampAsync(context.Principal);
        if (user == null || !user.IsActive || user.RequiresAccountActivation)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme);
            return;
        }
        await Microsoft.AspNetCore.Identity.SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal?.Identity is System.Security.Claims.ClaimsIdentity identity)
        {
            var accessToken = identity.FindFirst("access_token")?.Value;
            var reader = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
            // The cookie and security stamp authenticate the user. JWT parsing here
            // only determines when this trusted server-side session needs fresh API credentials.
            if (string.IsNullOrWhiteSpace(accessToken) || !reader.CanReadToken(accessToken) ||
                reader.ReadJwtToken(accessToken).ValidTo <= DateTime.UtcNow.AddSeconds(15))
            {
                var auth = context.HttpContext.RequestServices.GetRequiredService<IAuthService>();
                // Renew only the API access token. Parallel page requests must not
                // rotate refresh tokens or update the user's concurrency stamp.
                var token = await auth.GenerateAccessTokenForUserAsync(user);
                foreach (var claim in identity.FindAll("access_token").ToList())
                    identity.RemoveClaim(claim);
                identity.AddClaim(new System.Security.Claims.Claim("access_token", token));
                context.ShouldRenew = true;
            }
        }
    };
});

// Google OAuth 2.0 (External Login)
var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];

if (!string.IsNullOrEmpty(googleClientId) && !string.IsNullOrEmpty(googleClientSecret))
{
    builder.Services.AddAuthentication()
        .AddGoogle(options =>
        {
            options.ClientId = googleClientId;
            options.ClientSecret = googleClientSecret;
        });
}

var app = builder.Build();

// Keep the standalone admin portal ready even when WebApi has not started yet.
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<IGMSDbContext>().Database.MigrateAsync();
}

// =============================================
// Middleware Pipeline
// =============================================

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Mã lỗi trả về không kèm nội dung (404, 400, 403...) hiện trang lỗi tiếng Việt của IGMS
// thay cho trang trắng hoặc trang "HTTP ERROR" của trình duyệt. Phản hồi đã có nội dung (JSON) giữ nguyên.
app.UseStatusCodePagesWithReExecute("/Home/StatusCode/{0}");

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
});

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.UseRateLimiter();

app.MapControllerRoute(
    name: "login",
    pattern: "",
    defaults: new { controller = "Account", action = "Login" });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller}/{action=Index}/{id?}");

app.Run();


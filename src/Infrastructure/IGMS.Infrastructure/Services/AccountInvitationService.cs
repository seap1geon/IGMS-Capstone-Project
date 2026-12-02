using System.Net;
using System.Security.Cryptography;
using System.Text;
using IGMS.Application.DTOs.Auth;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

public class AccountInvitationService(
    IGMSDbContext db, UserManager<ApplicationUser> users, RoleManager<ApplicationRole> roles,
    IEmailSender email, IConfiguration config, ILogger<AccountInvitationService> logger) : IAccountInvitationService
{
    public async Task<InvitationResponseDto> CreateAsync(RegisterUserDto request, string actor)
    {
        if (!new[] { "SystemAdmin", "FarmManager", "Farmer" }.Contains(request.Role) ||
            !await roles.RoleExistsAsync(request.Role))
            throw new ArgumentException("Vai trò không hợp lệ.");
        if (request.AssignedGardenId.HasValue && !await db.Gardens.AnyAsync(g =>
                g.Id == request.AssignedGardenId && !g.IsDeleted))
            throw new ArgumentException("Vườn được chọn không tồn tại hoặc đã ngừng sử dụng.");

        var user = new ApplicationUser
        {
            UserName = request.Email.Trim(), Email = request.Email.Trim(), FullName = request.FullName.Trim(),
            AssignedGardenId = request.AssignedGardenId, IsActive = true,
            EmailConfirmed = false, RequiresAccountActivation = true
        };
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            Ensure(await users.CreateAsync(user)); // No password until the invitation is accepted.
            Ensure(await users.AddToRoleAsync(user, request.Role));
            Audit("CREATE", actor, $"Tạo tài khoản chờ kích hoạt {user.Email}; quyền {request.Role}.");
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        return await SendAsync(user, actor);
    }

    public async Task<InvitationResponseDto> ResendAsync(string userId, string actor)
    {
        var user = await users.FindByIdAsync(userId);
        if (user == null || !user.IsActive || !user.RequiresAccountActivation)
            throw new ArgumentException("Chỉ gửi lời mời cho tài khoản đang chờ kích hoạt và chưa bị khóa.");
        if (user.InvitationSentAt > DateTime.UtcNow.AddMinutes(-1))
            throw new InvalidOperationException("Vui lòng đợi ít nhất 1 phút trước khi gửi lại lời mời.");
        return await SendAsync(user, actor);
    }

    private async Task<InvitationResponseDto> SendAsync(ApplicationUser user, string actor)
    {
        var configuredUrl = config["AccountInvitation:PublicBaseUrl"];
        if (!Uri.TryCreate(configuredUrl, UriKind.Absolute, out var baseUri) ||
            !(baseUri.Scheme == "https" || baseUri.Scheme == "http" && baseUri.IsLoopback) ||
            !string.IsNullOrEmpty(baseUri.UserInfo) || !string.IsNullOrEmpty(baseUri.Query) || !string.IsNullOrEmpty(baseUri.Fragment))
        {
            logger.LogWarning("Invitation delivery unavailable: configure AccountInvitation:PublicBaseUrl.");
            Audit("WARN", actor, $"Chưa gửi lời mời cho {user.Email}: thiếu địa chỉ kích hoạt hợp lệ.");
            await db.SaveChangesAsync();
            return DeliveryFailed(user.Id);
        }

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var lifetime = Math.Clamp(config.GetValue<int?>("AccountInvitation:ExpiryHours") ?? 24, 1, 168);
        // Persist replacement before sending: previous invitations are immediately invalidated.
        // Identity's ConcurrencyStamp prevents two simultaneous resends/activations from winning.
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            user.InvitationTokenHash = Hash(token);
            user.InvitationExpiresAt = DateTime.UtcNow.AddHours(lifetime);
            user.InvitationSentAt = DateTime.UtcNow;
            Ensure(await users.UpdateAsync(user));
            Audit("AUTH", actor, $"Tạo lời mời kích hoạt cho {user.Email}.");
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        var link = QueryHelpers.AddQueryString(baseUri.AbsoluteUri.TrimEnd('/') + "/Account/Activate",
            new Dictionary<string, string?> { ["userId"] = user.Id, ["token"] = token });
        try
        {
            await email.SendEmailAsync(user.Email!, "Kích hoạt tài khoản IGMS và đặt mật khẩu",
                $"<h2>Chào mừng bạn đến với IGMS</h2><p>Xin chào {WebUtility.HtmlEncode(user.FullName)},</p>" +
                "<p>Quản trị viên đã tạo tài khoản cho bạn. Hãy xác nhận email và tự đặt mật khẩu.</p>" +
                $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">Kích hoạt tài khoản và đặt mật khẩu</a></p>" +
                $"<p>Liên kết có hiệu lực {lifetime} giờ và chỉ dùng một lần. Nếu hết hạn, hãy liên hệ quản trị viên để gửi lại.</p>" +
                "<p>Nếu bạn không mong đợi lời mời này, hãy bỏ qua email.</p>");
        }
        catch (Exception)
        {
            // Do not log the email body, invitation token, or SMTP exception details here.
            logger.LogWarning("Invitation email delivery failed for user {UserId}.", user.Id);
            Audit("WARN", actor, $"Gửi email mời thất bại cho {user.Email}; tài khoản vẫn chờ kích hoạt.");
            await db.SaveChangesAsync();
            return DeliveryFailed(user.Id);
        }
        Audit("AUTH", actor, $"Máy chủ email đã tiếp nhận lời mời kích hoạt cho {user.Email}.");
        await db.SaveChangesAsync();
        return new(user.Id, true, "Đã tạo lời mời và gửi email. Người dùng cần xác nhận email và đặt mật khẩu trước khi đăng nhập.");
    }

    public async Task<bool> IsValidAsync(string userId, string token)
    {
        if (string.IsNullOrWhiteSpace(userId) || userId.Length > 450 || string.IsNullOrEmpty(token) || token.Length > 128)
            return false;
        var user = await users.FindByIdAsync(userId);
        return Valid(user, token);
    }

    public async Task<IdentityResult> ActivateAsync(string userId, string token, string password)
    {
        if (string.IsNullOrWhiteSpace(userId) || userId.Length > 450) return InvalidInvitation();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = await users.FindByIdAsync(userId);
        if (!Valid(user, token)) return InvalidInvitation();
        // Persist all activation changes together; a failed password/concurrency check rolls back.
        user!.EmailConfirmed = true;
        user.RequiresAccountActivation = false;
        user.InvitationTokenHash = null;
        user.InvitationExpiresAt = null;
        user.UpdatedAt = DateTime.UtcNow;
        var result = await users.AddPasswordAsync(user, password);
        if (!result.Succeeded) return result;
        Audit("AUTH", user.Email!, "Xác nhận email và đặt mật khẩu lần đầu thành công.");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return IdentityResult.Success;
    }

    private static bool Valid(ApplicationUser? user, string token)
    {
        if (user == null || !user.IsActive || !user.RequiresAccountActivation || user.PasswordHash != null ||
            user.InvitationExpiresAt is not DateTime expires || expires <= DateTime.UtcNow ||
            string.IsNullOrEmpty(user.InvitationTokenHash) || string.IsNullOrEmpty(token) || token.Length > 128)
            return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(user.InvitationTokenHash), Encoding.ASCII.GetBytes(Hash(token)));
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static IdentityResult InvalidInvitation() => IdentityResult.Failed(new IdentityError
    { Code = "InvalidInvitation", Description = "Liên kết không hợp lệ, đã hết hạn hoặc đã được sử dụng. Hãy liên hệ quản trị viên để gửi lại lời mời." });
    private static InvitationResponseDto DeliveryFailed(string id) => new(id, false,
        "Tài khoản vẫn chờ kích hoạt nhưng chưa gửi được email. Kiểm tra cấu hình email/địa chỉ kích hoạt, sau đó gửi lại lời mời.");
    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
    private void Audit(string action, string actor, string description) => db.AdminAuditLogs.Add(new AdminAuditLog
    { Action = action, Actor = actor, Description = description });
}

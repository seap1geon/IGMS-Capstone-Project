using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IGMS.Infrastructure.Services;

public sealed class IrrigationCommandService(IGMSDbContext db, IMqttService mqtt,
    IOptions<IrrigationOptions> settings, TimeProvider clock, ILogger<IrrigationCommandService> logger) : IIrrigationCommandService
{
    private readonly IrrigationOptions options = settings.Value;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateTime Cutoff => Now.AddSeconds(-options.AckTimeoutSeconds);

    private async Task<ApplicationUser?> ActorAsync(ClaimsPrincipal actor, CancellationToken ct)
    {
        if (actor.Identity?.IsAuthenticated != true) return null;
        var id = actor.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null || !user.IsActive || user.RequiresAccountActivation) return null;
        // JWT endpoints already validate this stamp. Recheck it for this shared boundary.
        if (actor.FindFirst("security_stamp") is { } stamp && stamp.Value != user.SecurityStamp) return null;
        return user;
    }

    private async Task<string[]> RolesAsync(ApplicationUser user, ClaimsPrincipal actor, CancellationToken ct) =>
        (await (from membership in db.UserRoles join role in db.Roles on membership.RoleId equals role.Id
                where membership.UserId == user.Id select role.Name!).ToArrayAsync(ct))
        .Where(actor.IsInRole).ToArray();

    private IQueryable<Garden> Gardens(ApplicationUser user, string[] roles)
    {
        var gardens = db.Gardens.Where(g => !g.IsDeleted);
        if (roles.Contains("SystemAdmin")) return gardens;
        if (roles.Contains("FarmManager"))
            return gardens.Where(g => db.GardenManagerAssignments.Any(a => a.GardenId == g.Id && a.ManagerUserId == user.Id && a.EndedAt == null) || g.CreatedBy == user.Id || g.Id == user.AssignedGardenId);
        if (roles.Contains("Farmer")) return gardens.Where(g => g.Id == user.AssignedGardenId);
        return gardens.Where(g => false);
    }

    private bool EnforceParcelAccess(string[] roles) => db.ParcelAccessEnabled &&
        roles.Contains("Farmer") && !roles.Contains("FarmManager") && !roles.Contains("SystemAdmin");

    private IQueryable<Device> AllowedDevices(ApplicationUser user, string[] roles)
    {
        var gardens = Gardens(user, roles);
        var devices = db.Devices.AsNoTracking().Where(d => !d.IsDeleted && d.Status == "Active" &&
            !d.DeviceCode.StartsWith(DemoDevice.CodePrefix) &&
            gardens.Any(g => g.Id == d.GardenId));
        if (!EnforceParcelAccess(roles)) return devices;

        var parcels = db.FarmerParcels(user.Id);
        return devices.Where(d => parcels.Any(p => p.Id == d.ParcelId));
    }

    private static bool SupportsIrrigation(string? deviceType) => deviceType is not null &&
        (deviceType.Contains("actuator", StringComparison.OrdinalIgnoreCase) ||
         deviceType.Contains("irrigation", StringComparison.OrdinalIgnoreCase) ||
         deviceType.Contains("pump", StringComparison.OrdinalIgnoreCase) ||
         deviceType.Contains("watering", StringComparison.OrdinalIgnoreCase) ||
         deviceType.Contains("sensor", StringComparison.OrdinalIgnoreCase) ||
         deviceType.Contains("esp32", StringComparison.OrdinalIgnoreCase));

    public async Task<IrrigationTargets> GetTargetsAsync(ClaimsPrincipal actor, CancellationToken ct = default)
    {
        var user = await ActorAsync(actor, ct);
        if (user is null) return new(false, options.MaxDurationSeconds, []);
        var roles = await RolesAsync(user, actor, ct);
        var devices = await AllowedDevices(user, roles).OrderBy(d => d.DeviceCode)
            .Select(d => new { d.GardenId, GardenName = d.Garden.Name, d.DeviceCode, d.DeviceType }).ToListAsync(ct);
        var targets = devices.Where(d => SupportsIrrigation(d.DeviceType))
            .Select(d => new IrrigationTarget(d.GardenId, d.GardenName, d.DeviceCode)).ToList();
        return new(options.AllowStartCommands, options.MaxDurationSeconds, targets);
    }

    public async Task<IrrigationResult> SubmitAsync(ClaimsPrincipal actor, IrrigationRequest input, string? requestKey, CancellationToken ct = default)
    {
        var user = await ActorAsync(actor, ct);
        if (user is null) return new(401, "Tài khoản hoặc phiên đăng nhập không còn hợp lệ.");
        if (string.IsNullOrWhiteSpace(input.DeviceId) || input.DeviceId.Length > 100 ||
            input.DeviceId.Contains('/') || input.DeviceId.Contains('+') || input.DeviceId.Contains('#') ||
            input.RelayId is not (1 or 3) || input.Action is not ("ON" or "OFF") ||
            (input.Action == "ON" && (input.DurationSec < 1 || input.DurationSec > options.MaxDurationSeconds)))
            return new(400, $"Thiết bị hiện hỗ trợ relay 1 (Tưới), relay 3 (Đèn LED), ON/OFF và thời lượng bật 1–{options.MaxDurationSeconds} giây.");
        if (!string.IsNullOrEmpty(requestKey) && !Guid.TryParse(requestKey, out _))
            return new(400, "Idempotency-Key phải là UUID.");

        var roles = await RolesAsync(user, actor, ct);
        var gardenId = input.GardenId ?? user.AssignedGardenId;
        if (!gardenId.HasValue || !await Gardens(user, roles).AnyAsync(g => g.Id == gardenId, ct))
            return new(403, "Bạn không có quyền điều khiển vườn này.");

        var duration = input.Action == "OFF" ? 1 : input.DurationSec;
        var commandId = string.IsNullOrEmpty(requestKey) ? $"CMD-{Guid.NewGuid():N}" :
            "CMD-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.Id + "|" + Guid.Parse(requestKey).ToString("N"))))[..32];
        var created = false;
        var reservation = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await LockAsync("command:" + commandId, ct);
            await LockAsync($"relay:{gardenId}:{input.DeviceId}:{input.RelayId}", ct);
            var device = await AllowedDevices(user, roles)
                .SingleOrDefaultAsync(d => d.DeviceCode == input.DeviceId && d.GardenId == gardenId, ct);
            if (device is null)
                return new IrrigationResult(404, "Không tìm thấy thiết bị đang hoạt động trong phạm vi được phép.");
            if (!SupportsIrrigation(device.DeviceType))
                return new IrrigationResult(400, "Thiết bị này không được cấu hình để điều khiển tưới.");

            var existing = await db.IrrigationCommandLogs.AsNoTracking().SingleOrDefaultAsync(c => c.CommandId == commandId, ct);
            if (existing is not null)
            {
                if (EnforceParcelAccess(roles) && existing.ParcelId != device.ParcelId)
                    return new IrrigationResult(404, "Không tìm thấy lệnh trong phạm vi được phép.");
                if (existing.GardenId != gardenId || existing.DeviceId != input.DeviceId || existing.RelayId != input.RelayId ||
                    existing.Action != input.Action || existing.DurationSec != duration || existing.RequestedByUserId != user.Id)
                    return new IrrigationResult(409, "Idempotency-Key đã được dùng cho một yêu cầu khác.");
                return new IrrigationResult(200, "Trả lại lệnh đã tạo; không phát MQTT lần nữa.", Snapshot(existing));
            }
            if (input.Action == "ON" && !options.AllowStartCommands)
                return new IrrigationResult(503, "Bật tưới đang khóa cho đến khi xác nhận firmware tự ngắt van an toàn. Bạn vẫn có thể gửi OFF.");
            var now = Now;
            var switchMode = MonitoringRules.NormalizeSwitchMode(device.HardwareSwitchMode);
            var isTelemetryOnline = device.HardwareStateUpdatedAt.HasValue
                && (now - DateTime.SpecifyKind(device.HardwareStateUpdatedAt.Value, DateTimeKind.Utc)) <= MonitoringRules.OnlineWindow;
            // Lệnh OFF luôn được phép (an toàn, dùng cho dừng khẩn cấp); công tắc TẮT/THỦ CÔNG chỉ chặn lệnh ON từ xa.
            if (isTelemetryOnline && input.Action == "ON" && switchMode == "OFF")
                return new IrrigationResult(409, "Công tắc tủ điện đang ở nấc TẮT — hãy chuyển sang TỰ ĐỘNG để điều khiển từ xa.");
            if (isTelemetryOnline && input.Action == "ON" && switchMode == "MANUAL")
                return new IrrigationResult(409, "Công tắc tủ điện đang ở nấc THỦ CÔNG — hãy chuyển sang TỰ ĐỘNG để điều khiển từ xa.");
            if (input.Action == "ON" && input.RelayId == 3 && isTelemetryOnline &&
                MonitoringRules.NormalizeRelayStatus(device.HardwareLightStatus) == "ON")
            {
                var (lightLow, _) = DeviceConfigPayloads.NormalizeLightThresholds(device.LightThresholdLow, device.LightThresholdHigh);
                var latestLux = await db.TelemetryLogs.AsNoTracking()
                    .Where(t => t.GardenId == gardenId && t.DeviceId == input.DeviceId && !t.IsDeleted)
                    .OrderByDescending(t => t.Timestamp)
                    .Select(t => (double?)t.LightLux)
                    .FirstOrDefaultAsync(ct);

                if (device.IsAutoLightEnabled && (switchMode is null or "AUTO") && latestLux.HasValue && latestLux.Value < lightLow)
                {
                    return new IrrigationResult(409,
                        $"Đèn LED hiện đang BẬT tự động vì ánh sáng thực tế ({Math.Round(latestLux.Value)} lx) đang dưới ngưỡng bật (< {lightLow:0.#} lx). Không cần gửi lệnh bật thủ công; có thể bấm Tắt Đèn nếu muốn ngắt.");
                }

                return new IrrigationResult(409, "Đèn LED hiện đang BẬT trên thiết bị. Có thể bấm Tắt Đèn nếu muốn ngắt.");
            }

            if (input.Action == "ON")
            {
                var activeOn = await db.IrrigationCommandLogs.AsNoTracking()
                    .Where(c => c.GardenId == gardenId &&
                                c.DeviceId == input.DeviceId &&
                                c.RelayId == input.RelayId &&
                                c.Action == "ON" &&
                                c.Status != "FAILED" &&
                                c.Status != "COMPLETED" &&
                                c.CommandSentAt.AddSeconds(c.DurationSec + options.AckTimeoutSeconds) > now)
                    .OrderByDescending(c => c.CommandSentAt)
                    .FirstOrDefaultAsync(ct);

                if (activeOn != null)
                {
                    var hasAcknowledgedOff = await db.IrrigationCommandLogs.AnyAsync(off =>
                        off.GardenId == gardenId &&
                        off.DeviceId == input.DeviceId &&
                        off.RelayId == input.RelayId &&
                        off.Action == "OFF" &&
                        (off.Status == "Acknowledged" || off.Status == "SUCCESS") &&
                        off.Id > activeOn.Id, ct);

                    var sentAtUtc = DateTime.SpecifyKind(activeOn.CommandSentAt, DateTimeKind.Utc);
                    var hwUpdatedUtc = device.HardwareStateUpdatedAt.HasValue
                        ? DateTime.SpecifyKind(device.HardwareStateUpdatedAt.Value, DateTimeKind.Utc)
                        : (DateTime?)null;
                    var hwRelayStatus = input.RelayId == 3
                        ? MonitoringRules.NormalizeRelayStatus(device.HardwareLightStatus)
                        : MonitoringRules.NormalizeRelayStatus(device.HardwarePumpStatus);
                    var hwConfirmedOffAfterTimeout = activeOn.Status == "TIMEOUT"
                        && isTelemetryOnline
                        && hwUpdatedUtc.HasValue && hwUpdatedUtc.Value > sentAtUtc
                        && hwRelayStatus == "OFF";

                    if (!hasAcknowledgedOff && !hwConfirmedOffAfterTimeout)
                    {
                        var lockWindowSec = Math.Max(0, options.AckTimeoutSeconds);
                        var waitRemainingSec = Math.Max(1, (int)Math.Ceiling((sentAtUtc.AddSeconds(activeOn.DurationSec + lockWindowSec) - now).TotalSeconds));
                        var runStartUtc = activeOn.ExecutedAt.HasValue
                            ? DateTime.SpecifyKind(activeOn.ExecutedAt.Value, DateTimeKind.Utc)
                            : sentAtUtc;
                        var runRemainingSec = Math.Max(0, (int)Math.Ceiling((runStartUtc.AddSeconds(activeOn.DurationSec) - now).TotalSeconds));
                        var relayLabel = input.RelayId == 3 ? "đèn LED" : "tưới";

                        string msg;
                        if (activeOn.Status is "Acknowledged" or "SUCCESS")
                        {
                            msg = runRemainingSec > 0
                                ? $"Lệnh {relayLabel} hiện tại còn {FormatDurationVi(runRemainingSec)} (tự mở khóa gửi lại sau {FormatDurationVi(waitRemainingSec)}). Có thể gửi OFF."
                                : $"Lệnh {relayLabel} vừa hết thời lượng, đang chờ xác nhận hoàn tất (còn {FormatDurationVi(waitRemainingSec)}). Có thể gửi OFF.";
                        }
                        else if (activeOn.Status == "Pending" && sentAtUtc.AddSeconds(lockWindowSec) > now)
                        {
                            var ackWaitSec = Math.Max(1, (int)Math.Ceiling((sentAtUtc.AddSeconds(lockWindowSec) - now).TotalSeconds));
                            msg = $"Relay {relayLabel} đang có lệnh bật ({FormatDurationVi(activeOn.DurationSec)}) chờ phản hồi (chờ ACK còn {FormatDurationVi(ackWaitSec)}, mở khóa sau {FormatDurationVi(waitRemainingSec)}). Có thể gửi OFF.";
                        }
                        else
                        {
                            msg = $"Relay {relayLabel} đang chờ kết thúc chu kỳ lệnh trước — còn {FormatDurationVi(waitRemainingSec)} nữa mới gửi lại được (hoặc gửi OFF).";
                        }

                        return new IrrigationResult(409, msg);
                    }
                }
            }
            var command = new IrrigationCommandLog
            {
                CommandId = commandId, GardenId = gardenId.Value, ParcelId = device.ParcelId, DeviceId = input.DeviceId,
                RelayId = input.RelayId, Action = input.Action, DurationSec = duration, RequestedByUserId = user.Id,
                CommandSource = "Manual", Status = "Pending", CommandSentAt = now
            };
            db.IrrigationCommandLogs.Add(command);
            Audit(user.Id, $"Tạo lệnh {commandId}, vườn {gardenId}, thiết bị {input.DeviceId}, {input.Action}, {duration}s.");
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            created = true;
            return new IrrigationResult(202, "Lệnh đã lưu, đang chờ phản hồi thiết bị.", Snapshot(command));
        });
        if (!created) return reservation;

        // No external side effect inside a retried SQL transaction. Never automatically resend.
        try
        {
            await mqtt.PublishIrrigationCommandAsync(gardenId.Value, input.DeviceId,
                new() { CommandId = commandId, RelayId = input.RelayId, Action = input.Action, DurationSec = duration }, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning("MQTT delivery uncertain for {CommandId}: {ErrorType}", commandId, ex.GetType().Name);
            await db.IrrigationCommandLogs.Where(c => c.CommandId == commandId && c.Status == "Pending")
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, "DeliveryUnknown")
                    .SetProperty(c => c.FailureReason, "Không xác định được kết quả gửi MQTT. Không tự gửi lại; kiểm tra trạng thái hoặc gửi OFF."), CancellationToken.None);
            Audit(user.Id, $"Kết quả gửi MQTT chưa xác định: {commandId}.");
            await db.SaveChangesAsync(CancellationToken.None);
            return new(503, "Chưa xác định thiết bị đã nhận lệnh hay chưa. Kiểm tra trạng thái lệnh; không tự gửi lại.",
                Snapshot(await db.IrrigationCommandLogs.AsNoTracking().SingleAsync(c => c.CommandId == commandId)));
        }
        return new(202, reservation.Message, Snapshot(await db.IrrigationCommandLogs.AsNoTracking().SingleAsync(c => c.CommandId == commandId, ct)));
    }

    public async Task<LightThresholdResult> UpdateLightThresholdAsync(ClaimsPrincipal actor, LightThresholdRequest input, CancellationToken ct = default)
    {
        var user = await ActorAsync(actor, ct);
        if (user is null) return new(401, "Tài khoản hoặc phiên đăng nhập không còn hợp lệ.");
        if (string.IsNullOrWhiteSpace(input.DeviceId) || input.DeviceId.Length > 100 ||
            input.DeviceId.Contains('/') || input.DeviceId.Contains('+') || input.DeviceId.Contains('#') ||
            !double.IsFinite(input.LowThreshold) || !double.IsFinite(input.HighThreshold) ||
            input.LowThreshold < 10 || input.HighThreshold > 100000 || input.LowThreshold >= input.HighThreshold)
            return new(400, "Ngưỡng không hợp lệ (Ngưỡng bật phải nhỏ hơn ngưỡng tắt, từ 10 - 100.000 Lux).");

        var roles = await RolesAsync(user, actor, ct);
        var query = AllowedDevices(user, roles).Where(d => d.DeviceCode == input.DeviceId);
        if (input.GardenId.HasValue)
        {
            if (!await Gardens(user, roles).AnyAsync(g => g.Id == input.GardenId.Value, ct))
                return new(403, "Bạn không có quyền điều khiển vườn này.");
            query = query.Where(d => d.GardenId == input.GardenId.Value);
        }

        var devices = await query.Take(2).ToListAsync(ct);
        if (devices.Count == 0)
            return new(404, "Không tìm thấy thiết bị đang hoạt động trong phạm vi được phép.");
        if (devices.Count > 1)
            return new(400, "Thiếu mã vườn để xác định thiết bị cần cấu hình.");

        var device = devices[0];
        var now = Now;
        var autoLight = input.IsAutoLightEnabled ?? true;
        var payload = DeviceConfigPayloads.ForLightThreshold(input.LowThreshold, input.HighThreshold, autoLight, now);

        try
        {
            await mqtt.PublishDeviceConfigAsync(device.GardenId, device.DeviceCode, payload, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MQTT delivery failed when updating light threshold for {DeviceId}", device.DeviceCode);
            return new(503, "Chưa gửi được cấu hình ngưỡng ánh sáng xuống ESP32 qua MQTT. Vui lòng kiểm tra kết nối và thử lại.");
        }

        await db.Devices.Where(d => d.Id == device.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.LightThresholdLow, input.LowThreshold)
                .SetProperty(d => d.LightThresholdHigh, input.HighThreshold)
                .SetProperty(d => d.IsAutoLightEnabled, autoLight)
                .SetProperty(d => d.UpdatedAt, now)
                .SetProperty(d => d.UpdatedBy, user.Id), ct);

        Audit(user.Id, $"Cập nhật ngưỡng ánh sáng thiết bị {device.DeviceCode}: bật < {input.LowThreshold:0.#} lx, tắt >= {input.HighThreshold:0.#} lx, auto={autoLight}.");
        await db.SaveChangesAsync(ct);

        return new(200, "Đã lưu và đồng bộ cấu hình ngưỡng ánh sáng xuống thiết bị thành công.", input.LowThreshold, input.HighThreshold);
    }

    private async Task LockAsync(string resource, CancellationToken ct)
    {
        // SQL Server locks coordinate all API instances without changing the schema.
        // SQLite tests exercise the relational state machine, not SQL Server app-lock behavior.
        if (db.Database.IsSqlServer())
            await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @result int; EXEC @result = sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @result < 0 THROW 51000, 'Irrigation lock unavailable', 1;", ct);
    }

    public async Task<IrrigationResult> GetAsync(ClaimsPrincipal actor, string commandId, CancellationToken ct = default)
    {
        var user = await ActorAsync(actor, ct);
        if (user is null) return new(401, "Phiên đăng nhập không còn hợp lệ.");
        var roles = await RolesAsync(user, actor, ct);
        var gardens = Gardens(user, roles);
        var query = db.IrrigationCommandLogs.AsNoTracking().Where(c => c.CommandId == commandId &&
            !c.IsDeleted && gardens.Any(g => g.Id == c.GardenId));
        if (EnforceParcelAccess(roles))
        {
            var parcels = db.FarmerParcels(user.Id);
            query = query.Where(c => parcels.Any(p => p.Id == c.ParcelId));
        }

        var command = await query.SingleOrDefaultAsync(ct);
        if (command is null) return new(404, "Không tìm thấy lệnh trong phạm vi được phép.");
        await ExpireQueryAsync(db.IrrigationCommandLogs.Where(c => c.CommandId == commandId), ct);
        command = await query.SingleOrDefaultAsync(ct);
        return command is null ? new(404, "Không tìm thấy lệnh trong phạm vi được phép.") :
            new(200, "Trạng thái giao lệnh; không phải xác nhận đã tưới đủ nước.", Snapshot(command));
    }

    public async Task<bool> HandleAckAsync(string topic, CommandAckDto ack, CancellationToken ct = default)
    {
        var parts = topic.Split('/');
        if (parts.Length != 5 || parts[0] != "igms" || parts[1] != "actuator" || parts[4] != "ack" ||
            !int.TryParse(parts[2], out var gardenId) || gardenId <= 0 ||
            string.IsNullOrWhiteSpace(ack.CommandId) || ack.CommandId.Length > 100 || ack.RelayId is not (1 or 3) ||
            ack.Status is not ("SUCCESS" or "FAILED" or "COMPLETED") || ack.ExecutedAt.Kind != DateTimeKind.Utc ||
            ack.ExecutedAt > Now.AddMinutes(5) || ack.ExecutedAt < Now.AddMinutes(-5)) return false;

        var deviceId = parts[3];
        if (DemoDevice.IsDemo(deviceId)) return false;
        var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(d => d.DeviceCode == deviceId &&
            d.GardenId == gardenId && !d.IsDeleted && !d.Garden.IsDeleted && d.Status == "Active", ct);
        if (device is null) return false;
        if (ack.CommandId.StartsWith("AUTO-", StringComparison.Ordinal))
            return await RecordAutomaticEventAsync(device, ack, ct);
        if (ack.Status == "COMPLETED") return false;
        var status = ack.Status == "SUCCESS" ? "Acknowledged" : "FAILED";
        var changed = await db.IrrigationCommandLogs.Where(c => c.CommandId == ack.CommandId && !c.IsDeleted &&
            c.GardenId == gardenId && c.DeviceId == deviceId && c.RelayId == ack.RelayId && c.CommandSentAt >= Cutoff &&
            (c.Status == "Pending" || c.Status == "DeliveryUnknown"))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, status).SetProperty(c => c.ExecutedAt, ack.ExecutedAt)
                .SetProperty(c => c.FailureReason, ack.Status == "FAILED" ? "Thiết bị báo không thực hiện được lệnh." : null), ct);
        if (changed == 0) return false; // Unknown, duplicate or late ACK cannot rewrite a command.

        if (ack.Status == "SUCCESS")
        {
            var matched = await db.IrrigationCommandLogs.AsNoTracking()
                .Where(c => c.CommandId == ack.CommandId)
                .Select(c => new { c.Action })
                .SingleOrDefaultAsync(ct);
            if (matched?.Action == "OFF")
            {
                await db.IrrigationCommandLogs.Where(c => c.GardenId == gardenId && c.DeviceId == deviceId &&
                    c.RelayId == ack.RelayId && c.Action == "ON" && (c.Status == "Pending" || c.Status == "Acknowledged") &&
                    c.Id < db.IrrigationCommandLogs.Where(off => off.CommandId == ack.CommandId).Select(off => off.Id).First())
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, "COMPLETED").SetProperty(c => c.ExecutedAt, ack.ExecutedAt), ct);
            }
            if (matched is not null)
                await UpdateDeviceRelayStateAsync(device.Id, ack.RelayId, matched.Action, ack.ExecutedAt, ct);
        }

        Audit("device:" + deviceId, $"ACK {ack.CommandId}: {status}; vườn {gardenId}, relay {ack.RelayId}.");
        await db.SaveChangesAsync(ct);
        return true;
    }

    private Task UpdateDeviceRelayStateAsync(int deviceId, int relayId, string relayState, DateTime utcNow, CancellationToken ct) =>
        relayId switch
        {
            1 => db.Devices.Where(d => d.Id == deviceId).ExecuteUpdateAsync(s => s
                .SetProperty(d => d.HardwarePumpStatus, relayState)
                .SetProperty(d => d.HardwareStateUpdatedAt, utcNow), ct),
            3 => db.Devices.Where(d => d.Id == deviceId).ExecuteUpdateAsync(s => s
                .SetProperty(d => d.HardwareLightStatus, relayState)
                .SetProperty(d => d.HardwareStateUpdatedAt, utcNow), ct),
            _ => Task.CompletedTask
        };

    private async Task<bool> RecordAutomaticEventAsync(Device device, CommandAckDto ack, CancellationToken ct)
    {
        // Firmware uses the local millisecond counter for edge-generated events.
        if (!uint.TryParse(ack.CommandId.AsSpan(5), out _) || ack.Status is not ("SUCCESS" or "COMPLETED"))
            return false;

        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await LockAsync("command:" + ack.CommandId, ct);
            var existing = await db.IrrigationCommandLogs.SingleOrDefaultAsync(c => c.CommandId == ack.CommandId, ct);
            if (existing is null)
            {
                if (ack.Status != "SUCCESS") return false;
                db.IrrigationCommandLogs.Add(new IrrigationCommandLog
                {
                    CommandId = ack.CommandId, GardenId = device.GardenId, ParcelId = device.ParcelId,
                    DeviceId = device.DeviceCode, RelayId = ack.RelayId, Action = "ON", DurationSec = 15,
                    Status = "SUCCESS", CommandSource = "Automatic", CommandSentAt = ack.ExecutedAt,
                    ExecutedAt = ack.ExecutedAt
                });
            }
            else
            {
                if (existing.IsDeleted || existing.CommandSource != "Automatic" || existing.GardenId != device.GardenId ||
                    existing.DeviceId != device.DeviceCode || existing.RelayId != ack.RelayId || existing.Status != "SUCCESS" ||
                    ack.Status != "COMPLETED" || ack.ExecutedAt < existing.CommandSentAt) return false;
                existing.Status = "COMPLETED";
                existing.ExecutedAt = ack.ExecutedAt;
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        });
    }

    public Task<int> ExpireAsync(CancellationToken ct = default) => ExpireQueryAsync(db.IrrigationCommandLogs, ct);
    private Task<int> ExpireQueryAsync(IQueryable<IrrigationCommandLog> commands, CancellationToken ct) =>
        commands.Where(c => !c.IsDeleted && c.CommandSentAt < Cutoff && (c.Status == "Pending" || c.Status == "DeliveryUnknown"))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, "TIMEOUT")
                .SetProperty(c => c.FailureReason, "Hết thời gian chờ ACK. Trạng thái van chưa được xác nhận; không tự phát lại lệnh."), ct);

    private static string FormatDurationVi(int totalSeconds)
    {
        if (totalSeconds < 60) return $"{totalSeconds} giây";
        var minutes = totalSeconds / 60;
        var seconds = totalSeconds % 60;
        return seconds == 0 ? $"{minutes} phút" : $"{minutes} phút {seconds} giây";
    }

    private void Audit(string actor, string description) => db.AdminAuditLogs.Add(new() { Actor = actor, Action = "IRRIGATION", Timestamp = Now, Description = description });
    private static IrrigationStatus Snapshot(IrrigationCommandLog c) => new(c.CommandId, c.GardenId, c.DeviceId, c.RelayId,
        c.Action, c.DurationSec, c.Status, c.Status switch
        {
            "Pending" => "Đang chờ phản hồi", "Acknowledged" or "SUCCESS" => "Thiết bị đã phản hồi; chưa xác nhận tưới hoàn tất",
            "FAILED" => "Thiết bị báo lỗi", "TIMEOUT" => "Quá hạn phản hồi; chưa rõ trạng thái van",
            "DeliveryUnknown" => "Chưa rõ kết quả gửi", _ => "Chưa xác định"
        }, DateTime.SpecifyKind(c.CommandSentAt, DateTimeKind.Utc),
        c.ExecutedAt.HasValue ? DateTime.SpecifyKind(c.ExecutedAt.Value, DateTimeKind.Utc) : null, c.FailureReason);
}

using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Domain.Ginseng;
using IGMS.Persistence;
using IGMS.WebApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

/// <summary>
/// Tưới cho FarmManager qua API (dùng cho ứng dụng di động): quy tắc tưới tự động, quy tắc theo giai đoạn
/// sâm Ngọc Linh, chế độ tưới của thiết bị, điều kiện tự dừng tưới, sổ bệnh hại và lệnh tưới tay.
/// Đọc và ghi cùng bảng, gửi cùng gói cấu hình MQTT như trang /FarmManager/AutoIrrigation của WebAdmin,
/// nên thay đổi trên web và trên điện thoại luôn thấy nhau.
/// </summary>
[ApiController]
[Route("api/manager/irrigation")]
[Authorize(Roles = "FarmManager")]
public sealed class ManagerIrrigationController(
    IGMSDbContext db,
    IMqttService mqtt,
    IIrrigationCommandService commands,
    IGinsengIrrigationService ginseng,
    ILogger<ManagerIrrigationController> logger) : ControllerBase
{
    // Cùng bộ chấp hành mặc định với WebAdmin (FarmManagerController._actuatorTypes[0]).
    private const int ActuatorTypeId = 1;
    private const string ActuatorName = "ESP32_ZONE_A_01 · Van Điện Từ 12V (Relay Kênh 1 - GPIO 26)";
    private const int DefaultRelayId = 1;
    private const string DefaultSchedule = "Tự Động 24/7 (AI Guard)";

    private static DateTime VietnamNow => DateTime.UtcNow.AddHours(7);
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    #region Tổng quan

    /// <summary>Toàn bộ dữ liệu màn hình tưới: quy tắc, thiết bị, điều kiện tự dừng, lô đang khóa tưới.</summary>
    [HttpGet("overview")]
    public async Task<ActionResult<ManagerIrrigationOverview>> Overview(CancellationToken ct)
    {
        var localNow = VietnamNow;
        var rules = await OwnedRules().AsNoTracking()
            .Include(rule => rule.Devices.Where(device => !device.IsDeleted)).ThenInclude(device => device.Garden)
            .Include(rule => rule.Devices.Where(device => !device.IsDeleted)).ThenInclude(device => device.Parcel)
            .OrderBy(rule => rule.GrowthStage == null ? 1 : 0).ThenBy(rule => rule.Id)
            .ToListAsync(ct);

        var devices = await ScopedDevices().AsNoTracking()
            .OrderBy(device => device.Garden.Name)
            .ThenBy(device => device.Parcel != null ? device.Parcel.Name : "")
            .ThenBy(device => device.DeviceCode)
            .Select(device => new
            {
                device.Id, device.DeviceCode, device.DeviceType, device.Status, device.GardenId,
                GardenName = device.Garden.Name, device.ParcelId,
                ParcelName = device.Parcel != null ? device.Parcel.Name : null,
                ParcelType = device.Parcel != null ? device.Parcel.ParcelType : GinsengParcelTypes.Main,
                PlantedOn = device.Parcel != null ? device.Parcel.PlantedOn : null,
                device.IrrigationRuleId,
                RuleName = device.IrrigationRule != null && !device.IrrigationRule.IsDeleted ? device.IrrigationRule.RuleName : null,
                RuleEnabled = device.IrrigationRule != null && !device.IrrigationRule.IsDeleted && device.IrrigationRule.IsEnabled,
                RuleStage = device.IrrigationRule != null && !device.IrrigationRule.IsDeleted ? device.IrrigationRule.GrowthStage : null,
                device.HardwareSwitchMode,
                device.HardwarePumpStatus,
                device.HardwareLightStatus,
                device.LightThresholdLow,
                device.LightThresholdHigh,
                device.IsAutoLightEnabled
            })
            .ToListAsync(ct);

        var deviceIds = devices.Select(device => device.Id).ToList();
        var parcelIds = devices.Where(device => device.ParcelId != null).Select(device => device.ParcelId!.Value).Distinct().ToList();
        var diseases = await db.ParcelDiseaseRecords.AsNoTracking()
            .Where(record => !record.IsDeleted && record.Status == DiseaseRecordStatuses.Treating && parcelIds.Contains(record.ParcelId))
            .Select(record => new { record.ParcelId, record.DiseaseCode })
            .ToListAsync(ct);
        var openHolds = await db.IrrigationHolds.AsNoTracking()
            .Where(hold => hold.EndedAt == null && deviceIds.Contains(hold.DeviceId))
            .OrderBy(hold => hold.StartedAt)
            .ToListAsync(ct);
        var guards = await LoadGuardsAsync(ct);
        var guardMap = guards.ToDictionary(guard => guard.GuardType);
        var targets = await commands.GetTargetsAsync(User, ct);
        var irrigable = targets.Devices.Select(target => $"{target.GardenId}|{target.DeviceId}").ToHashSet();

        var holdRows = openHolds.Select(hold =>
        {
            var device = devices.First(item => item.Id == hold.DeviceId);
            return new ManagerIrrigationHold(hold.Id, hold.DeviceId, device.DeviceCode, device.GardenId, device.GardenName,
                device.ParcelId, device.ParcelName, hold.GuardType, IrrigationGuardTypes.Label(hold.GuardType),
                hold.Reason, AsUtc(hold.StartedAt), ReleaseText(guardMap.GetValueOrDefault(hold.GuardType)),
                IrrigationGuardTypes.Action(hold.GuardType));
        }).ToList();

        var deviceRows = devices.Select(device =>
        {
            var deviceDiseases = device.ParcelId == null
                ? new List<string>()
                : diseases.Where(record => record.ParcelId == device.ParcelId).Select(record => record.DiseaseCode).ToList();
            var ruleId = device.RuleName != null ? device.IrrigationRuleId : null;
            var stage = GinsengGrowthStages.Resolve(device.ParcelType ?? GinsengParcelTypes.Main, device.PlantedOn,
                deviceDiseases.Any(GinsengDiseases.IsRootDisease), localNow);
            return new ManagerIrrigationDevice(
                device.Id, device.DeviceCode, device.DeviceType, device.Status, device.GardenId, device.GardenName,
                device.ParcelId, device.ParcelName, device.ParcelType ?? GinsengParcelTypes.Main, device.PlantedOn,
                ruleId, device.RuleName, device.RuleEnabled, ruleId != null && device.RuleStage != null,
                stage, GinsengGrowthStages.Label(stage),
                device.Status == "Active" && (device.DeviceType == null || device.DeviceType != "Actuator"),
                irrigable.Contains($"{device.GardenId}|{device.DeviceCode}"),
                MonitoringRules.NormalizeSwitchMode(device.HardwareSwitchMode) ?? "AUTO",
                MonitoringRules.NormalizeRelayStatus(device.HardwarePumpStatus) ?? "OFF",
                MonitoringRules.NormalizeRelayStatus(device.HardwareLightStatus) ?? "OFF",
                device.LightThresholdLow,
                device.LightThresholdHigh,
                device.IsAutoLightEnabled,
                deviceDiseases.Select(GinsengDiseases.Label).Distinct().ToList(),
                holdRows.Where(hold => hold.DeviceId == device.Id).ToList());
        }).ToList();

        var currentStage = GinsengGrowthStages.Resolve(GinsengParcelTypes.Main, null, false, localNow);
        return Ok(new ManagerIrrigationOverview(
            DateTime.UtcNow,
            currentStage,
            GinsengGrowthStages.Label(currentStage),
            GinsengGrowthStages.SeasonLabel(localNow.Month),
            GinsengGrowthStages.All.All(stage => rules.Any(rule => rule.GrowthStage == stage.Code)),
            targets.CanStart,
            targets.MaxDurationSeconds,
            GinsengGrowthStages.All.Select(stage => new ManagerGrowthStage(stage.Code, stage.Name, stage.MonthsLabel,
                stage.DryThreshold, stage.WetThreshold, stage.PumpDurationSeconds, stage.CooldownSeconds, stage.Note)).ToList(),
            rules.Select(ToRuleResponse).ToList(),
            deviceRows,
            guards.Select(ToGuardResponse).ToList(),
            holdRows,
            GinsengDiseases.All.Select(disease => new ManagerOption(disease.Code, disease.Name, disease.AffectsRoot)).ToList(),
            DiseaseSeverities.All.Select(item => new ManagerOption(item.Code, item.Name, false)).ToList()));
    }

    /// <summary>Lịch sử lệnh tưới gần đây trong các vườn đang quản lý.</summary>
    [HttpGet("commands")]
    public async Task<ActionResult<IReadOnlyList<ManagerIrrigationCommand>>> RecentCommands(string? deviceId, int take = 20, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 100);
        var gardenIds = ScopedGardenIds();
        var query = db.IrrigationCommandLogs.AsNoTracking().Where(command => gardenIds.Contains(command.GardenId));
        if (!string.IsNullOrWhiteSpace(deviceId)) query = query.Where(command => command.DeviceId == deviceId);
        var rows = await query.OrderByDescending(command => command.CommandSentAt).Take(take)
            .Select(command => new
            {
                command.CommandId, command.DeviceId, command.GardenId, GardenName = command.Garden.Name, command.Action,
                command.DurationSec, command.Status, command.CommandSource, command.CommandSentAt, command.ExecutedAt,
                command.FailureReason
            })
            .ToListAsync(ct);
        return Ok(rows.Select(row => new ManagerIrrigationCommand(row.CommandId, row.DeviceId, row.GardenId, row.GardenName,
            row.Action, row.DurationSec, row.Status, row.CommandSource, AsUtc(row.CommandSentAt),
            row.ExecutedAt is DateTime executed ? AsUtc(executed) : null, row.FailureReason)).ToList());
    }

    #endregion

    #region Lệnh tưới tay

    /// <summary>
    /// Bật hoặc tắt tưới tay. Giống WebAdmin: thiết bị đang tạm dừng tưới để phòng bệnh thì lệnh ON
    /// cần ConfirmHold = true và lần tưới vượt khóa được ghi lại.
    /// </summary>
    [HttpPost("manual")]
    public async Task<IActionResult> Manual(ManagerManualIrrigationRequest request, CancellationToken ct)
    {
        if (!await ScopedGardenIds().ContainsAsync(request.GardenId, ct))
            return StatusCode(403, new { message = "Bạn không có quyền điều khiển vườn này." });

        if (request.Action == "ON")
        {
            var hold = await db.IrrigationHolds
                .Where(item => item.EndedAt == null && item.GardenId == request.GardenId && item.Device.DeviceCode == request.DeviceId)
                .OrderBy(item => item.StartedAt)
                .FirstOrDefaultAsync(ct);
            if (hold != null)
            {
                if (!request.ConfirmHold)
                    return Conflict(new
                    {
                        message = $"Lô đang tạm dừng tưới ({IrrigationGuardTypes.Label(hold.GuardType)}): {hold.Reason}. Hãy xác nhận nếu vẫn muốn tưới.",
                        requiresHoldConfirmation = true
                    });
                hold.ManualOverrideCount++;
                hold.LastManualOverrideAt = DateTime.UtcNow;
                hold.LastManualOverrideBy = UserId;
                await db.SaveChangesAsync(ct);
            }
        }

        var result = await commands.SubmitAsync(User,
            new IrrigationRequest(request.GardenId, request.DeviceId, request.RelayId, request.Action, request.DurationSec),
            Request.Headers["Idempotency-Key"].FirstOrDefault(), ct);
        return StatusCode(result.StatusCode, new
        {
            commandId = result.Command?.CommandId,
            status = result.Command?.Status,
            message = result.Message,
            command = result.Command
        });
    }

    #endregion

    #region Quy tắc tùy chỉnh

    [HttpPost("rules")]
    public Task<IActionResult> CreateRule(ManagerRuleUpsertRequest request, CancellationToken ct) => SaveRuleAsync(null, request, ct);

    [HttpPut("rules/{id:int}")]
    public Task<IActionResult> UpdateRule(int id, ManagerRuleUpsertRequest request, CancellationToken ct) => SaveRuleAsync(id, request, ct);

    private async Task<IActionResult> SaveRuleAsync(int? id, ManagerRuleUpsertRequest input, CancellationToken ct)
    {
        var ruleName = input.RuleName?.Trim() ?? string.Empty;
        if (ruleName.Length == 0 || ruleName.Length > 200
            || input.DryThreshold is < 0 or > 100
            || input.WetThreshold is < 0 or > 100
            || input.DryThreshold >= input.WetThreshold
            || input.PumpDurationSeconds is < 5 or > 300
            || input.CooldownSeconds is < 10 or > 600)
            return BadRequest(new { message = "Kiểm tra tên quy tắc, ngưỡng độ ẩm (ngưỡng bật phải nhỏ hơn ngưỡng dừng), thời lượng tưới 5–300 giây và nghỉ 10–600 giây." });

        var requestedIds = input.DeviceIds?.Where(deviceId => deviceId > 0).Distinct().ToList() ?? new List<int>();
        var devices = requestedIds.Count == 0
            ? new List<Device>()
            : await EligibleDevices()
                .Where(device => requestedIds.Contains(device.Id))
                .Include(device => device.IrrigationRule)
                .ToListAsync(ct);
        if (devices.Count != requestedIds.Count)
            return BadRequest(new { message = "Một hoặc nhiều thiết bị không còn hoạt động hoặc nằm ngoài phạm vi quản lý." });

        IrrigationRule? rule = null;
        if (id.HasValue)
        {
            rule = await OwnedRules().FirstOrDefaultAsync(item => item.Id == id.Value, ct);
            if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc trong phạm vi quản lý của bạn." });
            if (rule.GrowthStage != null)
                return BadRequest(new { message = "Quy tắc theo giai đoạn chỉ sửa 4 thông số ở mục \"Theo giai đoạn\"." });
        }

        var conflicting = devices.Where(device => device.IrrigationRuleId.HasValue && device.IrrigationRuleId != rule?.Id).ToList();
        if (conflicting.Any(device => device.IrrigationRule?.OwnerUserId != UserId))
            return BadRequest(new { message = "Một thiết bị đang gắn với quy tắc ngoài quyền quản lý của bạn và không thể chuyển." });
        if (conflicting.Count > 0 && !input.ConfirmReassignment)
            return Conflict(new
            {
                message = $"Thiết bị {string.Join(", ", conflicting.Select(device => device.DeviceCode))} đã có quy tắc. Xác nhận để chuyển thiết bị sang quy tắc này.",
                requiresReassignmentConfirmation = true,
                devices = conflicting.Select(device => device.DeviceCode).ToList()
            });

        var oldRuleIds = conflicting.Select(device => device.IrrigationRuleId!.Value).Distinct().ToList();
        var previousConfig = rule == null ? null : RuleConfig.From(rule);
        var isNewRule = rule == null;
        rule ??= new IrrigationRule
        {
            OwnerUserId = UserId,
            CreatedBy = UserId,
            CreatedAt = DateTime.UtcNow,
            IsEnabled = requestedIds.Count > 0
        };
        rule.RuleName = ruleName;
        rule.SensorMetric = "SoilMoisture";
        rule.Operator = "<";
        rule.ThresholdValue = input.DryThreshold;
        rule.DryThreshold = input.DryThreshold;
        rule.WetThreshold = input.WetThreshold;
        rule.PumpDurationSeconds = input.PumpDurationSeconds;
        rule.CooldownSeconds = input.CooldownSeconds;
        rule.ActuatorTypeId = ActuatorTypeId;
        rule.TargetActuatorTypeName = ActuatorName;
        rule.TargetActuator = ActuatorName;
        rule.RelayId = DefaultRelayId;
        rule.ScheduleType = string.IsNullOrWhiteSpace(input.ScheduleType) ? DefaultSchedule : input.ScheduleType.Trim()[..Math.Min(input.ScheduleType.Trim().Length, 100)];
        rule.UpdatedAt = DateTime.UtcNow;
        rule.UpdatedBy = UserId;
        if (requestedIds.Count == 0)
        {
            rule.IsEnabled = false;
            rule.IsSynced = false;
        }

        if (isNewRule) db.IrrigationRules.Add(rule);
        ApiAudit.Add(db, HttpContext, isNewRule ? "CREATE" : "UPDATE", $"{(isNewRule ? "Tạo" : "Cập nhật")} quy tắc tưới '{ruleName}' qua API.");
        await db.SaveChangesAsync(ct);

        var previouslyAssigned = await db.Devices
            .Where(device => device.IrrigationRuleId == rule.Id && !device.IsDeleted)
            .ToListAsync(ct);
        foreach (var device in previouslyAssigned.Where(device => !requestedIds.Contains(device.Id)))
        {
            if (previousConfig?.IsEnabled == true) await PublishDisableAsync(previousConfig, device, ct);
            device.IrrigationRuleId = null;
            device.UpdatedAt = DateTime.UtcNow;
            device.UpdatedBy = UserId;
        }

        foreach (var device in devices)
        {
            if (device.IrrigationRule is { IsEnabled: true } oldRule && oldRule.Id != rule.Id)
                await PublishDisableAsync(RuleConfig.From(oldRule), device, ct);
            device.IrrigationRuleId = rule.Id;
            device.UpdatedAt = DateTime.UtcNow;
            device.UpdatedBy = UserId;
        }
        await db.SaveChangesAsync(ct);

        if (oldRuleIds.Count > 0)
        {
            var oldRules = await OwnedRules().Where(item => oldRuleIds.Contains(item.Id)).ToListAsync(ct);
            foreach (var oldRule in oldRules)
            {
                if (await db.Devices.AnyAsync(device => !device.IsDeleted && device.IrrigationRuleId == oldRule.Id, ct)) continue;
                oldRule.IsEnabled = false;
                oldRule.IsSynced = false;
                oldRule.UpdatedAt = DateTime.UtcNow;
                oldRule.UpdatedBy = UserId;
            }
        }

        string message;
        var synced = false;
        if (requestedIds.Count == 0)
        {
            message = $"Đã lưu quy tắc '{ruleName}' ở trạng thái chưa gán thiết bị. Quy tắc chưa được kích hoạt.";
        }
        else if (rule.IsEnabled)
        {
            synced = await PublishRuleAsync(rule, ct);
            message = synced
                ? $"Đã {(isNewRule ? "tạo" : "cập nhật")} quy tắc '{ruleName}' và đồng bộ tới {requestedIds.Count} thiết bị."
                : $"Đã lưu quy tắc '{ruleName}', nhưng chưa đồng bộ được tới tất cả thiết bị.";
        }
        else
        {
            message = $"Đã cập nhật quy tắc '{ruleName}'. Quy tắc đang tạm dừng.";
        }
        await db.SaveChangesAsync(ct);
        return Ok(new { message, synced, ruleId = rule.Id });
    }

    [HttpPost("rules/{id:int}/toggle")]
    public async Task<IActionResult> ToggleRule(int id, CancellationToken ct)
    {
        var rule = await OwnedRules().FirstOrDefaultAsync(item => item.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc." });
        var assigned = await AssignedDeviceCountAsync(rule.Id, ct);
        if (!rule.IsEnabled && assigned == 0)
            return BadRequest(new { message = "Chưa thể kích hoạt quy tắc vì chưa gán thiết bị." });

        rule.IsEnabled = !rule.IsEnabled;
        var synced = await PublishRuleAsync(rule, ct);
        rule.UpdatedAt = DateTime.UtcNow;
        rule.UpdatedBy = UserId;
        ApiAudit.Add(db, HttpContext, "UPDATE", $"{(rule.IsEnabled ? "Kích hoạt" : "Tạm ngừng")} quy tắc tưới '{rule.RuleName}' qua API.");
        await db.SaveChangesAsync(ct);
        var action = rule.IsEnabled ? "kích hoạt" : "tạm ngừng";
        return Ok(new
        {
            message = synced
                ? $"Đã {action} quy tắc '{rule.RuleName}' và đồng bộ tới {assigned} thiết bị."
                : $"Đã {action} quy tắc '{rule.RuleName}', nhưng chưa đồng bộ được tới tất cả thiết bị.",
            synced,
            isEnabled = rule.IsEnabled
        });
    }

    [HttpPost("rules/{id:int}/sync")]
    public async Task<IActionResult> SyncRule(int id, CancellationToken ct)
    {
        var rule = await OwnedRules().FirstOrDefaultAsync(item => item.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc." });
        var assigned = await AssignedDeviceCountAsync(rule.Id, ct);
        if (assigned == 0)
            return BadRequest(new { message = "Quy tắc chưa gán thiết bị nên chưa có cấu hình để đồng bộ." });

        var synced = await PublishRuleAsync(rule, ct);
        rule.UpdatedAt = DateTime.UtcNow;
        rule.UpdatedBy = UserId;
        await db.SaveChangesAsync(ct);
        return Ok(new
        {
            message = synced
                ? $"Đã đồng bộ quy tắc '{rule.RuleName}' tới {assigned} thiết bị."
                : $"Chưa đồng bộ được quy tắc '{rule.RuleName}' tới tất cả thiết bị. Kiểm tra kết nối MQTT và trạng thái thiết bị.",
            synced
        });
    }

    [HttpDelete("rules/{id:int}")]
    public async Task<IActionResult> DeleteRule(int id, CancellationToken ct)
    {
        var rule = await OwnedRules().FirstOrDefaultAsync(item => item.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc." });

        if (rule.IsEnabled && await AssignedDeviceCountAsync(rule.Id, ct) > 0)
        {
            rule.IsEnabled = false;
            await PublishRuleAsync(rule, ct);
        }

        var assignedDevices = await db.Devices.Where(device => device.IrrigationRuleId == rule.Id && !device.IsDeleted).ToListAsync(ct);
        foreach (var device in assignedDevices)
        {
            device.IrrigationRuleId = null;
            device.UpdatedAt = DateTime.UtcNow;
            device.UpdatedBy = UserId;
        }
        rule.IsEnabled = false;
        rule.IsDeleted = true;
        rule.IsSynced = false;
        rule.UpdatedAt = DateTime.UtcNow;
        rule.UpdatedBy = UserId;
        ApiAudit.Add(db, HttpContext, "DELETE", $"Xóa quy tắc tưới '{rule.RuleName}' qua API.");
        await db.SaveChangesAsync(ct);
        return Ok(new { message = "Đã xóa quy tắc tưới tự động." });
    }

    #endregion

    #region Quy tắc của thiết bị

    /// <summary>Gắn hoặc bỏ quy tắc của một thiết bị (RuleId null là bỏ gắn).</summary>
    [HttpPut("devices/{deviceId:int}/rule")]
    public async Task<IActionResult> AssignRule(int deviceId, ManagerAssignRuleRequest request, CancellationToken ct)
    {
        var device = await ScopedDevices().FirstOrDefaultAsync(item => item.Id == deviceId, ct);
        if (device == null) return NotFound(new { message = "Không tìm thấy thiết bị." });

        var previousRuleId = device.IrrigationRuleId;
        if (previousRuleId.HasValue && previousRuleId != request.RuleId)
        {
            var previousRule = await OwnedRules().AsNoTracking().FirstOrDefaultAsync(item => item.Id == previousRuleId.Value, ct);
            if (previousRule?.IsEnabled == true) await PublishDisableAsync(RuleConfig.From(previousRule), device, ct);
        }

        IrrigationRule? rule = null;
        if (request.RuleId is > 0)
        {
            rule = await OwnedRules().FirstOrDefaultAsync(item => item.Id == request.RuleId.Value, ct);
            if (rule == null) return BadRequest(new { message = "Quy tắc được chọn không tồn tại hoặc không thuộc quyền quản lý của bạn." });
        }

        device.IrrigationRuleId = rule?.Id;
        device.UpdatedAt = DateTime.UtcNow;
        device.UpdatedBy = UserId;
        await db.SaveChangesAsync(ct);

        if (previousRuleId.HasValue && previousRuleId != device.IrrigationRuleId)
        {
            var previousRule = await OwnedRules().FirstOrDefaultAsync(item => item.Id == previousRuleId.Value, ct);
            if (previousRule != null && !await ScopedDevices().AnyAsync(item => item.IrrigationRuleId == previousRule.Id, ct))
            {
                previousRule.IsEnabled = false;
                previousRule.IsSynced = false;
                previousRule.UpdatedAt = DateTime.UtcNow;
                previousRule.UpdatedBy = UserId;
                await db.SaveChangesAsync(ct);
            }
        }

        if (rule == null) return Ok(new { message = "Đã hủy gán quy tắc cho thiết bị.", synced = false });

        var synced = false;
        if (rule.IsEnabled)
        {
            synced = await PublishRuleAsync(rule, ct);
            await db.SaveChangesAsync(ct);
        }
        return Ok(new { message = $"Đã gán quy tắc '{rule.RuleName}' cho thiết bị {device.DeviceCode}.", synced });
    }

    /// <summary>
    /// Chế độ tưới của thiết bị: "Auto" dùng quy tắc mẫu của giai đoạn hiện tại (server tự đổi khi sang giai đoạn mới),
    /// "Manual" dùng quy tắc tùy chỉnh. Kèm cập nhật loại lô và ngày trồng của lô chứa thiết bị.
    /// </summary>
    [HttpPut("devices/{deviceId:int}/mode")]
    public async Task<IActionResult> SetDeviceMode(int deviceId, ManagerDeviceModeRequest request, CancellationToken ct)
    {
        var device = await ScopedDevices()
            .Include(item => item.Parcel)
            .FirstOrDefaultAsync(item => item.Id == deviceId && item.Status == "Active", ct);
        if (device == null) return NotFound(new { message = "Không tìm thấy thiết bị đang hoạt động." });
        if (request.PlantedOn.HasValue && (request.PlantedOn.Value.Year < 2000 || request.PlantedOn.Value.Date > VietnamNow.Date))
            return BadRequest(new { message = "Ngày trồng không hợp lệ." });

        if (device.Parcel != null)
        {
            device.Parcel.ParcelType = request.ParcelType == GinsengParcelTypes.Nursery ? GinsengParcelTypes.Nursery : GinsengParcelTypes.Main;
            device.Parcel.PlantedOn = request.PlantedOn?.Date;
            device.Parcel.UpdatedAt = DateTime.UtcNow;
            device.Parcel.UpdatedBy = UserId;
        }

        IrrigationRule? target;
        if (request.Mode == ParcelIrrigationModes.Auto)
        {
            var hasRootDisease = device.ParcelId != null && (await db.ParcelDiseaseRecords.AsNoTracking()
                    .Where(record => record.ParcelId == device.ParcelId && !record.IsDeleted && record.Status == DiseaseRecordStatuses.Treating)
                    .Select(record => record.DiseaseCode).ToListAsync(ct))
                .Any(GinsengDiseases.IsRootDisease);
            var stage = GinsengGrowthStages.Resolve(device.Parcel?.ParcelType ?? GinsengParcelTypes.Main, device.Parcel?.PlantedOn, hasRootDisease, VietnamNow);
            target = await OwnedRules().Where(rule => rule.GrowthStage == stage).OrderBy(rule => rule.Id).FirstOrDefaultAsync(ct);
            if (target == null)
                return BadRequest(new { message = "Hãy tạo bộ quy tắc mẫu trước khi chọn tưới tự động theo giai đoạn." });
        }
        else
        {
            target = request.RuleId is > 0
                ? await OwnedRules().FirstOrDefaultAsync(rule => rule.Id == request.RuleId.Value && rule.GrowthStage == null, ct)
                : null;
            if (request.RuleId is > 0 && target == null)
                return BadRequest(new { message = "Quy tắc được chọn không thuộc quyền quản lý của bạn." });
            if (target == null)
            {
                var usesStageRule = device.IrrigationRuleId.HasValue && await db.IrrigationRules
                    .AnyAsync(rule => rule.Id == device.IrrigationRuleId.Value && rule.GrowthStage != null, ct);
                if (usesStageRule || !device.IrrigationRuleId.HasValue)
                    return BadRequest(new { message = $"Hãy chọn một quy tắc tùy chỉnh để chuyển thiết bị {device.DeviceCode} sang thủ công." });
                await db.SaveChangesAsync(ct);
                return Ok(new { message = $"Đã lưu thông tin lô của thiết bị {device.DeviceCode}; quy tắc giữ nguyên.", synced = false });
            }
        }

        device.IrrigationRuleId = target.Id;
        device.UpdatedAt = DateTime.UtcNow;
        device.UpdatedBy = UserId;
        if (!target.IsEnabled) target.IsEnabled = true;
        await db.SaveChangesAsync(ct);

        var synced = await PublishRuleAsync(target, ct);
        await db.SaveChangesAsync(ct);
        return Ok(new
        {
            message = request.Mode == ParcelIrrigationModes.Auto
                ? $"Thiết bị {device.DeviceCode} tưới tự động theo giai đoạn, đang dùng '{target.RuleName}'."
                : $"Thiết bị {device.DeviceCode} dùng quy tắc '{target.RuleName}' (thủ công).",
            synced
        });
    }

    #endregion

    #region Quy tắc theo giai đoạn và điều kiện tự dừng tưới

    /// <summary>Tạo các quy tắc mẫu theo giai đoạn còn thiếu và bật ba điều kiện tự dừng tưới mặc định.</summary>
    [HttpPost("templates")]
    public async Task<IActionResult> SetupTemplates(CancellationToken ct)
    {
        var existing = await OwnedRules()
            .Where(rule => rule.GrowthStage != null)
            .Select(rule => rule.GrowthStage!)
            .ToListAsync(ct);
        var created = 0;
        foreach (var stage in GinsengGrowthStages.All.Where(stage => !existing.Contains(stage.Code)))
        {
            db.IrrigationRules.Add(new IrrigationRule
            {
                OwnerUserId = UserId,
                RuleName = $"Sâm NL · {stage.Name}",
                GrowthStage = stage.Code,
                SensorMetric = "SoilMoisture",
                Operator = "<",
                ThresholdValue = stage.DryThreshold,
                DryThreshold = stage.DryThreshold,
                WetThreshold = stage.WetThreshold,
                PumpDurationSeconds = stage.PumpDurationSeconds,
                CooldownSeconds = stage.CooldownSeconds,
                ActuatorTypeId = ActuatorTypeId,
                TargetActuatorTypeName = ActuatorName,
                TargetActuator = ActuatorName,
                RelayId = DefaultRelayId,
                ScheduleType = $"Theo giai đoạn: {stage.MonthsLabel}",
                IsEnabled = true,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = UserId
            });
            created++;
        }

        var guardTypes = await db.IrrigationGuardSettings
            .Where(setting => setting.OwnerUserId == UserId)
            .Select(setting => setting.GuardType)
            .ToListAsync(ct);
        foreach (var type in IrrigationGuardTypes.All.Where(type => !guardTypes.Contains(type)))
            db.IrrigationGuardSettings.Add(DefaultGuard(UserId, type, enabled: true));

        await db.SaveChangesAsync(ct);
        return Ok(new
        {
            message = created > 0
                ? $"Đã tạo {created} quy tắc mẫu theo giai đoạn sinh trưởng sâm Ngọc Linh. Chọn thiết bị và bật \"Tự động theo giai đoạn\" để áp dụng."
                : "Bộ quy tắc mẫu đã đủ.",
            created
        });
    }

    /// <summary>Sửa 4 thông số của một quy tắc theo giai đoạn và gửi lại xuống thiết bị đang dùng.</summary>
    [HttpPut("stage-rules/{id:int}")]
    public async Task<IActionResult> UpdateStageRule(int id, ManagerStageRuleRequest request, CancellationToken ct)
    {
        if (request.DryThreshold is < 20 or > 80 || request.WetThreshold is < 30 or > 95 || request.DryThreshold >= request.WetThreshold
            || request.PumpDurationSeconds is < 5 or > 300 || request.CooldownSeconds is < 10 or > 600)
            return BadRequest(new { message = "Ngưỡng bật 20–80%, ngưỡng dừng 30–95% và lớn hơn ngưỡng bật; tưới mỗi lần 5–300 giây; nghỉ ngấm 10–600 giây." });

        var rule = await OwnedRules().FirstOrDefaultAsync(item => item.Id == id && item.GrowthStage != null, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc theo giai đoạn." });
        rule.DryThreshold = request.DryThreshold;
        rule.ThresholdValue = request.DryThreshold;
        rule.WetThreshold = request.WetThreshold;
        rule.PumpDurationSeconds = request.PumpDurationSeconds;
        rule.CooldownSeconds = request.CooldownSeconds;
        rule.UpdatedAt = DateTime.UtcNow;
        rule.UpdatedBy = UserId;
        await db.SaveChangesAsync(ct);

        var assigned = await AssignedDeviceCountAsync(rule.Id, ct);
        var synced = false;
        if (assigned > 0)
        {
            synced = await PublishRuleAsync(rule, ct);
            await db.SaveChangesAsync(ct);
        }
        return Ok(new
        {
            message = assigned > 0
                ? $"Đã cập nhật quy tắc '{rule.RuleName}' và gửi tới {assigned} thiết bị đang dùng."
                : $"Đã cập nhật quy tắc '{rule.RuleName}'. Quy tắc sẽ được gửi khi lô sang giai đoạn này.",
            synced
        });
    }

    [HttpPut("guards")]
    public async Task<IActionResult> SaveGuards(ManagerGuardSettingsRequest input, CancellationToken ct)
    {
        if (input.RootRotHumidity is < 50 or > 100 || input.RootRotRelease is < 40 or > 100 || input.RootRotRelease >= input.RootRotHumidity
            || input.RootRotMinutes is < 5 or > 720 || input.RootRotSoil is < 30 or > 100
            || input.LeafStartHour is < 0 or > 23 || input.LeafEndHour is < 0 or > 23
            || input.LeafHumidity is < 50 or > 100 || input.LeafRelease is < 40 or > 100 || input.LeafRelease >= input.LeafHumidity
            || input.FrostTemperature is < -10 or > 20 || input.FrostRelease is < -10 or > 25 || input.FrostRelease <= input.FrostTemperature)
            return BadRequest(new { message = "Kiểm tra lại ngưỡng: giá trị mở lại phải an toàn hơn giá trị dừng (ẩm thấp hơn, nhiệt độ cao hơn)." });

        var settings = await db.IrrigationGuardSettings.Where(setting => setting.OwnerUserId == UserId).ToListAsync(ct);
        IrrigationGuardSetting Get(string type)
        {
            var setting = settings.FirstOrDefault(item => item.GuardType == type);
            if (setting != null) return setting;
            setting = DefaultGuard(UserId, type, enabled: false);
            db.IrrigationGuardSettings.Add(setting);
            settings.Add(setting);
            return setting;
        }

        var rootRot = Get(IrrigationGuardTypes.RootRot);
        rootRot.IsEnabled = input.RootRotEnabled;
        rootRot.TriggerValue = input.RootRotHumidity;
        rootRot.SustainMinutes = input.RootRotMinutes;
        rootRot.SecondaryValue = input.RootRotSoil;
        rootRot.ReleaseValue = input.RootRotRelease;
        rootRot.UpdatedAt = DateTime.UtcNow;

        var leaf = Get(IrrigationGuardTypes.LeafDisease);
        leaf.IsEnabled = input.LeafEnabled;
        leaf.StartHour = input.LeafStartHour;
        leaf.EndHour = input.LeafEndHour;
        leaf.TriggerValue = input.LeafHumidity;
        leaf.ReleaseValue = input.LeafRelease;
        leaf.UpdatedAt = DateTime.UtcNow;

        var frost = Get(IrrigationGuardTypes.Frost);
        frost.IsEnabled = input.FrostEnabled;
        frost.TriggerValue = input.FrostTemperature;
        frost.ReleaseValue = input.FrostRelease;
        frost.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        await RunPolicySafelyAsync(null, ct);
        return Ok(new { message = "Đã lưu điều kiện tự dừng tưới. Hệ thống áp dụng ngay với số đo mới nhất." });
    }

    #endregion

    #region Bệnh hại

    [HttpGet("parcels/{parcelId:int}/diseases")]
    public async Task<ActionResult<IReadOnlyList<ManagerDiseaseRecord>>> Diseases(int parcelId, CancellationToken ct)
    {
        if (!await ScopedParcels().AnyAsync(parcel => parcel.Id == parcelId, ct)) return NotFound(new { message = "Không tìm thấy lô." });
        var rows = await db.ParcelDiseaseRecords.AsNoTracking()
            .Where(record => record.ParcelId == parcelId && !record.IsDeleted)
            .OrderBy(record => record.Status == DiseaseRecordStatuses.Treating ? 0 : 1)
            .ThenByDescending(record => record.DetectedOn)
            .ToListAsync(ct);
        return Ok(rows.Select(record => new ManagerDiseaseRecord(record.Id, record.ParcelId, record.DiseaseCode,
            GinsengDiseases.Label(record.DiseaseCode), GinsengDiseases.IsRootDisease(record.DiseaseCode), record.DetectedOn,
            record.AffectedPlants, record.Severity, DiseaseSeverities.Label(record.Severity), record.Measures, record.Status,
            record.ResolvedAt is DateTime resolved ? AsUtc(resolved) : null, record.ResolutionNote)).ToList());
    }

    [HttpPost("parcels/{parcelId:int}/diseases")]
    public async Task<IActionResult> AddDisease(int parcelId, ManagerDiseaseRequest request, CancellationToken ct)
    {
        if (!await ScopedParcels().AnyAsync(parcel => parcel.Id == parcelId, ct)) return NotFound(new { message = "Không tìm thấy lô." });
        var disease = GinsengDiseases.Find(request.DiseaseCode);
        if (disease == null || request.DetectedOn.Year < 2000 || request.DetectedOn.Date > VietnamNow.Date
            || request.AffectedPlants is < 0 or > 1_000_000 || DiseaseSeverities.All.All(item => item.Code != request.Severity)
            || (request.Measures?.Length ?? 0) > 1000)
            return BadRequest(new { message = "Kiểm tra lại bệnh, ngày phát hiện, số cây và mức độ." });

        db.ParcelDiseaseRecords.Add(new ParcelDiseaseRecord
        {
            ParcelId = parcelId,
            DiseaseCode = disease.Code,
            DetectedOn = request.DetectedOn.Date,
            AffectedPlants = request.AffectedPlants,
            Severity = request.Severity,
            Measures = string.IsNullOrWhiteSpace(request.Measures) ? null : request.Measures.Trim(),
            Status = DiseaseRecordStatuses.Treating,
            RecordedByUserId = UserId,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        if (!disease.AffectsRoot)
            return Ok(new { message = $"Đã ghi nhận {disease.Name}. Quy tắc tưới giữ nguyên; điều kiện phòng bệnh lá vẫn hạn chế làm ướt lá." });
        await RunPolicySafelyAsync(parcelId, ct);
        return Ok(new { message = $"Đã ghi nhận {disease.Name}. Thiết bị tưới tự động trong lô chuyển sang quy tắc \"Lô có bệnh\" cho đến khi đánh dấu đã xử lý; thiết bị dùng quy tắc tùy chỉnh giữ nguyên." });
    }

    [HttpPost("parcels/{parcelId:int}/diseases/{id:long}/resolve")]
    public async Task<IActionResult> ResolveDisease(int parcelId, long id, ManagerResolveDiseaseRequest? request, CancellationToken ct)
    {
        if (!await ScopedParcels().AnyAsync(parcel => parcel.Id == parcelId, ct)) return NotFound(new { message = "Không tìm thấy lô." });
        var record = await db.ParcelDiseaseRecords.FirstOrDefaultAsync(item => item.Id == id && item.ParcelId == parcelId && !item.IsDeleted, ct);
        if (record == null) return NotFound(new { message = "Không tìm thấy bản ghi bệnh." });
        if (record.Status != DiseaseRecordStatuses.Resolved)
        {
            var note = request?.Note?.Trim();
            record.Status = DiseaseRecordStatuses.Resolved;
            record.ResolvedAt = DateTime.UtcNow;
            record.ResolvedByUserId = UserId;
            record.ResolutionNote = string.IsNullOrWhiteSpace(note) ? null : note[..Math.Min(note.Length, 500)];
            await db.SaveChangesAsync(ct);
            await RunPolicySafelyAsync(parcelId, ct);
        }
        return Ok(new { message = $"Đã đánh dấu đã xử lý {GinsengDiseases.Label(record.DiseaseCode)}." });
    }

    #endregion

    #region Hỗ trợ

    private IQueryable<int> ScopedGardenIds() => db.ManagedGardens(UserId).Select(garden => garden.Id);

    private IQueryable<Device> ScopedDevices()
    {
        var gardenIds = ScopedGardenIds();
        return db.Devices.Where(device => !device.IsDeleted && gardenIds.Contains(device.GardenId));
    }

    private IQueryable<Device> EligibleDevices() => ScopedDevices()
        .Where(device => device.Status == "Active" && (device.DeviceType == null || device.DeviceType != "Actuator"));

    private IQueryable<Parcel> ScopedParcels()
    {
        var gardenIds = ScopedGardenIds();
        return db.Parcels.Where(parcel => !parcel.IsDeleted && gardenIds.Contains(parcel.GardenId));
    }

    private IQueryable<IrrigationRule> OwnedRules()
    {
        var userId = UserId;
        return db.IrrigationRules.Where(rule => !rule.IsDeleted && rule.OwnerUserId == userId);
    }

    private Task<int> AssignedDeviceCountAsync(int ruleId, CancellationToken ct) =>
        db.Devices.CountAsync(device => !device.IsDeleted && device.IrrigationRuleId == ruleId, ct);

    /// <summary>Gửi cấu hình của quy tắc tới mọi thiết bị đang hoạt động đang gắn quy tắc. Trả về true khi gửi được hết.</summary>
    private async Task<bool> PublishRuleAsync(IrrigationRule rule, CancellationToken ct)
    {
        var devices = await EligibleDevices().AsNoTracking()
            .Where(device => device.IrrigationRuleId == rule.Id)
            .ToListAsync(ct);
        if (devices.Count == 0)
        {
            rule.IsSynced = false;
            logger.LogWarning("Không có thiết bị đang hoạt động trong phạm vi quản lý cho quy tắc {RuleId}", rule.Id);
            return false;
        }

        // Thiết bị đang tạm dừng tưới để phòng bệnh giữ is_auto=false cho đến khi hết nguy cơ.
        var deviceIds = devices.Select(device => device.Id).ToList();
        var heldDeviceIds = await db.IrrigationHolds.AsNoTracking()
            .Where(hold => hold.EndedAt == null && deviceIds.Contains(hold.DeviceId))
            .Select(hold => hold.DeviceId)
            .ToListAsync(ct);

        var config = RuleConfig.From(rule);
        var allPublished = true;
        foreach (var device in devices)
        {
            try
            {
                await mqtt.PublishDeviceConfigAsync(device.GardenId, device.DeviceCode,
                    config.Payload(device, rule.IsEnabled && !heldDeviceIds.Contains(device.Id)), ct);
            }
            catch (Exception exception)
            {
                allPublished = false;
                logger.LogError(exception, "Lỗi khi gửi cấu hình quy tắc {RuleId} xuống thiết bị {DeviceCode}", rule.Id, device.DeviceCode);
            }
        }

        rule.IsSynced = allPublished;
        if (allPublished) rule.LastSyncedAt = DateTime.UtcNow;
        return allPublished;
    }

    private async Task PublishDisableAsync(RuleConfig config, Device device, CancellationToken ct)
    {
        try
        {
            await mqtt.PublishDeviceConfigAsync(device.GardenId, device.DeviceCode, config.Payload(device, false), ct);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Không gửi được lệnh tắt quy tắc {RuleId} tới thiết bị {DeviceCode}", config.Id, device.DeviceCode);
        }
    }

    private async Task RunPolicySafelyAsync(int? parcelId, CancellationToken ct)
    {
        try
        {
            await ginseng.RunAsync(DateTime.UtcNow, parcelId, ct);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Không chạy được chính sách tưới sâm cho lô {ParcelId}", parcelId);
        }
    }

    /// <summary>Ba điều kiện tự dừng tưới; loại chưa lưu dùng giá trị mặc định (đang tắt).</summary>
    private async Task<List<IrrigationGuardSetting>> LoadGuardsAsync(CancellationToken ct)
    {
        var userId = UserId;
        var saved = await db.IrrigationGuardSettings.AsNoTracking()
            .Where(setting => setting.OwnerUserId == userId)
            .ToListAsync(ct);
        return IrrigationGuardTypes.All
            .Select(type => saved.FirstOrDefault(setting => setting.GuardType == type) ?? DefaultGuard(userId, type, enabled: false))
            .ToList();
    }

    // Giá trị mặc định giống GinsengGuardDefaults của WebAdmin.
    private static IrrigationGuardSetting DefaultGuard(string ownerUserId, string type, bool enabled) => type switch
    {
        IrrigationGuardTypes.RootRot => new IrrigationGuardSetting
        {
            OwnerUserId = ownerUserId, GuardType = type, IsEnabled = enabled,
            TriggerValue = 95, SecondaryValue = 80, ReleaseValue = 90, SustainMinutes = 120
        },
        IrrigationGuardTypes.LeafDisease => new IrrigationGuardSetting
        {
            OwnerUserId = ownerUserId, GuardType = type, IsEnabled = enabled,
            TriggerValue = 90, ReleaseValue = 85, StartHour = 18, EndHour = 6
        },
        _ => new IrrigationGuardSetting
        {
            OwnerUserId = ownerUserId, GuardType = IrrigationGuardTypes.Frost, IsEnabled = enabled,
            TriggerValue = 8, ReleaseValue = 10
        }
    };

    private static string ReleaseText(IrrigationGuardSetting? setting) => setting?.GuardType switch
    {
        IrrigationGuardTypes.RootRot => $"mở lại khi không khí < {setting.ReleaseValue:0}%" + (setting.SecondaryValue.HasValue ? $" và đất < {setting.SecondaryValue.Value:0}%" : ""),
        IrrigationGuardTypes.LeafDisease => $"mở lại sau {setting.EndHour:00}h và không khí < {setting.ReleaseValue:0}%",
        IrrigationGuardTypes.Frost => $"mở lại khi ≥ {setting.ReleaseValue:0.#}°C",
        _ => "mở lại khi hết nguy cơ"
    };

    private static ManagerGuardSetting ToGuardResponse(IrrigationGuardSetting setting) => new(
        setting.GuardType, IrrigationGuardTypes.Label(setting.GuardType), setting.IsEnabled, setting.TriggerValue,
        setting.SecondaryValue, setting.ReleaseValue, setting.SustainMinutes, setting.StartHour, setting.EndHour,
        ReleaseText(setting), IrrigationGuardTypes.Action(setting.GuardType));

    private static ManagerIrrigationRule ToRuleResponse(IrrigationRule rule)
    {
        var devices = rule.Devices.Where(device => !device.IsDeleted)
            .OrderBy(device => device.DeviceCode)
            .Select(device => new ManagerRuleDevice(device.Id, device.DeviceCode, device.GardenId, device.Garden?.Name ?? "Vườn chưa xác định",
                device.ParcelId, device.Parcel?.Name))
            .ToList();
        var stage = GinsengGrowthStages.Find(rule.GrowthStage);
        return new ManagerIrrigationRule(rule.Id, rule.RuleName, rule.GrowthStage, stage?.Name, stage?.MonthsLabel,
            rule.DryThreshold, rule.WetThreshold, rule.PumpDurationSeconds, rule.CooldownSeconds, rule.ScheduleType,
            rule.IsEnabled, rule.IsSynced, rule.LastSyncedAt is DateTime synced ? AsUtc(synced) : null,
            rule.LastTriggered is DateTime triggered ? AsUtc(triggered) : null, devices);
    }

    private static DateTime AsUtc(DateTime value) => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>Bốn thông số gửi xuống ESP32 (giống gói cấu hình của WebAdmin).</summary>
    private sealed record RuleConfig(int Id, double DryThreshold, double WetThreshold, int PumpDurationSeconds, int CooldownSeconds, bool IsEnabled)
    {
        public static RuleConfig From(IrrigationRule rule) =>
            new(rule.Id, rule.DryThreshold, rule.WetThreshold, rule.PumpDurationSeconds, rule.CooldownSeconds, rule.IsEnabled);

        public object Payload(Device device, bool isAuto) =>
            DeviceConfigPayloads.ForRule(
                Id,
                device.DeviceCode,
                DryThreshold,
                WetThreshold,
                PumpDurationSeconds,
                CooldownSeconds,
                isAuto,
                device.LightThresholdLow,
                device.LightThresholdHigh,
                device.IsAutoLightEnabled);
    }

    #endregion
}

#region Hợp đồng dữ liệu

public sealed record ManagerIrrigationOverview(
    DateTime GeneratedAtUtc,
    string CurrentStage,
    string CurrentStageName,
    string SeasonLabel,
    bool HasTemplates,
    bool CanStartManual,
    int MaxManualDurationSeconds,
    IReadOnlyList<ManagerGrowthStage> Stages,
    IReadOnlyList<ManagerIrrigationRule> Rules,
    IReadOnlyList<ManagerIrrigationDevice> Devices,
    IReadOnlyList<ManagerGuardSetting> Guards,
    IReadOnlyList<ManagerIrrigationHold> Holds,
    IReadOnlyList<ManagerOption> Diseases,
    IReadOnlyList<ManagerOption> Severities);

public sealed record ManagerGrowthStage(string Code, string Name, string MonthsLabel, double DryThreshold, double WetThreshold,
    int PumpDurationSeconds, int CooldownSeconds, string Note);

public sealed record ManagerIrrigationRule(int Id, string RuleName, string? GrowthStage, string? GrowthStageName, string? StageMonths,
    double DryThreshold, double WetThreshold, int PumpDurationSeconds, int CooldownSeconds, string ScheduleType,
    bool IsEnabled, bool IsSynced, DateTime? LastSyncedAt, DateTime? LastTriggered, IReadOnlyList<ManagerRuleDevice> Devices);

public sealed record ManagerRuleDevice(int DeviceId, string DeviceCode, int GardenId, string GardenName, int? ParcelId, string? ParcelName);

public sealed record ManagerIrrigationDevice(int DeviceId, string DeviceCode, string? DeviceType, string Status, int GardenId, string GardenName,
    int? ParcelId, string? ParcelName, string ParcelType, DateTime? PlantedOn, int? RuleId, string? RuleName, bool RuleEnabled, bool IsAuto,
    string Stage, string StageName, bool CanUseRule, bool CanIrrigate, string SwitchMode, string PumpStatus, string LightStatus, double LightThresholdLow,
    double LightThresholdHigh, bool IsAutoLightEnabled, IReadOnlyList<string> Diseases, IReadOnlyList<ManagerIrrigationHold> Holds);

public sealed record ManagerIrrigationHold(long Id, int DeviceId, string DeviceCode, int GardenId, string GardenName, int? ParcelId, string? ParcelName,
    string GuardType, string GuardLabel, string Reason, DateTime StartedAtUtc, string ReleaseText, string SuggestedAction);

public sealed record ManagerGuardSetting(string GuardType, string Label, bool IsEnabled, double TriggerValue, double? SecondaryValue,
    double ReleaseValue, int SustainMinutes, int? StartHour, int? EndHour, string ReleaseText, string SuggestedAction);

public sealed record ManagerOption(string Code, string Name, bool Flag);

public sealed record ManagerIrrigationCommand(string CommandId, string DeviceId, int GardenId, string GardenName, string Action, int DurationSec,
    string Status, string CommandSource, DateTime SentAtUtc, DateTime? ExecutedAtUtc, string? FailureReason);

public sealed record ManagerDiseaseRecord(long Id, int ParcelId, string DiseaseCode, string DiseaseName, bool AffectsRoot, DateTime DetectedOn,
    int? AffectedPlants, string Severity, string SeverityName, string? Measures, string Status, DateTime? ResolvedAtUtc, string? ResolutionNote);

public sealed class ManagerManualIrrigationRequest
{
    public int GardenId { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public int RelayId { get; set; } = 1;
    public string Action { get; set; } = "ON";
    public int DurationSec { get; set; } = 60;
    public bool ConfirmHold { get; set; }
}

public sealed class ManagerRuleUpsertRequest
{
    public string? RuleName { get; set; }
    public double DryThreshold { get; set; } = 50;
    public double WetThreshold { get; set; } = 75;
    public int PumpDurationSeconds { get; set; } = 15;
    public int CooldownSeconds { get; set; } = 60;
    public string? ScheduleType { get; set; }
    public List<int>? DeviceIds { get; set; }
    public bool ConfirmReassignment { get; set; }
}

public sealed class ManagerAssignRuleRequest
{
    public int? RuleId { get; set; }
}

public sealed class ManagerDeviceModeRequest
{
    /// <summary>Auto hoặc Manual.</summary>
    public string Mode { get; set; } = ParcelIrrigationModes.Manual;
    public int? RuleId { get; set; }
    /// <summary>Main hoặc Nursery.</summary>
    public string? ParcelType { get; set; }
    public DateTime? PlantedOn { get; set; }
}

public sealed class ManagerStageRuleRequest
{
    public double DryThreshold { get; set; }
    public double WetThreshold { get; set; }
    public int PumpDurationSeconds { get; set; }
    public int CooldownSeconds { get; set; }
}

public sealed class ManagerGuardSettingsRequest
{
    public bool RootRotEnabled { get; set; }
    public double RootRotHumidity { get; set; } = 95;
    public int RootRotMinutes { get; set; } = 120;
    public double RootRotSoil { get; set; } = 80;
    public double RootRotRelease { get; set; } = 90;
    public bool LeafEnabled { get; set; }
    public int LeafStartHour { get; set; } = 18;
    public int LeafEndHour { get; set; } = 6;
    public double LeafHumidity { get; set; } = 90;
    public double LeafRelease { get; set; } = 85;
    public bool FrostEnabled { get; set; }
    public double FrostTemperature { get; set; } = 8;
    public double FrostRelease { get; set; } = 10;
}

public sealed class ManagerDiseaseRequest
{
    public string DiseaseCode { get; set; } = string.Empty;
    public DateTime DetectedOn { get; set; }
    public int? AffectedPlants { get; set; }
    public string Severity { get; set; } = "Medium";
    public string? Measures { get; set; }
}

public sealed class ManagerResolveDiseaseRequest
{
    public string? Note { get; set; }
}

#endregion

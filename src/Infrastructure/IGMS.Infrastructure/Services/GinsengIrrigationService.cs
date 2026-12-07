using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Domain.Ginseng;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

/// <summary>Xem <see cref="IGinsengIrrigationService"/>.</summary>
public sealed class GinsengIrrigationService : IGinsengIrrigationService
{
    /// <summary>Số đo cũ hơn khoảng này không được dùng để khóa hay mở tưới.</summary>
    private static readonly TimeSpan FreshReading = TimeSpan.FromMinutes(30);
    private const string SystemActor = "ginseng-policy";

    private readonly IGMSDbContext _db;
    private readonly IMqttService _mqtt;
    private readonly ILogger<GinsengIrrigationService> _logger;

    public GinsengIrrigationService(IGMSDbContext db, IMqttService mqtt, ILogger<GinsengIrrigationService> logger)
        => (_db, _mqtt, _logger) = (db, mqtt, logger);

    public async Task<GinsengIrrigationRunResult> RunAsync(DateTime utcNow, int? parcelId = null, CancellationToken cancellationToken = default)
    {
        var result = new GinsengIrrigationRunResult();
        var localNow = utcNow.AddHours(7);
        var changedDeviceIds = await ApplyGrowthStagesAsync(utcNow, localNow, parcelId, result, cancellationToken);
        var guardChangedDeviceIds = await EvaluateGuardsAsync(utcNow, localNow, parcelId, result, cancellationToken);
        changedDeviceIds.UnionWith(guardChangedDeviceIds);
        if (changedDeviceIds.Count > 0)
            await PublishDevicesAsync(changedDeviceIds, cancellationToken);
        return result;
    }

    public async Task<int> LockParcelForDiseaseAsync(int parcelId, string reason, CancellationToken cancellationToken = default)
    {
        var utcNow = DateTime.UtcNow;
        var devices = await _db.Devices.AsNoTracking()
            .Where(device => device.ParcelId == parcelId && !device.IsDeleted && device.Status == "Active"
                && !device.DeviceCode.StartsWith(DemoDevice.CodePrefix)
                && (device.DeviceType == null || device.DeviceType != "Actuator")
                && device.IrrigationRuleId != null && !device.IrrigationRule!.IsDeleted && device.IrrigationRule.IsEnabled)
            .Select(device => new { device.Id, device.GardenId })
            .ToListAsync(cancellationToken);
        if (devices.Count == 0) return 0;

        var deviceIds = devices.Select(device => device.Id).ToList();
        var alreadyLockedIds = await _db.IrrigationHolds.AsNoTracking()
            .Where(hold => hold.EndedAt == null && hold.GuardType == IrrigationGuardTypes.DiseaseLock && deviceIds.Contains(hold.DeviceId))
            .Select(hold => hold.DeviceId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var toLock = devices.Where(device => !alreadyLockedIds.Contains(device.Id)).ToList();
        if (toLock.Count == 0) return 0;

        var truncatedReason = reason.Length > 500 ? reason[..500] : reason;
        foreach (var device in toLock)
        {
            _db.IrrigationHolds.Add(new IrrigationHold
            {
                DeviceId = device.Id,
                GardenId = device.GardenId,
                ParcelId = parcelId,
                GuardType = IrrigationGuardTypes.DiseaseLock,
                Reason = truncatedReason,
                StartedAt = utcNow
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        await PublishDevicesAsync(toLock.Select(device => device.Id).ToList(), cancellationToken);
        return toLock.Count;
    }

    public async Task<int> ReleaseDiseaseLockAsync(int parcelId, string endReason, CancellationToken cancellationToken = default)
    {
        var utcNow = DateTime.UtcNow;
        var openLocks = await _db.IrrigationHolds
            .Where(hold => hold.ParcelId == parcelId && hold.EndedAt == null && hold.GuardType == IrrigationGuardTypes.DiseaseLock)
            .ToListAsync(cancellationToken);
        if (openLocks.Count == 0) return 0;

        foreach (var hold in openLocks)
        {
            hold.EndedAt = utcNow;
            hold.EndReason = endReason.Length > 500 ? endReason[..500] : endReason;
        }

        await _db.SaveChangesAsync(cancellationToken);
        await PublishDevicesAsync(openLocks.Select(hold => hold.DeviceId).Distinct().ToList(), cancellationToken);
        return openLocks.Count;
    }

    /// <summary>
    /// Thiết bị đang dùng quy tắc mẫu "Sâm NL" (tự động theo giai đoạn) được chuyển sang quy tắc mẫu
    /// của giai đoạn hiện tại, tính từ lô chứa thiết bị. Thiết bị dùng quy tắc tùy chỉnh (thủ công) không bị đụng tới.
    /// Trả về các thiết bị đã đổi quy tắc.
    /// </summary>
    private async Task<HashSet<int>> ApplyGrowthStagesAsync(DateTime utcNow, DateTime localNow, int? parcelId,
        GinsengIrrigationRunResult result, CancellationToken cancellationToken)
    {
        var changed = new HashSet<int>();
        var devices = await _db.Devices
            .Include(device => device.Parcel)
            .Include(device => device.IrrigationRule)
            .Where(device => !device.IsDeleted && device.Status == "Active"
                && !device.DeviceCode.StartsWith(DemoDevice.CodePrefix)
                && (device.DeviceType == null || device.DeviceType != "Actuator")
                && device.IrrigationRule != null && !device.IrrigationRule.IsDeleted && device.IrrigationRule.GrowthStage != null
                && (parcelId == null || device.ParcelId == parcelId))
            .ToListAsync(cancellationToken);
        if (devices.Count == 0) return changed;

        var parcelIds = devices.Where(device => device.ParcelId != null).Select(device => device.ParcelId!.Value).Distinct().ToList();
        var treating = await _db.ParcelDiseaseRecords.AsNoTracking()
            .Where(record => !record.IsDeleted && record.Status == DiseaseRecordStatuses.Treating && parcelIds.Contains(record.ParcelId))
            .Select(record => new { record.ParcelId, record.DiseaseCode })
            .ToListAsync(cancellationToken);
        var rootDiseaseParcels = treating.Where(record => GinsengDiseases.IsRootDisease(record.DiseaseCode))
            .Select(record => record.ParcelId).ToHashSet();

        var owners = devices.Select(device => device.IrrigationRule!.OwnerUserId).Distinct().ToList();
        var stageRules = await _db.IrrigationRules
            .Where(rule => !rule.IsDeleted && rule.GrowthStage != null && owners.Contains(rule.OwnerUserId))
            .ToListAsync(cancellationToken);

        foreach (var device in devices)
        {
            var parcel = device.Parcel != null && !device.Parcel.IsDeleted ? device.Parcel : null;
            var stage = GinsengGrowthStages.Resolve(parcel?.ParcelType ?? GinsengParcelTypes.Main, parcel?.PlantedOn,
                parcel != null && rootDiseaseParcels.Contains(parcel.Id), localNow);
            var owner = device.IrrigationRule!.OwnerUserId;
            var rule = stageRules
                .Where(item => item.OwnerUserId == owner && item.GrowthStage == stage)
                .OrderBy(item => item.Id)
                .FirstOrDefault();
            if (rule == null)
            {
                result.MissingStageRules.Add($"{device.DeviceCode}: {GinsengGrowthStages.Label(stage)}");
                continue;
            }

            if (device.IrrigationRuleId != rule.Id)
            {
                device.IrrigationRuleId = rule.Id;
                device.UpdatedAt = utcNow;
                device.UpdatedBy = SystemActor;
                changed.Add(device.Id);
                result.DevicesReassigned++;
                _logger.LogInformation("Thiết bị {Device} sang giai đoạn {Stage}: dùng quy tắc {Rule}", device.DeviceCode, stage, rule.Id);
            }

            // Quy tắc mẫu luôn bật khi đang được thiết bị dùng; muốn dừng thì gắn quy tắc tùy chỉnh hoặc gỡ quy tắc.
            if (!rule.IsEnabled)
            {
                rule.IsEnabled = true;
                rule.UpdatedAt = utcNow;
                rule.UpdatedBy = SystemActor;
                changed.Add(device.Id);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        return changed;
    }

    /// <summary>Khóa hoặc mở tưới tự động theo ba điều kiện phòng bệnh. Trả về các thiết bị đổi trạng thái khóa.</summary>
    private async Task<HashSet<int>> EvaluateGuardsAsync(DateTime utcNow, DateTime localNow, int? parcelId,
        GinsengIrrigationRunResult result, CancellationToken cancellationToken)
    {
        var changed = new HashSet<int>();
        var devices = await _db.Devices.AsNoTracking()
            .Where(device => !device.IsDeleted && device.Status == "Active"
                && !device.DeviceCode.StartsWith(DemoDevice.CodePrefix)
                && (device.DeviceType == null || device.DeviceType != "Actuator")
                && device.IrrigationRuleId != null && !device.IrrigationRule!.IsDeleted
                && (parcelId == null || device.ParcelId == parcelId))
            .Select(device => new
            {
                device.Id,
                device.DeviceCode,
                device.GardenId,
                device.ParcelId,
                Owner = device.IrrigationRule!.OwnerUserId,
                RuleEnabled = device.IrrigationRule.IsEnabled
            })
            .ToListAsync(cancellationToken);
        var deviceIds = devices.Select(device => device.Id).ToList();

        var openHolds = await _db.IrrigationHolds
            .Where(hold => hold.EndedAt == null && (parcelId == null || deviceIds.Contains(hold.DeviceId)))
            .ToListAsync(cancellationToken);
        // Khóa của thiết bị không còn quy tắc (bị gỡ quy tắc, bị xóa) thì đóng lại.
        foreach (var orphan in openHolds.Where(hold => !deviceIds.Contains(hold.DeviceId)))
        {
            orphan.EndedAt = utcNow;
            orphan.EndReason = "Thiết bị không còn quy tắc tưới";
            changed.Add(orphan.DeviceId);
            result.HoldsReleased++;
        }
        if (devices.Count == 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
            return changed;
        }

        var owners = devices.Select(device => device.Owner).Distinct().ToList();
        var settings = await _db.IrrigationGuardSettings.AsNoTracking()
            .Where(setting => owners.Contains(setting.OwnerUserId))
            .ToListAsync(cancellationToken);

        var longestWindow = Math.Max(30, settings.Select(setting => setting.SustainMinutes).DefaultIfEmpty(0).Max()) + 15;
        var since = utcNow.AddMinutes(-longestWindow);
        var codes = devices.Select(device => device.DeviceCode).Distinct().ToList();
        var readings = (await _db.TelemetryLogs.AsNoTracking()
                .Where(reading => reading.DataSource != DemoDevice.DataSource && reading.Timestamp >= since
                    && reading.Timestamp <= utcNow.AddMinutes(5) && codes.Contains(reading.DeviceId))
                .Select(reading => new { reading.DeviceId, reading.GardenId, reading.Timestamp, reading.SoilMoisture, reading.AirTemp, reading.AirHumidity })
                .ToListAsync(cancellationToken))
            .Select(reading => new GuardReading(reading.DeviceId, reading.GardenId, reading.Timestamp, reading.SoilMoisture, reading.AirTemp, reading.AirHumidity))
            .Where(reading => reading.IsValid)
            .ToList();

        foreach (var device in devices)
        {
            var deviceReadings = readings
                .Where(reading => reading.DeviceCode == device.DeviceCode && reading.GardenId == device.GardenId)
                .OrderBy(reading => reading.Timestamp)
                .ToList();
            var latest = deviceReadings.LastOrDefault();
            var fresh = latest != null && utcNow - latest.Timestamp <= FreshReading;
            var wasHeld = openHolds.Any(hold => hold.DeviceId == device.Id && hold.EndedAt == null);

            foreach (var guardType in IrrigationGuardTypes.All)
            {
                var setting = settings.FirstOrDefault(item => item.OwnerUserId == device.Owner && item.GuardType == guardType);
                var hold = openHolds.FirstOrDefault(item => item.DeviceId == device.Id && item.GuardType == guardType && item.EndedAt == null);

                if (setting == null || !setting.IsEnabled)
                {
                    if (hold != null)
                    {
                        hold.EndedAt = utcNow;
                        hold.EndReason = "Đã tắt điều kiện tự dừng tưới";
                        result.HoldsReleased++;
                    }
                    continue;
                }
                // Không có số đo mới thì giữ nguyên trạng thái, trừ khung giờ không tưới (không cần cảm biến).
                if (!fresh && guardType != IrrigationGuardTypes.LeafDisease) continue;

                if (hold == null)
                {
                    if (!device.RuleEnabled) continue;
                    var reason = TriggerReason(setting, fresh ? latest : null, fresh ? deviceReadings : new List<GuardReading>(), utcNow, localNow);
                    if (reason == null) continue;
                    var newHold = new IrrigationHold
                    {
                        DeviceId = device.Id,
                        GardenId = device.GardenId,
                        ParcelId = device.ParcelId,
                        GuardType = guardType,
                        Reason = reason.Length > 500 ? reason[..500] : reason,
                        StartedAt = utcNow
                    };
                    _db.IrrigationHolds.Add(newHold);
                    openHolds.Add(newHold);
                    result.HoldsStarted++;
                    _logger.LogInformation("Tạm dừng tưới thiết bị {Device}: {Reason}", device.DeviceCode, reason);
                }
                else if (IsReleased(setting, fresh ? latest : null, localNow))
                {
                    hold.EndedAt = utcNow;
                    hold.EndReason = "Hết nguy cơ";
                    result.HoldsReleased++;
                    _logger.LogInformation("Mở lại tưới thiết bị {Device} sau khi hết nguy cơ {Guard}", device.DeviceCode, guardType);
                }
            }

            var isHeld = openHolds.Any(hold => hold.DeviceId == device.Id && hold.EndedAt == null);
            if (isHeld != wasHeld) changed.Add(device.Id);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return changed;
    }

    private static string? TriggerReason(IrrigationGuardSetting setting, GuardReading? latest, IReadOnlyList<GuardReading> readings,
        DateTime utcNow, DateTime localNow)
    {
        switch (setting.GuardType)
        {
            case IrrigationGuardTypes.RootRot:
                if (latest == null) return null;
                if (setting.SecondaryValue.HasValue && latest.SoilMoisture >= setting.SecondaryValue.Value)
                    return $"Đất {latest.SoilMoisture:0}% (giới hạn úng {setting.SecondaryValue.Value:0}%)";
                var sustain = Math.Max(5, setting.SustainMinutes);
                var windowStart = utcNow.AddMinutes(-sustain);
                var window = readings.Where(reading => reading.Timestamp >= windowStart).ToList();
                // Phải có số đo phủ gần hết khoảng thời gian, tránh khóa vì một mẫu lẻ.
                var covered = window.Count >= 2 && window[0].Timestamp <= windowStart.AddMinutes(Math.Min(15, sustain / 2.0));
                if (covered && window.All(reading => reading.AirHumidity >= setting.TriggerValue))
                    return $"Không khí {latest.AirHumidity:0}% (giới hạn {setting.TriggerValue:0}%) liên tục {sustain} phút";
                return null;
            case IrrigationGuardTypes.LeafDisease:
                if (InQuietHours(setting, localNow))
                    return $"Khung giờ {setting.StartHour:00}h–{setting.EndHour:00}h không tưới để lá không ướt qua đêm";
                if (latest != null && latest.AirHumidity >= setting.TriggerValue)
                    return $"Không khí {latest.AirHumidity:0}% (giới hạn {setting.TriggerValue:0}%), lá dễ ướt lâu";
                return null;
            case IrrigationGuardTypes.Frost:
                if (latest != null && latest.AirTemp < setting.TriggerValue)
                    return $"Nhiệt độ {latest.AirTemp:0.#}°C (dưới {setting.TriggerValue:0.#}°C)";
                return null;
            default:
                return null;
        }
    }

    private static bool IsReleased(IrrigationGuardSetting setting, GuardReading? latest, DateTime localNow) => setting.GuardType switch
    {
        IrrigationGuardTypes.RootRot => latest != null && latest.AirHumidity < setting.ReleaseValue
            && (!setting.SecondaryValue.HasValue || latest.SoilMoisture < setting.SecondaryValue.Value),
        IrrigationGuardTypes.LeafDisease => !InQuietHours(setting, localNow)
            && (latest == null || latest.AirHumidity < setting.ReleaseValue),
        IrrigationGuardTypes.Frost => latest != null && latest.AirTemp >= setting.ReleaseValue,
        _ => true
    };

    public static bool InQuietHours(IrrigationGuardSetting setting, DateTime localNow)
    {
        if (!setting.StartHour.HasValue || !setting.EndHour.HasValue || setting.StartHour == setting.EndHour) return false;
        var hour = localNow.Hour;
        var start = setting.StartHour.Value;
        var end = setting.EndHour.Value;
        return start < end ? hour >= start && hour < end : hour >= start || hour < end;
    }

    /// <summary>Gửi lại cấu hình quy tắc xuống thiết bị; is_auto tắt nếu quy tắc tạm dừng hoặc thiết bị đang bị khóa.</summary>
    private async Task PublishDevicesAsync(IReadOnlyCollection<int> deviceIds, CancellationToken cancellationToken)
    {
        var ids = deviceIds.ToList();
        var devices = await _db.Devices.AsNoTracking()
            .Where(device => ids.Contains(device.Id) && !device.IsDeleted && device.IrrigationRuleId != null)
            .Select(device => new
            {
                device.Id,
                device.DeviceCode,
                device.GardenId,
                device.LightThresholdLow,
                device.LightThresholdHigh,
                device.IsAutoLightEnabled,
                Rule = device.IrrigationRule!
            })
            .ToListAsync(cancellationToken);
        var heldIds = await _db.IrrigationHolds.AsNoTracking()
            .Where(hold => hold.EndedAt == null && ids.Contains(hold.DeviceId))
            .Select(hold => hold.DeviceId).Distinct().ToListAsync(cancellationToken);

        var syncedRuleIds = new HashSet<int>();
        foreach (var device in devices)
        {
            var rule = device.Rule;
            try
            {
                await _mqtt.PublishDeviceConfigAsync(device.GardenId, device.DeviceCode, DeviceConfigPayloads.ForRule(
                    rule.Id,
                    device.DeviceCode,
                    rule.DryThreshold,
                    rule.WetThreshold,
                    rule.PumpDurationSeconds,
                    rule.CooldownSeconds,
                    rule.IsEnabled && !heldIds.Contains(device.Id),
                    device.LightThresholdLow,
                    device.LightThresholdHigh,
                    device.IsAutoLightEnabled), cancellationToken);
                syncedRuleIds.Add(rule.Id);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Không gửi được cấu hình tưới tới thiết bị {Device}", device.DeviceCode);
            }
        }

        if (syncedRuleIds.Count == 0) return;
        var rules = await _db.IrrigationRules.Where(rule => syncedRuleIds.Contains(rule.Id)).ToListAsync(cancellationToken);
        foreach (var rule in rules)
        {
            rule.IsSynced = true;
            rule.LastSyncedAt = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync(cancellationToken);
    }

    private sealed record GuardReading(string DeviceCode, int GardenId, DateTime Timestamp, float SoilMoisture, float AirTemp, float AirHumidity)
    {
        /// <summary>Bỏ mẫu lỗi cảm biến (ngoài dải đo hoặc cả nhiệt độ và ẩm đều bằng 0).</summary>
        public bool IsValid => AirHumidity >= 0f && AirHumidity <= 100f && AirTemp >= -40f && AirTemp <= 85f
            && SoilMoisture >= 0f && SoilMoisture <= 100f && !(AirTemp == 0f && AirHumidity == 0f);
    }
}

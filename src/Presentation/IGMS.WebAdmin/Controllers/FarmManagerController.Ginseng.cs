using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Domain.Ginseng;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebAdmin.Controllers;

/// <summary>
/// Chính sách tưới theo sâm Ngọc Linh: quy tắc theo giai đoạn sinh trưởng, chế độ quản lý lô,
/// điều kiện tự dừng tưới và sổ theo dõi bệnh hại.
/// </summary>
public partial class FarmManagerController
{
    private static DateTime VietnamNow => DateTime.UtcNow.AddHours(7);

    #region Dữ liệu dùng chung

    /// <summary>Lô có bệnh đang xử lý và lô đang bị khóa tưới trong phạm vi quản lý.</summary>
    private async Task<List<ParcelHealthItem>> GetParcelHealthAsync(IReadOnlyCollection<int>? onlyParcelIds = null)
    {
        var scoped = GetScopedParcels();
        if (onlyParcelIds != null) scoped = scoped.Where(parcel => onlyParcelIds.Contains(parcel.Id));
        var parcelIds = scoped.Select(parcel => parcel.Id);

        var diseases = await _context.ParcelDiseaseRecords.AsNoTracking()
            .Where(record => !record.IsDeleted && record.Status == DiseaseRecordStatuses.Treating && parcelIds.Contains(record.ParcelId))
            .Select(record => new { record.ParcelId, record.DiseaseCode, record.DetectedOn, record.AffectedPlants })
            .ToListAsync();
        var holds = await _context.IrrigationHolds.AsNoTracking()
            .Where(hold => hold.EndedAt == null && hold.ParcelId != null && parcelIds.Contains(hold.ParcelId.Value))
            .Select(hold => new { ParcelId = hold.ParcelId!.Value, hold.GuardType, hold.Reason })
            .ToListAsync();

        var flagged = diseases.Select(item => item.ParcelId).Concat(holds.Select(item => item.ParcelId)).Distinct().ToList();
        if (flagged.Count == 0) return new List<ParcelHealthItem>();
        var names = await _context.Parcels.AsNoTracking()
            .Where(parcel => flagged.Contains(parcel.Id))
            .Select(parcel => new { parcel.Id, parcel.Name, GardenName = parcel.Garden.Name })
            .ToListAsync();

        return names.OrderBy(item => item.GardenName).ThenBy(item => item.Name).Select(item => new ParcelHealthItem
        {
            ParcelId = item.Id,
            ParcelName = item.Name,
            GardenName = item.GardenName,
            Diseases = diseases.Where(record => record.ParcelId == item.Id)
                .OrderByDescending(record => record.DetectedOn)
                .Select(record => new ParcelHealthDisease(GinsengDiseases.Label(record.DiseaseCode), record.DetectedOn, record.AffectedPlants))
                .ToList(),
            HoldReasons = holds.Where(hold => hold.ParcelId == item.Id)
                .Select(hold => $"{IrrigationGuardTypes.Label(hold.GuardType)}: {hold.Reason}")
                .Distinct()
                .ToList()
        }).ToList();
    }

    /// <summary>Tình trạng bệnh, khóa tưới theo lô. Lỗi đọc dữ liệu không được làm hỏng trang đang có.</summary>
    private async Task<Dictionary<int, ParcelHealthItem>> TryGetParcelHealthMapAsync()
    {
        try
        {
            return (await GetParcelHealthAsync()).ToDictionary(item => item.ParcelId);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Không đọc được tình trạng bệnh và khóa tưới của lô");
            return new Dictionary<int, ParcelHealthItem>();
        }
    }

    /// <summary>Lý do đang khóa tưới theo thiết bị, dùng cho thông báo trong modal điều khiển tưới.</summary>
    private async Task<Dictionary<int, string>> GetDeviceHoldTextsAsync(IReadOnlyCollection<int> deviceIds)
    {
        if (deviceIds.Count == 0) return new Dictionary<int, string>();
        try
        {
            var holds = await _context.IrrigationHolds.AsNoTracking()
                .Where(hold => hold.EndedAt == null && deviceIds.Contains(hold.DeviceId))
                .OrderBy(hold => hold.StartedAt)
                .Select(hold => new { hold.DeviceId, hold.GuardType, hold.Reason, hold.StartedAt })
                .ToListAsync();
            return holds.GroupBy(hold => hold.DeviceId).ToDictionary(group => group.Key, group => string.Join("; ",
                group.Select(hold => $"{IrrigationGuardTypes.Label(hold.GuardType)}: {hold.Reason} (từ {hold.StartedAt.AddHours(7):HH:mm dd/MM})")));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Không đọc được trạng thái khóa tưới của thiết bị");
            return new Dictionary<int, string>();
        }
    }

    private async Task<GinsengIrrigationPageViewModel> BuildGinsengPageAsync()
    {
        var localNow = VietnamNow;
        var stageRules = await GetOwnedIrrigationRules().AsNoTracking()
            .Where(rule => rule.GrowthStage != null)
            .OrderBy(rule => rule.Id)
            .ToListAsync();
        var guards = await _context.IrrigationGuardSettings.AsNoTracking()
            .Where(setting => setting.OwnerUserId == CurrentUserId)
            .ToListAsync();

        // Chỉ thiết bị đang hoạt động mới nhận quy tắc tưới; lô không có thiết bị không hiện ở đây.
        var devices = await GetScopedDevices().AsNoTracking()
            .Where(device => device.Status == "Active" && (device.DeviceType == null || device.DeviceType != "Actuator"))
            .OrderBy(device => device.Garden.Name).ThenBy(device => device.Parcel != null ? device.Parcel.Name : "").ThenBy(device => device.DeviceCode)
            .Select(device => new
            {
                device.Id, device.DeviceCode, device.GardenId, GardenName = device.Garden.Name, device.ParcelId,
                ParcelName = device.Parcel != null ? device.Parcel.Name : null,
                ParcelType = device.Parcel != null ? device.Parcel.ParcelType : GinsengParcelTypes.Main,
                PlantedOn = device.Parcel != null ? device.Parcel.PlantedOn : null,
                device.IrrigationRuleId,
                RuleName = device.IrrigationRule != null && !device.IrrigationRule.IsDeleted ? device.IrrigationRule.RuleName : null,
                RuleEnabled = device.IrrigationRule != null && device.IrrigationRule.IsEnabled,
                RuleStage = device.IrrigationRule != null && !device.IrrigationRule.IsDeleted ? device.IrrigationRule.GrowthStage : null
            })
            .ToListAsync();
        var parcelIds = devices.Where(device => device.ParcelId != null).Select(device => device.ParcelId!.Value).Distinct().ToList();
        var deviceIds = devices.Select(device => device.Id).ToList();
        var diseases = await _context.ParcelDiseaseRecords.AsNoTracking()
            .Where(record => !record.IsDeleted && record.Status == DiseaseRecordStatuses.Treating && parcelIds.Contains(record.ParcelId))
            .Select(record => new { record.ParcelId, record.DiseaseCode })
            .ToListAsync();
        var openHolds = await _context.IrrigationHolds.AsNoTracking()
            .Where(hold => hold.EndedAt == null && deviceIds.Contains(hold.DeviceId))
            .OrderBy(hold => hold.StartedAt)
            .ToListAsync();

        var guardMap = guards.ToDictionary(setting => setting.GuardType);
        var holdRows = openHolds.Select(hold =>
        {
            var device = devices.First(item => item.Id == hold.DeviceId);
            return new GinsengHoldRow
            {
                Id = hold.Id,
                DeviceId = hold.DeviceId,
                DeviceCode = device.DeviceCode,
                ParcelId = device.ParcelId,
                ParcelName = device.ParcelName ?? "Chưa gắn lô",
                GardenId = device.GardenId,
                GardenName = device.GardenName,
                GuardType = hold.GuardType,
                Reason = hold.Reason,
                StartedAtLocal = hold.StartedAt.AddHours(7),
                ReleaseText = GinsengGuardDefaults.ReleaseText(guardMap.GetValueOrDefault(hold.GuardType))
            };
        }).ToList();

        var rows = devices.Select(device =>
        {
            var deviceDiseases = device.ParcelId == null
                ? new List<string>()
                : diseases.Where(record => record.ParcelId == device.ParcelId).Select(record => record.DiseaseCode).ToList();
            var ruleId = device.RuleName != null ? device.IrrigationRuleId : null;
            return new GinsengDeviceRow
            {
                DeviceId = device.Id,
                DeviceCode = device.DeviceCode,
                GardenId = device.GardenId,
                GardenName = device.GardenName,
                ParcelId = device.ParcelId,
                ParcelName = device.ParcelName,
                ParcelType = device.ParcelType,
                PlantedOn = device.PlantedOn,
                RuleId = ruleId,
                RuleName = device.RuleName,
                RuleEnabled = device.RuleEnabled,
                IsAuto = ruleId != null && device.RuleStage != null,
                Stage = GinsengGrowthStages.Resolve(device.ParcelType, device.PlantedOn,
                    deviceDiseases.Any(GinsengDiseases.IsRootDisease), localNow),
                Diseases = deviceDiseases.Select(GinsengDiseases.Label).Distinct().ToList(),
                Holds = holdRows.Where(hold => hold.DeviceId == device.Id).ToList()
            };
        }).ToList();

        var customRules = await GetOwnedIrrigationRules().AsNoTracking()
            .Where(rule => rule.GrowthStage == null)
            .OrderBy(rule => rule.RuleName)
            .ToListAsync();
        var irrigationAdvice = await BuildIrrigationAdviceRowsAsync(rows, stageRules, customRules,
            DateTime.SpecifyKind(localNow.AddHours(-7), DateTimeKind.Utc));

        return new GinsengIrrigationPageViewModel
        {
            LocalNow = localNow,
            CurrentStage = GinsengGrowthStages.Resolve(GinsengParcelTypes.Main, null, false, localNow),
            SeasonLabel = GinsengGrowthStages.SeasonLabel(localNow.Month),
            HasTemplates = GinsengGrowthStages.All.All(stage => stageRules.Any(rule => rule.GrowthStage == stage.Code)),
            StageRules = stageRules,
            Guards = guardMap,
            Devices = rows,
            Holds = holdRows,
            CustomRules = customRules,
            IrrigationAdvice = irrigationAdvice
        };
    }

    private async Task<IReadOnlyList<IrrigationAdviceRow>> BuildIrrigationAdviceRowsAsync(
        IReadOnlyCollection<GinsengDeviceRow> devices,
        IReadOnlyCollection<IrrigationRule> stageRules,
        IReadOnlyCollection<IrrigationRule> customRules,
        DateTime nowUtc)
    {
        var parcelDevices = devices.Where(device => device.ParcelId.HasValue).ToList();
        var readings = new List<IrrigationAdviceReading>();
        var readFailed = false;
        if (parcelDevices.Count > 0)
        {
            try
            {
                var gardenIds = parcelDevices.Select(device => device.GardenId).Distinct().ToList();
                var parcelIds = parcelDevices.Select(device => device.ParcelId!.Value).Distinct().ToList();
                var deviceCodes = parcelDevices.Select(device => device.DeviceCode).Distinct().ToList();
                readings = await _context.TelemetryLogs.AsNoTracking()
                    .Where(reading => !reading.IsDeleted && reading.Timestamp <= nowUtc &&
                        reading.Timestamp >= nowUtc.AddDays(-7) && gardenIds.Contains(reading.GardenId) &&
                        parcelIds.Contains(reading.ParcelId ?? 0) && deviceCodes.Contains(reading.DeviceId) &&
                        (reading.DataSource == "Device" || reading.DataSource == DemoDevice.DataSource))
                    .GroupBy(reading => new { reading.GardenId, reading.ParcelId, reading.DeviceId })
                    .Select(group => group.OrderByDescending(reading => reading.Timestamp).ThenByDescending(reading => reading.Id)
                        .Select(reading => new IrrigationAdviceReading(reading.GardenId, reading.ParcelId,
                            reading.DeviceId, reading.Timestamp, reading.SoilMoisture, reading.DataSource))
                        .First())
                    .ToListAsync();
            }
            catch (Exception exception)
            {
                readFailed = true;
                _logger.LogWarning(exception, "Không đọc được telemetry cho cố vấn tưới");
            }
        }

        var latestByDevice = readings.GroupBy(reading =>
                (reading.GardenId, reading.ParcelId, reading.DeviceId.ToUpperInvariant()))
            .ToDictionary(group => group.Key, group => group.OrderByDescending(reading => reading.Timestamp)
                .ThenByDescending(reading => reading.DeviceId, StringComparer.Ordinal).First());
        return devices.Select(device =>
        {
            var rule = device.IsAuto
                ? stageRules.Where(item => item.GrowthStage == device.Stage).OrderBy(item => item.Id).FirstOrDefault()
                : device.RuleId is int ruleId ? customRules.FirstOrDefault(item => item.Id == ruleId) : null;
            var holdReason = string.Join("; ", device.Holds.Select(hold => hold.Reason)
                .Where(reason => !string.IsNullOrWhiteSpace(reason)).Distinct());
            var sample = device.ParcelId.HasValue && latestByDevice.TryGetValue(
                (device.GardenId, device.ParcelId.Value, device.DeviceCode.ToUpperInvariant()), out var latest)
                ? latest
                : null;
            var status = IrrigationAdvicePolicy.Evaluate(
                hasRule: rule is not null,
                ruleEnabled: rule?.IsEnabled == true,
                holdReason: string.IsNullOrWhiteSpace(holdReason) ? null : holdReason,
                soilMoisture: sample?.SoilMoisture,
                observedAtUtc: sample?.Timestamp,
                dryThreshold: rule?.DryThreshold,
                wetThreshold: rule?.WetThreshold,
                nowUtc: nowUtc,
                maxSampleAge: TimeSpan.FromSeconds(120),
                sensorMetric: rule?.SensorMetric);
            return new IrrigationAdviceRow
            {
                DeviceId = device.DeviceId,
                ParcelId = device.ParcelId,
                DeviceCode = device.DeviceCode,
                GardenName = device.GardenName,
                ParcelName = device.ParcelName ?? "Chưa gắn lô",
                Status = status,
                SoilMoisture = sample?.SoilMoisture,
                SampleAtLocal = sample?.Timestamp.AddHours(7),
                DataSourceLabel = sample?.DataSource == DemoDevice.DataSource ? "Mô phỏng (Simulator)" : sample is null ? null : "Device",
                RuleName = rule?.RuleName,
                DryThreshold = rule?.DryThreshold,
                WetThreshold = rule?.WetThreshold,
                HoldReason = string.IsNullOrWhiteSpace(holdReason) ? null : holdReason,
                ReadFailed = readFailed
            };
        }).ToList();
    }

    private sealed record IrrigationAdviceReading(int GardenId, int? ParcelId, string DeviceId,
        DateTime Timestamp, float SoilMoisture, string DataSource);

    #endregion

    #region Quy tắc theo giai đoạn và điều kiện tự dừng tưới

    /// <summary>Tạo các quy tắc mẫu theo giai đoạn còn thiếu và bật ba điều kiện tự dừng tưới mặc định.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetupGinsengRules()
    {
        var existing = await GetOwnedIrrigationRules()
            .Where(rule => rule.GrowthStage != null)
            .Select(rule => rule.GrowthStage!)
            .ToListAsync();
        var actuator = _actuatorTypes[0];
        var created = 0;
        foreach (var stage in GinsengGrowthStages.All.Where(stage => !existing.Contains(stage.Code)))
        {
            _context.IrrigationRules.Add(new IrrigationRule
            {
                OwnerUserId = CurrentUserId,
                RuleName = $"Sâm NL · {stage.Name}",
                GrowthStage = stage.Code,
                SensorMetric = "SoilMoisture",
                Operator = "<",
                ThresholdValue = stage.DryThreshold,
                DryThreshold = stage.DryThreshold,
                WetThreshold = stage.WetThreshold,
                PumpDurationSeconds = stage.PumpDurationSeconds,
                CooldownSeconds = stage.CooldownSeconds,
                ActuatorTypeId = actuator.Id,
                TargetActuatorTypeName = actuator.Name,
                TargetActuator = actuator.Name,
                RelayId = actuator.DefaultRelayId,
                ScheduleType = $"Theo giai đoạn: {stage.MonthsLabel}",
                IsEnabled = true,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = CurrentUserId
            });
            created++;
        }

        var guardTypes = await _context.IrrigationGuardSettings
            .Where(setting => setting.OwnerUserId == CurrentUserId)
            .Select(setting => setting.GuardType)
            .ToListAsync();
        foreach (var type in IrrigationGuardTypes.All.Where(type => !guardTypes.Contains(type)))
            _context.IrrigationGuardSettings.Add(GinsengGuardDefaults.Create(CurrentUserId, type, enabled: true));

        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = created > 0
            ? $"Đã tạo {created} quy tắc mẫu theo giai đoạn sinh trưởng sâm Ngọc Linh. Chọn lô và bật \"Quản lý tự động\" để áp dụng."
            : "Bộ quy tắc mẫu đã đủ.";
        return RedirectToAction(nameof(AutoIrrigation));
    }

    /// <summary>Sửa 4 thông số của một quy tắc theo giai đoạn và gửi lại xuống thiết bị đang dùng.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStageRule(int id, double dryThreshold, double wetThreshold, int pumpDurationSeconds, int cooldownSeconds)
    {
        if (dryThreshold is < 20 or > 80 || wetThreshold is < 30 or > 95 || dryThreshold >= wetThreshold
            || pumpDurationSeconds is < 5 or > 300 || cooldownSeconds is < 10 or > 600)
        {
            TempData["ErrorMessage"] = "Ngưỡng bật 20–80%, ngưỡng dừng 30–95% và lớn hơn ngưỡng bật; tưới mỗi lần 5–300 giây; nghỉ ngấm 10–600 giây.";
            return RedirectToAction(nameof(AutoIrrigation));
        }

        var rule = await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, id);
        if (rule == null || rule.GrowthStage == null) return NotFound();
        rule.DryThreshold = dryThreshold;
        rule.ThresholdValue = dryThreshold;
        rule.WetThreshold = wetThreshold;
        rule.PumpDurationSeconds = pumpDurationSeconds;
        rule.CooldownSeconds = cooldownSeconds;
        rule.UpdatedAt = DateTime.UtcNow;
        rule.UpdatedBy = CurrentUserId;
        await _context.SaveChangesAsync();

        var viewModel = ToRuleViewModel(rule);
        if (viewModel.TargetDeviceIds.Count > 0)
        {
            await PublishRuleConfigToMqttAsync(viewModel);
            rule.IsSynced = viewModel.IsSynced;
            rule.LastSyncedAt = viewModel.LastSyncedAt;
            await _context.SaveChangesAsync();
        }
        TempData["SuccessMessage"] = viewModel.TargetDeviceIds.Count > 0
            ? $"Đã cập nhật quy tắc '{rule.RuleName}' và gửi tới {viewModel.TargetDeviceIds.Count} thiết bị đang dùng."
            : $"Đã cập nhật quy tắc '{rule.RuleName}'. Quy tắc sẽ được gửi khi lô sang giai đoạn này.";
        return RedirectToAction(nameof(AutoIrrigation));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveGuardSettings(GinsengGuardSettingsInput input, [FromServices] IGinsengIrrigationService ginseng)
    {
        if (input.RootRotHumidity is < 50 or > 100 || input.RootRotRelease is < 40 or > 100 || input.RootRotRelease >= input.RootRotHumidity
            || input.RootRotMinutes is < 5 or > 720 || input.RootRotSoil is < 30 or > 100
            || input.LeafStartHour is < 0 or > 23 || input.LeafEndHour is < 0 or > 23
            || input.LeafHumidity is < 50 or > 100 || input.LeafRelease is < 40 or > 100 || input.LeafRelease >= input.LeafHumidity
            || input.FrostTemperature is < -10 or > 20 || input.FrostRelease is < -10 or > 25 || input.FrostRelease <= input.FrostTemperature)
        {
            TempData["ErrorMessage"] = "Kiểm tra lại ngưỡng: giá trị mở lại phải an toàn hơn giá trị dừng (ẩm thấp hơn, nhiệt độ cao hơn).";
            return RedirectToAction(nameof(AutoIrrigation));
        }

        var settings = await _context.IrrigationGuardSettings.Where(setting => setting.OwnerUserId == CurrentUserId).ToListAsync();
        IrrigationGuardSetting Get(string type)
        {
            var setting = settings.FirstOrDefault(item => item.GuardType == type);
            if (setting != null) return setting;
            setting = GinsengGuardDefaults.Create(CurrentUserId, type, enabled: false);
            _context.IrrigationGuardSettings.Add(setting);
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

        await _context.SaveChangesAsync();
        await RunGinsengPolicySafelyAsync(ginseng, null);
        TempData["SuccessMessage"] = "Đã lưu điều kiện tự dừng tưới. Hệ thống áp dụng ngay với số đo mới nhất.";
        return RedirectToAction(nameof(AutoIrrigation));
    }

    /// <summary>
    /// Gắn quy tắc cho một thiết bị: "Auto" gắn quy tắc mẫu của giai đoạn hiện tại (server tự đổi khi sang giai đoạn mới),
    /// "Manual" gắn một quy tắc tùy chỉnh do quản lý chọn. Kèm cập nhật loại lô và ngày trồng của lô chứa thiết bị.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetDeviceIrrigation(int deviceId, string mode, int? ruleId, string? parcelType, DateTime? plantedOn)
    {
        var device = await GetScopedDevices()
            .Include(item => item.Parcel)
            .FirstOrDefaultAsync(item => item.Id == deviceId && item.Status == "Active");
        if (device == null) return NotFound();
        if (plantedOn.HasValue && (plantedOn.Value.Year < 2000 || plantedOn.Value.Date > VietnamNow.Date))
        {
            TempData["ErrorMessage"] = "Ngày trồng không hợp lệ.";
            return RedirectToAction(nameof(AutoIrrigation));
        }

        if (device.Parcel != null)
        {
            device.Parcel.ParcelType = parcelType == GinsengParcelTypes.Nursery ? GinsengParcelTypes.Nursery : GinsengParcelTypes.Main;
            device.Parcel.PlantedOn = plantedOn?.Date;
            device.Parcel.UpdatedAt = DateTime.UtcNow;
            device.Parcel.UpdatedBy = CurrentUserId;
        }

        IrrigationRule? target;
        if (mode == ParcelIrrigationModes.Auto)
        {
            var hasRootDisease = device.ParcelId != null && (await _context.ParcelDiseaseRecords.AsNoTracking()
                    .Where(record => record.ParcelId == device.ParcelId && !record.IsDeleted && record.Status == DiseaseRecordStatuses.Treating)
                    .Select(record => record.DiseaseCode).ToListAsync())
                .Any(GinsengDiseases.IsRootDisease);
            var stage = GinsengGrowthStages.Resolve(device.Parcel?.ParcelType ?? GinsengParcelTypes.Main, device.Parcel?.PlantedOn, hasRootDisease, VietnamNow);
            target = await GetOwnedIrrigationRules().Where(rule => rule.GrowthStage == stage).OrderBy(rule => rule.Id).FirstOrDefaultAsync();
            if (target == null)
            {
                TempData["ErrorMessage"] = "Hãy bấm \"Tạo bộ quy tắc mẫu\" trước khi chọn tưới tự động theo giai đoạn.";
                return RedirectToAction(nameof(AutoIrrigation));
            }
        }
        else
        {
            target = ruleId is > 0
                ? await GetOwnedIrrigationRules().FirstOrDefaultAsync(rule => rule.Id == ruleId.Value && rule.GrowthStage == null)
                : null;
            if (ruleId is > 0 && target == null)
            {
                TempData["ErrorMessage"] = "Quy tắc được chọn không thuộc quyền quản lý của bạn.";
                return RedirectToAction(nameof(AutoIrrigation));
            }
            if (target == null)
            {
                var usesStageRule = device.IrrigationRuleId.HasValue && await _context.IrrigationRules
                    .AnyAsync(rule => rule.Id == device.IrrigationRuleId.Value && rule.GrowthStage != null);
                if (usesStageRule || !device.IrrigationRuleId.HasValue)
                {
                    TempData["ErrorMessage"] = $"Hãy chọn một quy tắc tùy chỉnh để chuyển thiết bị {device.DeviceCode} sang thủ công.";
                    return RedirectToAction(nameof(AutoIrrigation));
                }
                // Thiết bị đang thủ công và không chọn quy tắc khác: giữ nguyên quy tắc, chỉ lưu thông tin lô.
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Đã lưu thông tin lô của thiết bị {device.DeviceCode}; quy tắc giữ nguyên.";
                return RedirectToAction(nameof(AutoIrrigation));
            }
        }

        // Giống "Đặt quy tắc" ở trang Thiết bị IoT: tắt quy tắc cũ trên thiết bị rồi gửi quy tắc mới.
        device.IrrigationRuleId = target.Id;
        device.UpdatedAt = DateTime.UtcNow;
        device.UpdatedBy = CurrentUserId;
        if (!target.IsEnabled) target.IsEnabled = true;
        await _context.SaveChangesAsync();

        // Gửi cấu hình mới xuống thiết bị (cùng cách nút "Đồng bộ"; thiết bị đang khóa tưới vẫn giữ is_auto=false).
        var refreshed = await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, target.Id);
        if (refreshed != null)
        {
            var viewModel = ToRuleViewModel(refreshed);
            await PublishRuleConfigToMqttAsync(viewModel);
            refreshed.IsSynced = viewModel.IsSynced;
            refreshed.LastSyncedAt = viewModel.LastSyncedAt;
            await _context.SaveChangesAsync();
        }

        TempData["SuccessMessage"] = mode == ParcelIrrigationModes.Auto
                ? $"Thiết bị {device.DeviceCode} tưới tự động theo giai đoạn, đang dùng '{target.RuleName}'."
                : $"Thiết bị {device.DeviceCode} dùng quy tắc '{target.RuleName}' (thủ công).";
        return RedirectToAction(nameof(AutoIrrigation));
    }

    private async Task<GinsengIrrigationRunResult?> RunGinsengPolicySafelyAsync(IGinsengIrrigationService ginseng, int? parcelId)
    {
        try
        {
            return await ginseng.RunAsync(DateTime.UtcNow, parcelId);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Không chạy được chính sách tưới sâm cho lô {ParcelId}", parcelId);
            return null;
        }
    }

    #endregion

    #region Bệnh hại

    [HttpGet]
    public async Task<IActionResult> ParcelDiseases(int parcelId, CancellationToken ct)
    {
        var parcel = await GetScopedParcels().AsNoTracking()
            .Where(item => item.Id == parcelId)
            .Select(item => new { item.Id, item.Name })
            .FirstOrDefaultAsync(ct);
        if (parcel == null) return NotFound();

        var diseaseRecords = await _context.ParcelDiseaseRecords.AsNoTracking()
            .Where(record => record.ParcelId == parcelId && !record.IsDeleted)
            .OrderBy(record => record.Status == DiseaseRecordStatuses.Treating ? 0 : 1)
            .ThenByDescending(record => record.DetectedOn)
            .ThenByDescending(record => record.Id)
            .ToListAsync(ct);

        var userIds = diseaseRecords
            .SelectMany(r => new[] { r.RecordedByUserId, r.ResolvedByUserId })
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .Cast<string>()
            .ToList();
        var userNames = userIds.Count == 0
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await _context.Users.AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(
                    u => u.Id,
                    u => string.IsNullOrWhiteSpace(u.FullName) ? (u.UserName ?? u.Email ?? "Người dùng") : u.FullName,
                    StringComparer.Ordinal,
                    ct);

        var parcelIrrigationMode = await _context.Devices.AsNoTracking()
            .AnyAsync(device => device.ParcelId == parcelId && !device.IsDeleted
                && device.IrrigationRule != null && !device.IrrigationRule.IsDeleted && device.IrrigationRule.GrowthStage != null, ct)
            ? ParcelIrrigationModes.Auto
            : ParcelIrrigationModes.Manual;
        var hasActiveAutoIrrigation = await _context.Devices.AsNoTracking()
            .AnyAsync(device => device.ParcelId == parcelId && !device.IsDeleted && device.Status == "Active"
                && !device.DeviceCode.StartsWith(DemoDevice.CodePrefix)
                && (device.DeviceType == null || device.DeviceType != "Actuator")
                && device.IrrigationRule != null && !device.IrrigationRule.IsDeleted && device.IrrigationRule.IsEnabled, ct);
        var hasDiseaseLock = await _context.IrrigationHolds.AsNoTracking()
            .AnyAsync(hold => hold.ParcelId == parcelId && hold.EndedAt == null
                && hold.GuardType == IrrigationGuardTypes.DiseaseLock, ct);

        var treatingRecords = diseaseRecords.Where(r => r.Status == DiseaseRecordStatuses.Treating).ToList();
        return Json(new
        {
            parcelId = parcel.Id,
            parcelName = parcel.Name,
            irrigationMode = parcelIrrigationMode,
            hasActiveAutoIrrigation,
            hasDiseaseLock,
            treatingCount = treatingRecords.Count,
            treatingRootCount = treatingRecords.Count(r => GinsengDiseases.IsRootDisease(r.DiseaseCode)),
            records = diseaseRecords.Select(r => new
            {
                id = r.Id,
                parcelId = r.ParcelId,
                diseaseCode = r.DiseaseCode,
                diseaseName = GinsengDiseases.Label(r.DiseaseCode),
                affectsRoot = GinsengDiseases.IsRootDisease(r.DiseaseCode),
                detectedOn = r.DetectedOn.ToString("dd/MM/yyyy"),
                affectedPlants = r.AffectedPlants,
                severity = r.Severity,
                severityLabel = DiseaseSeverities.Label(r.Severity),
                measures = r.Measures,
                status = r.Status,
                createdAt = DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc),
                resolvedAt = r.ResolvedAt.HasValue ? (DateTime?)DateTime.SpecifyKind(r.ResolvedAt.Value, DateTimeKind.Utc) : null,
                resolutionNote = r.ResolutionNote,
                recordedByName = userNames.GetValueOrDefault(r.RecordedByUserId, "Người dùng"),
                resolvedByName = r.ResolvedByUserId != null ? userNames.GetValueOrDefault(r.ResolvedByUserId, "Người dùng") : null
            })
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddParcelDisease(int parcelId, string diseaseCode, DateTime detectedOn, int? affectedPlants,
        string severity, string? measures, string? irrigationAction,
        [FromServices] IParcelDiseaseService diseaseService,
        [FromServices] IGMS.WebAdmin.Services.RealtimeScopeNotifier realtime)
    {
        var parcel = await GetScopedParcels().AsNoTracking().FirstOrDefaultAsync(item => item.Id == parcelId);
        if (parcel == null) return NotFound();

        var result = await diseaseService.RecordAsync(new RecordParcelDiseaseRequest(
            parcelId, diseaseCode, detectedOn, affectedPlants, severity, measures, irrigationAction,
            CurrentUserId, User.Identity?.Name, NotifyManagers: false));
        if (!result.Succeeded)
            TempData["ErrorMessage"] = result.Message;
        else
        {
            TempData["SuccessMessage"] = result.Message;
            await realtime.NotifyParcelUpdatedAsync(parcelId);
        }
        return RedirectToAction(nameof(ParcelClimate), new { parcelId, tab = "disease" });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolveParcelDisease(int parcelId, long id, string? note, bool? resumeAuto,
        [FromServices] IParcelDiseaseService diseaseService,
        [FromServices] IGMS.WebAdmin.Services.RealtimeScopeNotifier realtime)
    {
        var parcel = await GetScopedParcels().AsNoTracking().FirstOrDefaultAsync(item => item.Id == parcelId);
        if (parcel == null) return NotFound();

        var result = await diseaseService.ResolveAsync(new ResolveParcelDiseaseRequest(
            parcelId, id, note, resumeAuto, CurrentUserId, User.Identity?.Name, NotifyManagers: false));
        if (result.NotFound) return NotFound();
        if (!result.Succeeded)
            TempData["ErrorMessage"] = result.Message;
        else
        {
            TempData["SuccessMessage"] = result.Message;
            await realtime.NotifyParcelUpdatedAsync(parcelId);
        }
        return RedirectToAction(nameof(ParcelClimate), new { parcelId, tab = "disease" });
    }

    #endregion
}

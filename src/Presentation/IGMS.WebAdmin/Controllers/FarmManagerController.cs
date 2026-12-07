using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Hosting;
using static IGMS.WebAdmin.Controllers.BackendErrors;

namespace IGMS.WebAdmin.Controllers;

[Route("FarmManager/[action]")]
[Authorize(Roles = "FarmManager")]
public partial class FarmManagerController : Controller
{
    private readonly IGMSDbContext _context;
    private readonly ILogger<FarmManagerController> _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IWebHostEnvironment _webHostEnvironment;
    private readonly IMqttService _mqttService;

    // Current authenticated FarmManager identifier (scoped ownership)
    private string CurrentUserId => User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? string.Empty;

    public FarmManagerController(
        IGMSDbContext context,
        ILogger<FarmManagerController> logger,
        IHttpClientFactory httpClientFactory,
        IWebHostEnvironment webHostEnvironment,
        IMqttService mqttService)
    {
        _context = context;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _webHostEnvironment = webHostEnvironment;
        _mqttService = mqttService;
    }

    private static readonly List<ActuatorTypeOptionViewModel> _actuatorTypes = new()
    {
        new ActuatorTypeOptionViewModel
        {
            Id = 1,
            Name = "ESP32_ZONE_A_01 · Van Điện Từ 12V (Relay Kênh 1 - GPIO 26)",
            Description = "Hệ thống van điện từ tưới vi hạt bù ẩm tầng thảm mục sâm Ngọc Linh tại Lô A1",
            DefaultRelayId = 1
        },
        new ActuatorTypeOptionViewModel
        {
            Id = 2,
            Name = "ESP32_ZONE_A_01 · Đèn LED Bù Sáng Quang Hợp 5V (Relay Kênh 3 - GPIO 25)",
            Description = "Hệ thống đèn LED 5V bổ sung dải quang phổ chiếu sáng cho cây sâm Ngọc Linh khi thiếu sáng",
            DefaultRelayId = 3
        }
    };

    #region Tenant Scoping Security Helpers

    /// <summary>
    /// Mandatory Security Rule: Returns only Gardens owned by or assigned to the current FarmManager.
    /// </summary>
    private IQueryable<Garden> GetScopedGardens() => _context.ManagedGardens(CurrentUserId);

    /// <summary>
    /// Mandatory Security Rule: Returns only Parcels belonging to the FarmManager's owned Gardens.
    /// </summary>
    private IQueryable<Parcel> GetScopedParcels()
    {
        var ownedGardenIds = GetScopedGardens().Select(g => g.Id);
        return _context.Parcels
            .Where(p => !p.IsDeleted && ownedGardenIds.Contains(p.GardenId));
    }

    /// <summary>
    /// Mandatory Security Rule: Returns only Devices belonging to the FarmManager's owned Gardens.
    /// </summary>
    private IQueryable<Device> GetScopedDevices()
    {
        var ownedGardenIds = GetScopedGardens().Select(g => g.Id);
        return _context.Devices
            .Where(d => !d.IsDeleted && ownedGardenIds.Contains(d.GardenId));
    }

    private IQueryable<IrrigationRule> GetOwnedIrrigationRules() => _context.IrrigationRules
        .Where(rule => !rule.IsDeleted && rule.OwnerUserId == CurrentUserId);

    private static AutoIrrigationRuleViewModel ToRuleViewModel(IrrigationRule rule)
    {
        var targets = rule.Devices
            .Where(device => !device.IsDeleted)
            .Select(ToRuleDeviceTarget)
            .ToList();
        var gardens = targets.Select(target => target.GardenName).Distinct().ToList();

        return new AutoIrrigationRuleViewModel
        {
            Id = rule.Id,
            GardenId = targets.FirstOrDefault()?.GardenId ?? 0,
            GardenName = gardens.Count switch
            {
                0 => "Chưa gán thiết bị",
                1 => gardens[0],
                _ => $"{gardens.Count} vườn"
            },
            RuleName = rule.RuleName,
            ConditionDisplay = $"Độ ẩm đất < {rule.DryThreshold:F1}% (Tự ngắt >= {rule.WetThreshold:F1}%)",
            SensorMetric = rule.SensorMetric,
            ThresholdValue = rule.ThresholdValue,
            Operator = rule.Operator,
            ActuatorTypeId = rule.ActuatorTypeId,
            TargetActuatorTypeName = rule.TargetActuatorTypeName,
            TargetActuator = rule.TargetActuator,
            RelayId = rule.RelayId,
            DurationMinutes = Math.Max(1, (int)Math.Round(rule.PumpDurationSeconds / 60.0)),
            ScheduleType = rule.ScheduleType,
            AppliedParcelIds = targets.Where(target => target.ParcelId.HasValue).Select(target => target.ParcelId!.Value).Distinct().ToList(),
            AppliedParcelNames = targets.Where(target => !string.IsNullOrWhiteSpace(target.ParcelName)).Select(target => target.ParcelName!).Distinct().ToList(),
            TargetDeviceIds = targets.Select(target => target.DeviceId).Distinct().ToList(),
            TargetDeviceCodes = targets.Select(target => target.DeviceCode).Distinct().ToList(),
            AppliedDevices = targets,
            IsEnabled = rule.IsEnabled,
            LastTriggered = rule.LastTriggered,
            TargetDeviceId = targets.FirstOrDefault()?.DeviceId,
            TargetDeviceCode = targets.FirstOrDefault()?.DeviceCode ?? string.Empty,
            DryThreshold = rule.DryThreshold,
            WetThreshold = rule.WetThreshold,
            PumpDurationSeconds = rule.PumpDurationSeconds,
            CooldownSeconds = rule.CooldownSeconds,
            LastSyncedAt = rule.LastSyncedAt,
            IsSynced = rule.IsSynced
        };
    }

    private static async Task<IrrigationRule?> LoadOwnedIrrigationRuleAsync(IGMSDbContext context, string userId, int ruleId, bool tracking = true)
    {
        var query = context.IrrigationRules
            .Where(rule => !rule.IsDeleted && rule.OwnerUserId == userId && rule.Id == ruleId)
            .Include(rule => rule.Devices.Where(device => !device.IsDeleted)).ThenInclude(device => device.Garden)
            .Include(rule => rule.Devices.Where(device => !device.IsDeleted)).ThenInclude(device => device.Parcel);
        return tracking ? await query.FirstOrDefaultAsync() : await query.AsNoTracking().FirstOrDefaultAsync();
    }

    #endregion

    #region Views

    [HttpGet]
    [Route("~/FarmManager")]
    [Route("~/FarmManager/Index")]
    public async Task<IActionResult> Index()
    {
        try
        {
            var client = CreateApiClient();
            var gardens = await client.GetFromJsonAsync<List<GardenResponseDto>>("api/gardens") ?? new();
            var parcels = await client.GetFromJsonAsync<List<ParcelResponseDto>>("api/parcels") ?? new();
            var devices = new List<ParcelDeviceDto>();
            foreach (var garden in gardens)
            {
                var gardenDevices = await client.GetFromJsonAsync<List<ParcelDeviceDto>>(
                    $"api/devices/assignable?gardenId={garden.Id}") ?? new();
                devices.AddRange(gardenDevices);
            }

            ViewBag.GardenCount = gardens.Count;
            ViewBag.ParcelCount = parcels.Count;
            ViewBag.NodeCount = devices.Count + parcels.Sum(p => p.Devices.Count);
            ViewBag.TotalArea = parcels.Sum(p => p.AreaSquareMeters ?? 0);
            ViewBag.FirstGardenId = gardens.FirstOrDefault()?.Id ?? 1;
            var configuration = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
            ViewBag.WebApiHubBaseUrl = configuration["WebApi:HubBaseUrl"] ?? configuration["WebApi:BaseUrl"] ?? "http://localhost:5033";
            ViewBag.TelemetryTokenUrl = Url.Action("TelemetryToken", "FarmManager") ?? "/FarmManager/TelemetryToken";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to load FarmManager overview from IGMS WebApi");
            TempData["ErrorMessage"] = "Chưa tải được số liệu tổng quan vì máy chủ dữ liệu chưa phản hồi. Vui lòng tải lại trang sau ít phút.";
            ViewBag.GardenCount = ViewBag.ParcelCount = ViewBag.NodeCount = 0;
            ViewBag.TotalArea = 0d;
            ViewBag.FirstGardenId = 1;
        }

        return View();
    }

    [HttpGet]
    public async Task<IActionResult> RecentTelemetry(int? gardenId, int count = 10, CancellationToken cancellationToken = default)
    {
        var targetGardenId = gardenId;
        if (!targetGardenId.HasValue)
        {
            var firstGarden = await GetScopedGardens().FirstOrDefaultAsync(cancellationToken);
            targetGardenId = firstGarden?.Id;
        }
        else if (!await GetScopedGardens().AnyAsync(g => g.Id == targetGardenId.Value, cancellationToken))
        {
            // Vườn ngoài phạm vi quản lý: không trả dữ liệu của vườn khác (trước đây gardenId không được kiểm tra).
            return NotFound();
        }

        if (!targetGardenId.HasValue) return Json(new { logs = Array.Empty<object>(), defaultPumpStatus = "UNKNOWN" });

        count = Math.Clamp(count, 1, 50);
        var logs = await _context.TelemetryLogs.AsNoTracking()
            .Where(t => t.GardenId == targetGardenId.Value && !t.IsDeleted)
            .OrderByDescending(t => t.Timestamp)
            .Take(count)
            .Select(t => new
            {
                deviceId = t.DeviceId,
                timestamp = t.Timestamp,
                soilMoisture = t.SoilMoisture,
                airTemp = t.AirTemp,
                airHumidity = t.AirHumidity,
                lightLux = t.LightLux,
                batteryPct = t.BatteryPct,
                rssiDbm = t.RssiDbm
            })
            .ToListAsync(cancellationToken);

        var latestCmd = await _context.IrrigationCommandLogs.AsNoTracking()
            .Where(c => c.GardenId == targetGardenId.Value && c.RelayId == 1)
            .OrderByDescending(c => c.CommandSentAt)
            .FirstOrDefaultAsync(cancellationToken);
        var pumpStatus = OperationalReporting.PumpStatus(latestCmd, DateTime.UtcNow);

        return Json(new { logs, defaultPumpStatus = pumpStatus });
    }

    /// <summary>
    /// Task 2: Dynamic Gardens list scoped to tenant
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Gardens()
    {
        var model = new FarmManagerGardensPageViewModel();
        try
        {
            var client = CreateApiClient();
            model.Gardens = await client.GetFromJsonAsync<List<GardenResponseDto>>("api/gardens") ?? new();
            model.Parcels = await client.GetFromJsonAsync<List<ParcelResponseDto>>("api/parcels") ?? new();
            var devices = new List<ParcelDeviceDto>();
            foreach (var garden in model.Gardens)
            {
                var gardenDevices = await client.GetFromJsonAsync<List<ParcelDeviceDto>>(
                    $"api/devices/assignable?gardenId={garden.Id}") ?? new();
                devices.AddRange(gardenDevices);
            }
            model.AssignableDevices = devices;
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to load managed gardens and parcels from IGMS WebApi");
            TempData["ErrorMessage"] = "Chưa tải được danh sách vườn và lô vì máy chủ dữ liệu chưa phản hồi. Vui lòng tải lại trang; nếu vẫn lỗi, hãy đăng nhập lại.";
        }

        return View(model);
    }

    /// <summary>
    /// Task 2: Dynamic Parcels list scoped to tenant
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Parcels(int? gardenId, bool unassignedOnly = false, string? farmerId = null)
    {
        try
        {
            var client = CreateApiClient();
            var parcels = await client.GetFromJsonAsync<List<ParcelResponseDto>>("api/parcels") ?? new();
            var gardens = await client.GetFromJsonAsync<List<GardenResponseDto>>("api/gardens") ?? new();
            var selectedGarden = gardenId.HasValue ? gardens.FirstOrDefault(g => g.Id == gardenId.Value) : null;
            if (gardenId.HasValue && selectedGarden == null) return Forbid();

            var assignableDevices = new List<ParcelDeviceDto>();
            foreach (var garden in gardens)
            {
                var available = await client.GetFromJsonAsync<List<ParcelDeviceDto>>(
                    $"api/devices/assignable?gardenId={garden.Id}") ?? new();
                assignableDevices.AddRange(available);
            }

            if (selectedGarden != null)
                parcels = parcels.Where(p => p.GardenId == selectedGarden.Id).ToList();

            var farmers = await client.GetFromJsonAsync<List<ParcelFarmerDto>>("api/parcels/eligible-farmers") ?? [];
            // Current load of each farmer (all managed parcels, before filters) for the "Giao lô" dialog.
            ViewBag.FarmerParcels = parcels
                .Where(p => p.FarmerAssignment is { IsEffective: true })
                .GroupBy(p => p.FarmerAssignment!.FarmerId)
                .ToDictionary(g => g.Key, g => g.Select(p => p.Name).OrderBy(name => name).ToList());
            ViewBag.EligibleFarmers = farmers.Where(f => !gardenId.HasValue || f.GardenId == gardenId).ToList();
            ViewBag.UnassignedOnly = unassignedOnly;
            ViewBag.SelectedFarmerId = farmerId;
            if (unassignedOnly)
                parcels = parcels.Where(p => p.FarmerAssignment?.IsEffective != true).ToList();
            else if (!string.IsNullOrWhiteSpace(farmerId))
                parcels = parcels.Where(p => p.FarmerAssignment is { IsEffective: true } assignment && assignment.FarmerId == farmerId).ToList();
            ViewBag.ParcelAssignments = parcels.ToDictionary(p => p.Id, p => p.FarmerAssignment);

            ViewBag.SelectedGardenId = gardenId;
            ViewBag.SelectedGardenName = selectedGarden?.Name;
            ViewBag.AssignableDevices = assignableDevices;
            var visibleGardens = selectedGarden == null ? gardens : new List<GardenResponseDto> { selectedGarden };
            ViewBag.OwnedGardens = visibleGardens.Select(g => new Garden
            {
                Id = g.Id,
                Name = g.Name,
                Location = g.Location,
                Latitude = g.Latitude,
                Longitude = g.Longitude,
                ElevationMeters = g.ElevationMeters,
                MediaPath = g.MediaPath
            }).ToList();
            ViewBag.ParcelHealth = await TryGetParcelHealthMapAsync();
            // Danh sách vườn đầy đủ cho ô chọn vườn trên thanh lọc (OwnedGardens chỉ còn vườn đang chọn).
            ViewBag.FilterGardens = gardens
                .OrderBy(g => g.Name)
                .Select(g => new KeyValuePair<int, string>(g.Id, g.Name))
                .ToList();
            return View(parcels.Select(ToParcel).ToList());
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to load parcels from IGMS WebApi");
            TempData["ErrorMessage"] = "Chưa tải được danh sách lô vì máy chủ dữ liệu chưa phản hồi. Vui lòng tải lại trang sau ít phút.";
            ViewBag.SelectedGardenId = gardenId;
            ViewBag.SelectedGardenName = null;
            ViewBag.OwnedGardens = Array.Empty<Garden>();
            return View(new List<Parcel>());
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetParcelFarmer(int id, string? farmerId, long? expectedAssignmentId,
        int? returnGardenId, bool unassignedOnly, string? filterFarmerId, CancellationToken ct)
    {
        try
        {
            using var response = await CreateApiClient().PutAsJsonAsync($"api/parcels/{id}/farmer-assignment",
                new SetParcelFarmerRequest(farmerId, expectedAssignmentId), ct);
            if (response.IsSuccessStatusCode)
                TempData["SuccessMessage"] = "Đã lưu phân công lô.";
            else
                TempData["ErrorMessage"] = response.StatusCode switch
                {
                    System.Net.HttpStatusCode.Conflict => "Phân công đã thay đổi. Kiểm tra danh sách và thử lại.",
                    System.Net.HttpStatusCode.UnprocessableEntity => "Chọn Farmer đang hoạt động trong cùng vườn.",
                    _ => "Không thể cập nhật phân công của lô này."
                };
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogWarning(ex, "Unable to update assignment for parcel {ParcelId}", id);
            TempData["ErrorMessage"] = "Chưa lưu được phân công vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại.";
        }
        return RedirectToAction(nameof(Parcels), new { gardenId = returnGardenId, unassignedOnly, farmerId = filterFarmerId });
    }

    /// <summary>Assigns (or unassigns, when farmerId is empty) several parcels of one garden to one farmer.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkSetParcelFarmer(int[] parcelIds, string? farmerId,
        int? returnGardenId, bool unassignedOnly, string? filterFarmerId, CancellationToken ct)
    {
        var back = RedirectToAction(nameof(Parcels), new { gardenId = returnGardenId, unassignedOnly, farmerId = filterFarmerId });
        if (parcelIds is not { Length: > 0 })
        {
            TempData["ErrorMessage"] = "Chưa chọn lô nào.";
            return back;
        }

        try
        {
            using var client = CreateApiClient();
            var managed = await client.GetFromJsonAsync<List<ParcelResponseDto>>("api/parcels", ct) ?? new();
            var selected = managed.Where(p => parcelIds.Contains(p.Id)).ToList();
            if (selected.Count == 0)
            {
                TempData["ErrorMessage"] = "Không tìm thấy lô đã chọn trong các vườn bạn quản lý.";
                return back;
            }
            if (selected.Select(p => p.GardenId).Distinct().Count() > 1)
            {
                TempData["ErrorMessage"] = "Chỉ giao nhiều lô cùng lúc khi các lô thuộc cùng một vườn.";
                return back;
            }

            var target = string.IsNullOrWhiteSpace(farmerId) ? null : farmerId;
            var succeeded = 0;
            var failed = new List<string>();
            foreach (var parcel in selected)
            {
                if (parcel.FarmerAssignment is { IsEffective: true } current && current.FarmerId == target)
                {
                    succeeded++;
                    continue;
                }
                using var response = await client.PutAsJsonAsync($"api/parcels/{parcel.Id}/farmer-assignment",
                    new SetParcelFarmerRequest(target, parcel.FarmerAssignment?.Id), ct);
                if (response.IsSuccessStatusCode) succeeded++;
                else failed.Add(parcel.Name);
            }

            if (failed.Count == 0)
                TempData["SuccessMessage"] = target == null
                    ? $"Đã bỏ giao {succeeded} lô."
                    : $"Đã giao {succeeded} lô cho nông hộ.";
            else
                TempData["ErrorMessage"] = $"Đã cập nhật {succeeded} lô; chưa cập nhật được: {string.Join(", ", failed)}. Tải lại trang và thử lại.";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogWarning(ex, "Unable to bulk update parcel assignments");
            TempData["ErrorMessage"] = "Chưa lưu được phân công vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại.";
        }
        return back;
    }

    [HttpGet]
    public async Task<IActionResult> ParcelClimate(int parcelId, DateOnly? date, string? tab, CancellationToken ct)
    {
        var day = date ?? DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        if (day.Year is < 2000 or > 2100) return BadRequest();

        var managedGardens = GetScopedGardens();
        var header = await _context.Parcels.AsNoTracking()
            .Where(p => p.Id == parcelId && !p.IsDeleted && managedGardens.Any(g => g.Id == p.GardenId))
            .Select(p => new ParcelClimateHeader(
                p.Id, p.Name, p.GardenId, p.Garden.Name, p.AreaSquareMeters, p.PlantCount, p.IrrigationThreshold, p.CultivationStatus,
                p.Devices.Where(d => !d.IsDeleted).OrderBy(d => d.DeviceCode)
                    .Select(d => new ParcelClimateDevice(d.Id, d.DeviceCode, d.DeviceType)).ToList()))
            .SingleOrDefaultAsync(ct);
        if (header == null) return NotFound();

        var activeTab = tab switch
        {
            "alerts" => "alerts",
            "profile" => "profile",
            "disease" => "disease",
            _ => date.HasValue ? "profile" : "analytics"
        };
        var diseaseRecords = await _context.ParcelDiseaseRecords.AsNoTracking()
            .Where(record => record.ParcelId == parcelId && !record.IsDeleted)
            .OrderBy(record => record.Status == IGMS.Domain.Ginseng.DiseaseRecordStatuses.Resolved)
            .ThenByDescending(record => record.DetectedOn).ThenByDescending(record => record.Id)
            .ToListAsync(ct);
        // Lô có ít nhất một thiết bị dùng quy tắc mẫu theo giai đoạn thì xem là tưới tự động theo giai đoạn.
        var parcelIrrigationMode = await _context.Devices.AsNoTracking()
            .AnyAsync(device => device.ParcelId == parcelId && !device.IsDeleted
                && device.IrrigationRule != null && !device.IrrigationRule.IsDeleted && device.IrrigationRule.GrowthStage != null, ct)
            ? IGMS.Domain.Ginseng.ParcelIrrigationModes.Auto
            : IGMS.Domain.Ginseng.ParcelIrrigationModes.Manual;
        var hasActiveAutoIrrigation = await _context.Devices.AsNoTracking()
            .AnyAsync(device => device.ParcelId == parcelId && !device.IsDeleted && device.Status == "Active"
                && !device.DeviceCode.StartsWith(DemoDevice.CodePrefix)
                && (device.DeviceType == null || device.DeviceType != "Actuator")
                && device.IrrigationRule != null && !device.IrrigationRule.IsDeleted && device.IrrigationRule.IsEnabled, ct);
        var hasDiseaseLock = await _context.IrrigationHolds.AsNoTracking()
            .AnyAsync(hold => hold.ParcelId == parcelId && hold.EndedAt == null
                && hold.GuardType == IGMS.Domain.Ginseng.IrrigationGuardTypes.DiseaseLock, ct);

        // Threshold profiles come from WebApi. A failure there must not hide the analytics and alert tabs.
        IReadOnlyList<ParcelClimateProfile> profiles = [];
        ParcelClimateDaily? daily = null;
        string? profileError = null;
        try
        {
            using var client = CreateApiClient();
            var path = $"api/parcels/{parcelId}/climate";
            using var response = await client.GetAsync($"{path}/profiles", ct);
            if (response.IsSuccessStatusCode)
            {
                profiles = await response.Content.ReadFromJsonAsync<List<ParcelClimateProfile>>(cancellationToken: ct) ?? [];
                daily = await client.GetFromJsonAsync<ParcelClimateDaily>($"{path}/daily?date={day:yyyy-MM-dd}", ct);
            }
            else
            {
                profileError = "Chưa đọc được hồ sơ ngưỡng khí hậu của lô này. Vui lòng tải lại trang.";
            }
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogWarning(ex, "Unable to load climate profile for parcel {ParcelId}", parcelId);
            profileError = "Chưa tải được hồ sơ ngưỡng khí hậu vì máy chủ dữ liệu chưa phản hồi.";
        }

        return View(new ParcelClimateViewModel(parcelId, day, profiles, daily, header, activeTab, profileError,
            diseaseRecords, parcelIrrigationMode, hasActiveAutoIrrigation, hasDiseaseLock));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveParcelClimate(int parcelId, ParcelClimateProfileRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Kiểm tra các trường bắt buộc và phạm vi giá trị của hồ sơ.";
            return RedirectToAction(nameof(ParcelClimate), new { parcelId, tab = "profile" });
        }
        try
        {
            using var client = CreateApiClient();
            using var response = await client.PostAsJsonAsync($"api/parcels/{parcelId}/climate/profiles", request, ct);
            if (response.IsSuccessStatusCode)
            {
                TempData["SuccessMessage"] = "Đã lưu phiên bản hồ sơ khí hậu.";
                var scopeNotifier = HttpContext.RequestServices.GetService<IGMS.WebAdmin.Services.RealtimeScopeNotifier>();
                if (scopeNotifier != null)
                    await scopeNotifier.NotifyParcelsAsync([parcelId], "climate_updated", "Ngưỡng vi khí hậu của lô bạn phụ trách vừa được cập nhật.", ct);
            }
            else if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return NotFound();
            else
                TempData["ErrorMessage"] = "Không lưu được hồ sơ. Kiểm tra nguồn HTTPS, thứ tự ngưỡng và khoảng mất mẫu.";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogWarning(ex, "Unable to save climate profile for parcel {ParcelId}", parcelId);
            TempData["ErrorMessage"] = "Chưa lưu được hồ sơ ngưỡng vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại.";
        }
        return RedirectToAction(nameof(ParcelClimate), new { parcelId, tab = "profile" });
    }

    /// <summary>
    /// Task 3: Dynamic IoT Nodes list with telemetry state
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Nodes(int? gardenId, int? parcelId, int? deviceId)
    {
        List<GardenResponseDto> gardens;
        List<ParcelResponseDto> parcels;
        var deviceRecords = new Dictionary<int, (ParcelDeviceDto Device, string GardenName, string? ParcelName)>();
        try
        {
            var client = CreateApiClient();
            gardens = await client.GetFromJsonAsync<List<GardenResponseDto>>("api/gardens") ?? new();
            parcels = await client.GetFromJsonAsync<List<ParcelResponseDto>>("api/parcels") ?? new();

            // Parcels API includes devices already attached to each parcel. Add unassigned
            // devices from the same authorized API scope so the Nodes page matches Parcels.
            foreach (var parcel in parcels)
            {
                foreach (var device in parcel.Devices)
                    deviceRecords[device.Id] = (device, parcel.GardenName, parcel.Name);
            }

            foreach (var garden in gardens)
            {
                var unassignedDevices = await client.GetFromJsonAsync<List<ParcelDeviceDto>>(
                    $"api/devices/assignable?gardenId={garden.Id}") ?? new();
                foreach (var device in unassignedDevices)
                    deviceRecords.TryAdd(device.Id, (device, garden.Name, null));
            }
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to load managed devices from IGMS WebApi");
            TempData["ErrorMessage"] = "Chưa tải được thông tin thiết bị vì máy chủ dữ liệu chưa phản hồi. Vui lòng tải lại trang; nếu vẫn lỗi, hãy đăng nhập lại.";
            return View(new List<DeviceNodeViewModel>());
        }

        var authorizedDevices = deviceRecords.Values.AsEnumerable();
        if (gardenId.HasValue) authorizedDevices = authorizedDevices.Where(d => d.Device.GardenId == gardenId.Value);
        if (parcelId.HasValue) authorizedDevices = authorizedDevices.Where(d => d.Device.ParcelId == parcelId.Value);
        if (deviceId.HasValue) authorizedDevices = authorizedDevices.Where(d => d.Device.Id == deviceId.Value);
        var devices = authorizedDevices
            .OrderBy(d => d.GardenName)
            .ThenBy(d => d.ParcelName)
            .ThenBy(d => d.Device.DeviceCode)
            .ToList();

        if ((gardenId.HasValue || parcelId.HasValue || deviceId.HasValue) && devices.Count == 0) return NotFound();

        var deviceCodes = devices.Select(d => d.Device.DeviceCode).ToList();

        // Get latest telemetry records
        var latestTelemetry = await _context.TelemetryLogs
            .Where(t => deviceCodes.Contains(t.DeviceId))
            .GroupBy(t => t.DeviceId)
            .Select(g => g.OrderByDescending(t => t.Timestamp).FirstOrDefault())
            .ToListAsync();

        var telemetryMap = latestTelemetry.Where(t => t != null).ToDictionary(t => t!.DeviceId, t => t!);

        var nodeModels = devices.Select(record =>
        {
            var d = record.Device;
            telemetryMap.TryGetValue(d.DeviceCode, out var tel);
            return new DeviceNodeViewModel
            {
                Id = d.Id,
                GardenId = d.GardenId,
                GardenName = record.GardenName,
                ParcelId = d.ParcelId,
                ParcelName = record.ParcelName,
                DeviceCode = d.DeviceCode,
                DeviceType = d.DeviceType ?? "SensorNode",
                Status = d.Status,
                InstallDate = d.InstallDate,
                FirmwareVersion = DemoDevice.IsDemo(d.DeviceCode) ? string.Empty : d.FirmwareVersion ?? "v1.2.4-esp32",
                Description = d.Description,
                LastSoilMoisture = tel?.SoilMoisture,
                LastTemp = tel?.AirTemp,
                LastHumidity = tel?.AirHumidity,
                LastLightLux = tel?.LightLux,
                BatteryPct = tel?.BatteryPct,
                RssiDbm = tel?.RssiDbm,
                LastSeen = tel?.Timestamp,
                DataSource = tel?.DataSource ?? "Unknown",
                IsOnline = MonitoringRules.IsOnline(tel?.Timestamp, DateTime.UtcNow)
            };
        }).ToList();

        var scopedDeviceIds = nodeModels.Select(node => node.Id).ToArray();
        var deviceStates = await GetScopedDevices()
            .Where(device => scopedDeviceIds.Contains(device.Id))
            .Select(device => new
            {
                device.Id,
                device.IrrigationRuleId,
                RuleName = device.IrrigationRule != null && device.IrrigationRule.OwnerUserId == CurrentUserId
                    ? device.IrrigationRule.RuleName
                    : null,
                device.HardwareSwitchMode,
                device.HardwareLightStatus,
                device.HardwarePumpStatus,
                device.HardwareStateUpdatedAt,
                device.LightThresholdLow,
                device.LightThresholdHigh,
                device.IsAutoLightEnabled
            })
            .ToDictionaryAsync(device => device.Id);
        foreach (var node in nodeModels)
        {
            if (!deviceStates.TryGetValue(node.Id, out var deviceState)) continue;
            var (lightLow, lightHigh) = DeviceConfigPayloads.NormalizeLightThresholds(deviceState.LightThresholdLow, deviceState.LightThresholdHigh);
            node.AppliedRuleId = deviceState.IrrigationRuleId;
            node.AppliedRuleName = deviceState.RuleName;
            node.SwitchMode = MonitoringRules.NormalizeSwitchMode(deviceState.HardwareSwitchMode) ?? "AUTO";
            node.LightStatus = MonitoringRules.NormalizeRelayStatus(deviceState.HardwareLightStatus) ?? "OFF";
            node.HardwarePumpStatus = deviceState.HardwarePumpStatus;
            node.HardwareStateUpdatedAt = deviceState.HardwareStateUpdatedAt;
            node.LightThresholdLow = lightLow;
            node.LightThresholdHigh = lightHigh;
            node.IsAutoLightEnabled = deviceState.IsAutoLightEnabled;
        }

        ViewBag.SelectedGardenId = gardenId;
        ViewBag.SelectedParcelId = parcelId;
        ViewBag.SelectedDeviceId = deviceId;
        ViewBag.SelectedGardenName = devices.Count > 0 ? devices[0].GardenName : null;
        ViewBag.SelectedParcelName = devices.Count > 0 ? devices[0].ParcelName : null;
        var configuration = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        ViewBag.WebApiHubBaseUrl = configuration["WebApi:HubBaseUrl"] ?? configuration["WebApi:BaseUrl"] ?? "http://localhost:5033";
        ViewBag.ManagedGardenIds = gardens.Select(g => g.Id).ToList();
        var ruleEntities = await GetOwnedIrrigationRules()
            .Include(rule => rule.Devices.Where(device => !device.IsDeleted)).ThenInclude(device => device.Garden)
            .Include(rule => rule.Devices.Where(device => !device.IsDeleted)).ThenInclude(device => device.Parcel)
            .OrderBy(rule => rule.RuleName)
            .ToListAsync();
        ViewBag.AvailableRules = ruleEntities.Select(ToRuleViewModel).ToList();
        ViewBag.ActuatorTypes = _actuatorTypes;
        ViewBag.OwnedGardens = gardens.Select(g => new Garden
        {
            Id = g.Id,
            Name = g.Name,
            Location = g.Location,
            ElevationMeters = g.ElevationMeters,
            MediaPath = g.MediaPath
        }).ToList();
        ViewBag.OwnedParcels = parcels.Select(ToParcel).ToList();
        ViewBag.DeviceHolds = await GetDeviceHoldTextsAsync(nodeModels.Select(node => node.Id).ToList());
        ViewBag.IrrigatingSeconds = await GetIrrigatingSecondsAsync(nodeModels);
        return View(nodeModels);
    }

    /// <summary>
    /// Số giây tưới còn lại của từng thiết bị (0 = không tưới), theo lệnh tưới mới nhất của thiết bị,
    /// cùng quy tắc MonitoringRules.IsIrrigating với trang Tổng quan (tưới tay và tưới tự động, mọi người dùng).
    /// </summary>
    private async Task<Dictionary<int, int>> GetIrrigatingSecondsAsync(IReadOnlyCollection<DeviceNodeViewModel> nodes)
    {
        var result = new Dictionary<int, int>();
        if (nodes.Count == 0) return result;
        var gardenIds = nodes.Select(node => node.GardenId).Distinct().ToList();
        var deviceCodes = nodes.Select(node => node.DeviceCode).Distinct().ToList();
        var latestCommands = await _context.IrrigationCommandLogs.AsNoTracking()
            .Where(command => !command.IsDeleted && command.RelayId == 1 && gardenIds.Contains(command.GardenId) && deviceCodes.Contains(command.DeviceId))
            .GroupBy(command => new { command.GardenId, command.DeviceId })
            .Select(group => group.OrderByDescending(command => command.CommandSentAt).First())
            .ToListAsync();
        var nowUtc = DateTime.UtcNow;
        foreach (var node in nodes)
        {
            var command = latestCommands.FirstOrDefault(item => item.GardenId == node.GardenId && item.DeviceId == node.DeviceCode);
            var pumpState = OperationalReporting.ResolvePumpState(node.IsOnline, command, node.HardwarePumpStatus, node.HardwareStateUpdatedAt, nowUtc);
            node.PumpStatus = pumpState.PumpStatus;
            if (pumpState.IsIrrigating && pumpState.RemainingSec > 0)
                result[node.Id] = pumpState.RemainingSec;
        }
        return result;
    }

    /// <summary>
    /// Telemetry history for one managed device. "today" is the Vietnam calendar day.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> DeviceHistory(int id, string range = "15m")
    {
        var device = await FindScopedDeviceAsync(id);
        if (device == null) return NotFound();

        var from = HistoryRangeStartUtc(range);
        var query = DeviceHistoryQuery(device, from);
        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(t => t.Timestamp)
            .Take(50)
            .Select(t => new
            {
                timestamp = t.Timestamp,
                soilMoisture = t.SoilMoisture,
                airTemp = t.AirTemp,
                airHumidity = t.AirHumidity,
                lightLux = t.LightLux,
                batteryPct = t.BatteryPct,
                rssiDbm = t.RssiDbm
            })
            .ToListAsync();

        var bucketMinutes = range == "today" ? 10 : range == "1h" ? 2 : 1;
        var series = await query
            .GroupBy(t => EF.Functions.DateDiffMinute(from, t.Timestamp) / bucketMinutes)
            .Select(g => new
            {
                bucket = g.Key,
                timestamp = g.Min(t => t.Timestamp),
                soilMoisture = g.Average(t => (double)t.SoilMoisture),
                airTemp = g.Average(t => (double)t.AirTemp)
            })
            .OrderBy(g => g.bucket)
            .ToListAsync();

        return Json(new { deviceCode = device.DeviceCode, range = NormalizeHistoryRange(range), total, rows, series });
    }

    [HttpGet]
    public async Task<IActionResult> DeviceHistoryCsv(int id, string range = "15m")
    {
        var device = await FindScopedDeviceAsync(id);
        if (device == null) return NotFound();

        var from = HistoryRangeStartUtc(range);
        var rows = await DeviceHistoryQuery(device, from)
            .OrderBy(t => t.Timestamp)
            .Take(8000)
            .Select(t => new
            {
                t.Timestamp,
                t.SoilMoisture,
                t.AirTemp,
                t.AirHumidity,
                t.LightLux,
                t.BatteryPct,
                t.RssiDbm
            })
            .ToListAsync();

        var csv = new StringBuilder();
        // Thời gian ghi theo UTC (ISO 8601, hậu tố Z), không phụ thuộc múi giờ của máy chủ.
        csv.AppendLine("Thoi gian (UTC),Am dat (%),Nhiet do (C),Am khong khi (%),Anh sang (lux),Pin (%),RSSI (dBm)");
        foreach (var row in rows)
        {
            var utc = DateTime.SpecifyKind(row.Timestamp, DateTimeKind.Utc);
            csv.Append(utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)).Append(',')
                .Append(row.SoilMoisture.ToString("F1", CultureInfo.InvariantCulture)).Append(',')
                .Append(row.AirTemp.ToString("F1", CultureInfo.InvariantCulture)).Append(',')
                .Append(row.AirHumidity.ToString("F1", CultureInfo.InvariantCulture)).Append(',')
                .Append(row.LightLux.ToString("F0", CultureInfo.InvariantCulture)).Append(',')
                .Append(row.BatteryPct.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(row.RssiDbm.ToString(CultureInfo.InvariantCulture))
                .AppendLine();
        }

        var fileName = $"{device.DeviceCode}-{NormalizeHistoryRange(range)}.csv";
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(bytes, "text/csv", fileName);
    }

    private async Task<Device?> FindScopedDeviceAsync(int id) =>
        await GetScopedDevices().AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);

    private IQueryable<TelemetryLog> DeviceHistoryQuery(Device device, DateTime fromUtc) =>
        _context.TelemetryLogs.AsNoTracking()
            .Where(t => !t.IsDeleted && t.DeviceId == device.DeviceCode && t.GardenId == device.GardenId && t.Timestamp >= fromUtc);

    private static string NormalizeHistoryRange(string? range) =>
        range is "1h" or "today" ? range : "15m";

    private static DateTime HistoryRangeStartUtc(string? range)
    {
        var now = DateTime.UtcNow;
        return NormalizeHistoryRange(range) switch
        {
            "1h" => now.AddHours(-1),
            "today" => DateTime.SpecifyKind(now.AddHours(7).Date.AddHours(-7), DateTimeKind.Utc),
            _ => now.AddMinutes(-15)
        };
    }

    /// <summary>
    /// Task 4: Dynamic AutoIrrigation Rule Engine list
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveDeviceNode(int? id, string deviceCode, int gardenId, int? parcelId, string deviceType, string? firmwareVersion, string? description, int? appliedRuleId)
    {
        var trimmedCode = deviceCode?.Trim() ?? string.Empty;
        var isEdit = id.HasValue && id.Value > 0;
        var targetModal = isEdit ? $"#editDeviceModal-{id!.Value}" : "#addDeviceModal";

        // Lỗi của form thiết bị chỉ hiện trong hộp thoại (lỗi mã thiết bị: ngay dưới ô mã), không bật thêm toast hay khung đầu trang.
        void StoreFormState(string errorMessage, bool isCodeError = false)
        {
            TempData["DeviceModalError"] = errorMessage;
            TempData["DeviceForm_CodeError"] = isCodeError ? "1" : "0";
            TempData["DeviceForm_OpenModal"] = targetModal;
            TempData["DeviceForm_Code"] = trimmedCode;
            TempData["DeviceForm_GardenId"] = gardenId;
            TempData["DeviceForm_ParcelId"] = parcelId;
            TempData["DeviceForm_Type"] = deviceType;
            TempData["DeviceForm_Firmware"] = firmwareVersion;
            TempData["DeviceForm_Desc"] = description;
            TempData["DeviceForm_RuleId"] = appliedRuleId;
        }

        if (string.IsNullOrWhiteSpace(trimmedCode))
        {
            StoreFormState("Vui lòng nhập mã thiết bị, ví dụ ESP32_ZONE_A_01.", isCodeError: true);
            return RedirectToAction(nameof(Nodes));
        }

        // Kiểm tra xem mã thiết bị đã tồn tại trong hệ thống chưa (chỉ mục Unique IX_Devices_DeviceCode trên bảng Devices)
        var duplicateExists = await _context.Devices
            .AnyAsync(d => d.DeviceCode == trimmedCode && (!isEdit || d.Id != id!.Value));

        if (duplicateExists)
        {
            StoreFormState($"Mã {trimmedCode} đã được dùng cho một thiết bị khác. Hãy nhập mã khác.", isCodeError: true);
            return RedirectToAction(nameof(Nodes));
        }

        // Kiểm tra vườn sâm hợp lệ
        var gardenExists = await GetScopedGardens().AnyAsync(g => g.Id == gardenId);
        if (!gardenExists)
        {
            StoreFormState("Vườn sâm được chọn không tồn tại hoặc đã ngừng hoạt động.");
            return RedirectToAction(nameof(Nodes));
        }

        // Kiểm tra lô canh tác (nếu có gán)
        int? finalParcelId = null;
        if (parcelId.HasValue && parcelId.Value > 0)
        {
            var parcelValid = await GetScopedParcels().AnyAsync(p => p.Id == parcelId.Value && p.GardenId == gardenId);
            if (!parcelValid)
            {
                StoreFormState("Lô canh tác được chọn không hợp lệ hoặc không thuộc vườn sâm này.");
                return RedirectToAction(nameof(Nodes));
            }
            finalParcelId = parcelId.Value;
        }

        int? finalRuleId = appliedRuleId is > 0 ? appliedRuleId : null;
        if (finalRuleId.HasValue && !await GetOwnedIrrigationRules().AnyAsync(rule => rule.Id == finalRuleId.Value))
        {
            StoreFormState("Quy tắc được chọn không tồn tại hoặc không thuộc quyền quản lý của bạn.");
            return RedirectToAction(nameof(Nodes));
        }

        var previousDeviceState = isEdit
            ? await GetScopedDevices().Where(device => device.Id == id!.Value).Select(device => new { device.IrrigationRuleId, device.ParcelId }).FirstOrDefaultAsync()
            : null;
        var previousRuleId = previousDeviceState?.IrrigationRuleId;
        var previousParcelId = previousDeviceState?.ParcelId;
        if (previousRuleId.HasValue && previousRuleId != finalRuleId)
        {
            var previousRule = await GetOwnedIrrigationRules().FirstOrDefaultAsync(rule => rule.Id == previousRuleId.Value);
            if (previousRule?.IsEnabled == true)
            {
                var existingDevice = await GetScopedDevices().FirstOrDefaultAsync(device => device.Id == id!.Value);
                if (existingDevice != null)
                    await PublishRuleDisableToDeviceAsync(ToRuleViewModel(previousRule), existingDevice);
            }
        }

        var savedSuccessfully = false;
        try
        {
            if (isEdit)
            {
                var device = await GetScopedDevices().FirstOrDefaultAsync(d => d.Id == id!.Value);
                if (device == null)
                {
                    TempData["ErrorMessage"] = "Không tìm thấy thiết bị cần chỉnh sửa.";
                    return RedirectToAction(nameof(Nodes));
                }

                device.DeviceCode = trimmedCode;
                device.GardenId = gardenId;
                device.ParcelId = finalParcelId;
                device.IrrigationRuleId = finalRuleId;
                device.DeviceType = string.IsNullOrWhiteSpace(deviceType) ? "ESP32" : deviceType.Trim();
                device.FirmwareVersion = string.IsNullOrWhiteSpace(firmwareVersion) ? null : firmwareVersion.Trim();
                device.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
                device.UpdatedAt = DateTime.UtcNow;
                device.UpdatedBy = CurrentUserId;

                await _context.SaveChangesAsync();
                savedSuccessfully = true;

                TempData["SuccessMessage"] = $"Đã cập nhật thông tin thiết bị: {trimmedCode}";
            }
            else
            {
                var newDevice = new Device
                {
                    GardenId = gardenId,
                    ParcelId = finalParcelId,
                    IrrigationRuleId = finalRuleId,
                    DeviceCode = trimmedCode,
                    DeviceType = string.IsNullOrWhiteSpace(deviceType) ? "ESP32" : deviceType.Trim(),
                    FirmwareVersion = string.IsNullOrWhiteSpace(firmwareVersion) ? "v1.2.4-esp32" : firmwareVersion.Trim(),
                    Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                    Status = "Active",
                    InstallDate = DateTime.UtcNow,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = CurrentUserId
                };
                _context.Devices.Add(newDevice);
                await _context.SaveChangesAsync();
                savedSuccessfully = true;

                TempData["SuccessMessage"] = finalRuleId.HasValue
                    ? $"Đã thêm thiết bị {trimmedCode} và gán quy tắc tưới."
                    : $"Đã thêm thiết bị {trimmedCode}. Thiết bị đang ở trạng thái chưa gán quy tắc.";
            }
        }
        catch (DbUpdateException ex)
        {
            _context.ChangeTracker.Clear();
            _logger.LogWarning(ex, "Lỗi cập nhật CSDL khi lưu thiết bị {DeviceCode}", trimmedCode);
            var isUniqueConstraint = ex.InnerException?.Message.Contains("IX_Devices_DeviceCode", StringComparison.OrdinalIgnoreCase) == true
                || ex.Message.Contains("IX_Devices_DeviceCode", StringComparison.OrdinalIgnoreCase);

            if (isUniqueConstraint)
            {
                StoreFormState($"Mã {trimmedCode} đã được dùng cho một thiết bị khác. Hãy nhập mã khác.", isCodeError: true);
            }
            else
            {
                StoreFormState("Chưa lưu được thiết bị vì dữ liệu vừa bị thay đổi ở nơi khác. Hãy tải lại trang rồi thử lại.");
            }
        }
        catch (Exception ex)
        {
            _context.ChangeTracker.Clear();
            _logger.LogError(ex, "Lỗi khi lưu thiết bị {DeviceCode}", trimmedCode);
            StoreFormState("Chưa lưu được thiết bị do lỗi hệ thống. Dữ liệu chưa bị thay đổi; vui lòng thử lại, nếu vẫn lỗi hãy báo quản trị hệ thống.");
        }

        if (!savedSuccessfully)
            return RedirectToAction(nameof(Nodes));

        if (finalRuleId.HasValue && finalRuleId != previousRuleId)
        {
            var assignedRule = await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, finalRuleId.Value);
            if (assignedRule?.IsEnabled == true)
            {
                var ruleViewModel = ToRuleViewModel(assignedRule);
                await PublishRuleConfigToMqttAsync(ruleViewModel);
                assignedRule.IsSynced = ruleViewModel.IsSynced;
                assignedRule.LastSyncedAt = ruleViewModel.LastSyncedAt;
                await _context.SaveChangesAsync();
            }
        }

        if (previousRuleId.HasValue && previousRuleId != finalRuleId)
        {
            var previousRule = await GetOwnedIrrigationRules().FirstOrDefaultAsync(rule => rule.Id == previousRuleId.Value);
            if (previousRule != null && !await GetScopedDevices().AnyAsync(device => device.IrrigationRuleId == previousRule.Id))
            {
                previousRule.IsEnabled = false;
                previousRule.IsSynced = false;
                previousRule.UpdatedAt = DateTime.UtcNow;
                previousRule.UpdatedBy = CurrentUserId;
                await _context.SaveChangesAsync();
            }
        }

        var scopeNotifier = HttpContext.RequestServices.GetService<IGMS.WebAdmin.Services.RealtimeScopeNotifier>();
        if (scopeNotifier != null)
        {
            await scopeNotifier.NotifyParcelsAsync(
                [previousParcelId, finalParcelId],
                "device_updated",
                $"Thiết bị {trimmedCode} trong lô bạn phụ trách vừa được cập nhật.");
        }

        return RedirectToAction(nameof(Nodes));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteDeviceNode(int id)
    {
        try
        {
            var device = await GetScopedDevices().FirstOrDefaultAsync(d => d.Id == id);
            if (device != null)
            {
                var previousRuleId = device.IrrigationRuleId;
                if (previousRuleId.HasValue)
                {
                    var previousRule = await GetOwnedIrrigationRules().FirstOrDefaultAsync(rule => rule.Id == previousRuleId.Value);
                    if (previousRule?.IsEnabled == true)
                        await PublishRuleDisableToDeviceAsync(ToRuleViewModel(previousRule), device);
                }
                var deletedParcelId = device.ParcelId;
                device.IsDeleted = true;
                device.IrrigationRuleId = null;
                device.UpdatedAt = DateTime.UtcNow;
                device.UpdatedBy = CurrentUserId;
                await _context.SaveChangesAsync();

                var scopeNotifier = HttpContext.RequestServices.GetService<IGMS.WebAdmin.Services.RealtimeScopeNotifier>();
                if (scopeNotifier != null && deletedParcelId.HasValue)
                {
                    await scopeNotifier.NotifyParcelsAsync(
                        [deletedParcelId],
                        "device_deleted",
                        $"Thiết bị {device.DeviceCode} vừa bị gỡ khỏi lô bạn phụ trách.");
                }

                if (previousRuleId.HasValue)
                {
                    var previousRule = await GetOwnedIrrigationRules().FirstOrDefaultAsync(rule => rule.Id == previousRuleId.Value);
                    if (previousRule != null && !await GetScopedDevices().AnyAsync(item => item.IrrigationRuleId == previousRule.Id))
                    {
                        previousRule.IsEnabled = false;
                        previousRule.IsSynced = false;
                        previousRule.UpdatedAt = DateTime.UtcNow;
                        previousRule.UpdatedBy = CurrentUserId;
                        await _context.SaveChangesAsync();
                    }
                }
                TempData["SuccessMessage"] = $"Đã xóa nút thiết bị IoT: {device.DeviceCode}";
            }
        }
        catch (Exception ex)
        {
            _context.ChangeTracker.Clear();
            _logger.LogError(ex, "Lỗi khi xóa thiết bị IoT #{Id}", id);
            TempData["ErrorMessage"] = "Chưa xóa được thiết bị do lỗi hệ thống. Vui lòng thử lại, nếu vẫn lỗi hãy báo quản trị hệ thống.";
        }
        return RedirectToAction(nameof(Nodes));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignRuleToDeviceNode(int deviceId, int? ruleId)
    {
        var device = await GetScopedDevices().FirstOrDefaultAsync(item => item.Id == deviceId);
        if (device == null) return NotFound();
        var previousRuleId = device.IrrigationRuleId;
        if (previousRuleId.HasValue && previousRuleId != ruleId)
        {
            var previousRule = await GetOwnedIrrigationRules().FirstOrDefaultAsync(item => item.Id == previousRuleId.Value);
            if (previousRule?.IsEnabled == true)
                await PublishRuleDisableToDeviceAsync(ToRuleViewModel(previousRule), device);
        }

        IrrigationRule? rule = null;
        if (ruleId is > 0)
        {
            rule = await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, ruleId.Value);
            if (rule == null)
            {
                TempData["ErrorMessage"] = "Quy tắc được chọn không tồn tại hoặc không thuộc quyền quản lý của bạn.";
                return RedirectToAction(nameof(Nodes));
            }
        }

        device.IrrigationRuleId = rule?.Id;
        device.UpdatedAt = DateTime.UtcNow;
        device.UpdatedBy = CurrentUserId;
        await _context.SaveChangesAsync();

        if (previousRuleId.HasValue && previousRuleId != device.IrrigationRuleId)
        {
            var previousRule = await GetOwnedIrrigationRules().FirstOrDefaultAsync(item => item.Id == previousRuleId.Value);
            if (previousRule != null && !await GetScopedDevices().AnyAsync(item => item.IrrigationRuleId == previousRule.Id))
            {
                previousRule.IsEnabled = false;
                previousRule.IsSynced = false;
                previousRule.UpdatedAt = DateTime.UtcNow;
                previousRule.UpdatedBy = CurrentUserId;
                await _context.SaveChangesAsync();
            }
        }

        if (rule == null)
        {
            TempData["SuccessMessage"] = "Đã hủy gán quy tắc cho thiết bị.";
        }
        else
        {
            if (rule.IsEnabled)
            {
                var refreshedRule = await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, rule.Id);
                if (refreshedRule != null)
                {
                    var viewModel = ToRuleViewModel(refreshedRule);
                    await PublishRuleConfigToMqttAsync(viewModel);
                    refreshedRule.IsSynced = viewModel.IsSynced;
                    refreshedRule.LastSyncedAt = viewModel.LastSyncedAt;
                    await _context.SaveChangesAsync();
                }
            }
            TempData["SuccessMessage"] = $"Đã gán quy tắc '{rule.RuleName}' cho thiết bị.";
        }
        return RedirectToAction(nameof(Nodes));
    }

    public async Task<IActionResult> AutoIrrigation(int? deviceId)
    {
        var ownedGardens = await GetScopedGardens().ToListAsync();
        var ownedParcels = await GetScopedParcels().ToListAsync();
        var activeDevices = await GetScopedDevices()
            .Where(d => d.Status == "Active" && !d.DeviceCode.StartsWith(DemoDevice.CodePrefix)
                && (d.DeviceType == null || d.DeviceType != "Actuator"))
            .Include(d => d.Garden)
            .Include(d => d.Parcel)
            .Include(d => d.IrrigationRule)
            .OrderBy(d => d.Garden.Name).ThenBy(d => d.Parcel!.Name).ThenBy(d => d.DeviceCode)
            .ToListAsync();

        var ruleEntities = await GetOwnedIrrigationRules()
            .Include(rule => rule.Devices.Where(device => !device.IsDeleted)).ThenInclude(device => device.Garden)
            .Include(rule => rule.Devices.Where(device => !device.IsDeleted)).ThenInclude(device => device.Parcel)
            .OrderBy(rule => rule.RuleName)
            .AsNoTracking()
            .ToListAsync();

        ViewBag.OwnedGardens = ownedGardens;
        ViewBag.OwnedParcels = ownedParcels;
        ViewBag.ActuatorTypes = _actuatorTypes;
        ViewBag.ActiveDevices = activeDevices;
        ViewBag.PreselectedDeviceId = deviceId.HasValue && activeDevices.Any(device => device.Id == deviceId.Value)
            ? deviceId.Value
            : (int?)null;

        ViewBag.Ginseng = await BuildGinsengPageAsync();
        return View(ruleEntities.Select(ToRuleViewModel).ToList());
    }

    private async Task PublishRuleConfigToMqttAsync(AutoIrrigationRuleViewModel rule)
    {
        var targetIds = rule.TargetDeviceIds.Distinct().ToList();
        if (targetIds.Count == 0)
        {
            rule.IsSynced = false;
            return;
        }
        var devices = await GetScopedDevices()
            .Where(d => d.Status == "Active" && (d.DeviceType == null || d.DeviceType != "Actuator")
                && targetIds.Contains(d.Id) && d.IrrigationRuleId == rule.Id)
            .Include(d => d.Garden)
            .ToListAsync();
        if (devices.Count == 0)
        {
            rule.IsSynced = false;
            _logger.LogWarning("Không tìm thấy thiết bị đang hoạt động trong phạm vi được quản lý cho quy tắc {RuleId}", rule.Id);
            return;
        }

        // Thiết bị đang bị tạm dừng tưới để phòng bệnh giữ is_auto=false cho đến khi hết nguy cơ.
        var deviceIdsToPublish = devices.Select(device => device.Id).ToList();
        var heldDeviceIds = await _context.IrrigationHolds.AsNoTracking()
            .Where(hold => hold.EndedAt == null && deviceIdsToPublish.Contains(hold.DeviceId))
            .Select(hold => hold.DeviceId)
            .ToListAsync();

        var allPublished = true;
        foreach (var device in devices)
        {
            try
            {
                var configPayload = DeviceConfigPayloads.ForRule(
                    rule.Id,
                    device.DeviceCode,
                    rule.DryThreshold,
                    rule.WetThreshold,
                    rule.PumpDurationSeconds,
                    rule.CooldownSeconds,
                    rule.IsEnabled && !heldDeviceIds.Contains(device.Id),
                    device.LightThresholdLow,
                    device.LightThresholdHigh,
                    device.IsAutoLightEnabled);
                await _mqttService.PublishDeviceConfigAsync(device.GardenId, device.DeviceCode, configPayload);
                _logger.LogInformation("Đã đồng bộ cấu hình quy tắc {RuleId} qua MQTT xuống thiết bị {DeviceId}", rule.Id, device.DeviceCode);
            }
            catch (Exception ex)
            {
                allPublished = false;
                _logger.LogError(ex, "Lỗi khi gửi cấu hình quy tắc {RuleId} xuống thiết bị {DeviceId}", rule.Id, device.DeviceCode);
            }
        }

        rule.IsSynced = allPublished;
        if (allPublished) rule.LastSyncedAt = DateTime.UtcNow;
    }

    private async Task PublishRuleDisableToDeviceAsync(AutoIrrigationRuleViewModel rule, Device device)
    {
        try
        {
            var configPayload = DeviceConfigPayloads.ForRule(
                rule.Id,
                device.DeviceCode,
                rule.DryThreshold,
                rule.WetThreshold,
                rule.PumpDurationSeconds,
                rule.CooldownSeconds,
                isAuto: false,
                device.LightThresholdLow,
                device.LightThresholdHigh,
                device.IsAutoLightEnabled);
            await _mqttService.PublishDeviceConfigAsync(device.GardenId, device.DeviceCode, configPayload);
            _logger.LogInformation("Đã gửi lệnh tắt quy tắc {RuleId} trước khi bỏ thiết bị {DeviceCode}", rule.Id, device.DeviceCode);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không gửi được lệnh tắt quy tắc {RuleId} tới thiết bị {DeviceCode}", rule.Id, device.DeviceCode);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRule(AutoIrrigationRuleViewModel input, int[]? selectedDeviceIds, bool confirmReassignment = false, bool enableAfterAssign = false)
    {
        var ruleName = input.RuleName?.Trim() ?? string.Empty;
        if (ruleName.Length == 0 || ruleName.Length > 200
            || input.DryThreshold is < 0 or > 100
            || input.WetThreshold is < 0 or > 100
            || input.DryThreshold >= input.WetThreshold
            || input.PumpDurationSeconds is < 5 or > 300
            || input.CooldownSeconds is < 10 or > 600)
        {
            TempData["ErrorMessage"] = DescribeRuleInputError(ruleName, input.DryThreshold, input.WetThreshold, input.PumpDurationSeconds, input.CooldownSeconds);
            return RedirectToAction(nameof(AutoIrrigation));
        }

        var requestedIds = selectedDeviceIds?.Where(id => id > 0).Distinct().ToList() ?? new List<int>();
        var devices = requestedIds.Count == 0
            ? new List<Device>()
            : await GetScopedDevices()
                .Where(device => device.Status == "Active"
                    && (device.DeviceType == null || device.DeviceType != "Actuator")
                    && requestedIds.Contains(device.Id))
                .Include(device => device.Garden)
                .Include(device => device.Parcel)
                .Include(device => device.IrrigationRule)
                .ToListAsync();
        if (devices.Count != requestedIds.Count)
        {
            TempData["ErrorMessage"] = "Một hoặc nhiều thiết bị không còn hoạt động hoặc nằm ngoài phạm vi quản lý.";
            return RedirectToAction(nameof(AutoIrrigation));
        }

        var rule = input.Id > 0
            ? await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, input.Id)
            : null;
        if (input.Id > 0 && rule == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy quy tắc trong phạm vi quản lý của bạn.";
            return RedirectToAction(nameof(AutoIrrigation));
        }

        var conflictingDevices = devices
            .Where(device => device.IrrigationRuleId.HasValue && device.IrrigationRuleId != rule?.Id)
            .ToList();
        if (conflictingDevices.Any(device => device.IrrigationRule?.OwnerUserId != CurrentUserId))
        {
            TempData["ErrorMessage"] = "Một thiết bị đang gắn với quy tắc ngoài quyền quản lý của bạn và không thể chuyển.";
            return RedirectToAction(nameof(AutoIrrigation));
        }
        if (conflictingDevices.Count > 0 && !confirmReassignment)
        {
            TempData["ErrorMessage"] = $"Thiết bị {string.Join(", ", conflictingDevices.Select(device => device.DeviceCode))} đã có quy tắc. Hãy xác nhận chuyển thiết bị sang quy tắc này.";
            return RedirectToAction(nameof(AutoIrrigation));
        }

        var selectedActuator = _actuatorTypes.FirstOrDefault(item => item.Id == input.ActuatorTypeId) ?? _actuatorTypes[0];
        var dryThreshold = input.DryThreshold;
        var wetThreshold = input.WetThreshold;
        var oldRuleIds = conflictingDevices.Select(device => device.IrrigationRuleId!.Value).Distinct().ToList();
        var oldRuleTargets = oldRuleIds.Count == 0
            ? new List<IrrigationRule>()
            : await GetOwnedIrrigationRules().Where(item => oldRuleIds.Contains(item.Id)).ToListAsync();
        var previousRuleConfig = rule == null ? null : ToRuleViewModel(rule);

        var isNewRule = rule == null;
        rule ??= new IrrigationRule
        {
            OwnerUserId = CurrentUserId,
            CreatedBy = CurrentUserId,
            CreatedAt = DateTime.UtcNow,
            IsEnabled = requestedIds.Count > 0
        };
        rule.RuleName = ruleName;
        rule.SensorMetric = input.SensorMetric ?? "SoilMoisture";
        rule.Operator = input.Operator ?? "<";
        rule.ThresholdValue = dryThreshold;
        rule.DryThreshold = dryThreshold;
        rule.WetThreshold = wetThreshold;
        rule.PumpDurationSeconds = input.PumpDurationSeconds;
        rule.CooldownSeconds = input.CooldownSeconds;
        rule.ActuatorTypeId = selectedActuator.Id;
        rule.TargetActuatorTypeName = selectedActuator.Name;
        rule.TargetActuator = selectedActuator.Name;
        rule.RelayId = selectedActuator.DefaultRelayId;
        rule.ScheduleType = string.IsNullOrWhiteSpace(input.ScheduleType) ? "Tự Động 24/7 (AI Guard)" : input.ScheduleType.Trim();
        rule.UpdatedAt = DateTime.UtcNow;
        rule.UpdatedBy = CurrentUserId;
        if (requestedIds.Count == 0)
        {
            rule.IsEnabled = false;
            rule.IsSynced = false;
        }
        else if (enableAfterAssign)
        {
            rule.IsEnabled = true;
        }

        if (isNewRule) _context.IrrigationRules.Add(rule);
        await _context.SaveChangesAsync();

        var previouslyAssignedDeviceIds = await _context.Devices
            .Where(device => device.IrrigationRuleId == rule.Id && !device.IsDeleted)
            .Select(device => device.Id)
            .ToListAsync();
        var selectedSet = requestedIds.ToHashSet();
        var removedIds = previouslyAssignedDeviceIds.Where(deviceId => !selectedSet.Contains(deviceId)).ToArray();
        if (removedIds.Length > 0)
        {
            var removedDevices = await _context.Devices.Where(device => removedIds.Contains(device.Id)).ToListAsync();
            foreach (var device in removedDevices)
            {
                if (previousRuleConfig?.IsEnabled == true)
                    await PublishRuleDisableToDeviceAsync(previousRuleConfig, device);
                device.IrrigationRuleId = null;
                device.UpdatedAt = DateTime.UtcNow;
                device.UpdatedBy = CurrentUserId;
            }
        }

        foreach (var device in devices)
        {
            if (device.IrrigationRule?.IsEnabled == true)
                await PublishRuleDisableToDeviceAsync(ToRuleViewModel(device.IrrigationRule), device);
            device.IrrigationRuleId = rule.Id;
            device.UpdatedAt = DateTime.UtcNow;
            device.UpdatedBy = CurrentUserId;
        }
        await _context.SaveChangesAsync();

        foreach (var oldRule in oldRuleTargets)
        {
            if (!await _context.Devices.AnyAsync(device => !device.IsDeleted && device.IrrigationRuleId == oldRule.Id))
            {
                oldRule.IsEnabled = false;
                oldRule.IsSynced = false;
                oldRule.UpdatedAt = DateTime.UtcNow;
                oldRule.UpdatedBy = CurrentUserId;
            }
        }

        if (requestedIds.Count == 0)
        {
            TempData["SuccessMessage"] = $"Đã lưu quy tắc '{ruleName}' ở trạng thái chưa gán thiết bị. Quy tắc chưa được kích hoạt.";
        }
        else if (rule.IsEnabled)
        {
            var ruleViewModel = ToRuleViewModel(await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, rule.Id) ?? rule);
            await PublishRuleConfigToMqttAsync(ruleViewModel);
            rule.IsSynced = ruleViewModel.IsSynced;
            rule.LastSyncedAt = ruleViewModel.LastSyncedAt;
            TempData[rule.IsSynced ? "SuccessMessage" : "ErrorMessage"] = rule.IsSynced
                ? $"Đã {(isNewRule ? "tạo" : "cập nhật")} quy tắc '{ruleName}' và đồng bộ tới {requestedIds.Count} thiết bị."
                : $"Đã lưu quy tắc '{ruleName}', nhưng chưa đồng bộ được tới tất cả thiết bị.";
        }
        else
        {
            TempData["SuccessMessage"] = $"Đã cập nhật quy tắc '{ruleName}'. Quy tắc đang tạm dừng.";
        }

        await _context.SaveChangesAsync();
        return RedirectToAction(nameof(AutoIrrigation));
    }

    private static IrrigationRuleDeviceTargetViewModel ToRuleDeviceTarget(Device device) => new()
    {
        DeviceId = device.Id,
        DeviceCode = device.DeviceCode,
        DeviceType = device.DeviceType ?? "SensorNode",
        GardenId = device.GardenId,
        GardenName = device.Garden?.Name ?? "Vườn chưa xác định",
        ParcelId = device.ParcelId,
        ParcelName = device.Parcel?.Name
    };

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleRule(int id)
    {
        var entity = await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, id);
        var rule = entity == null ? null : ToRuleViewModel(entity);
        if (rule != null)
        {
            if (!rule.IsEnabled && rule.TargetDeviceIds.Count == 0)
            {
                TempData["ErrorMessage"] = "Chưa thể kích hoạt quy tắc vì chưa gán thiết bị.";
                return RedirectToAction(nameof(AutoIrrigation));
            }

            rule.IsEnabled = !rule.IsEnabled;
            await PublishRuleConfigToMqttAsync(rule);
            entity!.IsEnabled = rule.IsEnabled;
            entity.IsSynced = rule.IsSynced;
            entity.LastSyncedAt = rule.LastSyncedAt;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedBy = CurrentUserId;
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = rule.IsSynced
                ? $"Đã {(rule.IsEnabled ? "kích hoạt" : "tạm ngừng")} quy tắc '{rule.RuleName}' và đồng bộ tới {rule.TargetDeviceIds.Count} thiết bị."
                : $"Đã {(rule.IsEnabled ? "kích hoạt" : "tạm ngừng")} quy tắc '{rule.RuleName}', nhưng chưa đồng bộ được tới tất cả thiết bị.";
        }
        return RedirectToAction(nameof(AutoIrrigation));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncRule(int id)
    {
        var entity = await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, id);
        if (entity != null)
        {
            var rule = ToRuleViewModel(entity);
            if (rule.TargetDeviceIds.Count == 0)
            {
                TempData["ErrorMessage"] = "Quy tắc chưa gán thiết bị nên chưa có cấu hình để đồng bộ.";
                return RedirectToAction(nameof(AutoIrrigation));
            }
            await PublishRuleConfigToMqttAsync(rule);
            entity.IsSynced = rule.IsSynced;
            entity.LastSyncedAt = rule.LastSyncedAt;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedBy = CurrentUserId;
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = rule.IsSynced
                ? $"Đã đồng bộ quy tắc '{rule.RuleName}' tới {rule.TargetDeviceIds.Count} thiết bị."
                : $"Chưa đồng bộ được quy tắc '{rule.RuleName}' tới tất cả thiết bị. Kiểm tra kết nối MQTT và trạng thái thiết bị.";
        }
        return RedirectToAction(nameof(AutoIrrigation));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteRule(int id)
    {
        var rule = await LoadOwnedIrrigationRuleAsync(_context, CurrentUserId, id);
        if (rule != null)
        {
            var ruleViewModel = ToRuleViewModel(rule);
            if (rule.IsEnabled && ruleViewModel.TargetDeviceIds.Count > 0)
            {
                ruleViewModel.IsEnabled = false;
                await PublishRuleConfigToMqttAsync(ruleViewModel);
            }

            foreach (var device in rule.Devices)
            {
                device.IrrigationRuleId = null;
                device.UpdatedAt = DateTime.UtcNow;
                device.UpdatedBy = CurrentUserId;
            }
            rule.IsEnabled = false;
            rule.IsDeleted = true;
            rule.IsSynced = false;
            rule.UpdatedAt = DateTime.UtcNow;
            rule.UpdatedBy = CurrentUserId;
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "Đã xóa quy tắc tưới tự động.";
        }
        return RedirectToAction(nameof(AutoIrrigation));
    }

    [HttpGet]
    public async Task<IActionResult> Reports(int? gardenId, int days = 30, CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid || days is not (7 or 30 or 90))
        {
            // Link cũ hoặc gõ tay sai tham số: đưa về báo cáo 30 ngày và báo nhẹ, không hiện trang lỗi thô.
            TempData["WarningMessage"] = "Báo cáo chỉ hỗ trợ 7, 30 hoặc 90 ngày. Đã chuyển sang báo cáo 30 ngày.";
            return RedirectToAction(nameof(Reports), new { gardenId = ModelState.IsValid ? gardenId : null, days = 30 });
        }

        var gardens = await GetScopedGardens().AsNoTracking()
            .OrderBy(g => g.Name).ThenBy(g => g.Id)
            .Select(g => new ReportGardenOption(g.Id, g.Name))
            .ToListAsync(cancellationToken);
        if (gardenId.HasValue && gardens.All(g => g.Id != gardenId.Value))
            return NotFound();

        var gardenIds = gardens.Where(g => !gardenId.HasValue || g.Id == gardenId.Value)
            .Select(g => g.Id).ToArray();

        // The report uses Vietnam calendar days. The database stores UTC timestamps.
        const int vietnamOffsetHours = 7;
        var endUtc = DateTime.UtcNow;
        var localToday = endUtc.AddHours(vietnamOffsetHours).Date;
        var localStart = localToday.AddDays(1 - days);
        var startUtc = localStart.AddHours(-vietnamOffsetHours);

        var daily = await _context.TelemetryLogs.AsNoTracking()
            .Where(t => !t.IsDeleted && gardenIds.Contains(t.GardenId) && t.DataSource == "Device"
                && t.Timestamp >= startUtc && t.Timestamp < endUtc)
            .GroupBy(t => t.Timestamp.AddHours(vietnamOffsetHours).Date)
            .Select(g => new DailyFarmReading(g.Key, g.LongCount(),
                g.Average(t => (double?)t.SoilMoisture),
                g.Average(t => (double?)t.AirTemp),
                g.Average(t => (double?)t.AirHumidity)))
            .ToListAsync(cancellationToken);

        var alertQuery = _context.AlertLogs.AsNoTracking()
            .Where(a => !a.IsDeleted && gardenIds.Contains(a.GardenId)
                && a.TriggeredAt >= startUtc && a.TriggeredAt < endUtc);
        var commandQuery = _context.IrrigationCommandLogs.AsNoTracking()
            .Where(c => !c.IsDeleted && gardenIds.Contains(c.GardenId)
                && c.CommandSentAt >= startUtc && c.CommandSentAt < endUtc);
        var byDay = daily.ToDictionary(row => row.Date);
        var count = daily.Sum(row => row.Count);

        return View(new FarmManagerReportViewModel
        {
            Gardens = gardens,
            SelectedGardenId = gardenId,
            Days = days,
            LocalStart = localStart,
            LocalEnd = localToday,
            TotalTelemetryPoints = count,
            AvgSoilMoisture = count == 0 ? null : daily.Sum(row => row.SoilMoisture * row.Count) / count,
            AvgAirTemp = count == 0 ? null : daily.Sum(row => row.AirTemp * row.Count) / count,
            AvgAirHumidity = count == 0 ? null : daily.Sum(row => row.AirHumidity * row.Count) / count,
            DailyReadings = Enumerable.Range(0, days).Select(offset =>
            {
                var date = localStart.AddDays(offset);
                return byDay.GetValueOrDefault(date) ?? new DailyFarmReading(date, 0, null, null, null);
            }).ToList(),
            AlertCount = await alertQuery.CountAsync(cancellationToken),
            AcknowledgedAlertCount = await alertQuery.CountAsync(a => a.IsAcknowledged, cancellationToken),
            CommandCount = await commandQuery.CountAsync(cancellationToken),
            Alerts = await alertQuery.OrderByDescending(a => a.TriggeredAt).ThenByDescending(a => a.Id)
                .Take(10).ToListAsync(cancellationToken),
            RecentCommands = await commandQuery.OrderByDescending(c => c.CommandSentAt).ThenByDescending(c => c.Id)
                .Take(10).ToListAsync(cancellationToken)
        });
    }

    [HttpGet]
    public async Task<IActionResult> ReportAlerts(
        int? gardenId,
        int days = 30,
        bool? acknowledged = null,
        string? severity = null,
        string? q = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (days is not (7 or 30 or 90)) days = 30;
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 5, 50);

        var gardens = await GetScopedGardens().AsNoTracking()
            .Select(g => new { g.Id, g.Name })
            .ToListAsync(cancellationToken);
        if (gardenId.HasValue && gardens.All(g => g.Id != gardenId.Value))
            return NotFound();

        var gardenIds = gardens.Where(g => !gardenId.HasValue || g.Id == gardenId.Value).Select(g => g.Id).ToArray();
        var gardenNames = gardens.ToDictionary(g => g.Id, g => g.Name);

        const int vietnamOffsetHours = 7;
        var endUtc = DateTime.UtcNow;
        var localStart = endUtc.AddHours(vietnamOffsetHours).Date.AddDays(1 - days);
        var startUtc = localStart.AddHours(-vietnamOffsetHours);

        var baseQuery = _context.AlertLogs.AsNoTracking()
            .Where(a => !a.IsDeleted && gardenIds.Contains(a.GardenId)
                && a.TriggeredAt >= startUtc && a.TriggeredAt < endUtc);

        var allCount = await baseQuery.CountAsync(cancellationToken);
        var ackCount = await baseQuery.CountAsync(a => a.IsAcknowledged, cancellationToken);
        var openCount = allCount - ackCount;

        var filtered = baseQuery;
        if (acknowledged.HasValue)
            filtered = filtered.Where(a => a.IsAcknowledged == acknowledged.Value);

        var sev = (severity ?? string.Empty).Trim().ToLowerInvariant();
        if (sev == "critical")
            filtered = filtered.Where(a => a.Severity == "Critical" || a.Severity == "Danger" || a.Severity == "High");
        else if (sev == "warning")
            filtered = filtered.Where(a => a.Severity == "Warning" || a.Severity == "Medium");
        else if (sev == "info")
            filtered = filtered.Where(a => a.Severity != "Critical" && a.Severity != "Danger" && a.Severity != "High"
                && a.Severity != "Warning" && a.Severity != "Medium");

        var keyword = (q ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            var matchedTypes = new[]
            {
                "DeviceOffline", "HighTemperature", "AirTemperatureHigh", "LowTemperature", "AirTemperatureLow",
                "LowSoilMoisture", "SoilMoistureLow", "HighSoilMoisture", "SoilMoistureHigh",
                "LowHumidity", "AirHumidityLow", "HighHumidity", "AirHumidityHigh",
                "LightLow", "LightHigh", "BatteryLow", "RssiWeak"
            }
            .Where(t => FarmManagerReportLocalization.AlertTypeLabel(t).Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .ToArray();

            var matchedGardenIds = gardens
                .Where(g => g.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .Select(g => g.Id)
                .ToArray();

            filtered = filtered.Where(a =>
                (a.DeviceId != null && a.DeviceId.Contains(keyword))
                || a.AlertType.Contains(keyword)
                || a.Message.Contains(keyword)
                || (matchedTypes.Length > 0 && matchedTypes.Contains(a.AlertType))
                || (matchedGardenIds.Length > 0 && matchedGardenIds.Contains(a.GardenId)));
        }

        var totalCount = await filtered.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        if (page > totalPages) page = totalPages;

        var rows = await filtered
            .OrderByDescending(a => a.TriggeredAt).ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return Json(new
        {
            page,
            pageSize,
            totalCount,
            totalPages,
            allCount,
            openCount,
            acknowledgedCount = ackCount,
            items = rows.Select(a =>
            {
                var badge = FarmManagerReportLocalization.SeverityDisplay(a.Severity);
                return new
                {
                    id = a.Id,
                    timeLabel = a.TriggeredAt.AddHours(vietnamOffsetHours).ToString("dd/MM HH:mm"),
                    gardenName = gardenNames.GetValueOrDefault(a.GardenId, $"Vườn #{a.GardenId}"),
                    deviceId = a.DeviceId ?? string.Empty,
                    alertTypeLabel = FarmManagerReportLocalization.AlertTypeLabel(a.AlertType),
                    message = FarmManagerReportLocalization.FormatAlertMessage(a.Message),
                    severityLabel = badge.Label,
                    severityTone = badge.Tone,
                    isAcknowledged = a.IsAcknowledged
                };
            })
        });
    }

    [HttpGet]
    public async Task<IActionResult> ReportCommands(
        int? gardenId,
        int days = 30,
        string? source = null,
        string? status = null,
        string? q = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (days is not (7 or 30 or 90)) days = 30;
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 5, 50);

        var gardens = await GetScopedGardens().AsNoTracking()
            .Select(g => new { g.Id, g.Name })
            .ToListAsync(cancellationToken);
        if (gardenId.HasValue && gardens.All(g => g.Id != gardenId.Value))
            return NotFound();

        var gardenIds = gardens.Where(g => !gardenId.HasValue || g.Id == gardenId.Value).Select(g => g.Id).ToArray();
        var gardenNames = gardens.ToDictionary(g => g.Id, g => g.Name);

        const int vietnamOffsetHours = 7;
        var endUtc = DateTime.UtcNow;
        var localStart = endUtc.AddHours(vietnamOffsetHours).Date.AddDays(1 - days);
        var startUtc = localStart.AddHours(-vietnamOffsetHours);

        var baseQuery = _context.IrrigationCommandLogs.AsNoTracking()
            .Where(c => !c.IsDeleted && gardenIds.Contains(c.GardenId)
                && c.CommandSentAt >= startUtc && c.CommandSentAt < endUtc);

        var allCount = await baseQuery.CountAsync(cancellationToken);
        var manualCount = await baseQuery.CountAsync(c => c.CommandSource == "Manual", cancellationToken);
        var autoCount = await baseQuery.CountAsync(c => c.CommandSource == "Automatic", cancellationToken);

        var filtered = baseQuery;
        var src = (source ?? string.Empty).Trim();
        if (string.Equals(src, "Manual", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(c => c.CommandSource == "Manual");
        else if (string.Equals(src, "Automatic", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(c => c.CommandSource == "Automatic");

        var st = (status ?? string.Empty).Trim().ToLowerInvariant();
        if (st == "ok")
            filtered = filtered.Where(c => c.Status == "COMPLETED" || c.Status == "Acknowledged" || c.Status == "SUCCESS");
        else if (st == "pending")
            filtered = filtered.Where(c => c.Status == "Pending" || c.Status == "SENT" || c.Status == "DeliveryUnknown");
        else if (st == "failed")
            filtered = filtered.Where(c => c.Status == "FAILED" || c.Status == "TIMEOUT");

        var keyword = (q ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            var wantsOn = keyword.Contains("bật", StringComparison.OrdinalIgnoreCase)
                || string.Equals(keyword, "on", StringComparison.OrdinalIgnoreCase);
            var wantsOff = keyword.Contains("tắt", StringComparison.OrdinalIgnoreCase)
                || string.Equals(keyword, "off", StringComparison.OrdinalIgnoreCase);
            var matchedGardenIds = gardens
                .Where(g => g.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .Select(g => g.Id)
                .ToArray();

            filtered = filtered.Where(c =>
                c.DeviceId.Contains(keyword)
                || c.CommandId.Contains(keyword)
                || c.Action.Contains(keyword)
                || (wantsOn && c.Action == "ON")
                || (wantsOff && c.Action == "OFF")
                || (matchedGardenIds.Length > 0 && matchedGardenIds.Contains(c.GardenId)));
        }

        var totalCount = await filtered.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        if (page > totalPages) page = totalPages;

        var rows = await filtered
            .OrderByDescending(c => c.CommandSentAt).ThenByDescending(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return Json(new
        {
            page,
            pageSize,
            totalCount,
            totalPages,
            allCount,
            manualCount,
            autoCount,
            items = rows.Select(c =>
            {
                var badge = FarmManagerReportLocalization.CommandStatusDisplay(c.Status);
                return new
                {
                    id = c.Id,
                    timeLabel = c.CommandSentAt.AddHours(vietnamOffsetHours).ToString("dd/MM HH:mm"),
                    gardenName = gardenNames.GetValueOrDefault(c.GardenId, $"Vườn #{c.GardenId}"),
                    deviceId = c.DeviceId,
                    action = c.Action,
                    durationSec = c.DurationSec,
                    commandSource = c.CommandSource,
                    statusLabel = badge.Label,
                    statusTone = badge.Tone,
                    statusIcon = badge.Icon
                };
            })
        });
    }

    #endregion

    #region Manager analytics (overview dashboard and parcel climate page)

    private ManagerScopeActor ReportActor => new(CurrentUserId, User.IsInRole("SystemAdmin"));

    [HttpGet]
    public async Task<IActionResult> AnalyticsScope([FromServices] IManagerReportService reports, CancellationToken ct)
        => Json(await reports.GetScopeAsync(ReportActor, ct));

    [HttpGet]
    public async Task<IActionResult> AnalyticsSummary(DateTime from, DateTime to, int? gardenId, int? parcelId,
        [FromServices] IManagerReportService reports, CancellationToken ct)
    {
        var query = new ManagerReportQuery(from, to, gardenId, parcelId);
        if (query.Validate() is string error) return BadRequest(new { message = error });
        var result = await reports.GetSummaryAsync(ReportActor, query, ct);
        return result == null ? NotFound(new { message = "Vườn hoặc lô không thuộc phạm vi quản lý." }) : Json(result);
    }

    [HttpGet]
    public async Task<IActionResult> AnalyticsSeries(DateTime from, DateTime to, int? gardenId, int? parcelId,
        [FromServices] IManagerReportService reports, CancellationToken ct)
    {
        var query = new ManagerReportQuery(from, to, gardenId, parcelId);
        if (query.Validate() is string error) return BadRequest(new { message = error });
        var result = await reports.GetSeriesAsync(ReportActor, query, ct);
        return result == null ? NotFound(new { message = "Vườn hoặc lô không thuộc phạm vi quản lý." }) : Json(result);
    }

    [HttpGet]
    public async Task<IActionResult> ParcelAlerts(int parcelId, bool? acknowledged, string? q,
        [FromServices] IManagerReportService reports, int page = 1, int pageSize = 10, CancellationToken ct = default)
    {
        var result = await reports.GetParcelAlertsAsync(ReportActor, parcelId, acknowledged, q, page, pageSize, ct);
        return result == null ? NotFound(new { message = "Lô không thuộc phạm vi quản lý." }) : Json(result);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AcknowledgeParcelAlert(int parcelId, long id,
        [FromServices] IManagerReportService reports,
        [FromServices] IGMS.WebAdmin.Services.RealtimeScopeNotifier realtime,
        bool resolved = true, CancellationToken ct = default)
    {
        if (!await reports.SetParcelAlertAcknowledgedAsync(ReportActor, parcelId, id, resolved, ct))
            return NotFound();
        await realtime.NotifyParcelUpdatedAsync(parcelId, ct);
        return NoContent();
    }

    /// <summary>Trang Tổng quan: mọi thiết bị của mọi lô trong phạm vi, kèm số đo mới nhất, kết nối, trạng thái tưới, cảnh báo, bệnh hại.</summary>
    [HttpGet]
    public async Task<IActionResult> MonitoringOverview([FromServices] IManagerReportService reports, CancellationToken ct)
        => Json(await reports.GetMonitoringOverviewAsync(ReportActor, ct));

    /// <summary>Cảnh báo và bệnh hại mới nhất của mọi lô. filter: open | disease | all.</summary>
    [HttpGet]
    public async Task<IActionResult> RecentIncidents(string? filter, [FromServices] IManagerReportService reports, int take = 5, CancellationToken ct = default)
        => Json(await reports.GetRecentIncidentsAsync(ReportActor, filter, take, ct));

    /// <summary>Đánh dấu đã xử lý (hoặc mở lại) một cảnh báo bất kỳ trong phạm vi quản lý.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AcknowledgeAlert(long id, [FromServices] IManagerReportService reports, bool resolved = true, CancellationToken ct = default)
        => await reports.SetAlertAcknowledgedAsync(ReportActor, id, resolved, ct) ? NoContent() : NotFound();

    #endregion

    #region CRUD Actions with Tenant Enforcement

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(104857600)]
    [RequestFormLimits(MultipartBodyLengthLimit = 104857600)]
    public async Task<IActionResult> SaveGarden([Bind(Prefix = "")] GardenUpsertDto request, int? id, string? elevationInput,
        string? latitudeInput, string? longitudeInput, IFormFile? mediaFile,
        [FromServices] IGMS.WebAdmin.Services.GardenGeocodingService geocoding)
    {
        if (!TryParseVietnameseElevation(elevationInput, out var elevationMeters, out var elevationError))
        {
            TempData["ErrorMessage"] = elevationError;
            return RedirectToAction(nameof(Gardens));
        }

        request.ElevationMeters = elevationMeters;

        // Coordinates are posted as text and parsed culture-independently, so "15.0624" is never
        // misread as 150624 when the server runs with a Vietnamese culture.
        if (!TryParseCoordinate(latitudeInput, out var latitude) || !TryParseCoordinate(longitudeInput, out var longitude))
        {
            TempData["ErrorMessage"] = "Tọa độ không hợp lệ. Hãy chọn vị trí trên bản đồ hoặc nhập số thập phân, ví dụ 15.0624 và 107.9781.";
            return RedirectToAction(nameof(Gardens));
        }

        var locationError = GardenLocationRules.Validate(latitude, longitude);
        if (locationError != null)
        {
            TempData["ErrorMessage"] = locationError;
            return RedirectToAction(nameof(Gardens));
        }

        request.Latitude = latitude;
        request.Longitude = longitude;

        // A pinned garden without typed address still gets a readable address (best effort).
        if (string.IsNullOrWhiteSpace(request.Location) && latitude.HasValue && longitude.HasValue)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(HttpContext.RequestAborted);
                timeout.CancelAfter(TimeSpan.FromSeconds(6));
                request.Location = (await geocoding.ReverseAsync(latitude.Value, longitude.Value, timeout.Token))?.Address;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                _logger.LogWarning(ex, "Could not fill garden address from coordinates");
            }
        }

        if (mediaFile is { Length: > 0 })
        {
            if (!IsAllowedGardenMedia(mediaFile) || mediaFile.Length > 100 * 1024 * 1024)
            {
                TempData["ErrorMessage"] = "Chỉ nhận ảnh JPG, PNG, WEBP, GIF hoặc video MP4, WEBM, MOV tối đa 100 MB.";
                return RedirectToAction(nameof(Gardens));
            }
        }

        request.Name = EntityNameRules.Normalize(request.Name);
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = FirstModelError() ?? "Thông tin vườn chưa hợp lệ. Hãy kiểm tra tên và các trường đã nhập.";
            return RedirectToAction(nameof(Gardens));
        }

        try
        {
            using var client = CreateApiClient();
            if (id.HasValue)
            {
                var existingGarden = await client.GetFromJsonAsync<GardenResponseDto>($"api/gardens/{id.Value}");
                if (existingGarden == null) return NotFound();
                request.MediaPath = existingGarden.MediaPath;
            }

            if (mediaFile is { Length: > 0 })
                request.MediaPath = await SaveGardenMediaAsync(mediaFile);

            using var response = id.HasValue
                ? await client.PutAsJsonAsync($"api/gardens/{id.Value}", request)
                : await client.PostAsJsonAsync("api/gardens", request);
            if (!response.IsSuccessStatusCode)
                TempData["ErrorMessage"] = await GetApiErrorAsync(response, id.HasValue ? "Không thể cập nhật vườn." : "Không thể tạo vườn.");
            else
                TempData["SuccessMessage"] = id.HasValue ? "Đã cập nhật vườn sâm." : "Đã tạo vườn sâm.";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to save garden through IGMS WebApi");
            TempData["ErrorMessage"] = "Vườn chưa được lưu vì máy chủ dữ liệu chưa phản hồi. Kiểm tra mạng rồi thử lại sau ít phút.";
        }

        return RedirectToAction(nameof(Gardens));
    }

    /// <summary>Checks an address and returns its coordinates. Used by the garden form when Google Maps is not configured.</summary>
    [HttpGet]
    public async Task<IActionResult> GeocodeAddress(string? q, [FromServices] IGMS.WebAdmin.Services.GardenGeocodingService geocoding, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 3 || q.Length > 500)
            return BadRequest(new { message = "Địa chỉ cần từ 3 đến 500 ký tự." });
        try
        {
            var results = (await geocoding.SearchAsync(q, 5, cancellationToken))
                .Where(result => GardenLocationRules.Validate(result.Latitude, result.Longitude) == null)
                .Select(result => new
                {
                    latitude = result.Latitude,
                    longitude = result.Longitude,
                    address = result.Address,
                    matchLevel = result.MatchLevel,
                    approximate = result.Approximate
                })
                .ToList();
            if (results.Count == 0)
                return NotFound(new { message = "Không tìm thấy địa chỉ này ở Việt Nam." });
            return Json(new { results });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(ex, "Address lookup failed");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Dịch vụ tra địa chỉ đang không phản hồi." });
        }
    }

    /// <summary>Returns a readable address for coordinates (e.g. after "Dùng vị trí hiện tại").</summary>
    [HttpGet]
    public async Task<IActionResult> ReverseGeocode(string? lat, string? lng, [FromServices] IGMS.WebAdmin.Services.GardenGeocodingService geocoding, CancellationToken cancellationToken)
    {
        if (!TryParseCoordinate(lat, out var latitude) || !TryParseCoordinate(lng, out var longitude)
            || !latitude.HasValue || !longitude.HasValue || GardenLocationRules.Validate(latitude, longitude) != null)
            return BadRequest(new { message = "Tọa độ không hợp lệ." });
        try
        {
            var result = await geocoding.ReverseAsync(latitude.Value, longitude.Value, cancellationToken);
            return result == null
                ? NotFound(new { message = "Không có địa chỉ cho điểm này." })
                : Json(new { address = result.Address, hasHouseNumber = result.HasHouseNumber });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(ex, "Reverse address lookup failed");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Dịch vụ tra địa chỉ đang không phản hồi." });
        }
    }

    private static bool TryParseCoordinate(string? input, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(input)) return true;

        var normalized = input.Trim().Replace(',', '.');
        if (!double.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
            || double.IsNaN(parsed) || double.IsInfinity(parsed))
            return false;

        value = Math.Round(parsed, 7);
        return true;
    }

    private static bool IsAllowedGardenMedia(IFormFile file)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        return extension is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".mp4" or ".webm" or ".mov";
    }

    private static bool TryParseVietnameseElevation(string? input, out double? elevationMeters, out string? error)
    {
        elevationMeters = null;
        error = null;
        if (string.IsNullOrWhiteSpace(input)) return true;

        var value = input.Trim();
        var parts = value.Split(',');
        if (parts.Length > 2)
        {
            error = "Định dạng độ cao không hợp lệ. Dùng dấu phẩy cho phần thập phân, ví dụ 1024,4.";
            return false;
        }

        var integerPart = parts[0];
        var fractionPart = parts.Length == 2 ? parts[1] : null;
        static bool IsAsciiDigits(string text) => text.Length > 0 && text.All(character => character >= '0' && character <= '9');

        string normalizedInteger;
        if (integerPart.Contains('.'))
        {
            var groups = integerPart.Split('.');
            if (groups.Length < 2 || groups[0].Length > 3 || !IsAsciiDigits(groups[0]) || groups.Skip(1).Any(group => group.Length != 3 || !IsAsciiDigits(group)))
            {
                error = "Định dạng độ cao không hợp lệ. Dấu chấm chỉ phân nhóm hàng nghìn đủ 3 chữ số, ví dụ 1.024,4.";
                return false;
            }

            normalizedInteger = string.Concat(groups);
        }
        else
        {
            if (!IsAsciiDigits(integerPart))
            {
                error = "Định dạng độ cao không hợp lệ. Dùng dấu phẩy cho phần thập phân, ví dụ 1024,4.";
                return false;
            }

            normalizedInteger = integerPart;
        }

        if (fractionPart is not null && !IsAsciiDigits(fractionPart))
        {
            error = "Phần thập phân phải có chữ số sau dấu phẩy, ví dụ 1024,4.";
            return false;
        }

        var normalized = fractionPart is null ? normalizedInteger : $"{normalizedInteger}.{fractionPart}";
        if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
        {
            error = "Độ cao không hợp lệ. Hãy kiểm tra lại giá trị đã nhập.";
            return false;
        }

        if (EntityNameRules.ValidateElevation((double)parsed) is string rangeError)
        {
            error = rangeError;
            return false;
        }

        elevationMeters = (double)parsed;
        return true;
    }

    private async Task<string> SaveGardenMediaAsync(IFormFile mediaFile)
    {
        var extension = Path.GetExtension(mediaFile.FileName).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var webRoot = _webHostEnvironment.WebRootPath ?? Path.Combine(_webHostEnvironment.ContentRootPath, "wwwroot");
        var uploadDirectory = Path.Combine(webRoot, "uploads", "gardens");
        Directory.CreateDirectory(uploadDirectory);
        await using var output = System.IO.File.Create(Path.Combine(uploadDirectory, fileName));
        await mediaFile.CopyToAsync(output);
        return $"/uploads/gardens/{fileName}";
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateGarden(GardenUpsertDto garden)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Thông tin vườn chưa hợp lệ. Hãy kiểm tra tên và các trường đã nhập.";
            return RedirectToAction(nameof(Gardens));
        }

        try
        {
            using var response = await CreateApiClient().PostAsJsonAsync("api/gardens", garden);
            if (!response.IsSuccessStatusCode)
                TempData["ErrorMessage"] = await GetApiErrorAsync(response, "Không thể tạo vườn sâm.");
            else
                TempData["SuccessMessage"] = $"Đã tạo thành công vườn sâm: {garden.Name}";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to create garden through IGMS WebApi");
            TempData["ErrorMessage"] = "Vườn chưa được tạo vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại sau ít phút.";
        }
        return RedirectToAction(nameof(Gardens));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditGarden(int id, GardenUpsertDto garden)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Thông tin vườn chưa hợp lệ.";
            return RedirectToAction(nameof(Gardens));
        }

        try
        {
            using var response = await CreateApiClient().PutAsJsonAsync($"api/gardens/{id}", garden);
            if (!response.IsSuccessStatusCode)
                TempData["ErrorMessage"] = await GetApiErrorAsync(response, "Không thể cập nhật vườn sâm.");
            else
                TempData["SuccessMessage"] = $"Đã cập nhật vườn sâm: {garden.Name}";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to update garden through IGMS WebApi");
            TempData["ErrorMessage"] = "Vườn chưa được cập nhật vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại sau ít phút.";
        }
        return RedirectToAction(nameof(Gardens));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteGarden(int id)
    {
        try
        {
            using var response = await CreateApiClient().DeleteAsync($"api/gardens/{id}");
            if (!response.IsSuccessStatusCode)
                TempData["ErrorMessage"] = await GetApiErrorAsync(response, "Không thể xóa vườn sâm.");
            else
                TempData["SuccessMessage"] = "Đã xóa vườn cùng các lô và thiết bị trực thuộc.";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to delete garden through IGMS WebApi");
            TempData["ErrorMessage"] = "Vườn chưa được xóa vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại sau ít phút.";
        }
        return RedirectToAction(nameof(Gardens));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveParcel([Bind(Prefix = "")] ParcelUpsertDto request, int? id, int? returnGardenId, bool returnToParcels = false)
    {
        IActionResult ReturnToPage() => returnToParcels
            ? RedirectToAction(nameof(Parcels), new { gardenId = returnGardenId })
            : RedirectToAction(nameof(Gardens));

        request.Name = EntityNameRules.Normalize(request.Name);
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = FirstModelError() ?? "Thông tin lô chưa hợp lệ. Hãy kiểm tra tên, diện tích và ngưỡng tưới.";
            return ReturnToPage();
        }

        try
        {
            using var client = CreateApiClient();
            using var response = id.HasValue
                ? await client.PutAsJsonAsync($"api/parcels/{id.Value}", request)
                : await client.PostAsJsonAsync("api/parcels", request);
            if (!response.IsSuccessStatusCode)
                TempData["ErrorMessage"] = await GetApiErrorAsync(response, id.HasValue ? "Không thể cập nhật lô." : "Không thể tạo lô.");
            else
                TempData["SuccessMessage"] = id.HasValue ? "Đã lưu thay đổi lô canh tác." : "Đã thêm lô vào vườn.";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to save parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Lô chưa được lưu vì máy chủ dữ liệu chưa phản hồi. Kiểm tra mạng rồi thử lại sau ít phút.";
        }

        return ReturnToPage();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteManagedParcel(int id)
    {
        try
        {
            using var response = await CreateApiClient().DeleteAsync($"api/parcels/{id}");
            if (!response.IsSuccessStatusCode)
                TempData["ErrorMessage"] = await GetApiErrorAsync(response, "Không thể xóa lô.");
            else
                TempData["SuccessMessage"] = "Đã xóa lô canh tác.";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to delete parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Lô chưa được xóa vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại sau ít phút.";
        }
        return RedirectToAction(nameof(Gardens));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateParcel(Parcel parcel)
    {
        try
        {
            using var response = await CreateApiClient().PostAsJsonAsync("api/parcels", ToUpsert(parcel));
            if (!response.IsSuccessStatusCode)
            {
                TempData["ErrorMessage"] = await GetApiErrorAsync(response, "Không thể tạo lô canh tác.");
                return RedirectToAction(nameof(Parcels));
            }
            TempData["SuccessMessage"] = $"Đã tạo thành công lô canh tác: {parcel.Name}";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to create parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Lô chưa được tạo vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại sau ít phút.";
        }
        return RedirectToAction(nameof(Parcels));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditParcel(int id, Parcel parcel)
    {
        try
        {
            using var response = await CreateApiClient().PutAsJsonAsync($"api/parcels/{id}", ToUpsert(parcel));
            if (!response.IsSuccessStatusCode)
            {
                TempData["ErrorMessage"] = await GetApiErrorAsync(response, "Không thể cập nhật lô canh tác.");
                return RedirectToAction(nameof(Parcels));
            }
            TempData["SuccessMessage"] = $"Đã cập nhật lô canh tác: {parcel.Name}";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to update parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Lô chưa được cập nhật vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại sau ít phút.";
        }
        return RedirectToAction(nameof(Parcels));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteParcel(int id, int? returnGardenId, bool returnToParcels = false)
    {
        IActionResult ReturnToPage() => returnToParcels
            ? RedirectToAction(nameof(Parcels), new { gardenId = returnGardenId })
            : RedirectToAction(nameof(Parcels));

        try
        {
            using var response = await CreateApiClient().DeleteAsync($"api/parcels/{id}");
            if (!response.IsSuccessStatusCode)
            {
                TempData["ErrorMessage"] = await GetApiErrorAsync(response, "Không thể xóa lô canh tác.");
                return ReturnToPage();
            }
            TempData["SuccessMessage"] = "Đã xóa lô canh tác.";
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to delete parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Lô chưa được xóa vì máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại sau ít phút.";
        }
        return ReturnToPage();
    }

    [HttpGet]
    public async Task<IActionResult> LatestTelemetry()
    {
        try
        {
            var data = await CreateApiClient().GetFromJsonAsync<List<TelemetryDto>>(
                "api/telemetry/latest");
            return Ok(data ?? new List<TelemetryDto>());
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Failed to load latest telemetry from IGMS WebApi");
            return StatusCode(503, new { message = "Máy chủ dữ liệu chưa phản hồi." });
        }
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult TelemetryToken()
    {
        var token = User.FindFirst("access_token")?.Value;
        return string.IsNullOrWhiteSpace(token) ? Unauthorized() : Ok(new { accessToken = token });
    }

    private HttpClient CreateApiClient()
    {
        var client = _httpClientFactory.CreateClient("IGMS.WebApi");
        var accessToken = User.FindFirst("access_token")?.Value;
        if (!string.IsNullOrWhiteSpace(accessToken))
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private static Parcel ToParcel(ParcelResponseDto dto) => new()
    {
        Id = dto.Id,
        GardenId = dto.GardenId,
        Garden = new Garden
        {
            Id = dto.GardenId,
            Name = dto.GardenName,
            Location = dto.GardenLocation,
            ElevationMeters = dto.GardenElevationMeters
        },
        Name = dto.Name,
        AreaSquareMeters = dto.AreaSquareMeters,
        PlantCount = dto.PlantCount,
        SoilType = dto.SoilType,
        Description = dto.Description,
        IrrigationThreshold = dto.IrrigationThreshold,
        CultivationStatus = dto.CultivationStatus,
        Devices = dto.Devices.Select(d => new Device
        {
            Id = d.Id,
            GardenId = d.GardenId,
            ParcelId = d.ParcelId,
            DeviceCode = d.DeviceCode,
            DeviceType = d.DeviceType,
            Status = d.Status,
            InstallDate = d.InstallDate,
            FirmwareVersion = d.FirmwareVersion,
            Description = d.Description
        }).ToList()
    };

    private ParcelUpsertDto ToUpsert(Parcel parcel) => new()
    {
        GardenId = parcel.GardenId,
        Name = parcel.Name,
        AreaSquareMeters = parcel.AreaSquareMeters,
        PlantCount = parcel.PlantCount,
        SoilType = parcel.SoilType,
        Description = parcel.Description,
        IrrigationThreshold = parcel.IrrigationThreshold,
        CultivationStatus = parcel.CultivationStatus
    };

    /// <summary>Turns an ASP.NET ValidationProblemDetails body into readable Vietnamese messages.</summary>
    private static string? ReadValidationMessages(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.TrimStart().StartsWith('{')) return null;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("errors", out var errors) || errors.ValueKind != System.Text.Json.JsonValueKind.Object)
                return null;
            var messages = errors.EnumerateObject()
                .SelectMany(field => field.Value.ValueKind == System.Text.Json.JsonValueKind.Array
                    ? field.Value.EnumerateArray().Select(item => item.GetString())
                    : Enumerable.Empty<string?>())
                .Where(message => !string.IsNullOrWhiteSpace(message))
                .Distinct()
                .ToList();
            return messages.Count == 0 ? null : string.Join(" ", messages);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Câu báo lỗi cho người dùng khi máy chủ dữ liệu từ chối thao tác. Không bao giờ hiện nguyên nội dung
    /// phản hồi (JSON, HTML, câu tiếng Anh): chỉ dùng câu kiểm tra dữ liệu do API soạn, còn lại dùng câu của web.
    /// </summary>
    /// <summary>Câu báo lỗi đầu tiên của ModelState (đã là tiếng Việt trong DTO), để hiện đúng lý do thay vì câu chung.</summary>
    private string? FirstModelError() => ModelState.Values
        .SelectMany(entry => entry.Errors)
        .Select(error => error.ErrorMessage)
        .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));

    /// <summary>
    /// Kiểm tra tên vườn trước khi gửi form (hiện lỗi ngay dưới ô nhập, không đóng hộp thoại).
    /// Trùng tên được xét trên toàn hệ thống, không phân biệt hoa thường. WebApi vẫn kiểm tra lại khi lưu.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> CheckGardenName(string? name, int? id, CancellationToken ct)
    {
        var value = EntityNameRules.Normalize(name);
        if (EntityNameRules.ValidateGardenName(value) is string error) return Json(new { ok = false, message = error });
        var lowered = value.ToLower();
        if (id.HasValue)
        {
            var current = await GetScopedGardens().Where(g => g.Id == id.Value).Select(g => g.Name).FirstOrDefaultAsync(ct);
            if (current != null && EntityNameRules.Normalize(current).ToLower() == lowered) return Json(new { ok = true });
        }
        var taken = await _context.Gardens.AsNoTracking()
            .AnyAsync(g => !g.IsDeleted && g.Id != id && g.Name.Trim().ToLower() == lowered, ct);
        return taken ? Json(new { ok = false, message = EntityNameRules.GardenDuplicateMessage(value) }) : Json(new { ok = true });
    }

    /// <summary>Kiểm tra tên lô trong cùng một vườn (chỉ vườn thuộc phạm vi quản lý).</summary>
    [HttpGet]
    public async Task<IActionResult> CheckParcelName(int gardenId, string? name, int? id, CancellationToken ct)
    {
        var value = EntityNameRules.Normalize(name);
        if (EntityNameRules.ValidateParcelName(value) is string error) return Json(new { ok = false, message = error });
        if (!await GetScopedGardens().AnyAsync(g => g.Id == gardenId, ct)) return Json(new { ok = true });
        var lowered = value.ToLower();
        if (id.HasValue)
        {
            var current = await GetScopedParcels().Where(p => p.Id == id.Value && p.GardenId == gardenId).Select(p => p.Name).FirstOrDefaultAsync(ct);
            if (current != null && EntityNameRules.Normalize(current).ToLower() == lowered) return Json(new { ok = true });
        }
        var taken = await GetScopedParcels().AsNoTracking()
            .AnyAsync(p => p.GardenId == gardenId && p.Id != id && p.Name.Trim().ToLower() == lowered, ct);
        return taken ? Json(new { ok = false, message = EntityNameRules.ParcelDuplicateMessage(value) }) : Json(new { ok = true });
    }

    private static async Task<string> GetApiErrorAsync(HttpResponseMessage response, string fallback)
    {
        var body = await response.Content.ReadAsStringAsync();
        return response.StatusCode switch
        {
            System.Net.HttpStatusCode.Unauthorized => "Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại rồi thử lại.",
            System.Net.HttpStatusCode.Forbidden => "Tài khoản của bạn chưa được phân công quản lý mục này.",
            System.Net.HttpStatusCode.NotFound => $"{fallback} Mục này có thể đã bị xóa; hãy tải lại trang.",
            // API trả câu báo riêng khi trùng tên vườn / lô / mã thiết bị; không có thì dùng câu chung.
            System.Net.HttpStatusCode.Conflict => ReadApiMessage(body) ?? $"{fallback} Dữ liệu vừa được thay đổi ở nơi khác; hãy tải lại trang rồi thử lại.",
            System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.UnprocessableEntity =>
                ReadValidationMessages(body) ?? ReadApiMessage(body) ?? $"{fallback} Một số thông tin chưa hợp lệ, hãy kiểm tra lại các ô đã nhập.",
            _ => $"{fallback} Máy chủ dữ liệu đang gặp sự cố, vui lòng thử lại sau ít phút."
        };
    }

    /// <summary>Đọc trường "message" tiếng Việt mà API tự soạn ({"message":"..."}); bỏ qua mọi dạng khác.</summary>
    private static string? ReadApiMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.TrimStart().StartsWith('{')) return null;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("message", out var message)
                && message.ValueKind == System.Text.Json.JsonValueKind.String
                && !string.IsNullOrWhiteSpace(message.GetString())
                ? message.GetString()
                : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Nói rõ ô nào sai trong form quy tắc tưới (dự phòng khi trình duyệt bỏ qua kiểm tra phía giao diện).</summary>
    private static string DescribeRuleInputError(string ruleName, double dry, double wet, int pumpSeconds, int cooldownSeconds)
    {
        if (ruleName.Length == 0) return "Chưa lưu được quy tắc: vui lòng nhập tên quy tắc.";
        if (ruleName.Length > 200) return "Chưa lưu được quy tắc: tên quy tắc tối đa 200 ký tự.";
        if (dry is < 0 or > 100 || wet is < 0 or > 100) return "Chưa lưu được quy tắc: ngưỡng độ ẩm phải từ 0 đến 100%.";
        if (dry >= wet) return $"Chưa lưu được quy tắc: ngưỡng bật tưới ({dry:0.#}%) phải nhỏ hơn ngưỡng dừng ({wet:0.#}%).";
        if (pumpSeconds is < 5 or > 300) return "Chưa lưu được quy tắc: thời gian tưới mỗi lần phải từ 5 đến 300 giây.";
        return "Chưa lưu được quy tắc: thời gian nghỉ ngấm phải từ 10 đến 600 giây.";
    }

    #endregion
}

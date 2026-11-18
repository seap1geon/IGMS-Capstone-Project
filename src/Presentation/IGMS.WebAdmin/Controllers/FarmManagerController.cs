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

namespace IGMS.WebAdmin.Controllers;

[Route("FarmManager/[action]")]
[Authorize(Roles = "FarmManager")]
public class FarmManagerController : Controller
{
    private readonly IGMSDbContext _context;
    private readonly ILogger<FarmManagerController> _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IWebHostEnvironment _webHostEnvironment;
    private readonly IMqttService _mqttService;

    // Current authenticated FarmManager identifier (scoped ownership)
    private string CurrentUserId => User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? string.Empty;
    private int? AssignedGardenId => int.TryParse(User.FindFirst("garden_id")?.Value, out var id) ? id : null;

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
        }
    };

    #region Tenant Scoping Security Helpers

    /// <summary>
    /// Mandatory Security Rule: Returns only Gardens owned by or assigned to the current FarmManager.
    /// </summary>
    private IQueryable<Garden> GetScopedGardens()
    {
        var gardenId = AssignedGardenId;
        var userId = CurrentUserId;
        return _context.Gardens.Where(g => !g.IsDeleted &&
            ((gardenId.HasValue && g.Id == gardenId.Value) || (userId != string.Empty && g.CreatedBy == userId)));
    }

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

    /// <summary>
    /// Seeds realistic initial parcel and device assets if the primary garden lacks them.
    /// </summary>
    private async Task EnsureSampleDataSeededAsync()
    {
        if (!AssignedGardenId.HasValue) return;
        var defaultGarden = await GetScopedGardens().FirstOrDefaultAsync();
        if (defaultGarden != null)
        {
            if (!await _context.Parcels.AnyAsync(p => p.GardenId == defaultGarden.Id))
            {
                _context.Parcels.AddRange(
                    new Parcel
                    {
                        GardenId = defaultGarden.Id,
                        Name = "Lô A1",
                        AreaSquareMeters = 1200,
                        SoilType = "Đất mùn hữu cơ thảm mục",
                        Description = "Vườn sâm 3 năm tuổi - Khu vực thử nghiệm phun sương vi hạt",
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = CurrentUserId
                    },
                    new Parcel
                    {
                        GardenId = defaultGarden.Id,
                        Name = "Lô A2",
                        AreaSquareMeters = 850,
                        SoilType = "Đất mùn thảm mục rừng sương mù",
                        Description = "Vườn ươm cây giống F1 sâm Ngọc Linh thuần chủng",
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = CurrentUserId
                    }
                );
                await _context.SaveChangesAsync();
            }

        }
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to load FarmManager overview from IGMS WebApi");
            TempData["ErrorMessage"] = "Không tải được số liệu tổng quan từ WebApi. Hãy kiểm tra WebApi và phiên đăng nhập.";
            ViewBag.GardenCount = ViewBag.ParcelCount = ViewBag.NodeCount = 0;
            ViewBag.TotalArea = 0d;
            ViewBag.FirstGardenId = 1;
        }

        return View();
    }

    [HttpGet]
    public async Task<IActionResult> RecentTelemetry(int? gardenId, int count = 10, CancellationToken cancellationToken = default)
    {
        var targetGardenId = gardenId ?? AssignedGardenId;
        if (!targetGardenId.HasValue)
        {
            var firstGarden = await GetScopedGardens().FirstOrDefaultAsync(cancellationToken);
            targetGardenId = firstGarden?.Id;
        }

        if (!targetGardenId.HasValue) return Json(new { logs = Array.Empty<object>(), defaultPumpStatus = "TẮT" });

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
            .Where(c => c.GardenId == targetGardenId.Value)
            .OrderByDescending(c => c.CommandSentAt)
            .FirstOrDefaultAsync(cancellationToken);
        var pumpStatus = latestCmd?.Action == "ON" && (latestCmd.Status == "SUCCESS" || latestCmd.Status == "Pending") ? "ĐANG TƯỚI" : "TẮT";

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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to load managed gardens and parcels from IGMS WebApi");
            TempData["ErrorMessage"] = "Không tải được dữ liệu vườn/lô từ WebApi. Kiểm tra WebApi và đăng nhập lại nếu phiên đã hết hạn.";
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
                ElevationMeters = g.ElevationMeters,
                MediaPath = g.MediaPath
            }).ToList();
            return View(parcels.Select(ToParcel).ToList());
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to load parcels from IGMS WebApi");
            TempData["ErrorMessage"] = "Không tải được danh sách lô từ API. Hãy kiểm tra IGMS.WebApi.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Unable to update assignment for parcel {ParcelId}", id);
            TempData["ErrorMessage"] = "Không kết nối được API để lưu phân công.";
        }
        return RedirectToAction(nameof(Parcels), new { gardenId = returnGardenId, unassignedOnly, farmerId = filterFarmerId });
    }

    [HttpGet]
    public async Task<IActionResult> ParcelClimate(int parcelId, DateOnly? date, CancellationToken ct)
    {
        var day = date ?? DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        if (day.Year is < 2000 or > 2100) return BadRequest();
        using var client = CreateApiClient();
        var path = $"api/parcels/{parcelId}/climate";
        try
        {
            using var response = await client.GetAsync($"{path}/profiles", ct);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return NotFound();
            response.EnsureSuccessStatusCode();
            var profiles = await response.Content.ReadFromJsonAsync<List<ParcelClimateProfile>>(cancellationToken: ct) ?? [];
            var daily = await client.GetFromJsonAsync<ParcelClimateDaily>($"{path}/daily?date={day:yyyy-MM-dd}", ct);
            return View(new ParcelClimateViewModel(parcelId, day, profiles, daily));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Unable to load climate profile for parcel {ParcelId}", parcelId);
            TempData["ErrorMessage"] = "Không tải được hồ sơ khí hậu của lô.";
            return RedirectToAction(nameof(Parcels));
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveParcelClimate(int parcelId, ParcelClimateProfileRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Kiểm tra các trường bắt buộc và phạm vi giá trị của hồ sơ.";
            return RedirectToAction(nameof(ParcelClimate), new { parcelId });
        }
        try
        {
            using var client = CreateApiClient();
            using var response = await client.PostAsJsonAsync($"api/parcels/{parcelId}/climate/profiles", request, ct);
            if (response.IsSuccessStatusCode)
                TempData["SuccessMessage"] = "Đã lưu phiên bản hồ sơ khí hậu.";
            else if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return NotFound();
            else
                TempData["ErrorMessage"] = "Không lưu được hồ sơ. Kiểm tra nguồn HTTPS, thứ tự ngưỡng và khoảng mất mẫu.";
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Unable to save climate profile for parcel {ParcelId}", parcelId);
            TempData["ErrorMessage"] = "Không kết nối được API để lưu hồ sơ.";
        }
        return RedirectToAction(nameof(ParcelClimate), new { parcelId });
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to load managed devices from IGMS WebApi");
            TempData["ErrorMessage"] = "Không tải được thông tin thiết bị từ WebAPI. Hãy kiểm tra WebAPI và đăng nhập lại nếu phiên đã hết hạn.";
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
                FirmwareVersion = d.FirmwareVersion ?? "v1.2.4-esp32",
                Description = d.Description,
                LastSoilMoisture = tel?.SoilMoisture,
                LastTemp = tel?.AirTemp,
                LastHumidity = tel?.AirHumidity,
                LastLightLux = tel?.LightLux,
                BatteryPct = tel?.BatteryPct,
                RssiDbm = tel?.RssiDbm,
                LastSeen = tel?.Timestamp,
                DataSource = tel?.DataSource ?? "Unknown",
                IsOnline = tel != null && tel.Timestamp >= DateTime.UtcNow.AddMinutes(-15)
            };
        }).ToList();

        var scopedDeviceIds = nodeModels.Select(node => node.Id).ToArray();
        var deviceRules = await GetScopedDevices()
            .Where(device => scopedDeviceIds.Contains(device.Id))
            .Select(device => new
            {
                device.Id,
                device.IrrigationRuleId,
                RuleName = device.IrrigationRule != null && device.IrrigationRule.OwnerUserId == CurrentUserId
                    ? device.IrrigationRule.RuleName
                    : null
            })
            .ToDictionaryAsync(device => device.Id);
        foreach (var node in nodeModels)
        {
            if (!deviceRules.TryGetValue(node.Id, out var assignment)) continue;
            node.AppliedRuleId = assignment.IrrigationRuleId;
            node.AppliedRuleName = assignment.RuleName;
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
        return View(nodeModels);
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
        csv.AppendLine("Thoi gian,Am dat (%),Nhiet do (C),Am khong khi (%),Anh sang (lux),Pin (%),RSSI (dBm)");
        foreach (var row in rows)
        {
            var local = DateTime.SpecifyKind(row.Timestamp, DateTimeKind.Utc).ToLocalTime();
            csv.Append(local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',')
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

        void StoreFormState(string errorMessage)
        {
            TempData["ErrorMessage"] = errorMessage;
            TempData["DeviceModalError"] = errorMessage;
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
            StoreFormState("Mã thiết bị không được để trống. Vui lòng nhập mã thiết bị (ví dụ: ESP32_ZONE_A_01).");
            return RedirectToAction(nameof(Nodes));
        }

        // Kiểm tra xem mã thiết bị đã tồn tại trong hệ thống chưa (chỉ mục Unique IX_Devices_DeviceCode trên bảng Devices)
        var duplicateExists = await _context.Devices
            .AnyAsync(d => d.DeviceCode == trimmedCode && (!isEdit || d.Id != id!.Value));

        if (duplicateExists)
        {
            StoreFormState($"Mã thiết bị '{trimmedCode}' đã tồn tại trong cơ sở dữ liệu. Vui lòng kiểm tra lại hoặc nhập mã thiết bị khác.");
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

        var previousRuleId = isEdit
            ? await GetScopedDevices().Where(device => device.Id == id!.Value).Select(device => device.IrrigationRuleId).FirstOrDefaultAsync()
            : null;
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
                StoreFormState($"Mã thiết bị '{trimmedCode}' đã tồn tại trong cơ sở dữ liệu. Vui lòng nhập mã thiết bị khác.");
            }
            else
            {
                StoreFormState("Không thể lưu thiết bị do xung đột dữ liệu cơ sở dữ liệu. Vui lòng kiểm tra lại.");
            }
        }
        catch (Exception ex)
        {
            _context.ChangeTracker.Clear();
            _logger.LogError(ex, "Lỗi khi lưu thiết bị {DeviceCode}", trimmedCode);
            StoreFormState($"Đã xảy ra lỗi khi lưu thiết bị: {ex.Message}");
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
                device.IsDeleted = true;
                device.IrrigationRuleId = null;
                device.UpdatedAt = DateTime.UtcNow;
                device.UpdatedBy = CurrentUserId;
                await _context.SaveChangesAsync();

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
            TempData["ErrorMessage"] = $"Không thể xóa thiết bị: {ex.Message}";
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
            .Where(d => d.Status == "Active" && (d.DeviceType == null || d.DeviceType != "Actuator"))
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

        var allPublished = true;
        foreach (var device in devices)
        {
            try
            {
                var configPayload = new
                {
                    rule_id = rule.Id,
                    device_id = device.DeviceCode,
                    dry_threshold = rule.DryThreshold,
                    wet_threshold = rule.WetThreshold,
                    pump_time_sec = rule.PumpDurationSeconds,
                    cooldown_sec = rule.CooldownSeconds,
                    is_auto = rule.IsEnabled,
                    updated_at = DateTime.UtcNow.ToString("o")
                };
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
            var configPayload = new
            {
                rule_id = rule.Id,
                device_id = device.DeviceCode,
                dry_threshold = rule.DryThreshold,
                wet_threshold = rule.WetThreshold,
                pump_time_sec = rule.PumpDurationSeconds,
                cooldown_sec = rule.CooldownSeconds,
                is_auto = false,
                updated_at = DateTime.UtcNow.ToString("o")
            };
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
    public async Task<IActionResult> SaveRule(AutoIrrigationRuleViewModel input, int[]? selectedDeviceIds, bool confirmReassignment = false)
    {
        var ruleName = input.RuleName?.Trim() ?? string.Empty;
        if (ruleName.Length == 0 || ruleName.Length > 200
            || input.DryThreshold is < 0 or > 100
            || input.WetThreshold is < 0 or > 100
            || input.DryThreshold >= input.WetThreshold
            || input.PumpDurationSeconds is < 5 or > 300
            || input.CooldownSeconds is < 10 or > 600)
        {
            TempData["ErrorMessage"] = "Kiểm tra tên quy tắc, ngưỡng độ ẩm (ngưỡng bật phải nhỏ hơn ngưỡng dừng) và thời lượng tưới/nghỉ.";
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
            return BadRequest("Khoảng báo cáo phải là 7, 30 hoặc 90 ngày.");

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

    #endregion

    #region CRUD Actions with Tenant Enforcement

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(104857600)]
    [RequestFormLimits(MultipartBodyLengthLimit = 104857600)]
    public async Task<IActionResult> SaveGarden([Bind(Prefix = "")] GardenUpsertDto request, int? id, string? elevationInput, IFormFile? mediaFile)
    {
        if (!TryParseVietnameseElevation(elevationInput, out var elevationMeters, out var elevationError))
        {
            TempData["ErrorMessage"] = elevationError;
            return RedirectToAction(nameof(Gardens));
        }

        request.ElevationMeters = elevationMeters;

        if (mediaFile is { Length: > 0 })
        {
            if (!IsAllowedGardenMedia(mediaFile) || mediaFile.Length > 100 * 1024 * 1024)
            {
                TempData["ErrorMessage"] = "Chỉ nhận ảnh JPG, PNG, WEBP, GIF hoặc video MP4, WEBM, MOV tối đa 100 MB.";
                return RedirectToAction(nameof(Gardens));
            }
        }

        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Thông tin vườn chưa hợp lệ. Hãy kiểm tra tên và các trường đã nhập.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to save garden through IGMS WebApi");
            TempData["ErrorMessage"] = "Không kết nối được WebApi để lưu vườn.";
        }

        return RedirectToAction(nameof(Gardens));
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

        if (parsed > 9000)
        {
            error = "Độ cao không được vượt quá 9.000 m.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to create garden through IGMS WebApi");
            TempData["ErrorMessage"] = "Không kết nối được WebApi để tạo vườn.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to update garden through IGMS WebApi");
            TempData["ErrorMessage"] = "Không kết nối được WebApi để cập nhật vườn.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to delete garden through IGMS WebApi");
            TempData["ErrorMessage"] = "Không kết nối được WebApi để xóa vườn.";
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

        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Thông tin lô chưa hợp lệ. Hãy kiểm tra tên, diện tích và ngưỡng tưới.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to save parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Không kết nối được WebApi để lưu lô.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to delete parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Không kết nối được WebApi để xóa lô.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to create parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Không kết nối được WebApi để tạo lô.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to update parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Không kết nối được WebApi để cập nhật lô.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to delete parcel through IGMS WebApi");
            TempData["ErrorMessage"] = "Không kết nối được WebApi để xóa lô.";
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
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to load latest telemetry from IGMS WebApi");
            return StatusCode(503, new { message = "WebApi không khả dụng." });
        }
    }

    [HttpGet]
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

    private static async Task<string> GetApiErrorAsync(HttpResponseMessage response, string fallback)
    {
        var body = await response.Content.ReadAsStringAsync();
        return response.StatusCode switch
        {
            System.Net.HttpStatusCode.Unauthorized => "Phiên đăng nhập hết hạn. Hãy đăng nhập lại.",
            System.Net.HttpStatusCode.Forbidden => "Tài khoản không được phân công quản lý vườn này.",
            System.Net.HttpStatusCode.NotFound => "Không tìm thấy lô canh tác.",
            System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.UnprocessableEntity =>
                string.IsNullOrWhiteSpace(body) ? fallback : body,
            _ => fallback
        };
    }

    #endregion
}

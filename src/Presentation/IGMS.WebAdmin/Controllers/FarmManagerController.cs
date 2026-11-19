using System;
using System.Collections.Generic;
using System.Linq;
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

    private static readonly List<AutoIrrigationRuleViewModel> _rulesStore = new()
    {
        new AutoIrrigationRuleViewModel
        {
            Id = 1,
            GardenId = 4,
            GardenName = "Vườn Đỉnh Tu Mơ Rông",
            RuleName = "Tưới Phun Sương Vi Hạt Bù Ẩm Đất Sâm",
            ConditionDisplay = "Độ ẩm đất < 50.0%",
            SensorMetric = "SoilMoisture",
            ThresholdValue = 50.0,
            Operator = "<",
            ActuatorTypeId = 1,
            TargetDeviceId = 1,
            TargetDeviceCode = "ESP32_ZONE_A_01",
            TargetActuatorTypeName = "ESP32_ZONE_A_01 · Van Điện Từ 12V (Relay Kênh 1 - GPIO 26)",
            TargetActuator = "Van Điện Từ 12V (Lô A1)",
            RelayId = 1,
            DurationMinutes = 1,
            ScheduleType = "Tự Động 24/7 (AI Guard)",
            AppliedParcelIds = new List<int> { 5 },
            AppliedParcelNames = new List<string> { "Lô A1 Thực Địa" },
            IsEnabled = true,
            DryThreshold = 50.0,
            WetThreshold = 75.0,
            PumpDurationSeconds = 15,
            CooldownSeconds = 60,
            LightThresholdLow = 200.0,
            LightThresholdHigh = 500.0,
            IsAutoLightEnabled = true,
            LastSyncedAt = DateTime.UtcNow,
            IsSynced = true,
            LastTriggered = DateTime.UtcNow.AddMinutes(-20)
        }
    };

    private static readonly Dictionary<int, int> _deviceRuleMap = new()
    {
        { 1, 1 } // ESP32_ZONE_A_01 -> Rule 1
    };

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

        var targetNode = (deviceId.HasValue ? nodeModels.FirstOrDefault(n => n.Id == deviceId.Value) : null) ?? nodeModels.FirstOrDefault();
        if (targetNode != null)
        {
            var readings = await _context.TelemetryLogs.AsNoTracking()
                .Where(t => t.DeviceId == targetNode.DeviceCode && t.GardenId == targetNode.GardenId && !t.IsDeleted)
                .OrderByDescending(t => t.Timestamp)
                .Take(10)
                .Select(t => new DeviceTelemetryPointViewModel
                {
                    Timestamp = t.Timestamp,
                    SoilMoisture = t.SoilMoisture,
                    AirTemp = t.AirTemp,
                    AirHumidity = t.AirHumidity,
                    LightLux = t.LightLux,
                    BatteryPct = t.BatteryPct,
                    RssiDbm = t.RssiDbm,
                    DataSource = t.DataSource
                })
                .ToListAsync();

            targetNode.RecentReadings = readings;
        }

        ViewBag.SelectedGardenId = gardenId;
        ViewBag.SelectedParcelId = parcelId;
        ViewBag.SelectedDeviceId = deviceId;
        ViewBag.SelectedGardenName = devices.Count > 0 ? devices[0].GardenName : null;
        ViewBag.SelectedParcelName = devices.Count > 0 ? devices[0].ParcelName : null;
        var configuration = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        ViewBag.WebApiHubBaseUrl = configuration["WebApi:HubBaseUrl"] ?? configuration["WebApi:BaseUrl"] ?? "http://localhost:5033";
        ViewBag.ManagedGardenIds = gardens.Select(g => g.Id).ToList();
        ViewBag.AvailableRules = _rulesStore;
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
    /// Task 4: Dynamic AutoIrrigation Rule Engine list
    /// </summary>
    [HttpGet]
    
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveDeviceNode(int? id, string deviceCode, int gardenId, int? parcelId, string deviceType, string? firmwareVersion, string? description, int? appliedRuleId)
    {
        if (string.IsNullOrWhiteSpace(deviceCode))
        {
            TempData["ErrorMessage"] = "Mã thiết bị không được để trống.";
            return RedirectToAction(nameof(Nodes));
        }

        if (id.HasValue && id.Value > 0)
        {
            var device = await _context.Devices.FirstOrDefaultAsync(d => d.Id == id.Value);
            if (device != null)
            {
                device.DeviceCode = deviceCode;
                device.GardenId = gardenId;
                device.ParcelId = parcelId;
                device.DeviceType = string.IsNullOrWhiteSpace(deviceType) ? "SensorNode" : deviceType;
                device.FirmwareVersion = firmwareVersion;
                device.Description = description;
                await _context.SaveChangesAsync();

                if (appliedRuleId.HasValue && appliedRuleId.Value > 0)
                    _deviceRuleMap[device.Id] = appliedRuleId.Value;
                else
                    _deviceRuleMap.Remove(device.Id);

                TempData["SuccessMessage"] = $"Đã cập nhật thông tin thiết bị: {deviceCode}";
            }
        }
        else
        {
            var newDevice = new Device
            {
                GardenId = gardenId,
                ParcelId = parcelId,
                DeviceCode = deviceCode,
                DeviceType = string.IsNullOrWhiteSpace(deviceType) ? "SensorNode" : deviceType,
                FirmwareVersion = string.IsNullOrWhiteSpace(firmwareVersion) ? "v1.2.4-esp32" : firmwareVersion,
                Description = description,
                Status = "Active",
                InstallDate = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = CurrentUserId
            };
            _context.Devices.Add(newDevice);
            await _context.SaveChangesAsync();

            if (appliedRuleId.HasValue && appliedRuleId.Value > 0)
                _deviceRuleMap[newDevice.Id] = appliedRuleId.Value;

            TempData["SuccessMessage"] = $"Đã thêm mới nút cảm biến IoT: {deviceCode}";
        }

        return RedirectToAction(nameof(Nodes));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteDeviceNode(int id)
    {
        var device = await _context.Devices.FirstOrDefaultAsync(d => d.Id == id);
        if (device != null)
        {
            _context.Devices.Remove(device);
            await _context.SaveChangesAsync();
            _deviceRuleMap.Remove(id);
            TempData["SuccessMessage"] = "Đã xóa nút thiết bị IoT.";
        }
        return RedirectToAction(nameof(Nodes));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult AssignRuleToDeviceNode(int deviceId, int? ruleId)
    {
        if (ruleId.HasValue && ruleId.Value > 0)
        {
            _deviceRuleMap[deviceId] = ruleId.Value;
            var rule = _rulesStore.FirstOrDefault(r => r.Id == ruleId.Value);
            TempData["SuccessMessage"] = $"Đã gán quy tắc '{rule?.RuleName}' cho thiết bị.";
        }
        else
        {
            _deviceRuleMap.Remove(deviceId);
            TempData["SuccessMessage"] = "Đã hủy gán quy tắc cho thiết bị.";
        }
        return RedirectToAction(nameof(Nodes));
    }

    public async Task<IActionResult> AutoIrrigation()
    {
        var ownedGardens = await GetScopedGardens().ToListAsync();
        var ownedParcels = await GetScopedParcels().ToListAsync();
        var activeDevices = await GetScopedDevices().Where(d => d.Status == "Active").ToListAsync();

        var primaryDevice = activeDevices.FirstOrDefault(d => d.DeviceCode == "ESP32_ZONE_A_01") ?? activeDevices.FirstOrDefault();
        if (primaryDevice != null)
        {
            foreach (var rule in _rulesStore)
            {
                if (rule.TargetDeviceCode == primaryDevice.DeviceCode || rule.TargetDeviceId == primaryDevice.Id)
                {
                    rule.GardenId = primaryDevice.GardenId;
                    if (primaryDevice.Garden != null) rule.GardenName = primaryDevice.Garden.Name;
                }
            }
        }

        ViewBag.OwnedGardens = ownedGardens;
        ViewBag.OwnedParcels = ownedParcels;
        ViewBag.ActuatorTypes = _actuatorTypes;
        ViewBag.ActiveDevices = activeDevices;

        return View(_rulesStore);
    }

    private async Task PublishRuleConfigToMqttAsync(AutoIrrigationRuleViewModel rule)
    {
        try
        {
            var device = await _context.Devices
                .FirstOrDefaultAsync(d => !d.IsDeleted && (d.Id == rule.TargetDeviceId || d.DeviceCode == rule.TargetDeviceCode));

            var targetDeviceCode = device?.DeviceCode ?? (!string.IsNullOrEmpty(rule.TargetDeviceCode) ? rule.TargetDeviceCode : "ESP32_ZONE_A_01");
            var gardenId = device?.GardenId ?? (rule.GardenId > 0 ? rule.GardenId : 4);
            rule.GardenId = gardenId;

            var configPayload = new
            {
                rule_id = rule.Id,
                device_id = targetDeviceCode,
                dry_threshold = rule.DryThreshold,
                wet_threshold = rule.WetThreshold,
                pump_time_sec = rule.PumpDurationSeconds,
                cooldown_sec = rule.CooldownSeconds,
                is_auto = rule.IsEnabled,
                light_threshold_low = rule.LightThresholdLow,
                light_threshold_high = rule.LightThresholdHigh,
                is_auto_light = rule.IsAutoLightEnabled,
                updated_at = DateTime.UtcNow.ToString("o")
            };

            await _mqttService.PublishDeviceConfigAsync(gardenId, targetDeviceCode, configPayload);
            rule.LastSyncedAt = DateTime.UtcNow;
            rule.IsSynced = true;
            _logger.LogInformation("Đã đồng bộ cấu hình quy tắc {RuleId} qua MQTT xuống thiết bị {DeviceId} (Vườn {GardenId})", rule.Id, targetDeviceCode, gardenId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi publish cấu hình quy tắc qua MQTT xuống thiết bị {DeviceId}", rule.TargetDeviceCode);
            rule.IsSynced = false;
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRule(AutoIrrigationRuleViewModel input, int[]? selectedParcelIds)
    {
        var ownedGardens = await GetScopedGardens().ToListAsync();
        var ownedParcels = await GetScopedParcels().ToListAsync();
        var defaultGarden = ownedGardens.FirstOrDefault();

        var selectedActuator = _actuatorTypes.FirstOrDefault(a => a.Id == input.ActuatorTypeId) ?? _actuatorTypes[0];

        var dryTh = input.DryThreshold > 0 ? input.DryThreshold : (input.ThresholdValue > 0 ? input.ThresholdValue : 50.0);
        var wetTh = input.WetThreshold > 0 ? input.WetThreshold : 75.0;
        var pumpDuration = input.PumpDurationSeconds > 0 ? input.PumpDurationSeconds : (input.DurationMinutes > 0 ? input.DurationMinutes * 60 : 15);
        var cooldownSec = input.CooldownSeconds > 0 ? input.CooldownSeconds : 60;
        var lightThLow = input.LightThresholdLow > 0 ? input.LightThresholdLow : 200.0;
        var lightThHigh = input.LightThresholdHigh > 0 ? input.LightThresholdHigh : 500.0;
        var targetDeviceCode = !string.IsNullOrWhiteSpace(input.TargetDeviceCode) ? input.TargetDeviceCode : "ESP32_ZONE_A_01";

        // Selected parcels names
        var targetParcelIds = selectedParcelIds?.ToList() ?? new List<int> { 1 };
        var targetParcelNames = ownedParcels
            .Where(p => targetParcelIds.Contains(p.Id))
            .Select(p => p.Name)
            .ToList();
        if (!targetParcelNames.Any()) targetParcelNames.Add("Lô A1");

        if (input.Id > 0)
        {
            var existing = _rulesStore.FirstOrDefault(r => r.Id == input.Id);
            if (existing != null)
            {
                existing.RuleName = input.RuleName;
                existing.SensorMetric = input.SensorMetric ?? "SoilMoisture";
                existing.Operator = input.Operator ?? "<";
                existing.ThresholdValue = dryTh;
                existing.DryThreshold = dryTh;
                existing.WetThreshold = wetTh;
                existing.PumpDurationSeconds = pumpDuration;
                existing.CooldownSeconds = cooldownSec;
                existing.LightThresholdLow = lightThLow;
                existing.LightThresholdHigh = lightThHigh;
                existing.IsAutoLightEnabled = input.IsAutoLightEnabled;
                existing.DurationMinutes = Math.Max(1, (int)Math.Round((double)pumpDuration / 60));
                existing.ConditionDisplay = $"Độ ẩm đất < {dryTh:F1}% (Tự ngắt >= {wetTh:F1}%)";
                existing.ActuatorTypeId = input.ActuatorTypeId > 0 ? input.ActuatorTypeId : 1;
                existing.TargetActuatorTypeName = selectedActuator.Name;
                existing.TargetActuator = selectedActuator.Name;
                existing.TargetDeviceId = input.TargetDeviceId ?? 1;
                existing.TargetDeviceCode = targetDeviceCode;
                existing.RelayId = selectedActuator.DefaultRelayId;
                existing.ScheduleType = string.IsNullOrWhiteSpace(input.ScheduleType) ? "Tự Động 24/7 (AI Guard)" : input.ScheduleType;
                existing.AppliedParcelIds = targetParcelIds;
                existing.AppliedParcelNames = targetParcelNames;

                await PublishRuleConfigToMqttAsync(existing);
                TempData["SuccessMessage"] = $"Đã cập nhật và đồng bộ cấu hình quy tắc '{input.RuleName}' xuống thiết bị {targetDeviceCode} qua MQTT thành công!";
            }
        }
        else
        {
            var newId = _rulesStore.Count > 0 ? _rulesStore.Max(r => r.Id) + 1 : 1;
            var newRule = new AutoIrrigationRuleViewModel
            {
                Id = newId,
                GardenId = defaultGarden?.Id ?? 1,
                GardenName = defaultGarden?.Name ?? "Vườn Đỉnh Tu Mơ Rông",
                RuleName = input.RuleName,
                SensorMetric = input.SensorMetric ?? "SoilMoisture",
                Operator = input.Operator ?? "<",
                ThresholdValue = dryTh,
                DryThreshold = dryTh,
                WetThreshold = wetTh,
                PumpDurationSeconds = pumpDuration,
                CooldownSeconds = cooldownSec,
                LightThresholdLow = lightThLow,
                LightThresholdHigh = lightThHigh,
                IsAutoLightEnabled = input.IsAutoLightEnabled,
                DurationMinutes = Math.Max(1, (int)Math.Round((double)pumpDuration / 60)),
                ConditionDisplay = $"Độ ẩm đất < {dryTh:F1}% (Tự ngắt >= {wetTh:F1}%)",
                ActuatorTypeId = input.ActuatorTypeId > 0 ? input.ActuatorTypeId : 1,
                TargetActuatorTypeName = selectedActuator.Name,
                TargetActuator = selectedActuator.Name,
                TargetDeviceId = input.TargetDeviceId ?? 1,
                TargetDeviceCode = targetDeviceCode,
                RelayId = selectedActuator.DefaultRelayId,
                ScheduleType = string.IsNullOrWhiteSpace(input.ScheduleType) ? "Tự Động 24/7 (AI Guard)" : input.ScheduleType,
                AppliedParcelIds = targetParcelIds,
                AppliedParcelNames = targetParcelNames,
                IsEnabled = true
            };
            _rulesStore.Add(newRule);
            await PublishRuleConfigToMqttAsync(newRule);
            TempData["SuccessMessage"] = $"Đã kích hoạt và đồng bộ quy tắc tưới mới '{input.RuleName}' xuống thiết bị {targetDeviceCode} qua MQTT thành công!";
        }

        return RedirectToAction(nameof(AutoIrrigation));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleRule(int id)
    {
        var rule = _rulesStore.FirstOrDefault(r => r.Id == id);
        if (rule != null)
        {
            rule.IsEnabled = !rule.IsEnabled;
            await PublishRuleConfigToMqttAsync(rule);
            TempData["SuccessMessage"] = $"Đã {(rule.IsEnabled ? "kích hoạt" : "tạm ngừng")} quy tắc: {rule.RuleName} và gửi cập nhật xuống {rule.TargetDeviceCode}.";
        }
        return RedirectToAction(nameof(AutoIrrigation));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncRule(int id)
    {
        var rule = _rulesStore.FirstOrDefault(r => r.Id == id);
        if (rule != null)
        {
            await PublishRuleConfigToMqttAsync(rule);
            TempData["SuccessMessage"] = $"Đã phát lệnh đồng bộ cấu hình quy tắc '{rule.RuleName}' xuống thiết bị {rule.TargetDeviceCode} qua MQTT thành công!";
        }
        return RedirectToAction(nameof(AutoIrrigation));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult DeleteRule(int id)
    {
        var rule = _rulesStore.FirstOrDefault(r => r.Id == id);
        if (rule != null)
        {
            _rulesStore.Remove(rule);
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
    public async Task<IActionResult> SaveGarden([Bind(Prefix = "")] GardenUpsertDto request, int? id, IFormFile? mediaFile)
    {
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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using IGMS.Application.DTOs;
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

    // Current authenticated FarmManager identifier (scoped ownership)
    private string CurrentUserId => User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? string.Empty;
    private int? AssignedGardenId => int.TryParse(User.FindFirst("garden_id")?.Value, out var id) ? id : null;

    public FarmManagerController(IGMSDbContext context, ILogger<FarmManagerController> logger, IHttpClientFactory httpClientFactory, IWebHostEnvironment webHostEnvironment)
    {
        _context = context;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _webHostEnvironment = webHostEnvironment;
    }

    private static readonly List<AutoIrrigationRuleViewModel> _rulesStore = new()
    {
        new AutoIrrigationRuleViewModel
        {
            Id = 1,
            GardenId = 1,
            GardenName = "Vườn Đỉnh Tu Mơ Rông",
            RuleName = "Bơm Phun Sương Bù Ẩm Đất Sâm",
            ConditionDisplay = "Độ ẩm đất < 65%",
            SensorMetric = "SoilMoisture",
            ThresholdValue = 65.0,
            Operator = "<",
            ActuatorTypeId = 1,
            TargetActuatorTypeName = "Relay 1 - Hệ Thống Bơm Phun Sương Vi Hạt Áp Lực",
            TargetActuator = "Van Điện Từ Relay 1 - Bơm Phun Sương Áp Lực",
            RelayId = 1,
            DurationMinutes = 15,
            ScheduleType = "Tự Động 24/7 (AI Guard)",
            AppliedParcelIds = new List<int> { 1, 2 },
            AppliedParcelNames = new List<string> { "Lô A1 (Sâm 3 năm)", "Lô A2 (Vườn ươm F1)" },
            IsEnabled = true,
            LastTriggered = DateTime.UtcNow.AddHours(-3)
        },
        new AutoIrrigationRuleViewModel
        {
            Id = 2,
            GardenId = 1,
            GardenName = "Vườn Đỉnh Tu Mơ Rông",
            RuleName = "Thoát Ẩm Ngăn Ngừa Bệnh Thối Củ",
            ConditionDisplay = "Độ ẩm không khí > 95%",
            SensorMetric = "AirHumidity",
            ThresholdValue = 95.0,
            Operator = ">",
            ActuatorTypeId = 3,
            TargetActuatorTypeName = "Relay 3 - Quạt Đối Lưu Không Khí & Thoát Ẩm",
            TargetActuator = "Quạt Đối Lưu Gió & Cửa Thông Gió Relay 3",
            RelayId = 3,
            DurationMinutes = 20,
            ScheduleType = "Tự Động 24/7 (AI Guard)",
            AppliedParcelIds = new List<int> { 2 },
            AppliedParcelNames = new List<string> { "Lô A2 (Vườn ươm F1)" },
            IsEnabled = true,
            LastTriggered = DateTime.UtcNow.AddHours(-14)
        },
        new AutoIrrigationRuleViewModel
        {
            Id = 3,
            GardenId = 1,
            GardenName = "Vườn Đỉnh Tu Mơ Rông",
            RuleName = "Sưởi Ấm Chống Sương Muối Đêm Khuya",
            ConditionDisplay = "Nhiệt độ < 12°C",
            SensorMetric = "AirTemp",
            ThresholdValue = 12.0,
            Operator = "<",
            ActuatorTypeId = 4,
            TargetActuatorTypeName = "Relay 4 - Đèn Sưởi Hồng Ngoại Chống Sương Muối",
            TargetActuator = "Hệ Thống Đèn Sưởi Hồng Ngoại Relay 4",
            RelayId = 4,
            DurationMinutes = 30,
            ScheduleType = "Đêm Khuya (22:00 - 05:00)",
            AppliedParcelIds = new List<int> { 3 },
            AppliedParcelNames = new List<string> { "Lô B1 (Bảo tồn gen)" },
            IsEnabled = false,
            LastTriggered = DateTime.UtcNow.AddDays(-2)
        }
    };

    private static readonly Dictionary<int, int> _deviceRuleMap = new()
    {
        { 1, 2 }, // ESP32_ZONE_A_02 -> Rule 2
        { 2, 3 }, // ESP32_ZONE_B_01 -> Rule 3
        { 3, 1 }  // ACTUATOR_PUMP_01 -> Rule 1
    };

    private static readonly List<ActuatorTypeOptionViewModel> _actuatorTypes = new()
    {
        new ActuatorTypeOptionViewModel { Id = 1, Name = "Relay 1 - Hệ Thống Bơm Phun Sương Vi Hạt Áp Lực", Description = "Bơm vi hạt bù ẩm tầng thảm mục sâm Ngọc Linh", DefaultRelayId = 1 },
        new ActuatorTypeOptionViewModel { Id = 2, Name = "Relay 2 - Hệ Thống Bơm Tưới Nhỏ Giọt Gốc Sâm", Description = "Tưới nhỏ giọt trực tiếp tiết kiệm nước", DefaultRelayId = 2 },
        new ActuatorTypeOptionViewModel { Id = 3, Name = "Relay 3 - Quạt Đối Lưu Không Khí & Thoát Ẩm", Description = "Quạt đối lưu xua đọng sương tránh nấm thối củ", DefaultRelayId = 3 },
        new ActuatorTypeOptionViewModel { Id = 4, Name = "Relay 4 - Đèn Sưởi Hồng Ngoại Chống Sương Muối", Description = "Bức xạ nhiệt chống sương muối đêm núi cao", DefaultRelayId = 4 }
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
                    },
                    new Parcel
                    {
                        GardenId = defaultGarden.Id,
                        Name = "Lô B1",
                        AreaSquareMeters = 2400,
                        SoilType = "Đất feralit nâu đỏ giàu mùn",
                        Description = "Khu bảo tồn nguồn gen gốc cây mẹ trên 10 năm tuổi",
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = CurrentUserId
                    },
                    new Parcel
                    {
                        GardenId = defaultGarden.Id,
                        Name = "Lô B2",
                        AreaSquareMeters = 3100,
                        SoilType = "Đất mùn núi cao tầng dày >20cm",
                        Description = "Vườn sâm thương phẩm 6 năm tuổi chuẩn GACP-WHO",
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = CurrentUserId
                    }
                );
                await _context.SaveChangesAsync();
            }

            var sampleDevices = new[]
            {
                new Device
                {
                    GardenId = defaultGarden.Id,
                    DeviceCode = "ESP32_ZONE_A_02",
                    DeviceType = "SensorNode",
                    Status = "Active",
                    FirmwareVersion = "v1.2.4-esp32",
                    InstallDate = DateTime.UtcNow.AddMonths(-3),
                    Description = "Cảm biến vi khí hậu & đo bức xạ tán rừng Lô A2",
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = CurrentUserId
                },
                new Device
                {
                    GardenId = defaultGarden.Id,
                    DeviceCode = "ESP32_ZONE_B_01",
                    DeviceType = "SensorNode",
                    Status = "Active",
                    FirmwareVersion = "v1.2.4-esp32",
                    InstallDate = DateTime.UtcNow.AddMonths(-2),
                    Description = "Trạm quan trắc sâm Ngọc Linh khu bảo tồn gen Lô B1",
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = CurrentUserId
                },
                new Device
                {
                    GardenId = defaultGarden.Id,
                    DeviceCode = "ACTUATOR_PUMP_01",
                    DeviceType = "Actuator",
                    Status = "Active",
                    FirmwareVersion = "v2.0.1-relay",
                    InstallDate = DateTime.UtcNow.AddMonths(-4),
                    Description = "Tủ điều khiển van điện từ 4 cổng & bơm áp lực cao",
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = CurrentUserId
                }
            };

            // DeviceCode is globally unique. The API's demo seeder may already have
            // created ESP32_ZONE_A_02, so only add sample devices whose codes are
            // not present anywhere in the database (including soft-deleted rows).
            var sampleDeviceCodes = sampleDevices.Select(d => d.DeviceCode).ToArray();
            var existingDeviceCodes = await _context.Devices
                .Where(d => sampleDeviceCodes.Contains(d.DeviceCode))
                .Select(d => d.DeviceCode)
                .ToListAsync();
            var existingDeviceCodeSet = existingDeviceCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missingSampleDevices = sampleDevices
                .Where(d => !existingDeviceCodeSet.Contains(d.DeviceCode))
                .ToList();

            if (missingSampleDevices.Count > 0)
            {
                _context.Devices.AddRange(missingSampleDevices);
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
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to load FarmManager overview from IGMS WebApi");
            TempData["ErrorMessage"] = "Không tải được số liệu tổng quan từ WebApi. Hãy kiểm tra WebApi và phiên đăng nhập.";
            ViewBag.GardenCount = ViewBag.ParcelCount = ViewBag.NodeCount = 0;
            ViewBag.TotalArea = 0d;
        }

        return View();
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
    public async Task<IActionResult> Parcels(int? gardenId)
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

        if (deviceId.HasValue && nodeModels.Count == 1)
        {
            var historyEnd = DateTime.UtcNow;
            var historyStart = historyEnd.AddSeconds(-50);
            var telemetryHistory = await _context.TelemetryLogs.AsNoTracking()
                .Where(t => t.DeviceId == nodeModels[0].DeviceCode && t.GardenId == nodeModels[0].GardenId)
                .Where(t => t.Timestamp >= historyStart && t.Timestamp <= historyEnd)
                .OrderByDescending(t => t.Timestamp)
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
                .Take(5000)
                .ToListAsync();

            // Select one genuine SQL reading at or before each 5-second mark.
            // If the simulator/device has not been running long enough, show only
            // the history that actually exists instead of inventing measurements.
            var sampledReadings = new List<DeviceTelemetryPointViewModel>();
            var usedReadingTimes = new HashSet<DateTime>();
            for (var interval = 0; interval < 10; interval++)
            {
                var targetTime = historyEnd.AddSeconds(-interval * 5);
                var reading = telemetryHistory.FirstOrDefault(t =>
                    t.Timestamp <= targetTime && usedReadingTimes.Add(t.Timestamp));

                if (reading != null)
                {
                    sampledReadings.Add(reading);
                }
            }

            nodeModels[0].RecentReadings = sampledReadings;
        }

        ViewBag.SelectedGardenId = gardenId;
        ViewBag.SelectedParcelId = parcelId;
        ViewBag.SelectedDeviceId = deviceId;
        ViewBag.SelectedGardenName = devices.Count > 0 ? devices[0].GardenName : null;
        ViewBag.SelectedParcelName = devices.Count > 0 ? devices[0].ParcelName : null;
        ViewBag.WebApiHubBaseUrl = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()
            ["WebApi:HubBaseUrl"] ?? "https://localhost:50653";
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

        ViewBag.OwnedGardens = ownedGardens;
        ViewBag.OwnedParcels = ownedParcels;
        ViewBag.ActuatorTypes = _actuatorTypes;

        return View(_rulesStore);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRule(AutoIrrigationRuleViewModel input, int[]? selectedParcelIds)
    {
        var ownedGardens = await GetScopedGardens().ToListAsync();
        var ownedParcels = await GetScopedParcels().ToListAsync();
        var defaultGarden = ownedGardens.FirstOrDefault();

        var selectedActuator = _actuatorTypes.FirstOrDefault(a => a.Id == input.ActuatorTypeId) ?? _actuatorTypes[0];

        // Format ConditionDisplay
        var metricDisplay = input.SensorMetric switch
        {
            "SoilMoisture" => "Độ ẩm đất",
            "AirTemp" => "Nhiệt độ",
            "AirHumidity" => "Độ ẩm không khí",
            "LightLux" => "Bức xạ ánh sáng",
            _ => input.SensorMetric
        };
        var unit = input.SensorMetric switch
        {
            "SoilMoisture" => "%",
            "AirTemp" => "°C",
            "AirHumidity" => "%",
            "LightLux" => "Lux",
            _ => ""
        };

        var conditionDisplay = metricDisplay + " " + input.Operator + " " + input.ThresholdValue + unit;

        // Selected parcels names
        var targetParcelIds = selectedParcelIds?.ToList() ?? new List<int>();
        var targetParcelNames = ownedParcels
            .Where(p => targetParcelIds.Contains(p.Id))
            .Select(p => p.Name)
            .ToList();

        if (input.Id > 0)
        {
            var existing = _rulesStore.FirstOrDefault(r => r.Id == input.Id);
            if (existing != null)
            {
                existing.RuleName = input.RuleName;
                existing.SensorMetric = input.SensorMetric;
                existing.Operator = input.Operator;
                existing.ThresholdValue = input.ThresholdValue;
                existing.ConditionDisplay = conditionDisplay;
                existing.ActuatorTypeId = input.ActuatorTypeId;
                existing.TargetActuatorTypeName = selectedActuator.Name;
                existing.TargetActuator = selectedActuator.Name;
                existing.RelayId = selectedActuator.DefaultRelayId;
                existing.DurationMinutes = input.DurationMinutes;
                existing.ScheduleType = string.IsNullOrWhiteSpace(input.ScheduleType) ? "Tự Động 24/7 (AI Guard)" : input.ScheduleType;
                existing.AppliedParcelIds = targetParcelIds;
                existing.AppliedParcelNames = targetParcelNames;
                TempData["SuccessMessage"] = $"Đã cập nhật kịch bản quy tắc: {input.RuleName}";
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
                SensorMetric = input.SensorMetric,
                Operator = input.Operator,
                ThresholdValue = input.ThresholdValue,
                ConditionDisplay = conditionDisplay,
                ActuatorTypeId = input.ActuatorTypeId,
                TargetActuatorTypeName = selectedActuator.Name,
                TargetActuator = selectedActuator.Name,
                RelayId = selectedActuator.DefaultRelayId,
                DurationMinutes = input.DurationMinutes,
                ScheduleType = string.IsNullOrWhiteSpace(input.ScheduleType) ? "Tự Động 24/7 (AI Guard)" : input.ScheduleType,
                AppliedParcelIds = targetParcelIds,
                AppliedParcelNames = targetParcelNames,
                IsEnabled = true
            };
            _rulesStore.Add(newRule);
            TempData["SuccessMessage"] = $"Đã kích hoạt quy tắc tưới mới: {input.RuleName}";
        }

        return RedirectToAction(nameof(AutoIrrigation));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ToggleRule(int id)
    {
        var rule = _rulesStore.FirstOrDefault(r => r.Id == id);
        if (rule != null)
        {
            rule.IsEnabled = !rule.IsEnabled;
            TempData["SuccessMessage"] = $"Đã {(rule.IsEnabled ? "kích hoạt" : "tạm ngừng")} quy tắc: {rule.RuleName}";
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

    /// <summary>
    /// Task 5: Dynamic Comprehensive Farm Manager Report
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Reports()
    {
        var ownedGardenIds = await GetScopedGardens().Select(g => g.Id).ToListAsync();

        var telemetryList = await _context.TelemetryLogs
            .Where(t => ownedGardenIds.Contains(t.GardenId))
            .OrderByDescending(t => t.Timestamp)
            .Take(500)
            .ToListAsync();

        var alerts = await _context.AlertLogs
            .Where(a => !a.IsDeleted && ownedGardenIds.Contains(a.GardenId))
            .OrderByDescending(a => a.TriggeredAt)
            .Take(10)
            .ToListAsync();

        var commands = await _context.IrrigationCommandLogs
            .Where(c => !c.IsDeleted && ownedGardenIds.Contains(c.GardenId))
            .OrderByDescending(c => c.CommandSentAt)
            .Take(10)
            .ToListAsync();

        var report = new FarmManagerReportViewModel
        {
            GardenName = (await GetScopedGardens().FirstOrDefaultAsync())?.Name ?? "Vườn Đỉnh Tu Mơ Rông",
            GardenCount = await GetScopedGardens().CountAsync(),
            ParcelCount = await GetScopedParcels().CountAsync(),
            NodeCount = await GetScopedDevices().CountAsync(),
            ActiveRuleCount = 3,
            TotalTelemetryPoints = telemetryList.Count > 0 ? await _context.TelemetryLogs.Where(t => ownedGardenIds.Contains(t.GardenId)).CountAsync() : 0,
            AvgSoilMoisture = telemetryList.Count > 0 ? Math.Round(telemetryList.Average(t => t.SoilMoisture), 1) : 71.2,
            AvgAirTemp = telemetryList.Count > 0 ? Math.Round(telemetryList.Average(t => t.AirTemp), 1) : 17.8,
            AvgAirHumidity = telemetryList.Count > 0 ? Math.Round(telemetryList.Average(t => t.AirHumidity), 1) : 87.4,
            ComplianceScore = 98.4,
            Alerts = alerts,
            RecentCommands = commands
        };

        return View(report);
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

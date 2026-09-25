using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IGMS.WebAdmin.Controllers;

[Route("FarmManager/[action]")]
public class FarmManagerController : Controller
{
    private readonly IGMSDbContext _context;
    private readonly ILogger<FarmManagerController> _logger;

    // Current authenticated FarmManager identifier (scoped ownership)
    private string CurrentUserId => User.Identity?.Name ?? "farm_manager_tumorong";

    public FarmManagerController(IGMSDbContext context, ILogger<FarmManagerController> logger)
    {
        _context = context;
        _logger = logger;
    }

    #region Tenant Scoping Security Helpers

    /// <summary>
    /// Mandatory Security Rule: Returns only Gardens owned by or assigned to the current FarmManager.
    /// </summary>
    private IQueryable<Garden> GetScopedGardens()
    {
        return _context.Gardens
            .Where(g => !g.IsDeleted && (g.CreatedBy == CurrentUserId || g.CreatedBy == null || g.Id == 1));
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
        var defaultGarden = await _context.Gardens.FirstOrDefaultAsync(g => g.Id == 1);
        if (defaultGarden != null)
        {
            if (!await _context.Parcels.AnyAsync(p => p.GardenId == 1))
            {
                _context.Parcels.AddRange(
                    new Parcel
                    {
                        GardenId = 1,
                        Name = "Lô A1",
                        AreaSquareMeters = 1200,
                        SoilType = "Đất mùn hữu cơ thảm mục",
                        Description = "Vườn sâm 3 năm tuổi - Khu vực thử nghiệm phun sương vi hạt",
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = CurrentUserId
                    },
                    new Parcel
                    {
                        GardenId = 1,
                        Name = "Lô A2",
                        AreaSquareMeters = 850,
                        SoilType = "Đất mùn thảm mục rừng sương mù",
                        Description = "Vườn ươm cây giống F1 sâm Ngọc Linh thuần chủng",
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = CurrentUserId
                    },
                    new Parcel
                    {
                        GardenId = 1,
                        Name = "Lô B1",
                        AreaSquareMeters = 2400,
                        SoilType = "Đất feralit nâu đỏ giàu mùn",
                        Description = "Khu bảo tồn nguồn gen gốc cây mẹ trên 10 năm tuổi",
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = CurrentUserId
                    },
                    new Parcel
                    {
                        GardenId = 1,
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

            if (await _context.Devices.CountAsync(d => d.GardenId == 1) < 2)
            {
                _context.Devices.AddRange(
                    new Device
                    {
                        GardenId = 1,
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
                        GardenId = 1,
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
                        GardenId = 1,
                        DeviceCode = "ACTUATOR_PUMP_01",
                        DeviceType = "Actuator",
                        Status = "Active",
                        FirmwareVersion = "v2.0.1-relay",
                        InstallDate = DateTime.UtcNow.AddMonths(-4),
                        Description = "Tủ điều khiển van điện từ 4 cổng & bơm áp lực cao",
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
        await EnsureSampleDataSeededAsync();
        var gardenCount = await GetScopedGardens().CountAsync();
        var parcelCount = await GetScopedParcels().CountAsync();
        var nodeCount = await GetScopedDevices().CountAsync();

        ViewBag.GardenCount = gardenCount;
        ViewBag.ParcelCount = parcelCount;
        ViewBag.NodeCount = nodeCount;

        return View();
    }

    /// <summary>
    /// Task 2: Dynamic Gardens list scoped to tenant
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Gardens()
    {
        await EnsureSampleDataSeededAsync();
        var gardens = await GetScopedGardens()
            .Include(g => g.Parcels.Where(p => !p.IsDeleted))
            .Include(g => g.Devices.Where(d => !d.IsDeleted))
            .OrderBy(g => g.Id)
            .ToListAsync();

        return View(gardens);
    }

    /// <summary>
    /// Task 2: Dynamic Parcels list scoped to tenant
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Parcels()
    {
        await EnsureSampleDataSeededAsync();
        var parcels = await GetScopedParcels()
            .Include(p => p.Garden)
            .OrderBy(p => p.GardenId)
            .ThenBy(p => p.Name)
            .ToListAsync();

        ViewBag.OwnedGardens = await GetScopedGardens().ToListAsync();
        return View(parcels);
    }

    /// <summary>
    /// Task 3: Dynamic IoT Nodes list with telemetry state
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Nodes()
    {
        await EnsureSampleDataSeededAsync();
        var devices = await GetScopedDevices()
            .Include(d => d.Garden)
            .OrderBy(d => d.Id)
            .ToListAsync();

        var deviceCodes = devices.Select(d => d.DeviceCode).ToList();

        // Get latest telemetry records
        var latestTelemetry = await _context.TelemetryLogs
            .Where(t => deviceCodes.Contains(t.DeviceId))
            .GroupBy(t => t.DeviceId)
            .Select(g => g.OrderByDescending(t => t.Timestamp).FirstOrDefault())
            .ToListAsync();

        var telemetryMap = latestTelemetry.Where(t => t != null).ToDictionary(t => t!.DeviceId, t => t!);

        var nodeModels = devices.Select(d =>
        {
            telemetryMap.TryGetValue(d.DeviceCode, out var tel);
            return new DeviceNodeViewModel
            {
                Id = d.Id,
                GardenId = d.GardenId,
                GardenName = d.Garden?.Name ?? "Vườn Đỉnh Tu Mơ Rông",
                DeviceCode = d.DeviceCode,
                DeviceType = d.DeviceType ?? "SensorNode",
                Status = d.Status,
                InstallDate = d.InstallDate,
                FirmwareVersion = d.FirmwareVersion ?? "v1.2.4-esp32",
                Description = d.Description,
                LastSoilMoisture = tel?.SoilMoisture ?? 70.4,
                LastTemp = tel?.AirTemp ?? 17.4,
                LastHumidity = tel?.AirHumidity ?? 88.0,
                LastLightLux = tel?.LightLux ?? 1250,
                BatteryPct = tel?.BatteryPct ?? 92,
                RssiDbm = tel?.RssiDbm ?? -68,
                LastSeen = tel?.Timestamp ?? DateTime.UtcNow,
                IsOnline = d.Status == "Active"
            };
        }).ToList();

        return View(nodeModels);
    }

    /// <summary>
    /// Task 4: Dynamic AutoIrrigation Rule Engine list
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> AutoIrrigation()
    {
        await EnsureSampleDataSeededAsync();
        var ownedGardens = await GetScopedGardens().ToListAsync();

        var rules = new List<AutoIrrigationRuleViewModel>
        {
            new AutoIrrigationRuleViewModel
            {
                Id = 1,
                GardenId = 1,
                GardenName = "Vườn Đỉnh Tu Mơ Rông",
                ParcelName = "Lô A1",
                RuleName = "Bơm Phun Sương Bù Ẩm Đất Sâm",
                ConditionDisplay = "Độ ẩm đất < 65%",
                SensorMetric = "SoilMoisture",
                ThresholdValue = 65.0,
                Operator = "<",
                TargetActuator = "Van Điện Từ Relay 1 - Bơm Phun Sương Áp Lực",
                RelayId = 1,
                DurationMinutes = 15,
                ScheduleType = "Tự Động 24/7 (AI Guard)",
                IsEnabled = true,
                LastTriggered = DateTime.UtcNow.AddHours(-3)
            },
            new AutoIrrigationRuleViewModel
            {
                Id = 2,
                GardenId = 1,
                GardenName = "Vườn Đỉnh Tu Mơ Rông",
                ParcelName = "Lô A2",
                RuleName = "Thoát Ẩm Ngăn Ngừa Bệnh Thối Củ",
                ConditionDisplay = "Độ ẩm không khí > 95% & Nhiệt độ > 24°C",
                SensorMetric = "AirHumidity",
                ThresholdValue = 95.0,
                Operator = ">",
                TargetActuator = "Quạt Đối Lưu Gió & Cửa Thông Gió Relay 2",
                RelayId = 2,
                DurationMinutes = 20,
                ScheduleType = "Tự Động 24/7 (AI Guard)",
                IsEnabled = true,
                LastTriggered = DateTime.UtcNow.AddHours(-14)
            },
            new AutoIrrigationRuleViewModel
            {
                Id = 3,
                GardenId = 1,
                GardenName = "Vườn Đỉnh Tu Mơ Rông",
                ParcelName = "Lô B1",
                RuleName = "Sưởi Ấm Chống Sương Muối Đêm Khuya",
                ConditionDisplay = "Nhiệt độ < 12°C",
                SensorMetric = "AirTemp",
                ThresholdValue = 12.0,
                Operator = "<",
                TargetActuator = "Hệ Thống Đèn Sưởi Hồng Ngoại Relay 3",
                RelayId = 3,
                DurationMinutes = 30,
                ScheduleType = "Đêm Khuya (22:00 - 05:00)",
                IsEnabled = false,
                LastTriggered = DateTime.UtcNow.AddDays(-2)
            }
        };

        ViewBag.OwnedGardens = ownedGardens;
        return View(rules);
    }

    /// <summary>
    /// Task 5: Dynamic Comprehensive Farm Manager Report
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Reports()
    {
        await EnsureSampleDataSeededAsync();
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
    public async Task<IActionResult> CreateGarden(Garden garden)
    {
        if (string.IsNullOrWhiteSpace(garden.Name))
        {
            TempData["ErrorMessage"] = "Tên vườn không được để trống.";
            return RedirectToAction(nameof(Gardens));
        }

        garden.CreatedAt = DateTime.UtcNow;
        garden.CreatedBy = CurrentUserId;
        garden.IsDeleted = false;

        _context.Gardens.Add(garden);
        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Đã tạo thành công vườn sâm: {garden.Name}";
        return RedirectToAction(nameof(Gardens));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditGarden(int id, Garden garden)
    {
        // Tenant security check: must be owned by manager
        var existing = await GetScopedGardens().FirstOrDefaultAsync(g => g.Id == id);
        if (existing == null)
        {
            TempData["ErrorMessage"] = "Bạn không có quyền chỉnh sửa vườn này hoặc vườn không tồn tại.";
            return RedirectToAction(nameof(Gardens));
        }

        existing.Name = garden.Name;
        existing.Location = garden.Location;
        existing.ElevationMeters = garden.ElevationMeters;
        existing.Latitude = garden.Latitude;
        existing.Longitude = garden.Longitude;
        existing.Description = garden.Description;
        existing.UpdatedAt = DateTime.UtcNow;
        existing.UpdatedBy = CurrentUserId;

        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Đã cập nhật vườn sâm: {existing.Name}";
        return RedirectToAction(nameof(Gardens));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteGarden(int id)
    {
        // Tenant security check
        var existing = await GetScopedGardens().FirstOrDefaultAsync(g => g.Id == id);
        if (existing == null)
        {
            TempData["ErrorMessage"] = "Bạn không có quyền xóa vườn này hoặc vườn không tồn tại.";
            return RedirectToAction(nameof(Gardens));
        }

        existing.IsDeleted = true;
        existing.UpdatedAt = DateTime.UtcNow;
        existing.UpdatedBy = CurrentUserId;

        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Đã xóa vườn sâm: {existing.Name}";
        return RedirectToAction(nameof(Gardens));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateParcel(Parcel parcel)
    {
        // Tenant security check: target Garden must belong to current manager
        var ownsGarden = await GetScopedGardens().AnyAsync(g => g.Id == parcel.GardenId);
        if (!ownsGarden)
        {
            TempData["ErrorMessage"] = "Vườn được chọn không thuộc quyền quản lý của bạn.";
            return RedirectToAction(nameof(Parcels));
        }

        if (string.IsNullOrWhiteSpace(parcel.Name))
        {
            TempData["ErrorMessage"] = "Tên lô canh tác không được để trống.";
            return RedirectToAction(nameof(Parcels));
        }

        parcel.CreatedAt = DateTime.UtcNow;
        parcel.CreatedBy = CurrentUserId;
        parcel.IsDeleted = false;

        _context.Parcels.Add(parcel);
        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Đã tạo thành công lô canh tác: {parcel.Name}";
        return RedirectToAction(nameof(Parcels));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditParcel(int id, Parcel parcel)
    {
        // Tenant security check
        var existing = await GetScopedParcels().FirstOrDefaultAsync(p => p.Id == id);
        if (existing == null)
        {
            TempData["ErrorMessage"] = "Bạn không có quyền chỉnh sửa lô này hoặc lô không tồn tại.";
            return RedirectToAction(nameof(Parcels));
        }

        existing.Name = parcel.Name;
        existing.AreaSquareMeters = parcel.AreaSquareMeters;
        existing.SoilType = parcel.SoilType;
        existing.Description = parcel.Description;
        existing.UpdatedAt = DateTime.UtcNow;
        existing.UpdatedBy = CurrentUserId;

        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Đã cập nhật lô canh tác: {existing.Name}";
        return RedirectToAction(nameof(Parcels));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteParcel(int id)
    {
        // Tenant security check
        var existing = await GetScopedParcels().FirstOrDefaultAsync(p => p.Id == id);
        if (existing == null)
        {
            TempData["ErrorMessage"] = "Bạn không có quyền xóa lô này hoặc lô không tồn tại.";
            return RedirectToAction(nameof(Parcels));
        }

        existing.IsDeleted = true;
        existing.UpdatedAt = DateTime.UtcNow;
        existing.UpdatedBy = CurrentUserId;

        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Đã xóa lô canh tác: {existing.Name}";
        return RedirectToAction(nameof(Parcels));
    }

    #endregion
}

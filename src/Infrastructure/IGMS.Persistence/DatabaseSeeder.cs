using IGMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;

namespace IGMS.Persistence;

/// <summary>
/// Seeds the default SystemAdmin account on application startup.
/// Ensures there is always at least one admin to bootstrap the system.
/// </summary>
public static class DatabaseSeeder
{
    public static async Task SeedDemoFarmDataAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IGMSDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<IGMSDbContext>>();
        if (await db.Gardens.AnyAsync()) return;

        var tuMoRong = new Garden
        {
            Name = "Vườn Đỉnh Tu Mơ Rông",
            Location = "Xã Tê Xăng, Tu Mơ Rông, Kon Tum",
            ElevationMeters = 1500,
            Description = "Phân khu A1 - Rừng nguyên sinh",
            Parcels = new List<Parcel>
            {
                new() { Name = "Lô A1 - Cây 1 năm tuổi", AreaSquareMeters = 500, SoilType = "Đất mùn hữu cơ", Description = "Phân khu ươm hom và hạt giống F1", IrrigationThreshold = 60 },
                new() { Name = "Lô A2 - Cây 3 năm tuổi", AreaSquareMeters = 800, SoilType = "Đất mùn thảm mục", Description = "Giai đoạn tích lũy củ và đốt rễ", IrrigationThreshold = 65 }
            }
        };
        var traLinh = new Garden
        {
            Name = "Vườn Trà Linh - Nam Trà My",
            Location = "Xã Trà Linh, Nam Trà My, Quảng Nam",
            ElevationMeters = 1850,
            Description = "Phân khu B2 - Đỉnh Măng Lùng",
            Parcels = new List<Parcel>
            {
                new() { Name = "Lô B1 - Cây 5+ năm tuổi", AreaSquareMeters = 1200, SoilType = "Đất feralit giàu mùn", Description = "Vùng sâm quý thu hoạch hoa và hạt", IrrigationThreshold = 55 }
            }
        };
        var research = new Garden
        {
            Name = "Trạm Nghiên Cứu Giống Sâm Ngọc Linh",
            Location = "Đắk Tô, Kon Tum",
            ElevationMeters = 1350,
            Description = "Vườn ươm mô và cây mẹ di truyền",
            Parcels = new List<Parcel>
            {
                new() { Name = "Lô C1 - Vườn ươm mô tế bào", AreaSquareMeters = 300, SoilType = "Giá thể ươm hữu cơ", Description = "Vi khí hậu kiểm soát đặc biệt", IrrigationThreshold = 70 }
            }
        };

        foreach (var garden in new[] { tuMoRong, traLinh, research })
        {
            garden.CreatedAt = DateTime.UtcNow;
            foreach (var parcel in garden.Parcels)
            {
                parcel.CreatedAt = DateTime.UtcNow;
                parcel.CultivationStatus = "Growing";
            }
        }

        tuMoRong.Devices.Add(new Device
        {
            DeviceCode = "ESP32_ZONE_A_01",
            DeviceType = "SensorNode",
            Status = "Active",
            FirmwareVersion = "v1.2.4-esp32",
            InstallDate = DateTime.UtcNow,
            Description = "Node phần cứng ESP32 thực tế - Cảm biến SHT3x, Độ ẩm đất & Van tưới Lô A1",
            CreatedAt = DateTime.UtcNow
        });

        db.Gardens.AddRange(tuMoRong, traLinh, research);
        await db.SaveChangesAsync();
        logger.LogInformation("Seeded demo farm data with {GardenCount} gardens and {ParcelCount} parcels.", 3, 4);
    }

    public static async Task SeedDefaultAdminAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<IGMSDbContext>>();
        var configuration = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();

        var adminEmail = configuration["DefaultAdmin:Email"] ?? "admin@igms.local";
        var adminPassword = configuration["DefaultAdmin:Password"];

        if (string.IsNullOrEmpty(adminPassword))
        {
            logger.LogWarning("Default admin password is not configured in appsettings. Skipping seed.");
            return;
        }

        var existingAdmin = await userManager.FindByEmailAsync(adminEmail);
        if (existingAdmin != null)
        {
            logger.LogInformation("Default admin account already exists. Skipping seed.");
            return;
        }

        var adminUser = new ApplicationUser
        {
            UserName = adminEmail,
            Email = adminEmail,
            FullName = "System Administrator",
            IsActive = true,
            EmailConfirmed = true,
            CreatedAt = DateTime.UtcNow
        };

        var result = await userManager.CreateAsync(adminUser, adminPassword);
        if (result.Succeeded)
        {
            await userManager.AddToRoleAsync(adminUser, "SystemAdmin");
            logger.LogInformation("Default SystemAdmin account seeded with email: {Email}", adminEmail);
        }
        else
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            logger.LogError("Failed to seed default admin: {Errors}", errors);
        }
    }

}

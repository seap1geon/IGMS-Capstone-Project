using IGMS.Application.DTOs;
using IGMS.Domain.Entities;
using IGMS.Infrastructure.Hubs;
using IGMS.Persistence;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

/// <summary>Populates selected demonstration plots with labeled, read-only sensor data.</summary>
public sealed class DemoTelemetryService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    TimeProvider clock,
    TelemetrySubscriptions subscriptions,
    IHubContext<TelemetryHub> hub,
    ILogger<DemoTelemetryService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue<bool>("DemoTelemetry:Enabled")) return;

        var parcelIds = (configuration["DemoTelemetry:ParcelIds"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => int.TryParse(value, out var id) ? id : 0).Distinct().ToArray();
        if (parcelIds.Length is < 1 or > 12 || parcelIds.Any(id => id <= 0))
        {
            logger.LogWarning("DemoTelemetry requires 1 to 12 positive parcel IDs. Demo generation is disabled.");
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await GenerateAsync(parcelIds, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                logger.LogError(error, "Unable to generate demonstration telemetry");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task GenerateAsync(int[] parcelIds, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IGMSDbContext>();
        var parcels = await db.Parcels.AsNoTracking()
            .Where(p => parcelIds.Contains(p.Id) && !p.IsDeleted && !p.Garden.IsDeleted)
            .Select(p => new { p.Id, p.GardenId }).ToListAsync(ct);
        var codes = parcels.Select(p => DemoDevice.Code(p.GardenId, p.Id)).ToArray();
        var devices = await db.Devices.AsNoTracking().Where(d => codes.Contains(d.DeviceCode))
            .ToDictionaryAsync(d => d.DeviceCode, StringComparer.OrdinalIgnoreCase, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var latest = new List<TelemetryLog>();
        foreach (var parcel in parcels)
        {
            var code = DemoDevice.Code(parcel.GardenId, parcel.Id);
            if (devices.TryGetValue(code, out var existing))
            {
                if (existing.IsDeleted || existing.Status != "Active" || existing.DeviceType != DemoDevice.DeviceType ||
                    existing.GardenId != parcel.GardenId || existing.ParcelId != parcel.Id)
                    continue;
            }
            else
            {
                db.Devices.Add(new Device
                {
                    DeviceCode = code,
                    DeviceType = DemoDevice.DeviceType,
                    Status = "Active",
                    GardenId = parcel.GardenId,
                    ParcelId = parcel.Id,
                    Description = "Dữ liệu mô phỏng dùng để trình diễn.",
                    CreatedAt = now
                });
                for (var hoursAgo = 24; hoursAgo > 0; hoursAgo--)
                    db.TelemetryLogs.Add(Sample(parcel.GardenId, parcel.Id, code, now.AddHours(-hoursAgo), now));
            }

            var reading = Sample(parcel.GardenId, parcel.Id, code, now, now);
            db.TelemetryLogs.Add(reading);
            latest.Add(reading);
        }

        await db.SaveChangesAsync(ct);
        foreach (var reading in latest)
        {
            var recipients = await subscriptions.GetRecipientsAsync(db, reading.GardenId, reading.ParcelId, ct);
            if (recipients.Count == 0) continue;
            await hub.Clients.Clients(recipients).SendAsync("ReceiveTelemetry", new TelemetryDto
            {
                DeviceId = reading.DeviceId,
                GardenId = reading.GardenId,
                ParcelId = reading.ParcelId,
                Timestamp = reading.Timestamp,
                DataSource = reading.DataSource,
                SoilMoisture = reading.SoilMoisture,
                AirTemp = reading.AirTemp,
                AirHumidity = reading.AirHumidity,
                LightLux = reading.LightLux,
                BatteryPct = reading.BatteryPct,
                RssiDbm = reading.RssiDbm
            }, ct);
        }
    }

    private static TelemetryLog Sample(int gardenId, int parcelId, string code, DateTime at, DateTime createdAt)
    {
        var dayWave = Math.Cos((at.AddHours(7).TimeOfDay.TotalHours - 13) * Math.PI / 12);
        var plotOffset = parcelId % 7;
        var variation = Math.Sin(at.TimeOfDay.TotalMinutes / 10 + parcelId);
        return new TelemetryLog
        {
            DeviceId = code,
            GardenId = gardenId,
            ParcelId = parcelId,
            Timestamp = at,
            CreatedAt = createdAt,
            DataSource = DemoDevice.DataSource,
            SoilMoisture = (float)Math.Round(62 + plotOffset * 2 + variation * 2, 1),
            AirTemp = (float)Math.Round(17 + plotOffset * 0.6 + dayWave * 2, 1),
            AirHumidity = (float)Math.Round(89 - plotOffset - dayWave * 4 + variation, 1),
            LightLux = (float)Math.Round(Math.Max(0, dayWave) * (1650 + plotOffset * 140), 1),
            BatteryPct = 99 - plotOffset,
            RssiDbm = -58 - plotOffset
        };
    }
}

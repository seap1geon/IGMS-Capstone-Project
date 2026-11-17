using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using IGMS.WebApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "FarmManager")]
[Route("api/parcels/{parcelId:int}/climate")]
public sealed class ParcelClimateController(IGMSDbContext db) : ControllerBase
{
    [HttpGet("profiles")]
    public async Task<IActionResult> Profiles(int parcelId, CancellationToken ct)
    {
        if (!await CanManageAsync(parcelId, ct)) return NotFound();
        var profiles = await db.ParcelClimateProfiles.AsNoTracking().Where(p => p.ParcelId == parcelId)
            .OrderByDescending(p => p.EffectiveAt).ThenByDescending(p => p.Id).ToListAsync(ct);
        foreach (var profile in profiles)
            profile.EffectiveAt = DateTime.SpecifyKind(profile.EffectiveAt, DateTimeKind.Utc);
        return Ok(profiles);
    }

    [HttpPost("profiles")]
    public async Task<IActionResult> CreateProfile(int parcelId, ParcelClimateProfileRequest request, CancellationToken ct)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (actor == null || !await CanManageAsync(parcelId, ct)) return NotFound();
        if (!Uri.TryCreate(request.SourceUrl.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrWhiteSpace(uri.Host))
            return BadRequest(new { message = "Nhập liên kết HTTPS tới tài liệu làm căn cứ." });
        if (string.IsNullOrWhiteSpace(request.GrowthStage))
            return BadRequest(new { message = "Nhập giai đoạn cây." });
        if (request.CriticalTemperatureC <= request.HighTemperatureC || request.CriticalHumidityRh >= request.LowHumidityRh)
            return BadRequest(new { message = "Mức nghiêm trọng phải cao hơn ngưỡng nóng và thấp hơn ngưỡng độ ẩm." });
        if (request.MaxSampleGapSeconds >= 60 * Math.Min(request.SustainMinutes, request.RecoveryMinutes))
            return BadRequest(new { message = "Khoảng mất mẫu phải ngắn hơn cả thời gian vượt ngưỡng và hồi phục." });

        var profile = new ParcelClimateProfile
        {
            ParcelId = parcelId, GrowthStage = request.GrowthStage.Trim(), SourceUrl = uri.ToString(),
            RecordedByUserId = actor, Approved = request.Approved, EffectiveAt = DateTime.UtcNow,
            HighTemperatureC = request.HighTemperatureC, CriticalTemperatureC = request.CriticalTemperatureC,
            LowHumidityRh = request.LowHumidityRh, CriticalHumidityRh = request.CriticalHumidityRh,
            SustainMinutes = request.SustainMinutes, RecoveryMinutes = request.RecoveryMinutes,
            MaxSampleGapSeconds = request.MaxSampleGapSeconds
        };
        if (profile.SourceUrl.Length > 1000) return BadRequest(new { message = "Liên kết tài liệu quá dài." });
        db.ParcelClimateProfiles.Add(profile);
        ApiAudit.Add(db, HttpContext, "ParcelClimateProfile", $"Lưu hồ sơ khí hậu lô #{parcelId}. Đã duyệt: {profile.Approved}.");
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Profiles), new { parcelId }, profile);
    }

    [HttpGet("daily")]
    public async Task<IActionResult> Daily(int parcelId, DateOnly date, CancellationToken ct)
    {
        if (date.Year is < 2000 or > 2100)
            return BadRequest(new { message = "Chọn ngày theo định dạng YYYY-MM-DD." });
        if (!await CanManageAsync(parcelId, ct)) return NotFound();

        var start = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(-7);
        var end = start.AddDays(1);
        var query = from profile in db.ParcelClimateProfiles
                    where profile.ParcelId == parcelId
                    join reading in db.TelemetryLogs on (int?)profile.Id equals reading.ClimateProfileId
                    where reading.GardenId == profile.Parcel.GardenId && !reading.IsDeleted &&
                        reading.Timestamp >= start && reading.Timestamp < end
                    select new
                    {
                        reading.Id, reading.DeviceId, reading.Timestamp, reading.AirTemperatureMeasured, reading.AirHumidityMeasured,
                        reading.AirTemp, reading.AirHumidity, ProfileId = profile.Id, profile.HighTemperatureC,
                        profile.LowHumidityRh, profile.MaxSampleGapSeconds
                    };
        var rows = await query.AsNoTracking().ToListAsync(ct);
        var series = rows.GroupBy(r => new { r.DeviceId, r.ProfileId }).Select(group =>
        {
            var ordered = group.OrderBy(r => r.Timestamp).ThenBy(r => r.Id).ToArray();
            var intervals = ordered.Zip(ordered.Skip(1), (a, b) => new { A = a, B = b, Seconds = (b.Timestamp - a.Timestamp).TotalSeconds })
                .Where(pair => pair.Seconds > 0 && pair.Seconds <= pair.A.MaxSampleGapSeconds).ToArray();
            return new ClimateDailySeries(group.Key.DeviceId, group.Key.ProfileId, ordered.Length,
                Summarize(ordered.Where(r => r.AirTemperatureMeasured).Select(r => r.AirTemp),
                    intervals.Where(p => p.A.AirTemperatureMeasured && p.B.AirTemperatureMeasured).Sum(p => p.Seconds),
                    intervals.Where(p => p.A.AirTemperatureMeasured && p.B.AirTemperatureMeasured &&
                        p.A.AirTemp > p.A.HighTemperatureC && p.B.AirTemp > p.B.HighTemperatureC).Sum(p => p.Seconds)),
                Summarize(ordered.Where(r => r.AirHumidityMeasured).Select(r => r.AirHumidity),
                    intervals.Where(p => p.A.AirHumidityMeasured && p.B.AirHumidityMeasured).Sum(p => p.Seconds),
                    intervals.Where(p => p.A.AirHumidityMeasured && p.B.AirHumidityMeasured &&
                        p.A.AirHumidity < p.A.LowHumidityRh && p.B.AirHumidity < p.B.LowHumidityRh).Sum(p => p.Seconds)),
                ordered.GroupBy(r => r.Timestamp.AddHours(7).Hour)
                    .Select(hour => new ClimateHourlyPoint(hour.Key,
                        Average(hour.Where(r => r.AirTemperatureMeasured).Select(r => r.AirTemp)),
                        Average(hour.Where(r => r.AirHumidityMeasured).Select(r => r.AirHumidity)))).ToArray());
        }).ToList();
        return Ok(new ParcelClimateDaily(date, 7, series));
    }

    private static double? Average(IEnumerable<float> values) =>
        values.Select(value => (double?)value).Average() is double average ? Math.Round(average, 2) : null;

    private static ClimateMetricSummary Summarize(IEnumerable<float> values, double coveredSeconds, double breachSeconds)
    {
        var valid = values.ToArray();
        return new ClimateMetricSummary(valid.Length, valid.Length == 0 ? null : valid.Min(),
            valid.Length == 0 ? null : valid.Max(), valid.Length == 0 ? null : Math.Round(valid.Average(), 2),
            Math.Round(coveredSeconds / 60, 2), Math.Round(breachSeconds / 60, 2));
    }

    private async Task<bool> CanManageAsync(int parcelId, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return false;
        return await db.Parcels.AnyAsync(p => p.Id == parcelId && !p.IsDeleted && !p.Garden.IsDeleted &&
            db.Users.Any(u => u.Id == userId && u.IsActive && !u.RequiresAccountActivation &&
                (p.Garden.CreatedBy == userId || u.AssignedGardenId == p.GardenId)) &&
            (from membership in db.UserRoles
             join role in db.Roles on membership.RoleId equals role.Id
             where membership.UserId == userId && role.Name == "FarmManager"
             select membership.UserId).Any(), ct);
    }

}

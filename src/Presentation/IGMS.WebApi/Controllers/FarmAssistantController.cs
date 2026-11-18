using System.Globalization;
using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using IGMS.WebApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Farmer,FarmManager")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/farm-assistant")]
public sealed class FarmAssistantController(IGMSDbContext db, FarmAssistantNarrator narrator, IConfiguration configuration) : ControllerBase
{
    private IQueryable<Parcel> VisibleParcels()
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(actor)) return db.Parcels.Where(_ => false);
        var managed = db.ManagedGardens(actor);
        var farmer = User.IsInRole("Farmer");
        var manager = User.IsInRole("FarmManager");
        return db.Parcels.Where(p => !p.IsDeleted && !p.Garden.IsDeleted &&
            ((farmer && db.FarmerParcels(actor).Any(a => a.Id == p.Id)) ||
             (manager && managed.Any(g => g.Id == p.GardenId))));
    }

    [HttpGet("parcels")]
    public Task<List<FarmAssistantParcel>> Parcels(CancellationToken ct) =>
        VisibleParcels().OrderBy(p => p.Name).ThenBy(p => p.Id)
            .Select(p => new FarmAssistantParcel(p.Id, p.Name)).ToListAsync(ct);

    [HttpPost("ask")]
    [EnableRateLimiting("FarmAssistant")]
    [RequestSizeLimit(4096)]
    public Task<IActionResult> Ask(FarmAssistantQuestion request, CancellationToken ct) =>
        AnswerAsync(request, false, ct);

    [HttpPost("chat")]
    [EnableRateLimiting("FarmAssistant")]
    [RequestSizeLimit(4096)]
    public Task<IActionResult> Chat(FarmAssistantQuestion request, CancellationToken ct) =>
        AnswerAsync(request, true, ct);

    private async Task<IActionResult> AnswerAsync(FarmAssistantQuestion request, bool chat, CancellationToken ct)
    {
        var parcel = await VisibleParcels().Where(p => p.Id == request.ParcelId)
            .Select(p => new { p.Id, p.Name, p.GardenId }).SingleOrDefaultAsync(ct);
        if (parcel is null) return NotFound();

        var intent = ResolveIntent(request.Question);
        if (chat) intent ??= ResolveFollowUp(request.Question);
        if (intent is null && (!chat || string.IsNullOrWhiteSpace(request.Question)))
            return UnsupportedQuestion();

        var now = DateTime.UtcNow;
        var readings = db.TelemetryLogs.AsNoTracking().Where(t => !t.IsDeleted && t.GardenId == parcel.GardenId &&
            t.ParcelId == parcel.Id && t.Timestamp <= now);
        var alerts = db.AlertLogs.AsNoTracking().Where(a => !a.IsDeleted && a.GardenId == parcel.GardenId &&
            a.ParcelId == parcel.Id && a.TriggeredAt <= now && a.ClimateProfileId != null &&
            (a.AlertType == "AirTemperatureHigh" || a.AlertType == "AirHumidityLow"));

        AlertLog? alert = null;
        if (request.AlertId.HasValue && (chat || intent != "summary"))
        {
            alert = await alerts.SingleOrDefaultAsync(a => a.Id == request.AlertId.Value, ct);
            if (alert is null || (intent == "heat" && alert.AlertType != "AirTemperatureHigh")) return NotFound();
        }

        string? classificationMode = null;
        if (intent is null)
        {
            if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();
            // Classification receives only the current question and whether a scoped alert exists.
            var classification = await narrator.ClassifyAsync(request.Question!.Trim(), alert is not null, ct);
            if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();
            if (classification.Mode == "fallback")
                return StatusCode(503, new { message = "Chưa hiểu được câu hỏi. Hãy dùng các nút gợi ý để xem dữ liệu hệ thống." });
            if (classification.Value is null or "unsupported") return UnsupportedQuestion();
            intent = classification.Value;
            classificationMode = classification.Mode;
        }

        string[] evidence;
        string? nextCheck = null;
        string message;
        if (intent is "summary" or "temperature" or "humidity")
        {
            evidence = await SummarizeAsync(readings, alerts, now, ct, intent);
            message = intent switch
            {
                "temperature" => "Đây là số liệu nhiệt độ không khí trong 24 giờ.",
                "humidity" => "Đây là số liệu độ ẩm không khí trong 24 giờ.",
                _ => "Đây là tình hình khí hậu của lô trong 24 giờ."
            };
        }
        else
        {
            if (alert is null)
                return BadRequest(new { message = "Chọn một cảnh báo khí hậu để mình đối chiếu." });
            var explanation = await ExplainAsync(alert, readings, parcel.Id, intent, ct);
            evidence = explanation.Evidence;
            message = explanation.Message;
            if (chat)
            {
                var (sample, guidance) = await CheckLatestSampleAsync(alert, readings, now, ct);
                evidence = [.. evidence, sample];
                nextCheck = guidance;
            }
        }
        if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();
        // A classified question has already used its model call.
        var result = classificationMode is null
            ? await narrator.OrderAsync(intent, evidence, ct)
            : (Mode: "classified", Evidence: evidence);
        if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();

        return chat
            ? Ok(new FarmAssistantChatReply(parcel.Id, parcel.Name, result.Mode, message, result.Evidence, nextCheck))
            : Ok(new FarmAssistantReply(parcel.Id, parcel.Name, result.Mode, result.Evidence));
    }

    private BadRequestObjectResult UnsupportedQuestion() =>
        BadRequest(new { message = "Trợ lý hỗ trợ tóm tắt 24 giờ, giải thích cảnh báo và kiểm tra hồi phục. Điều khiển bơm, đổi ngưỡng và chẩn đoán bệnh nằm ngoài phạm vi." });

    [HttpGet("parcels/{parcelId:int}/alerts")]
    public async Task<IActionResult> AlertOptions(int parcelId, long? alertId, CancellationToken ct)
    {
        var garden = await VisibleParcels().Where(p => p.Id == parcelId)
            .Select(p => (int?)p.GardenId).SingleOrDefaultAsync(ct);
        if (garden is null) return NotFound();
        var options = await db.AlertLogs.AsNoTracking().Where(a => !a.IsDeleted && a.ParcelId == parcelId &&
            a.GardenId == garden && a.ClimateProfileId != null && (a.AlertType == "AirTemperatureHigh" || a.AlertType == "AirHumidityLow"))
            .OrderByDescending(a => a.Id == alertId).ThenByDescending(a => a.TriggeredAt).ThenByDescending(a => a.Id).Take(30)
            .Select(a => new { a.Id, a.AlertType, a.TriggeredAt }).ToListAsync(ct);
        if (!await VisibleParcels().AnyAsync(p => p.Id == parcelId, ct)) return NotFound();
        return Ok(options.Select(a => new { id = a.Id.ToString(CultureInfo.InvariantCulture), a.AlertType, time = Local(a.TriggeredAt) }));
    }

    private static string? ResolveIntent(string? question) => question?.Trim().Normalize().TrimEnd('?').Trim().ToLowerInvariant() switch
    {
        "summary" or "tóm tắt 24 giờ" or "24 giờ qua lô có gì đáng chú ý" => "summary",
        "explain" or "giải thích cảnh báo" => "explain",
        "vì sao lô này có cảnh báo nóng" => "heat",
        "recovery" or "đã hồi phục chưa" or "cảnh báo này đã hồi phục chưa" => "recovery",
        _ => null
    };

    private static string? ResolveFollowUp(string? question) =>
        question?.Trim().Normalize().TrimEnd('?').Trim().ToLowerInvariant() switch
        {
            "vì sao" or "tại sao" or "vì sao có cảnh báo này" or "nên kiểm tra gì trước" => "explain",
            "giờ đã ổn chưa" or "đã ổn chưa" or "giờ sao rồi" or "hồi phục chưa" => "recovery",
            "còn độ ẩm thì sao" or "độ ẩm thì sao" or "độ ẩm" => "humidity",
            "còn nhiệt độ thì sao" or "nhiệt độ thì sao" or "nhiệt độ" => "temperature",
            _ => null
        };

    private async Task<string[]> SummarizeAsync(
        IQueryable<TelemetryLog> readings, IQueryable<AlertLog> alerts, DateTime now, CancellationToken ct, string intent)
    {
        var start = now.AddHours(-24);
        var window = readings.Where(t => t.Timestamp >= start);
        var samples = window.Select(t => new
        {
            t.Timestamp,
            Device = t.DataSource == "Device",
            Temperature = t.DataSource == "Device" && t.AirTemperatureMeasured && t.AirTemp >= -80 && t.AirTemp <= 80 ? (double?)t.AirTemp : null,
            Humidity = t.DataSource == "Device" && t.AirHumidityMeasured && t.AirHumidity >= 0 && t.AirHumidity <= 100 ? (double?)t.AirHumidity : null
        });
        var data = await samples.GroupBy(_ => 1).Select(g => new
        {
            Total = g.Count(),
            Device = g.Count(t => t.Device),
            LastTemperature = g.Max(t => t.Temperature.HasValue ? (DateTime?)t.Timestamp : null),
            LastHumidity = g.Max(t => t.Humidity.HasValue ? (DateTime?)t.Timestamp : null),
            TemperatureCount = g.Count(t => t.Temperature.HasValue),
            TemperatureMin = g.Min(t => t.Temperature),
            TemperatureMax = g.Max(t => t.Temperature),
            TemperatureAvg = g.Average(t => t.Temperature),
            HumidityCount = g.Count(t => t.Humidity.HasValue),
            HumidityMin = g.Min(t => t.Humidity),
            HumidityMax = g.Max(t => t.Humidity),
            HumidityAvg = g.Average(t => t.Humidity)
        }).SingleOrDefaultAsync(ct);

        var alertIds = await alerts.Where(a => a.TriggeredAt >= start).OrderByDescending(a => a.TriggeredAt)
            .ThenByDescending(a => a.Id).Select(a => a.Id).Take(6).ToListAsync(ct);
        var alertEvidence = alertIds.Count == 0 ? "AlertLogs không ghi nhận cảnh báo khí hậu mới trong khoảng này." :
            "Cảnh báo khí hậu mới từ AlertLogs: " + string.Join(", ", alertIds.Take(5).Select(id => $"#{id}")) +
            (alertIds.Count > 5 ? " và các cảnh báo cũ hơn." : ".");
        var period = $"Nguồn TelemetryLogs, từ {Local(start)} đến {Local(now)}.";
        if (data is null)
        {
            var last = await readings.Where(t => t.DataSource == "Device").MaxAsync(t => (DateTime?)t.Timestamp, ct);
            return [period, last.HasValue ? $"Dữ liệu đã cũ. Bản ghi thiết bị gần nhất lúc {Local(last.Value)}." :
                "Chưa có mẫu trong 24 giờ và chưa có bản ghi thiết bị trước đó.", alertEvidence];
        }

        var temperature = Metric("Nhiệt độ không khí", "°C", data.TemperatureCount, data.Device, data.TemperatureMin, data.TemperatureAvg, data.TemperatureMax, data.LastTemperature, now);
        var humidity = Metric("Độ ẩm không khí", "%RH", data.HumidityCount, data.Device, data.HumidityMin, data.HumidityAvg, data.HumidityMax, data.LastHumidity, now);
        if (intent == "temperature") return [period, temperature];
        if (intent == "humidity") return [period, humidity];
        return [period,
            $"Có {data.Device}/{data.Total} bản ghi gắn nguồn Device. Thống kê theo mẫu hợp lệ, không biểu thị mức độ phủ đủ 24 giờ.",
            temperature, humidity,
            alertEvidence];
    }

    private async Task<(string[] Evidence, string Message)> ExplainAsync(
        AlertLog alert, IQueryable<TelemetryLog> readings, int parcelId, string intent, CancellationToken ct)
    {
        var profile = await db.ParcelClimateProfiles.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == alert.ClimateProfileId && p.ParcelId == parcelId, ct);
        var recovery = alert.RecoveredAt is DateTime recovered
            ? $"IGMS ghi nhận hồi phục lúc {Local(recovered)}."
            : "IGMS chưa ghi nhận hồi phục cho cảnh báo này.";
        var recoveryEvidence = alert.RecoveredAt.HasValue
            ? $"B4 ghi nhận hồi phục lúc {Local(alert.RecoveredAt.Value)}."
            : "B4 chưa ghi nhận hồi phục; cần đủ mẫu hợp lệ trên cùng phiên bản hồ sơ.";
        var source = $"AlertLogs #{alert.Id} kích hoạt lúc {Local(alert.TriggeredAt)}, hồ sơ #{alert.ClimateProfileId}.";
        const string missingProfile = "Thiếu phiên bản hồ sơ gốc để đối chiếu ngưỡng.";
        if (profile is null)
            return ([source, recoveryEvidence, missingProfile], intent == "recovery" ? recovery : missingProfile);
        var heat = alert.AlertType == "AirTemperatureHigh";
        var unit = heat ? "°C" : "%RH";
        var threshold = heat ? profile.HighTemperatureC : profile.LowHumidityRh;
        var critical = heat ? profile.CriticalTemperatureC : profile.CriticalHumidityRh;
        var metric = heat ? "Nhiệt độ không khí" : "Độ ẩm không khí";
        var direction = heat ? "trên" : "dưới";
        var rule = $"{metric} {direction} {Number(threshold)} {unit} trong ít nhất {profile.SustainMinutes} phút. " +
            $"Ngưỡng nghiêm trọng {Number(critical)} {unit}; khoảng cách mẫu tối đa {profile.MaxSampleGapSeconds} giây. " +
            (profile.Approved ? "Hồ sơ đã duyệt." : "Hồ sơ thử nghiệm.");
        var candidates = await readings.Where(t => t.DataSource == "Device" && t.DeviceId == alert.DeviceId &&
            t.ClimateProfileId == profile.Id && t.Timestamp == alert.TriggeredAt)
            .OrderByDescending(t => t.Id).Select(t => new {
                t.Id, Value = heat ? t.AirTemp : t.AirHumidity, Valid = heat ? t.AirTemperatureMeasured : t.AirHumidityMeasured
            }).Take(2).ToListAsync(ct);
        var sample = candidates.Count == 1 ? candidates[0] : null;
        var validSample = sample is { Valid: true } && float.IsFinite(sample.Value) &&
            (heat ? sample.Value is >= -80 and <= 80 : sample.Value is >= 0 and <= 100) ? sample : null;
        var sampleEvidence = validSample is not null
            ? $"Mẫu kích hoạt TelemetryLogs #{validSample.Id}: {Number(validSample.Value)} {unit}. Đây là số đo lúc cảnh báo."
            : "Không xác định được một mẫu kích hoạt hợp lệ duy nhất. Ngưỡng được đối chiếu từ hồ sơ gốc.";
        var condition = $"B4 yêu cầu {profile.RecoveryMinutes} phút đủ mẫu về vùng an toàn trên cùng phiên bản. Xác nhận xử lý là trạng thái riêng.";
        if (intent == "recovery")
            return ([recoveryEvidence, condition, source, rule, sampleEvidence], recovery);
        var explanation = $"Hồ sơ cảnh báo quy định {metric.ToLowerInvariant()} {direction} {Number(threshold)} {unit} " +
            $"trong ít nhất {profile.SustainMinutes} phút.";
        if (validSample is not null)
            explanation += $" Mẫu lúc cảnh báo là {Number(validSample.Value)} {unit}.";
        return ([source, rule, sampleEvidence, recoveryEvidence, condition], explanation);
    }

    private async Task<(string Sample, string Guidance)> CheckLatestSampleAsync(
        AlertLog alert, IQueryable<TelemetryLog> readings, DateTime now, CancellationToken ct)
    {
        var heat = alert.AlertType == "AirTemperatureHigh";
        var matching = readings.Where(t => t.DataSource == "Device" && t.DeviceId == alert.DeviceId &&
            t.ClimateProfileId == alert.ClimateProfileId && t.Timestamp >= alert.TriggeredAt);
        var valid = heat
            ? matching.Where(t => t.AirTemperatureMeasured && t.AirTemp >= -80 && t.AirTemp <= 80)
            : matching.Where(t => t.AirHumidityMeasured && t.AirHumidity >= 0 && t.AirHumidity <= 100);
        var last = await valid.MaxAsync(t => (DateTime?)t.Timestamp, ct);
        const string checkSensor = "Kiểm tra kết nối cảm biến và chờ số đo mới trước khi đánh giá lại.";
        if (last is null)
            return ("Chưa có mẫu hợp lệ của thiết bị từ lúc cảnh báo theo cùng phiên bản hồ sơ.", checkSensor);
        var sample = $"Mẫu hợp lệ gần nhất theo phiên bản hồ sơ cảnh báo lúc {Local(last.Value)}.";
        if (now - last.Value > TimeSpan.FromSeconds(MaxSampleAgeSeconds()))
            return (sample + " Dữ liệu này đã cũ.", checkSensor);
        return (sample, alert.RecoveredAt.HasValue
            ? "Tiếp tục theo dõi số đo mới và các cảnh báo phát sinh."
            : "Đối chiếu số đo mới tại lô và theo dõi trạng thái hồi phục trên IGMS.");
    }

    private string Metric(string label, string unit, int valid, int deviceCount, double? min, double? average,
        double? max, DateTime? last, DateTime now)
    {
        if (valid == 0) return $"{label}: thiếu mẫu hợp lệ. {deviceCount} bản ghi Device không có số đo hợp lệ cho chỉ số này.";
        var age = now - last!.Value;
        var maxAge = MaxSampleAgeSeconds();
        return $"{label}: {valid}/{deviceCount} mẫu thiết bị hợp lệ; thấp/TB/cao {Number(min!.Value)}/{Number(average!.Value)}/{Number(max!.Value)} {unit}. " +
            $"Mẫu hợp lệ cuối lúc {Local(last.Value)}." + (age > TimeSpan.FromSeconds(maxAge) ? $" Dữ liệu chỉ số đã cũ (quá {maxAge} giây)." : "");
    }

    private int MaxSampleAgeSeconds() => Math.Max(1, configuration.GetValue("AlertRules:MaxSampleAgeSeconds", 120));
    private static string Number(double value) => value.ToString("0.##", CultureInfo.GetCultureInfo("vi-VN"));
    private static string Local(DateTime value) => value.AddHours(7).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) + " UTC+7";
}

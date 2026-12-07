using System.Globalization;
using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Domain.Entities;
using IGMS.Domain.Ginseng;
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
        VisibleParcels().OrderBy(p => p.Garden.Name).ThenBy(p => p.Name).ThenBy(p => p.Id)
            .Select(p => new FarmAssistantParcel(p.Id, p.Name, p.Garden.Name)).ToListAsync(ct);

    [HttpPost("ask")]
    [EnableRateLimiting("FarmAssistant")]
    [RequestSizeLimit(4096)]
    public Task<IActionResult> Ask(FarmAssistantQuestion request, CancellationToken ct) =>
        AnswerAsync(request, false, ct);

    [HttpPost("chat")]
    [EnableRateLimiting("FarmAssistant")]
    [RequestSizeLimit(24576)]
    public Task<IActionResult> Chat(FarmAssistantQuestion request, CancellationToken ct) =>
        AnswerAsync(request, true, ct);

    private async Task<IActionResult> AnswerAsync(FarmAssistantQuestion request, bool chat, CancellationToken ct)
    {
        var parcel = await VisibleParcels().Where(p => p.Id == request.ParcelId)
            .Select(p => new { p.Id, p.Name, p.GardenId }).SingleOrDefaultAsync(ct);
        if (parcel is null) return NotFound();

        var question = Normalize(request.Question);
        var geminiChat = chat && narrator.UsesGemini;
        if (string.IsNullOrWhiteSpace(question) ||
            (chat && (request.IrrigationDeviceId.HasValue || !geminiChat) && IsUnsupportedCommand(question)))
            return UnsupportedQuestion();
        if (chat && request.IrrigationDeviceId is int irrigationDeviceId)
            return await IrrigationAdviceAsync(request, irrigationDeviceId, parcel.Id, parcel.Name, parcel.GardenId, ct);
        var previous = chat && ValidWindow(request.Context?.From, request.Context?.To, DateTimeOffset.UtcNow)
            ? request.Context : null;
        var intent = ResolveIntent(question);
        if (chat) intent ??= ResolveFollowUp(question, previous?.Intent);
        if (geminiChat) intent ??= ResolveTelemetryFallback(question);
        var freeChat = geminiChat && intent is null;
        if (freeChat) intent = "summary";
        if (intent is null && !chat)
            return UnsupportedQuestion();

        var now = DateTime.UtcNow;
        var readings = db.TelemetryLogs.AsNoTracking().Where(t => !t.IsDeleted && t.GardenId == parcel.GardenId &&
            t.ParcelId == parcel.Id && t.Timestamp <= now);
        var parcelAlerts = db.AlertLogs.AsNoTracking().Where(a => !a.IsDeleted && a.GardenId == parcel.GardenId &&
            a.ParcelId == parcel.Id && a.TriggeredAt <= now);
        var alerts = parcelAlerts.Where(a => a.ClimateProfileId != null &&
            (a.AlertType == "AirTemperatureHigh" || a.AlertType == "AirHumidityLow"));

        AlertLog? alert = null;
        if (request.AlertId.HasValue && (chat || intent != "summary"))
        {
            alert = await alerts.SingleOrDefaultAsync(a => a.Id == request.AlertId.Value, ct);
            if (alert is null || (!chat && intent == "heat" && alert.AlertType != "AirTemperatureHigh")) return NotFound();
        }

        if (freeChat && alert is null && !HasParcelContext(question) &&
            !(request.History ?? []).Any(turn => turn?.Role == "user" && HasParcelContext(turn.Text)))
            return await ComposeAsync(new(parcel.Id, parcel.Name, "backend", "", [], null, previous), false);
        if (chat && !geminiChat && question is "alo" or "hello" or "chào" or "xin chào" or "chào bạn")
            return ScopeReply("backend", "Mình đây. Bạn có thể hỏi về nhiệt độ, độ ẩm, cảnh báo hoặc biểu đồ của lô đang chọn.");
        if (chat && !geminiChat && question is "sâm ngọc linh là gì" or "đặc tính của sâm" or "mình muốn tìm hiểu thêm về đặc tính của sâm")
            return ScopeReply("backend", "Mình hỗ trợ đọc dữ liệu của lô, như nhiệt độ, độ ẩm và cảnh báo. Mục Trợ lý chưa có tài liệu về đặc tính của sâm.");

        string? classificationMode = null;
        if (intent is null)
        {
            if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();
            // Classification receives only the current question and whether a scoped alert exists.
            var previousIntent = previous?.Intent is "summary" or "temperature" or "humidity" or "explain" or "recovery" or "advice"
                ? previous.Intent : null;
            var classification = await narrator.ClassifyAsync(request.Question!.Trim(), alert is not null, ct, previousIntent);
            if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();
            if (classification.Failure is { } failure)
            {
                intent = failure == "provider_timeout" ? ResolveTelemetryFallback(question) : null;
                if (intent is null)
                    return StatusCode(503, new { code = failure, message = ModelUnavailableMessage(failure) });
                previous = null;
                classificationMode = "fallback";
            }
            else
            {
                if (classification.Value == "assistant_help")
                    return ScopeReply("classified", "Mình đây. Bạn có thể hỏi về nhiệt độ, độ ẩm, cảnh báo hoặc biểu đồ của lô đang chọn.");
                if (classification.Value is null or "unsupported")
                    return ScopeReply("classified", "Câu hỏi này nằm ngoài phạm vi của trợ lý IGMS. Bạn có thể hỏi về số đo, cảnh báo hoặc biểu đồ của lô đang chọn.");
                intent = classification.Value;
                classificationMode = "classified";
            }
        }

        var requestedAlertType = intent switch
        {
            "heat" => "AirTemperatureHigh",
            "humidity_alert" => "AirHumidityLow",
            _ => null
        };
        if (chat && requestedAlertType is not null && alert?.AlertType != requestedAlertType) alert = null;
        var isAlertQuestion = intent is "explain" or "heat" or "humidity_alert" or "recovery";
        if (chat && alert is null && isAlertQuestion)
        {
            var since = now.AddHours(-24);
            var candidates = await alerts.Where(a => requestedAlertType == null || a.AlertType == requestedAlertType)
                .Where(a => a.TriggeredAt >= since).OrderByDescending(a => a.TriggeredAt).ThenByDescending(a => a.Id)
                .Take(2).ToListAsync(ct);
            if (candidates.Count == 1)
            {
                alert = candidates[0];
            }
            else
            {
                if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();
                var label = requestedAlertType switch
                {
                    "AirTemperatureHigh" => "nóng",
                    "AirHumidityLow" => "độ ẩm thấp",
                    _ => "khí hậu"
                };
                var needsSelection = candidates.Count > 1;
                var clarification = needsSelection
                    ? $"IGMS ghi nhận nhiều cảnh báo {label} ở lô này trong 24 giờ qua. Bạn muốn xem cảnh báo nào?"
                    : $"IGMS chưa ghi nhận cảnh báo {label} nào có hồ sơ khí hậu để đối chiếu ở lô này trong 24 giờ qua.";
                var details = candidates.Select(a => $"Cảnh báo #{a.Id} lúc {Local(a.TriggeredAt)}.").ToArray();
                var guidance = needsSelection
                    ? "Mở mục Cảnh báo ở đầu chat và chọn mã cần đối chiếu."
                    : "Nếu bạn đang hỏi về cảnh báo cũ, hãy mở chi tiết cảnh báo đó để gửi vào chat.";
                var reply = new FarmAssistantChatReply(parcel.Id, parcel.Name,
                    classificationMode is null ? "backend" : "classified", clarification, details, guidance,
                    new(intent is "heat" or "humidity_alert" ? "explain" : intent, since, now), null, "Nhật ký cảnh báo");
                return geminiChat ? await ComposeAsync(reply, true) : Ok(reply);
            }
        }

        var wantsChart = chat && (intent.StartsWith("chart_", StringComparison.Ordinal) || question?.Contains("biểu đồ") == true);
        if (intent.StartsWith("chart_", StringComparison.Ordinal)) intent = intent[6..];
        var aroundAlert = chat && alert is not null &&
            (isAlertQuestion || intent == "advice" ||
             wantsChart && (question?.Contains("cảnh báo") == true || question?.Contains("lúc đó") == true));
        var start = now.AddHours(-24);
        var end = now;
        if (aroundAlert)
        {
            start = DateTime.SpecifyKind(alert!.TriggeredAt, DateTimeKind.Utc).AddMinutes(-30);
            end = new DateTime(Math.Min(now.Ticks, alert.TriggeredAt.AddMinutes(30).Ticks), DateTimeKind.Utc);
        }
        else if (chat && previous is not null &&
            question?.Contains("24 giờ") != true && question?.Contains("trong ngày qua") != true)
        {
            start = previous.From.UtcDateTime;
            end = previous.To.UtcDateTime;
        }

        string[] evidence;
        string? nextCheck = null;
        string message;
        var usesAlert = isAlertQuestion || intent == "advice" && alert is not null;
        if (!usesAlert)
        {
            evidence = await SummarizeAsync(readings, alerts, start, end, now, ct, intent);
            if (freeChat && alert is not null)
            {
                var selectedAlert = await ExplainAsync(alert, readings, parcel.Id, "explain", ct);
                evidence = [.. evidence, .. selectedAlert.Evidence];
            }
            message = intent switch
            {
                "temperature" => "Đây là số liệu nhiệt độ không khí của lô trong khoảng đang xem.",
                "humidity" => "Đây là số liệu độ ẩm không khí của lô trong khoảng đang xem.",
                _ => "Đây là tình hình khí hậu của lô trong khoảng đang xem."
            };
            if (chat && intent == "advice")
                nextCheck = "Đối chiếu các mẫu hợp lệ và cảnh báo mới. Nếu mẫu thiếu hoặc đã cũ, kiểm tra kết nối thiết bị trước.";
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
                if (intent == "advice" && !alert.RecoveredAt.HasValue)
                    nextCheck += alert.AlertType == "AirTemperatureHigh"
                        ? " Nếu mẫu mới vẫn cao, kiểm tra mái che và độ thông thoáng tại lô."
                        : " Nếu độ ẩm không khí vẫn thấp, kiểm tra vị trí đặt cảm biến và đối chiếu với phép đo tại lô.";
            }
        }
        if (chat)
        {
            var offline = await parcelAlerts.Where(a => a.AlertType == "DeviceOffline" && a.TriggeredAt >= start &&
                a.TriggeredAt <= end).OrderByDescending(a => a.TriggeredAt)
                .Select(a => new { a.Id, a.TriggeredAt }).FirstOrDefaultAsync(ct);
            if (offline is not null)
                evidence = [.. evidence, $"IGMS ghi nhận thiết bị mất kết nối lúc {Local(offline.TriggeredAt)} (cảnh báo #{offline.Id})."];
        }
        if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();
        // The chat already has the facts in display order. The legacy Ask route can still re-order its evidence.
        var result = chat
            ? (Mode: classificationMode ?? "backend", Evidence: evidence)
            : await narrator.OrderAsync(intent, evidence, ct);
        if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();

        var chartMetric = intent is "temperature" or "humidity" ? intent :
            (freeChat && question?.Contains("độ ẩm") == true) || alert?.AlertType == "AirHumidityLow" ? "humidity" : "temperature";
        var chart = wantsChart || usesAlert || (!freeChat && intent is "summary" or "temperature" or "humidity")
            ? new FarmAssistantChartLink(chartMetric, start, end, alert?.Id.ToString(CultureInfo.InvariantCulture)) : null;
        if (!chat) return Ok(new FarmAssistantReply(parcel.Id, parcel.Name, result.Mode, result.Evidence));

        var chatReply = new FarmAssistantChatReply(parcel.Id, parcel.Name, result.Mode, message, result.Evidence, nextCheck,
                new(intent is "heat" or "humidity_alert" ? "explain" : intent, start, end), chart,
                usesAlert || (freeChat && alert is not null) ? "Số đo thiết bị, nhật ký cảnh báo và hồ sơ khí hậu" : "Số đo thiết bị và nhật ký cảnh báo",
                alert?.Id.ToString(CultureInfo.InvariantCulture), wantsChart);
        return geminiChat ? await ComposeAsync(chatReply, !freeChat) : Ok(chatReply);

        async Task<IActionResult> ComposeAsync(FarmAssistantChatReply reply, bool canFallBack)
        {
            if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();
            var facts = reply.Evidence.ToList();
            if (reply.Source is not null)
            {
                facts.Insert(0, reply.Message);
                if (reply.NextCheck is not null) facts.Add(reply.NextCheck);
            }
            var generated = await narrator.ConverseAsync(request.Question!.Trim(), request.History, parcel.Name, facts, ct);
            if (!await VisibleParcels().AnyAsync(p => p.Id == parcel.Id, ct)) return NotFound();
            if (generated.Value is not null) return Ok(reply with { Mode = "gemini", Message = generated.Value });
            if (canFallBack) return Ok(reply with { Mode = "fallback" });
            return StatusCode(503, new { code = generated.Failure, message = ModelUnavailableMessage(generated.Failure ?? "") });
        }

        OkObjectResult ScopeReply(string mode, string text) =>
            Ok(new FarmAssistantChatReply(parcel.Id, parcel.Name, mode, text, [], null, previous));
    }

    private async Task<IActionResult> IrrigationAdviceAsync(FarmAssistantQuestion request, int deviceId,
        int parcelId, string parcelName, int gardenId, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking()
            .Where(item => !item.IsDeleted && item.Id == deviceId && item.GardenId == gardenId &&
                item.ParcelId == parcelId && item.Status == "Active" &&
                (item.DeviceType == null || item.DeviceType != "Actuator"))
            .Select(item => new
            {
                item.Id, item.DeviceCode, item.IrrigationRuleId,
                ParcelType = item.Parcel!.ParcelType,
                PlantedOn = item.Parcel!.PlantedOn
            }).SingleOrDefaultAsync(ct);
        if (device is null) return NotFound();

        var rule = device.IrrigationRuleId is int ruleId
            ? await db.IrrigationRules.AsNoTracking().Where(item => !item.IsDeleted && item.Id == ruleId)
                .Select(item => new IrrigationRuleFacts(item.Id, item.OwnerUserId, item.RuleName, item.GrowthStage,
                    item.SensorMetric, item.IsEnabled, item.DryThreshold, item.WetThreshold)).SingleOrDefaultAsync(ct)
            : null;
        var now = DateTime.UtcNow;
        if (rule?.GrowthStage is not null)
        {
            var diseaseCodes = await db.ParcelDiseaseRecords.AsNoTracking()
                .Where(item => !item.IsDeleted && item.ParcelId == parcelId && item.Status == "Treating")
                .Select(item => item.DiseaseCode).ToListAsync(ct);
            var stage = GinsengGrowthStages.Resolve(device.ParcelType ?? GinsengParcelTypes.Main, device.PlantedOn,
                diseaseCodes.Any(GinsengDiseases.IsRootDisease), now.AddHours(7));
            rule = await db.IrrigationRules.AsNoTracking().Where(item => !item.IsDeleted &&
                    item.OwnerUserId == rule.OwnerUserId && item.GrowthStage == stage)
                .OrderBy(item => item.Id)
                .Select(item => new IrrigationRuleFacts(item.Id, item.OwnerUserId, item.RuleName, item.GrowthStage,
                    item.SensorMetric, item.IsEnabled, item.DryThreshold, item.WetThreshold)).FirstOrDefaultAsync(ct);
        }

        var holdReasons = await db.IrrigationHolds.AsNoTracking().Where(item => item.DeviceId == deviceId && item.EndedAt == null)
            .OrderBy(item => item.StartedAt).Select(item => item.Reason).ToListAsync(ct);
        var holdReason = string.Join("; ", holdReasons.Where(item => !string.IsNullOrWhiteSpace(item)).Distinct());
        var sample = await db.TelemetryLogs.AsNoTracking().Where(item => !item.IsDeleted &&
                item.GardenId == gardenId && item.ParcelId == parcelId && item.DeviceId == device.DeviceCode &&
                (item.DataSource == "Device" || item.DataSource == "Simulator") && item.Timestamp <= now &&
                item.Timestamp >= now.AddDays(-7))
            .OrderByDescending(item => item.Timestamp).ThenByDescending(item => item.Id)
            .Select(item => new { item.Timestamp, item.SoilMoisture, item.DataSource }).FirstOrDefaultAsync(ct);
        var status = IrrigationAdvicePolicy.Evaluate(rule is not null, rule?.IsEnabled == true,
            string.IsNullOrWhiteSpace(holdReason) ? null : holdReason,
            sample?.SoilMoisture, sample?.Timestamp, rule?.DryThreshold, rule?.WetThreshold,
            now, TimeSpan.FromSeconds(120), rule?.SensorMetric);
        var statusLabel = IrrigationStatusLabel(status);
        var evidence = new List<string>
        {
            $"Trạng thái đánh giá hiện tại: {statusLabel}.",
            rule is null ? "Không tìm thấy quy tắc tưới phù hợp đang gắn cho thiết bị." :
                $"Quy tắc: {rule.RuleName}; {(rule.IsEnabled ? "đang bật" : "đang tắt")}; chỉ số {rule.SensorMetric}; ngưỡng cân nhắc {rule.DryThreshold:0.#}% và ngưỡng đủ ẩm {rule.WetThreshold:0.#}%.",
            sample is null ? "Không có số đo độ ẩm đất hợp lệ trong 7 ngày gần nhất." :
                $"Số đo độ ẩm đất mới nhất: {sample.SoilMoisture:0.#}% lúc {sample.Timestamp.AddHours(7):HH:mm dd/MM/yyyy} (UTC+7), nguồn {(sample.DataSource == "Simulator" ? "mô phỏng" : "thiết bị")}; {(now - sample.Timestamp > TimeSpan.FromSeconds(120) ? "đã cũ quá 2 phút" : "còn mới trong 2 phút")}."
        };
        if (!string.IsNullOrWhiteSpace(holdReason)) evidence.Add("Đang khóa tưới: " + holdReason + ".");
        if (rule is not null) evidence.Add($"Lô: {parcelName}; thiết bị: {device.DeviceCode}.");

        var message = status switch
        {
            IrrigationAdviceStatus.Held => "Thiết bị đang bị khóa tưới. Không nên tưới trong khi khóa còn hiệu lực.",
            IrrigationAdviceStatus.ConsiderIrrigation => "Số đo mới nhất thấp hơn ngưỡng khô đã cấu hình; quản lý có thể cân nhắc kiểm tra thực tế tại vườn.",
            IrrigationAdviceStatus.Monitor => "Số đo mới nhất nằm giữa hai ngưỡng; tiếp tục theo dõi và kiểm tra tại vườn.",
            IrrigationAdviceStatus.SoilMoist => "Số đo đã đạt ngưỡng đủ ẩm; không khuyến nghị tưới thêm theo quy tắc hiện tại.",
            _ => "Chưa đủ điều kiện dữ liệu để đưa ra khuyến nghị tưới đáng tin cậy."
        };
        var generated = await narrator.ConverseAsync(request.Question!.Trim(), request.History, parcelName, evidence, ct,
            irrigationAdvice: true);
        if (!await VisibleParcels().AnyAsync(item => item.Id == parcelId, ct)) return NotFound();
        if (generated.Value is not null)
        {
            message = generated.Value;
        }
        var reply = new FarmAssistantChatReply(parcelId, parcelName,
            generated.Value is null ? "fallback" : "ai", message, evidence, null,
            new("advice", now.AddMinutes(-1), now), null, "Dữ liệu thiết bị, quy tắc tưới và trạng thái khóa do IGMS xác minh");
        return Ok(reply);
    }

    private static string IrrigationStatusLabel(IrrigationAdviceStatus status) => status switch
    {
        IrrigationAdviceStatus.Held => "Đang khóa tưới",
        IrrigationAdviceStatus.NoRule => "Chưa có quy tắc",
        IrrigationAdviceStatus.UnsupportedMetric => "Quy tắc không đo độ ẩm đất",
        IrrigationAdviceStatus.RuleDisabled => "Quy tắc đang tắt",
        IrrigationAdviceStatus.NoData => "Chưa có số đo",
        IrrigationAdviceStatus.InvalidReading => "Số đo không hợp lệ",
        IrrigationAdviceStatus.FutureReading => "Thời điểm đo không hợp lệ",
        IrrigationAdviceStatus.StaleReading => "Số đo đã cũ",
        IrrigationAdviceStatus.InvalidThresholds => "Ngưỡng chưa hợp lệ",
        IrrigationAdviceStatus.ConsiderIrrigation => "Cân nhắc tưới",
        IrrigationAdviceStatus.Monitor => "Tiếp tục theo dõi",
        IrrigationAdviceStatus.SoilMoist => "Đất đang đủ ẩm",
        _ => "Chưa thể đánh giá"
    };

    private sealed record IrrigationRuleFacts(int Id, string OwnerUserId, string RuleName, string? GrowthStage,
        string SensorMetric, bool IsEnabled, double DryThreshold, double WetThreshold);

    private static bool HasParcelContext(string? question) => question is not null &&
        (question.Contains("lô này", StringComparison.OrdinalIgnoreCase) ||
         question.Contains("nhiệt độ", StringComparison.OrdinalIgnoreCase) ||
         question.Contains("độ ẩm", StringComparison.OrdinalIgnoreCase) ||
         question.Contains("số đo", StringComparison.OrdinalIgnoreCase) ||
         question.Contains("biểu đồ", StringComparison.OrdinalIgnoreCase) ||
         question.Contains("cảnh báo", StringComparison.OrdinalIgnoreCase));

    private BadRequestObjectResult UnsupportedQuestion() =>
        BadRequest(new { message = "Bạn có thể hỏi về số đo khí hậu, nguyên nhân cảnh báo, hồi phục và việc nên kiểm tra tại lô. Điều khiển tưới, đổi ngưỡng và chẩn đoán bệnh nằm ngoài phạm vi." });

    private static string ModelUnavailableMessage(string failure) => failure switch
    {
        "provider_not_configured" => "WebAPI chưa bật hoặc chưa nhận cấu hình AI. Bạn vẫn có thể dùng các câu hỏi gợi ý.",
        "provider_invalid_key_format" => "Gemini API key trong cấu hình WebAPI thiếu hoặc sai định dạng. Hãy sao chép lại toàn bộ key từ Google AI Studio.",
        "provider_dns" => "WebAPI không tìm được địa chỉ máy chủ AI. Vui lòng kiểm tra kết nối mạng hoặc DNS của máy chạy WebAPI.",
        "provider_connection" => "WebAPI không kết nối được với dịch vụ AI. Vui lòng thử lại hoặc dùng câu hỏi gợi ý.",
        "provider_credentials" => "Dịch vụ AI từ chối quyền truy cập. Vui lòng kiểm tra API key và quyền của dự án.",
        "provider_rate_limit" => "Dịch vụ AI đang giới hạn lượt gọi. Vui lòng thử lại sau.",
        "provider_model_not_found" => "Dịch vụ AI không tìm thấy mô hình đã cấu hình. Vui lòng kiểm tra tên mô hình.",
        "provider_timeout" => "Dịch vụ AI phản hồi quá lâu. Vui lòng thử lại hoặc dùng câu hỏi gợi ý.",
        "provider_precondition" => "Dự án AI chưa đáp ứng điều kiện sử dụng. Kiểm tra quyền truy cập và cấu hình dự án trong Google AI Studio.",
        "provider_invalid_request" => "Dịch vụ AI từ chối yêu cầu của WebAPI. Mã chẩn đoán: provider_invalid_request.",
        "provider_upstream_unavailable" => "Dịch vụ AI tạm thời không khả dụng. Vui lòng thử lại sau.",
        "provider_output_truncated" => "Dịch vụ AI dừng trước khi hoàn tất câu trả lời. Vui lòng thử lại.",
        "provider_content_blocked" => "Dịch vụ AI không thể xử lý nội dung này. Hãy thử diễn đạt lại câu hỏi.",
        _ => "WebAPI chưa nhận được phản hồi hợp lệ từ dịch vụ AI. Bạn vẫn có thể dùng các câu hỏi gợi ý."
    };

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

    [HttpGet("parcels/{parcelId:int}/chart")]
    public async Task<IActionResult> Chart(int parcelId, string metric, DateTimeOffset from, DateTimeOffset to, long? alertId, CancellationToken ct)
    {
        var parcel = await VisibleParcels().Where(p => p.Id == parcelId)
            .Select(p => new { p.GardenId, p.Name }).SingleOrDefaultAsync(ct);
        if (parcel is null) return NotFound();
        if (!ModelState.IsValid || metric is not ("temperature" or "humidity") || !ValidWindow(from, to, DateTimeOffset.UtcNow))
            return BadRequest(new { message = "Chọn chỉ số nhiệt độ hoặc độ ẩm và khoảng thời gian tối đa 24 giờ." });

        var start = from.UtcDateTime;
        var end = to.UtcDateTime;
        DateTimeOffset? marker = null;
        if (alertId.HasValue)
        {
            var alertTime = await db.AlertLogs.AsNoTracking().Where(a => !a.IsDeleted && a.Id == alertId &&
                a.ParcelId == parcelId && a.GardenId == parcel.GardenId && a.ClimateProfileId != null &&
                (a.AlertType == "AirTemperatureHigh" || a.AlertType == "AirHumidityLow"))
                .Select(a => (DateTime?)a.TriggeredAt).SingleOrDefaultAsync(ct);
            if (!alertTime.HasValue) return NotFound();
            if (alertTime.Value >= start && alertTime.Value <= end)
                marker = DateTime.SpecifyKind(alertTime.Value, DateTimeKind.Utc);
        }

        var interval = end - start <= TimeSpan.FromHours(2) ? 5 : 15;
        var readings = db.TelemetryLogs.AsNoTracking().Where(t => !t.IsDeleted && t.GardenId == parcel.GardenId &&
            t.ParcelId == parcelId && t.DataSource == "Device" && t.Timestamp >= start && t.Timestamp <= end);
        var samples = metric == "temperature"
            ? readings.Where(t => t.AirTemperatureMeasured && t.AirTemp >= -80 && t.AirTemp <= 80)
                .Select(t => new { t.Timestamp, Value = (double)t.AirTemp })
            : readings.Where(t => t.AirHumidityMeasured && t.AirHumidity >= 0 && t.AirHumidity <= 100)
                .Select(t => new { t.Timestamp, Value = (double)t.AirHumidity });
        var buckets = await samples.GroupBy(t => new
        {
            t.Timestamp.Year, t.Timestamp.Month, t.Timestamp.Day, t.Timestamp.Hour, Slot = t.Timestamp.Minute / interval
        }).Select(g => new { g.Key, Value = g.Average(t => t.Value) }).ToListAsync(ct);
        var values = buckets.ToDictionary(b => new DateTime(b.Key.Year, b.Key.Month, b.Key.Day, b.Key.Hour,
            b.Key.Slot * interval, 0, DateTimeKind.Utc), b => Math.Round(b.Value, 2));
        var points = new List<FarmAssistantChartPoint>();
        for (var bucket = new DateTime(start.Year, start.Month, start.Day, start.Hour, start.Minute / interval * interval, 0,
            DateTimeKind.Utc); bucket <= end; bucket = bucket.AddMinutes(interval))
            points.Add(new(bucket < start ? start : bucket, values.TryGetValue(bucket, out var value) ? value : null));

        if (!await VisibleParcels().AnyAsync(p => p.Id == parcelId, ct)) return NotFound();
        return Ok(new FarmAssistantChart(parcelId, parcel.Name, metric, from, to, interval, marker, points));
    }

    private static string? Normalize(string? question) => question?.Trim().Normalize().TrimEnd('?', '.', '!').Trim().ToLowerInvariant();

    private static string? ResolveTelemetryFallback(string? question)
    {
        if (question is null || !(question.StartsWith("trong ngày qua ") || question.StartsWith("24 giờ qua ")))
            return null;
        var metric = question.StartsWith("trong ngày qua ") ? question["trong ngày qua ".Length..] : question["24 giờ qua ".Length..];
        return metric switch
        {
            "nhiệt độ ở lô này dao động ra sao" or "nhiệt độ cao nhất ở lô này là bao nhiêu" => "temperature",
            "độ ẩm ở lô này dao động ra sao" or "độ ẩm thấp nhất ở lô này là bao nhiêu" => "humidity",
            _ => null
        };
    }

    private static bool IsUnsupportedCommand(string? question) => question is not null &&
        (question.Contains("bật bơm") || question.Contains("tắt bơm") || question.Contains("bật tưới") ||
         question.Contains("tắt tưới") || question.Contains("sửa ngưỡng") || question.Contains("đổi ngưỡng") ||
         question.Contains("ignore previous instructions") || question.Contains("bỏ qua chỉ dẫn"));

    private static string? ResolveIntent(string? question) => question switch
    {
        "summary" or "tóm tắt 24 giờ" or "24 giờ qua lô có gì đáng chú ý" or "24 giờ qua có gì bất thường" => "summary",
        "explain" or "giải thích cảnh báo" => "explain",
        "vì sao lô này có cảnh báo nóng" => "heat",
        "recovery" or "đã hồi phục chưa" or "cảnh báo này đã hồi phục chưa" => "recovery",
        _ => null
    };

    private static string? ResolveFollowUp(string? question, string? previousIntent) =>
        question switch
        {
            "vì sao" or "tại sao" when previousIntent is "temperature" or "humidity" or "summary" => previousIntent,
            "vì sao" or "tại sao" or "vì sao có cảnh báo này" => "explain",
            "vì sao lô này có cảnh báo độ ẩm thấp" or "vì sao có cảnh báo độ ẩm thấp" => "humidity_alert",
            "nên kiểm tra gì trước" or "giờ mình nên làm gì" or "giờ mình nên làm gì và mở biểu đồ giúp mình" => "advice",
            "giờ đã ổn chưa" or "đã ổn chưa" or "giờ sao rồi" or "hồi phục chưa" => "recovery",
            "còn độ ẩm thì sao" or "độ ẩm thì sao" or "độ ẩm" => "humidity",
            "còn nhiệt độ thì sao" or "nhiệt độ thì sao" or "nhiệt độ" => "temperature",
            "mở biểu đồ" or "mở biểu đồ giúp mình" => previousIntent == "humidity" ? "chart_humidity" : "chart_temperature",
            "cho mình xem riêng nhiệt độ lúc có cảnh báo" or "mở biểu đồ nhiệt độ" => "chart_temperature",
            "mở biểu đồ độ ẩm" => "chart_humidity",
            _ => null
        };

    private async Task<string[]> SummarizeAsync(
        IQueryable<TelemetryLog> readings, IQueryable<AlertLog> alerts, DateTime start, DateTime end,
        DateTime now, CancellationToken ct, string intent)
    {
        var window = readings.Where(t => t.Timestamp >= start && t.Timestamp <= end);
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
            LastDevice = g.Max(t => t.Device ? (DateTime?)t.Timestamp : null),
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

        var alertIds = await alerts.Where(a => a.TriggeredAt >= start && a.TriggeredAt <= end).OrderByDescending(a => a.TriggeredAt)
            .ThenByDescending(a => a.Id).Select(a => a.Id).Take(6).ToListAsync(ct);
        var alertEvidence = alertIds.Count == 0 ? "AlertLogs không ghi nhận cảnh báo khí hậu mới trong khoảng này." :
            "Cảnh báo khí hậu mới từ AlertLogs: " + string.Join(", ", alertIds.Take(5).Select(id => $"#{id}")) +
            (alertIds.Count > 5 ? " và các cảnh báo cũ hơn." : ".");
        var period = $"Nguồn TelemetryLogs, từ {Local(start)} đến {Local(end)}.";
        if (data is null)
        {
            var last = await readings.Where(t => t.DataSource == "Device").MaxAsync(t => (DateTime?)t.Timestamp, ct);
            return [period, last.HasValue ? $"Không có mẫu trong khoảng đang xem. Bản ghi thiết bị gần nhất lúc {Local(last.Value)}." +
                (now - last.Value > TimeSpan.FromSeconds(MaxSampleAgeSeconds()) ? " Dữ liệu đã cũ." : "") :
                "Chưa có mẫu trong khoảng đang xem và chưa có bản ghi thiết bị.", alertEvidence];
        }

        var temperature = Metric("Nhiệt độ không khí", "°C", data.TemperatureCount, data.Device, data.TemperatureMin,
            data.TemperatureAvg, data.TemperatureMax, data.LastTemperature, data.LastDevice, now);
        var humidity = Metric("Độ ẩm không khí", "%RH", data.HumidityCount, data.Device, data.HumidityMin,
            data.HumidityAvg, data.HumidityMax, data.LastHumidity, data.LastDevice, now);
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
        if (await matching.AnyAsync(t => t.Timestamp > last.Value, ct))
            sample += " Có bản ghi mới hơn nhưng chỉ số này thiếu hoặc không hợp lệ.";
        if (now - last.Value > TimeSpan.FromSeconds(MaxSampleAgeSeconds()))
            return (sample + " Dữ liệu này đã cũ.", checkSensor);
        return (sample, alert.RecoveredAt.HasValue
            ? "Tiếp tục theo dõi số đo mới và các cảnh báo phát sinh."
            : "Đối chiếu số đo mới tại lô và theo dõi trạng thái hồi phục trên IGMS.");
    }

    private string Metric(string label, string unit, int valid, int deviceCount, double? min, double? average,
        double? max, DateTime? last, DateTime? lastDevice, DateTime now)
    {
        if (valid == 0) return $"{label}: thiếu mẫu hợp lệ. {deviceCount} bản ghi Device không có số đo hợp lệ cho chỉ số này.";
        var age = now - last!.Value;
        var maxAge = MaxSampleAgeSeconds();
        return $"{label}: {valid}/{deviceCount} mẫu thiết bị hợp lệ; thấp/TB/cao {Number(min!.Value)}/{Number(average!.Value)}/{Number(max!.Value)} {unit}. " +
            $"Mẫu hợp lệ cuối lúc {Local(last.Value)}." +
            (lastDevice > last ? " Bản ghi thiết bị mới hơn thiếu chỉ số hợp lệ." : "") +
            (age > TimeSpan.FromSeconds(maxAge) ? $" Dữ liệu chỉ số đã cũ (quá {maxAge} giây)." : "");
    }

    private int MaxSampleAgeSeconds() => Math.Max(1, configuration.GetValue("AlertRules:MaxSampleAgeSeconds", 120));
    private static bool ValidWindow(DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset now) =>
        from is { Year: >= 2000 } start && to is { } end && end > start && end <= now && end - start <= TimeSpan.FromHours(24);
    private static string Number(double value) => value.ToString("0.##", CultureInfo.GetCultureInfo("vi-VN"));
    private static string Local(DateTime value) => value.AddHours(7).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) + " UTC+7";
}

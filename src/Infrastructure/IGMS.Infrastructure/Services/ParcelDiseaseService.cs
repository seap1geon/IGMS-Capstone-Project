using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Domain.Ginseng;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

/// <inheritdoc cref="IParcelDiseaseService"/>
public sealed class ParcelDiseaseService(
    IGMSDbContext db,
    IGinsengIrrigationService ginseng,
    IStaffNotificationService staffNotifications,
    ILogger<ParcelDiseaseService> logger) : IParcelDiseaseService
{
    private static DateTime VietnamNow => DateTime.UtcNow.AddHours(7);

    public async Task<ParcelDiseaseOperationResult> RecordAsync(RecordParcelDiseaseRequest request, CancellationToken ct = default)
    {
        var parcel = await db.Parcels.AsNoTracking()
            .Where(p => p.Id == request.ParcelId && !p.IsDeleted && !p.Garden.IsDeleted)
            .Select(p => new { p.Id, p.Name, p.GardenId, GardenName = p.Garden.Name })
            .FirstOrDefaultAsync(ct);
        if (parcel is null)
            return new ParcelDiseaseOperationResult(false, "Không tìm thấy lô canh tác.", NotFound: true);

        var disease = GinsengDiseases.Find(request.DiseaseCode);
        if (disease is null
            || request.DetectedOn.Year < 2000
            || request.DetectedOn.Date > VietnamNow.Date
            || request.AffectedPlants is < 0 or > 1_000_000
            || DiseaseSeverities.All.All(item => item.Code != request.Severity)
            || (request.Measures?.Length ?? 0) > 1000)
        {
            return new ParcelDiseaseOperationResult(false, "Kiểm tra lại bệnh, ngày phát hiện, số cây và mức độ.");
        }

        var record = new ParcelDiseaseRecord
        {
            ParcelId = parcel.Id,
            DiseaseCode = disease.Code,
            DetectedOn = request.DetectedOn.Date,
            AffectedPlants = request.AffectedPlants,
            Severity = request.Severity,
            Measures = string.IsNullOrWhiteSpace(request.Measures) ? null : request.Measures.Trim(),
            Status = DiseaseRecordStatuses.Treating,
            RecordedByUserId = request.ActorUserId,
            CreatedAt = DateTime.UtcNow
        };
        db.ParcelDiseaseRecords.Add(record);
        await db.SaveChangesAsync(ct);

        var action = string.IsNullOrWhiteSpace(request.IrrigationAction)
            ? (disease.AffectsRoot ? DiseaseIrrigationActions.DiseasedRule : DiseaseIrrigationActions.Keep)
            : request.IrrigationAction.Trim();

        string message;
        string? irrigationNote = null;
        if (action == DiseaseIrrigationActions.Disable)
        {
            var lockedCount = await ginseng.LockParcelForDiseaseAsync(parcel.Id, $"Tạm dừng tưới khi ghi nhận {disease.Name}", ct);
            message = lockedCount > 0
                ? $"Đã ghi nhận {disease.Name} và tắt tạm thời tưới tự động cho {lockedCount} thiết bị trong lô cho đến khi xử lý xong."
                : $"Đã ghi nhận {disease.Name}. Tưới tự động của các thiết bị trong lô hiện đang tạm dừng.";
            irrigationNote = "Tưới tự động của lô đã được tạm dừng.";
        }
        else if (action == DiseaseIrrigationActions.Keep)
        {
            message = disease.AffectsRoot
                ? $"Đã ghi nhận {disease.Name} và giữ nguyên quy tắc tưới hiện tại theo lựa chọn của bạn."
                : $"Đã ghi nhận {disease.Name}. Quy tắc tưới giữ nguyên; điều kiện phòng bệnh lá vẫn hạn chế làm ướt lá.";
        }
        else if (disease.AffectsRoot)
        {
            await RunGinsengPolicySafelyAsync(parcel.Id, ct);
            message = $"Đã ghi nhận {disease.Name}. Thiết bị tưới tự động trong lô chuyển sang quy tắc \"Lô có bệnh\" cho đến khi bấm \"Đã xử lý\"; thiết bị dùng quy tắc tùy chỉnh giữ nguyên.";
            irrigationNote = "Tưới tự động trong lô đã chuyển sang quy tắc \"Lô có bệnh\".";
        }
        else
        {
            message = $"Đã ghi nhận {disease.Name}. Quy tắc tưới giữ nguyên; điều kiện phòng bệnh lá vẫn hạn chế làm ướt lá.";
        }

        if (request.NotifyManagers)
        {
            try
            {
                await staffNotifications.NotifyDiseaseRecordedAsync(
                    parcel.GardenId,
                    parcel.GardenName,
                    parcel.Name,
                    disease.Name,
                    DiseaseSeverities.Label(request.Severity),
                    irrigationNote,
                    request.ActorUserId,
                    request.ActorDisplay,
                    ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Không thể gửi thông báo ghi nhận bệnh cho quản lý vườn {GardenId}", parcel.GardenId);
            }
        }

        return new ParcelDiseaseOperationResult(true, message, record.Id);
    }

    public async Task<ParcelDiseaseOperationResult> ResolveAsync(ResolveParcelDiseaseRequest request, CancellationToken ct = default)
    {
        var parcel = await db.Parcels.AsNoTracking()
            .Where(p => p.Id == request.ParcelId && !p.IsDeleted && !p.Garden.IsDeleted)
            .Select(p => new { p.Id, p.Name, p.GardenId, GardenName = p.Garden.Name })
            .FirstOrDefaultAsync(ct);
        if (parcel is null)
            return new ParcelDiseaseOperationResult(false, "Không tìm thấy lô canh tác.", NotFound: true);

        var record = await db.ParcelDiseaseRecords
            .FirstOrDefaultAsync(item => item.Id == request.RecordId && item.ParcelId == parcel.Id && !item.IsDeleted, ct);
        if (record is null)
            return new ParcelDiseaseOperationResult(false, "Không tìm thấy bản ghi bệnh hại.", NotFound: true);

        var diseaseName = GinsengDiseases.Label(record.DiseaseCode);
        if (record.Status == DiseaseRecordStatuses.Resolved)
            return new ParcelDiseaseOperationResult(true, $"Đã đánh dấu đã xử lý {diseaseName}.", record.Id);

        var cleanNote = string.IsNullOrWhiteSpace(request.Note)
            ? null
            : request.Note.Trim()[..Math.Min(request.Note.Trim().Length, 500)];

        record.Status = DiseaseRecordStatuses.Resolved;
        record.ResolvedAt = DateTime.UtcNow;
        record.ResolvedByUserId = request.ActorUserId;
        record.ResolutionNote = cleanNote;
        await db.SaveChangesAsync(ct);

        var treatingCodes = await db.ParcelDiseaseRecords.AsNoTracking()
            .Where(item => item.ParcelId == parcel.Id && !item.IsDeleted && item.Status == DiseaseRecordStatuses.Treating)
            .Select(item => item.DiseaseCode)
            .ToListAsync(ct);
        var hasRemainingRootDisease = treatingCodes.Any(GinsengDiseases.IsRootDisease);

        string message;
        string? notifySummary;
        if (hasRemainingRootDisease)
        {
            await RunGinsengPolicySafelyAsync(parcel.Id, ct);
            message = $"Đã đánh dấu đã xử lý {diseaseName}. Lô vẫn còn bệnh rễ/củ khác đang xử lý nên chế độ hạn chế/tạm dừng tưới được giữ nguyên.";
            notifySummary = "Lô vẫn còn bệnh rễ/củ khác đang điều trị nên chế độ hạn chế tưới được giữ nguyên.";
        }
        else if (request.ResumeAuto == false)
        {
            await ginseng.LockParcelForDiseaseAsync(parcel.Id, $"Giữ tạm dừng tưới sau khi xử lý {diseaseName}", ct);
            message = $"Đã đánh dấu đã xử lý {diseaseName}. Tưới tự động vẫn đang tạm dừng theo lựa chọn của bạn.";
            notifySummary = "Tưới tự động vẫn đang giữ tạm dừng để theo dõi thêm.";
        }
        else
        {
            var released = await ginseng.ReleaseDiseaseLockAsync(parcel.Id, $"Đã xử lý {diseaseName}", ct);
            await RunGinsengPolicySafelyAsync(parcel.Id, ct);
            message = released > 0
                ? $"Đã đánh dấu đã xử lý {diseaseName} và bật lại tưới tự động cho lô."
                : $"Đã đánh dấu đã xử lý {diseaseName}.";
            notifySummary = released > 0
                ? "Tưới tự động của lô đã được mở khóa trở lại."
                : cleanNote != null ? $"Ghi chú xử lý: {cleanNote}" : null;
        }

        if (request.NotifyManagers)
        {
            try
            {
                await staffNotifications.NotifyDiseaseResolvedAsync(
                    parcel.GardenId,
                    parcel.GardenName,
                    parcel.Name,
                    diseaseName,
                    notifySummary,
                    request.ActorUserId,
                    request.ActorDisplay,
                    ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Không thể gửi thông báo xử lý bệnh cho quản lý vườn {GardenId}", parcel.GardenId);
            }
        }

        return new ParcelDiseaseOperationResult(true, message, record.Id);
    }

    private async Task RunGinsengPolicySafelyAsync(int parcelId, CancellationToken ct)
    {
        try
        {
            await ginseng.RunAsync(DateTime.UtcNow, parcelId, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể áp dụng lại chính sách tưới sâm Ngọc Linh cho lô {ParcelId}", parcelId);
        }
    }
}

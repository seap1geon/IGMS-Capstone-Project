namespace IGMS.Application.Interfaces;

/// <summary>
/// Chính sách tưới theo sâm Ngọc Linh, chạy trên server:
/// 1. Lô ở chế độ Auto được gán quy tắc theo giai đoạn sinh trưởng (tháng hiện tại, loại lô, ngày trồng, bệnh rễ/củ).
/// 2. Điều kiện tự dừng tưới (phòng thối củ, bệnh lá, sương muối) tạm tắt tưới tự động của thiết bị
///    bằng cờ is_auto=false và mở lại khi hết nguy cơ.
/// ESP32 vẫn nhận đúng gói cấu hình 4 thông số như trước.
/// </summary>
public interface IGinsengIrrigationService
{
    /// <param name="utcNow">Thời điểm UTC đang xét.</param>
    /// <param name="parcelId">Chỉ xử lý một lô; null là tất cả.</param>
    Task<GinsengIrrigationRunResult> RunAsync(DateTime utcNow, int? parcelId = null, CancellationToken cancellationToken = default);

    /// <summary>Tạm khóa tưới tự động của các thiết bị đang chạy quy tắc trong lô khi ghi nhận bệnh hại.</summary>
    Task<int> LockParcelForDiseaseAsync(int parcelId, string reason, CancellationToken cancellationToken = default);

    /// <summary>Gỡ khóa tưới do bệnh hại của các thiết bị trong lô.</summary>
    Task<int> ReleaseDiseaseLockAsync(int parcelId, string endReason, CancellationToken cancellationToken = default);
}

public sealed class GinsengIrrigationRunResult
{
    public int DevicesReassigned { get; set; }
    public int HoldsStarted { get; set; }
    public int HoldsReleased { get; set; }
    /// <summary>Lô Auto chưa có quy tắc mẫu cho giai đoạn hiện tại.</summary>
    public List<string> MissingStageRules { get; } = new();
}

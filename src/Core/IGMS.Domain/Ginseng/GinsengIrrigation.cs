namespace IGMS.Domain.Ginseng;

/// <summary>
/// Danh mục giai đoạn sinh trưởng sâm Ngọc Linh dùng để chọn quy tắc tưới.
/// Mốc tháng theo "Quy_trinh_trong_Sam_Ngoc_Linh.docx" và Hướng dẫn GACP-WHO (QĐ 985/QĐ-SNNMT, 2026).
/// Giá trị mặc định 4 thông số là giá trị khởi điểm đề xuất; quản lý chỉnh được và cần hiệu chỉnh theo cảm biến tại vườn.
/// Thời gian nghỉ là "nghỉ ngấm" giữa hai nhịp tưới (10–600 giây) như firmware đang dùng.
/// </summary>
public static class GinsengGrowthStages
{
    public const string NurseryDry = "NurseryDry";
    public const string NurseryWet = "NurseryWet";
    public const string NewlyPlanted = "NewlyPlanted";
    public const string Emergence = "Emergence";
    public const string LeafFlower = "LeafFlower";
    public const string RainySeason = "RainySeason";
    public const string Dormancy = "Dormancy";
    public const string Diseased = "Diseased";

    /// <summary>Số ngày đầu sau khi trồng được xem là "mới trồng".</summary>
    public const int NewlyPlantedDays = 60;

    public static readonly IReadOnlyList<GinsengStageDefinition> All = new[]
    {
        new GinsengStageDefinition(NurseryDry, "Vườn ươm, mùa khô", "T11–T4", 65, 75, 60, 300,
            "Cây con 1–2 tuổi chịu hạn kém; GACP-WHO: vườn ươm tưới 2–3 lần/tuần hoặc nhiều hơn trong mùa khô."),
        new GinsengStageDefinition(NurseryWet, "Vườn ươm, mùa mưa", "T5–T10", 60, 70, 45, 600,
            "Giữ ẩm nhưng không để đọng nước; phá váng mặt luống sau mưa lớn."),
        new GinsengStageDefinition(NewlyPlanted, "Mới trồng", $"{NewlyPlantedDays} ngày đầu", 55, 65, 45, 600,
            "Sau khi trồng tưới nhẹ, phủ lá khô 3–5 cm giữ ẩm."),
        new GinsengStageDefinition(Emergence, "Nảy mầm, ra lá", "T1–T3", 60, 72, 60, 300,
            "Mùa khô, cây đâm chồi ra lá cần giữ ẩm."),
        new GinsengStageDefinition(LeafFlower, "Lá phát triển, ra hoa", "T4–T5", 58, 70, 60, 300,
            "Giữ ẩm ổn định trong giai đoạn lá phát triển và ra hoa."),
        new GinsengStageDefinition(RainySeason, "Mùa mưa, nuôi quả và củ", "T6–T9", 50, 62, 30, 600,
            "Nguy cơ thối củ cao nhất; ưu tiên thoát nước, không để ngập úng cục bộ."),
        new GinsengStageDefinition(Dormancy, "Tàn lụi, ngủ đông", "T10–T12", 45, 55, 30, 600,
            "Cây tàn lụi và ngủ đông; chỉ giữ ẩm tối thiểu, rễ dễ thối."),
        new GinsengStageDefinition(Diseased, "Lô có bệnh (rễ, củ)", "Khi ghi nhận bệnh", 40, 50, 30, 600,
            "Hạn chế nước để bệnh không lan qua đất ẩm; nhổ, tiêu hủy cây bệnh.")
    };

    public static GinsengStageDefinition? Find(string? code) =>
        code == null ? null : All.FirstOrDefault(stage => stage.Code == code);

    public static string Label(string? code) => Find(code)?.Name ?? "Quy tắc tùy chỉnh";

    /// <summary>
    /// Giai đoạn của lô tại ngày giờ Việt Nam <paramref name="localNow"/>.
    /// Ưu tiên: lô có bệnh rễ/củ → vườn ươm → mới trồng → giai đoạn theo tháng.
    /// </summary>
    public static string Resolve(string parcelType, DateTime? plantedOn, bool hasRootDisease, DateTime localNow)
    {
        if (hasRootDisease) return Diseased;
        var month = localNow.Month;
        if (parcelType == GinsengParcelTypes.Nursery)
            return month is >= 5 and <= 10 ? NurseryWet : NurseryDry;
        if (plantedOn.HasValue && localNow.Date >= plantedOn.Value.Date && localNow.Date < plantedOn.Value.Date.AddDays(NewlyPlantedDays))
            return NewlyPlanted;
        return month switch
        {
            <= 3 => Emergence,
            <= 5 => LeafFlower,
            <= 9 => RainySeason,
            _ => Dormancy
        };
    }

    /// <summary>Mùa khí hậu vùng núi Ngọc Linh: mùa khô T11–T4, mùa mưa T5–T10.</summary>
    public static string SeasonLabel(int month) => month is >= 5 and <= 10 ? "mùa mưa" : "mùa khô";
}

public sealed record GinsengStageDefinition(string Code, string Name, string MonthsLabel,
    double DryThreshold, double WetThreshold, int PumpDurationSeconds, int CooldownSeconds, string Note);

public static class GinsengParcelTypes
{
    public const string Main = "Main";
    public const string Nursery = "Nursery";

    public static string Label(string? type) => type == Nursery ? "Vườn ươm" : "Trồng chính";
}

/// <summary>
/// Chế độ tưới của một thiết bị, suy ra từ quy tắc đang gắn (không lưu riêng):
/// quy tắc mẫu "Sâm NL" (có GrowthStage) là Auto, quy tắc tùy chỉnh là Manual.
/// </summary>
public static class ParcelIrrigationModes
{
    /// <summary>Thiết bị dùng quy tắc tùy chỉnh do quản lý chọn (hành vi như trước).</summary>
    public const string Manual = "Manual";
    /// <summary>Thiết bị dùng quy tắc mẫu; server tự đổi quy tắc theo giai đoạn sinh trưởng.</summary>
    public const string Auto = "Auto";
}

/// <summary>Bệnh hại thường gặp trên sâm Ngọc Linh theo mục 7.1 Hướng dẫn GACP-WHO.</summary>
public static class GinsengDiseases
{
    public static readonly IReadOnlyList<GinsengDiseaseDefinition> All = new[]
    {
        new GinsengDiseaseDefinition("RootRot", "Thối củ", true),
        new GinsengDiseaseDefinition("CollarRot", "Lở cổ rễ", true),
        new GinsengDiseaseDefinition("BlackStemRot", "Thối đen gốc", true),
        new GinsengDiseaseDefinition("LeafSpot", "Đốm lá", false),
        new GinsengDiseaseDefinition("Anthracnose", "Thán thư", false),
        new GinsengDiseaseDefinition("Other", "Bệnh khác", false)
    };

    public static GinsengDiseaseDefinition? Find(string? code) =>
        code == null ? null : All.FirstOrDefault(disease => disease.Code == code);

    public static string Label(string? code) => Find(code)?.Name ?? code ?? "";

    public static bool IsRootDisease(string? code) => Find(code)?.AffectsRoot == true;
}

public sealed record GinsengDiseaseDefinition(string Code, string Name, bool AffectsRoot);

public static class DiseaseRecordStatuses
{
    public const string Treating = "Treating";
    public const string Resolved = "Resolved";
}

public static class DiseaseSeverities
{
    public static readonly IReadOnlyList<(string Code, string Name)> All = new[]
    {
        ("Light", "Nhẹ"), ("Medium", "Trung bình"), ("Severe", "Nặng")
    };

    public static string Label(string? code) => All.FirstOrDefault(item => item.Code == code).Name ?? code ?? "";
}

/// <summary>Ba điều kiện tự dừng tưới để phòng bệnh. Ngưỡng mặc định là đề xuất, quản lý chỉnh được.</summary>
public static class IrrigationGuardTypes
{
    public const string RootRot = "RootRot";
    public const string LeafDisease = "LeafDisease";
    public const string Frost = "Frost";
    public const string DiseaseLock = "DiseaseLock";

    public static readonly IReadOnlyList<string> All = new[] { RootRot, LeafDisease, Frost };

    public static string Label(string? type) => type switch
    {
        RootRot => "Phòng thối củ",
        LeafDisease => "Phòng bệnh lá",
        Frost => "Phòng sương muối",
        DiseaseLock => "Khóa do bệnh hại",
        _ => type ?? ""
    };

    public static string Action(string? type) => type switch
    {
        RootRot => "Khơi rãnh thoát nước, phá váng mặt luống",
        LeafDisease => "Tỉa bỏ lá bệnh, giữ luống thông thoáng",
        Frost => "Phủ thêm lá khô, kiểm tra mái che",
        DiseaseLock => "Xử lý xong bệnh hại và bật lại tưới tự động",
        _ => ""
    };
}

public static class DiseaseIrrigationActions
{
    public const string Disable = "disable";
    public const string DiseasedRule = "diseased_rule";
    public const string Keep = "keep";
}

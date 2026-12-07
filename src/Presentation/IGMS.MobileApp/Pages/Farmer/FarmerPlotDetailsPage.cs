using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmerPlotDetailsPage : FarmerSubPage
{
    public FarmerPlotDetailsPage(FarmerService farmerService, FarmerParcelDetail parcel, int onlineCount, int totalCount, double? soilMoisture, double? airTemperature, bool isIrrigating)
        : base($"Chi tiết lô · {parcel.Name}", "Thông tin canh tác và tình trạng khu vườn", "🌱")
    {
        var overview = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 9,
            RowSpacing = 9
        };
        AddField(overview, 0, 0, "Mã lô", parcel.Id.ToString());
        AddField(overview, 0, 1, "Diện tích", FormatArea(parcel.AreaSquareMeters));
        AddField(overview, 1, 0, "Số lượng cây", parcel.PlantCount?.ToString("N0") ?? "Chưa cập nhật");
        AddField(overview, 1, 1, "Tình trạng", Display(parcel.CultivationStatus));
        AddField(overview, 2, 0, "Trạm hoạt động", $"{onlineCount}/{totalCount}");
        AddField(overview, 2, 1, "Trạng thái tưới", isIrrigating ? "Đang tưới" : "Không tưới");
        AddField(overview, 3, 0, "Ngưỡng tưới", $"{parcel.IrrigationThreshold:N0}%");
        AddField(overview, 3, 1, "Thổ nhưỡng", Display(parcel.SoilType));

        var climate = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 9
        };
        climate.Add(Metric("Độ ẩm đất trung bình", FormatMetric(soilMoisture, "%"), "#ECFDF5"), 0, 0);
        climate.Add(Metric("Nhiệt độ trung bình", FormatMetric(airTemperature, "°C"), "#FFFBEB"), 1, 0);

        var deviceCodes = parcel.DeviceCodes.Count == 0 ? "Chưa gán thiết bị" : string.Join(", ", parcel.DeviceCodes);
        PageBody.Children.Add(FarmerUi.Label("🌱 TỔNG QUAN LÔ", 12, FarmerUi.Muted, FontAttributes.Bold));
        PageBody.Children.Add(overview);
        PageBody.Children.Add(FarmerUi.Label("🌡️ ĐIỀU KIỆN VƯỜN", 12, FarmerUi.Muted, FontAttributes.Bold));
        PageBody.Children.Add(climate);
        var diseaseStatus = parcel.TreatingDiseaseCount > 0
            ? $"Đang điều trị {parcel.TreatingDiseaseCount} ca: {string.Join(", ", parcel.ActiveDiseases ?? [])}"
            : "Hiện không có bệnh đang điều trị.";
        if (parcel.HasDiseaseLock) diseaseStatus += "\nTưới tự động đang khóa do bệnh hại.";
        var openDiseases = new Button
        {
            Text = "Mở sổ bệnh hại",
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            BackgroundColor = FarmerUi.Green,
            CornerRadius = 14,
            Padding = new Thickness(14, 9)
        };
        openDiseases.Clicked += async (_, _) => await WorkspaceDialogs.PushPageAsync(new FarmerDiseasesPage(farmerService, parcel.Id));
        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 9,
            Children =
            {
                FarmerUi.Label("🦠 TÌNH TRẠNG BỆNH HẠI", 11, FarmerUi.Muted, FontAttributes.Bold),
                FarmerUi.Label(diseaseStatus, 13, parcel.TreatingDiseaseCount > 0 ? Color.FromArgb("#B91C1C") : FarmerUi.Text),
                openDiseases
            }
        }, Color.FromArgb("#E7EEE8"), 12));
        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                FarmerUi.Label("📡 THIẾT BỊ", 10, FarmerUi.Muted, FontAttributes.Bold),
                FarmerUi.Label(deviceCodes, 13, FarmerUi.Text),
                FarmerUi.Label("📝 GHI CHÚ", 10, FarmerUi.Muted, FontAttributes.Bold),
                FarmerUi.Label(Display(parcel.Description), 13, FarmerUi.Text)
            }
        }, Color.FromArgb("#E7EEE8"), 12));
    }

    private static void AddField(Grid grid, int row, int column, string label, string value)
    {
        grid.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 4,
            Children = { FarmerUi.Label(label.ToUpperInvariant(), 9, FarmerUi.Muted, FontAttributes.Bold), FarmerUi.Label(value, 12, FarmerUi.Text, FontAttributes.Bold) }
        }, Color.FromArgb("#E7EEE8"), 10), column, row);
    }

    private static View Metric(string title, string value, string background)
    {
        var card = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 4,
            Children = { FarmerUi.Label($"{(title.Contains("ẩm", StringComparison.OrdinalIgnoreCase) ? "💧" : "🌡️")} {title}", 10, FarmerUi.Muted), FarmerUi.Label(value, 16, FarmerUi.Text, FontAttributes.Bold) }
        }, Color.FromArgb("#E7EEE8"), 11);
        card.BackgroundColor = Color.FromArgb(background);
        return card;
    }

    private static string FormatMetric(double? value, string unit) => value is null ? "--" : $"{value:0.0}{unit}";
    private static string FormatArea(double? area) => area is null ? "Quy mô chưa cập nhật" : $"{area:N0} m²";
    private static string Display(string? value) => string.IsNullOrWhiteSpace(value) ? "Chưa cập nhật" : value;
}

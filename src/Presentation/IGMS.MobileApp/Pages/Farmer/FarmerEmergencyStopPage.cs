using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmerEmergencyStopPage : FarmerSubPage
{
    private readonly FarmerService _farmerService;
    private readonly IReadOnlyList<FarmerDevice> _devices;
    private readonly Func<Task> _onUpdated;
    private readonly Label _feedback;
    private readonly Button _requestButton;
    private readonly VerticalStackLayout _confirmation;
    private bool _isSending;

    public FarmerEmergencyStopPage(FarmerService farmerService, IReadOnlyList<FarmerDevice> devices, Func<Task> onUpdated)
        : base("Tắt tưới khẩn cấp", "Gửi yêu cầu dừng đến thiết bị đang tưới", "🛑")
    {
        _farmerService = farmerService;
        _devices = devices;
        _onUpdated = onUpdated;
        _feedback = FarmerUi.Label("Kiểm tra danh sách trước khi xác nhận.", 12, FarmerUi.Muted);
        _requestButton = new Button
        {
            Text = $"Dừng tưới cho {devices.Count} thiết bị",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            BackgroundColor = Color.FromArgb("#B3261E"),
            CornerRadius = 12,
            Padding = new Thickness(14, 12)
        };
        _requestButton.Clicked += (_, _) => _confirmation.IsVisible = true;

        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                FarmerUi.Label("YÊU CẦU KHẨN CẤP", 11, Color.FromArgb("#B3261E"), FontAttributes.Bold),
                FarmerUi.Label("Thao tác này gửi lệnh tắt relay tưới cho các thiết bị dưới đây. Thiết bị sẽ cần kết nối để nhận lệnh.", 13, FarmerUi.Text)
            }
        }, Color.FromArgb("#F6C5BF"), 13));

        var deviceList = new VerticalStackLayout { Spacing = 8 };
        foreach (var device in devices)
        {
            deviceList.Children.Add(FarmerUi.Card(new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 8,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 3,
                        Children = { FarmerUi.Label(device.DeviceCode, 14, FarmerUi.GreenDark, FontAttributes.Bold), FarmerUi.Label(device.ParcelDisplayName, 12, FarmerUi.Muted) }
                    },
                    FarmerUi.Label("ĐANG TƯỚI", 10, Color.FromArgb("#A04B00"), FontAttributes.Bold)
                }
            }, padding: 12));
            var row = (Grid)((Border)deviceList.Children[^1]).Content;
            row.SetColumn(row.Children[1], 1);
        }
        PageBody.Children.Add(deviceList);
        PageBody.Children.Add(_feedback);
        PageBody.Children.Add(_requestButton);

        _confirmation = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 8,
            Children =
            {
                FarmerUi.Label($"Gửi {devices.Count} lệnh dừng tưới?", 13, FarmerUi.Text, FontAttributes.Bold),
                new HorizontalStackLayout
                {
                    Spacing = 8,
                    Children = { ConfirmButton(), CancelButton() }
                }
            }
        };
        PageBody.Children.Add(FarmerUi.Card(_confirmation, Color.FromArgb("#F6C5BF"), 12));
    }

    private Button ConfirmButton()
    {
        var button = new Button { Text = "Xác nhận dừng tất cả", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, BackgroundColor = Color.FromArgb("#B3261E"), CornerRadius = 10, Padding = new Thickness(10, 9) };
        button.Clicked += OnConfirmClicked;
        return button;
    }

    private Button CancelButton()
    {
        var button = new Button { Text = "Hủy", FontSize = 12, TextColor = FarmerUi.Text, BackgroundColor = Color.FromArgb("#F2F4F7"), CornerRadius = 10, Padding = new Thickness(12, 9) };
        button.Clicked += (_, _) => _confirmation.IsVisible = false;
        return button;
    }

    private async void OnConfirmClicked(object? sender, EventArgs e)
    {
        if (_isSending) return;
        _isSending = true;
        _requestButton.IsEnabled = false;
        _feedback.Text = "Đang gửi lệnh dừng...";
        var succeeded = 0;
        var failed = 0;
        await WorkspaceDialogs.RunWithLoadingAsync("Đang gửi lệnh dừng khẩn cấp…", async () =>
        {
            foreach (var device in _devices)
            {
                try
                {
                    await _farmerService.SendIrrigationCommandAsync(new IrrigationRequest(device.DeviceCode, 1, "OFF", 1));
                    device.IsIrrigating = false;
                    device.RemainingDurationSec = 0;
                    succeeded++;
                }
                catch
                {
                    failed++;
                }
            }
            await _onUpdated();
        });
        _feedback.Text = $"Đã gửi thành công {succeeded}/{_devices.Count} yêu cầu dừng. Thất bại: {failed}. Kiểm tra trạng thái thiết bị để xác nhận.";
        _feedback.TextColor = failed == 0 ? FarmerUi.GreenDark : Color.FromArgb("#A04B00");
        _confirmation.IsVisible = false;
        _isSending = false;
        _requestButton.IsEnabled = true;
    }
}

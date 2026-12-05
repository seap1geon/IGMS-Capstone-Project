using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminDeviceFormPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly IReadOnlyList<GardenSummary> _gardens;
    private readonly ManagedDevice? _existing;
    private readonly Func<Task> _onSaved;
    private readonly Entry _code = new() { Placeholder = "Mã thiết bị", MaxLength = 100 };
    private readonly Entry _type = new() { Placeholder = "SensorNode", MaxLength = 100 };
    private readonly OptionSelector _garden = new() { Title = "Chọn vườn" };
    private readonly Editor _description = new() { Placeholder = "Vị trí lắp đặt hoặc ghi chú phần cứng", HeightRequest = 95 };
    private readonly Switch _disabled = new();
    private readonly Button _save = new() { Text = "Lưu thiết bị", BackgroundColor = Color.FromArgb("#1B5E20"), TextColor = Colors.White, CornerRadius = 10, FontAttributes = FontAttributes.Bold };
    private bool _saving;

    public AdminDeviceFormPage(ManagementService management, IReadOnlyList<GardenSummary> gardens, ManagedDevice? existing, Func<Task> onSaved)
    {
        _management = management;
        _gardens = gardens;
        _existing = existing;
        _onSaved = onSaved;
        Title = existing == null ? "Đăng ký thiết bị" : "Chỉnh sửa thiết bị";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        _code.Text = existing?.DeviceCode;
        _code.IsReadOnly = existing != null;
        _type.Text = existing?.DeviceType ?? "SensorNode";
        _description.Text = existing?.Description;
        _disabled.IsToggled = string.Equals(existing?.Status, "Disabled", StringComparison.OrdinalIgnoreCase);
        _garden.IsEnabled = existing?.ParcelId == null;
        _garden.Borderless = true;
        _garden.ItemsSource = _gardens.ToList();
        _garden.ItemDisplayBinding = new Binding(nameof(GardenSummary.Name));
        var selectedIndex = existing == null ? 0 : _gardens.ToList().FindIndex(g => g.Id == existing.GardenId);
        _garden.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;

        var back = new Button { Text = "← Quay lại", BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White, CornerRadius = 8, FontSize = 12 };
        back.Clicked += async (_, _) => await Navigation.PopAsync();
        var header = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            Padding = new Thickness(14, 10),
            Content = new HorizontalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    back,
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        VerticalOptions = LayoutOptions.Center,
                        Children =
                        {
                            new Label { Text = existing == null ? "Đăng ký thiết bị" : "Cấu hình thiết bị", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                            new Label { Text = "Quản trị hệ thống · Thiết bị", FontSize = 11, TextColor = Color.FromArgb("#C8E6C9") }
                        }
                    }
                }
            }
        };

        var disabledRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label { Text = "NGỪNG SỬ DỤNG", FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#66756B") },
                        new Label { Text = "Thiết bị ngừng sử dụng không thể kết nối hoặc nhận lệnh.", FontSize = 11, TextColor = Color.FromArgb("#66756B") }
                    }
                },
                _disabled
            }
        };
        disabledRow.SetColumn(_disabled, 1);

        var form = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = 18,
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    new Label { Text = "THÔNG TIN THIẾT BỊ", FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = .7, TextColor = Color.FromArgb("#2E7D32") },
                    Field("MÃ THIẾT BỊ *", _code),
                    Field("LOẠI THIẾT BỊ *", _type),
                    Field("VƯỜN TRỰC THUỘC *", _garden),
                    existing?.ParcelId != null
                        ? new Label { Text = "Thiết bị đang gắn với lô nên không thể đổi vườn tại đây.", FontSize = 11, TextColor = Color.FromArgb("#A04B00") }
                        : new Label { IsVisible = false, HeightRequest = 0 },
                    Field("MÔ TẢ", _description),
                    new Border { Stroke = Color.FromArgb("#E0ECE0"), StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = 11, Content = disabledRow },
                    new Label { Text = "Thiết bị mới bắt đầu ở trạng thái Chờ kết nối. Trạng thái kết nối được xác định từ dữ liệu cảm biến thực nhận.", FontSize = 12, TextColor = Color.FromArgb("#66756B") },
                    _save
                }
            }
        };

        _save.Clicked += async (_, _) => await SaveAsync();
        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children =
            {
                header,
                new ScrollView { Content = new VerticalStackLayout { Padding = new Thickness(18, 16, 18, 26), Children = { form } } }
            }
        };
        ((Grid)Content).SetRow(((Grid)Content).Children[1], 1);
    }

    private static Border Field(string label, View input) => new()
    {
        Stroke = Color.FromArgb("#E0ECE0"),
        StrokeShape = new RoundRectangle { CornerRadius = 10 },
        BackgroundColor = Colors.White,
        Padding = new Thickness(11, 7),
        Content = new VerticalStackLayout
        {
            Spacing = 2,
            Children = { new Label { Text = label, FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#66756B") }, input }
        }
    };

    private static bool IsValidDeviceCodeCharacter(char value) =>
        value is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-';

    private async Task SaveAsync()
    {
        if (_saving) return;
        var code = _code.Text?.Trim();
        var type = _type.Text?.Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Any(c => !IsValidDeviceCodeCharacter(c)))
        {
            await DisplayAlert("Kiểm tra mã thiết bị", "Chỉ dùng chữ không dấu, số, dấu gạch ngang hoặc dấu gạch dưới.", "Đóng");
            return;
        }
        if (string.IsNullOrWhiteSpace(type))
        {
            await DisplayAlert("Thiếu loại thiết bị", "Nhập loại thiết bị để tiếp tục.", "Đóng");
            return;
        }
        if (_garden.SelectedItem is not GardenSummary garden)
        {
            await DisplayAlert("Thiếu vườn trực thuộc", "Chọn vườn cho thiết bị này.", "Đóng");
            return;
        }

        _saving = true;
        _save.IsEnabled = false;
        _save.Text = "Đang lưu…";
        try
        {
            var request = new DeviceMutationRequest
            {
                DeviceCode = code,
                DeviceType = type,
                GardenId = garden.Id,
                ParcelId = _existing?.ParcelId,
                InstallDate = _existing?.InstallDate,
                FirmwareVersion = _existing?.FirmwareVersion,
                Description = string.IsNullOrWhiteSpace(_description.Text) ? null : _description.Text.Trim(),
                Status = _disabled.IsToggled
                    ? "Disabled"
                    : _existing != null && string.Equals(_existing.Status, "Disabled", StringComparison.OrdinalIgnoreCase)
                        ? "Pending"
                        : null
            };

            await WorkspaceDialogs.RunWithLoadingAsync("Đang lưu thiết bị…", async () =>
            {
                if (_existing == null)
                    await _management.CreateAdminDeviceAsync(request);
                else
                    await _management.UpdateAdminDeviceAsync(_existing.Id, request);
                await _onSaved();
            });
            await Navigation.PopAsync();
            await WorkspaceDialogs.DisplayAlertAsync("Đã lưu thiết bị", "Cấu hình thiết bị đã được lưu.", "Đóng");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Không thể lưu thiết bị", ex.Message, "Đóng");
        }
        finally
        {
            _saving = false;
            _save.IsEnabled = true;
            _save.Text = "Lưu thiết bị";
        }
    }
}

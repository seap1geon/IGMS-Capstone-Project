using System.Globalization;
using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminGardenFormPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly GardenSummary? _existing;
    private readonly Func<Task> _onSaved;
    private readonly Entry _name = new() { Placeholder = "Tên vườn", MaxLength = 200 };
    private readonly Entry _location = new() { Placeholder = "Vị trí", MaxLength = 500 };
    private readonly Entry _elevation = new() { Placeholder = "Độ cao, tính bằng mét", Keyboard = Keyboard.Numeric };
    private readonly Editor _description = new() { Placeholder = "Mô tả", HeightRequest = 100, MaxLength = 1000 };
    private readonly Button _save = new() { Text = "Lưu vườn", BackgroundColor = Color.FromArgb("#1B5E20"), TextColor = Colors.White, CornerRadius = 10, FontAttributes = FontAttributes.Bold };
    private bool _saving;

    public AdminGardenFormPage(ManagementService management, GardenSummary? existing, Func<Task> onSaved)
    {
        _management = management;
        _existing = existing;
        _onSaved = onSaved;
        Title = existing == null ? "Tạo vườn" : "Chỉnh sửa vườn";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        _name.Text = existing?.Name;
        _location.Text = existing?.Location;
        _elevation.Text = existing?.ElevationMeters?.ToString(CultureInfo.InvariantCulture);
        _description.Text = existing?.Description;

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
                            new Label { Text = existing == null ? "Tạo vườn mới" : "Chỉnh sửa vườn", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                            new Label { Text = "Quản trị hệ thống · Vùng trồng", FontSize = 11, TextColor = Color.FromArgb("#C8E6C9") }
                        }
                    }
                }
            }
        };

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
                    new Label { Text = "THÔNG TIN VƯỜN", FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = .7, TextColor = Color.FromArgb("#2E7D32") },
                    Field("TÊN VƯỜN *", _name),
                    Field("VỊ TRÍ", _location),
                    Field("ĐỘ CAO (M SO VỚI MỰC NƯỚC BIỂN)", _elevation),
                    Field("MÔ TẢ", _description),
                    new Label { Text = "Vườn do SystemAdmin tạo sẽ chưa có lô. Quản lý lô bằng tài khoản FarmManager.", FontSize = 12, TextColor = Color.FromArgb("#66756B") },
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
                new ScrollView
                {
                    Content = new VerticalStackLayout
                    {
                        Padding = new Thickness(18, 16, 18, 26),
                        Children = { form }
                    }
                }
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
            Children =
            {
                new Label { Text = label, FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#66756B") },
                input
            }
        }
    };

    private async Task SaveAsync()
    {
        if (_saving) return;
        var name = _name.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            await DisplayAlert("Thiếu tên vườn", "Nhập tên vườn để tiếp tục.", "Đóng");
            return;
        }

        double? elevation = null;
        if (!string.IsNullOrWhiteSpace(_elevation.Text))
        {
            if (!double.TryParse(_elevation.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) || parsed is < 0 or > 9000)
            {
                await DisplayAlert("Kiểm tra độ cao", "Nhập số từ 0 đến 9.000 mét.", "Đóng");
                return;
            }
            elevation = parsed;
        }

        _saving = true;
        _save.IsEnabled = false;
        _save.Text = "Đang lưu…";
        try
        {
            var request = new GardenUpsertDto
            {
                Name = name,
                Location = Clean(_location.Text),
                ElevationMeters = elevation,
                Description = Clean(_description.Text),
                Latitude = _existing?.Latitude,
                Longitude = _existing?.Longitude,
                MediaPath = _existing?.MediaPath
            };

            await WorkspaceDialogs.RunWithLoadingAsync("Đang lưu vườn…", async () =>
            {
                if (_existing == null)
                    await _management.CreateGardenAsync(request);
                else
                    await _management.UpdateGardenAsync(_existing.Id, request);
                await _onSaved();
            });
            await Navigation.PopAsync();
            await WorkspaceDialogs.DisplayAlertAsync("Đã lưu vườn", "Thông tin vườn đã được lưu.", "Đóng");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Không thể lưu vườn", ex.Message, "Đóng");
        }
        finally
        {
            _saving = false;
            _save.IsEnabled = true;
            _save.Text = "Lưu vườn";
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

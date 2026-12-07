using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmDeviceFormPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly List<GardenSummary> _gardens;
    private readonly List<ParcelSummary> _allParcels;
    private readonly ManagedDevice? _existing;
    private readonly Func<Task>? _onSaved;

    private readonly Entry _codeEntry;
    private readonly OptionSelector _gardenPicker;
    private readonly OptionSelector _parcelPicker;
    private readonly OptionSelector _typePicker;
    private readonly OptionSelector _statusPicker;
    private readonly Entry _firmwareEntry;
    private readonly Editor _descriptionEditor;
    private bool _isSaving;

    public FarmDeviceFormPage(ManagementService management, List<GardenSummary> gardens, List<ParcelSummary> parcels, ManagedDevice? existingDevice = null, Func<Task>? onSaved = null)
    {
        _management = management;
        _gardens = gardens;
        _allParcels = parcels;
        _existing = existingDevice;
        _onSaved = onSaved;

        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        var isEdit = existingDevice != null;
        Title = isEdit ? "Chỉnh Sửa Thiết Bị IoT" : "Thêm Thiết Bị IoT Mới";

        // Top App Bar
        var topBar = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            Padding = new Thickness(14, 10, 14, 10),
            Content = new HorizontalStackLayout
            {
                Spacing = 12,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Border
                    {
                        Stroke = Color.FromArgb("#81C784"),
                        BackgroundColor = Color.FromArgb("#2E7D32"),
                        StrokeShape = new RoundRectangle { CornerRadius = 8 },
                        Padding = new Thickness(12, 6),
                        VerticalOptions = LayoutOptions.Center,
                        Content = new Label
                        {
                            Text = "⬅️ Quay lại",
                            FontSize = 12,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Colors.White
                        },
                        GestureRecognizers =
                        {
                            new TapGestureRecognizer
                            {
                                Command = new Command(async () => await Navigation.PopAsync())
                            }
                        }
                    },
                    new Label
                    {
                        Text = isEdit ? "Chỉnh Sửa Thiết Bị IoT" : "Thêm Thiết Bị IoT Mới",
                        FontSize = 15,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Colors.White,
                        VerticalOptions = LayoutOptions.Center
                    }
                }
            }
        };

        // Form Fields
        _codeEntry = new Entry
        {
            Placeholder = "Ví dụ: ESP32_ZONE_A_01",
            Text = existingDevice?.DeviceCode ?? string.Empty,
            FontSize = 14
        };

        _gardenPicker = new OptionSelector
        {
            Title = "Chọn Vườn sâm trực thuộc",
            ItemsSource = _gardens.Select(g => g.Name).ToList(),
            FontSize = 14
        };
        if (_gardens.Count > 0)
        {
            var targetGardenId = existingDevice?.GardenId ?? _gardens[0].Id;
            var gIdx = _gardens.FindIndex(g => g.Id == targetGardenId);
            _gardenPicker.SelectedIndex = gIdx >= 0 ? gIdx : 0;
        }

        _parcelPicker = new OptionSelector
        {
            Title = "Chọn Lô canh tác (tùy chọn)",
            FontSize = 14
        };
        UpdateParcelPickerOptions();
        _gardenPicker.SelectedIndexChanged += (_, _) => UpdateParcelPickerOptions();

        _typePicker = new OptionSelector
        {
            Title = "Loại thiết bị",
            ItemsSource = new List<string> { "SensorNode (Node Cảm Biến Vi Khí Hậu)", "ActuatorRelay (Tủ Van Bơm Relay)" },
            SelectedIndex = string.Equals(existingDevice?.DeviceType, "ActuatorRelay", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
            FontSize = 14
        };

        _statusPicker = new OptionSelector
        {
            Title = "Trạng thái hoạt động",
            ItemsSource = new List<string> { "Active (Đang hoạt động)", "Inactive (Tạm ngưng)", "Maintenance (Bảo trì)" },
            SelectedIndex = existingDevice?.Status switch
            {
                "Inactive" => 1,
                "Maintenance" => 2,
                _ => 0
            },
            FontSize = 14
        };
        _gardenPicker.Borderless = true;
        _parcelPicker.Borderless = true;
        _typePicker.Borderless = true;
        _statusPicker.Borderless = true;

        _firmwareEntry = new Entry
        {
            Placeholder = "Ví dụ: v1.2.4-esp32",
            Text = existingDevice?.FirmwareVersion ?? "v1.2.4-esp32",
            FontSize = 14
        };

        _descriptionEditor = new Editor
        {
            Placeholder = "Mô tả vị trí gắn, relay điều khiển, thông số SHT3x...",
            Text = existingDevice?.Description ?? "Trạm IoT quan trắc vi khí hậu và van tưới sâm Ngọc Linh.",
            HeightRequest = 70,
            FontSize = 14
        };

        // Save Button
        var saveButton = new Button
        {
            Text = isEdit ? "💾 Cập Nhật Thiết Bị" : "➕ Lưu Thiết Bị Mới",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            TextColor = Colors.White,
            CornerRadius = 10,
            HeightRequest = 48
        };
        saveButton.Clicked += async (_, _) => await SaveDeviceAsync();

        // Cancel Button
        var cancelButton = new Button
        {
            Text = "Hủy",
            FontSize = 13,
            BackgroundColor = Colors.Transparent,
            TextColor = Color.FromArgb("#757575"),
            HeightRequest = 48,
            WidthRequest = 64
        };
        cancelButton.Clicked += async (_, _) => await Navigation.PopAsync();

        // Form Container Card
        var formCard = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(18, 16),
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    CreateFieldLabel("MÃ THIẾT BỊ IOT *"),
                    CreateInputWrapper(_codeEntry),

                    CreateFieldLabel("VƯỜN SÂM TRỰC THUỘC *"),
                    CreateInputWrapper(_gardenPicker),

                    CreateFieldLabel("GẮN VÀO LÔ CANH TÁC (TÙY CHỌN)"),
                    CreateInputWrapper(_parcelPicker),

                    CreateFieldLabel("TRẠNG THÁI HOẠT ĐỘNG"),
                    CreateInputWrapper(_statusPicker),

                    CreateFieldLabel("PHIÊN BẢN FIRMWARE"),
                    CreateInputWrapper(_firmwareEntry),

                    CreateFieldLabel("MÔ TẢ CHI TIẾT"),
                    CreateInputWrapper(_descriptionEditor)
                }
            }
        };

        var scroll = new ScrollView
        {
            Padding = new Thickness(16, 14, 16, 20),
            Content = formCard
        };

        // Sticky Bottom Bar
        var bottomBar = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeThickness = 1,
            BackgroundColor = Colors.White,
            Padding = new Thickness(16, 8, 16, 10),
            Content = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 8,
                Children = { saveButton, cancelButton }
            }
        };
        Grid.SetColumn(saveButton, 0);
        Grid.SetColumn(cancelButton, 1);

        Grid.SetRow(topBar, 0);
        Grid.SetRow(scroll, 1);
        Grid.SetRow(bottomBar, 2);

        Content = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star },
                new RowDefinition { Height = GridLength.Auto }
            },
            Children = { topBar, scroll, bottomBar }
        };
    }

    private void UpdateParcelPickerOptions()
    {
        if (_gardenPicker.SelectedIndex < 0 || _gardenPicker.SelectedIndex >= _gardens.Count)
        {
            _parcelPicker.ItemsSource = new List<string> { "Không gắn lô (Chỉ thuộc vườn)" };
            _parcelPicker.SelectedIndex = 0;
            return;
        }

        var gardenId = _gardens[_gardenPicker.SelectedIndex].Id;
        var filteredParcels = _allParcels.Where(p => p.GardenId == gardenId).ToList();

        var options = new List<string> { "Không gắn lô (Chỉ thuộc vườn)" };
        options.AddRange(filteredParcels.Select(p => p.Name));
        _parcelPicker.ItemsSource = options;

        if (_existing?.ParcelId != null)
        {
            var idx = filteredParcels.FindIndex(p => p.Id == _existing.ParcelId);
            _parcelPicker.SelectedIndex = idx >= 0 ? idx + 1 : 0;
        }
        else
        {
            _parcelPicker.SelectedIndex = 0;
        }
    }

    private static Label CreateFieldLabel(string title) => new()
    {
        Text = title,
        FontSize = 11,
        FontAttributes = FontAttributes.Bold,
        TextColor = Color.FromArgb("#2E7D32"),
        CharacterSpacing = .6
    };

    private static Border CreateInputWrapper(View content) => new()
    {
        Stroke = Color.FromArgb("#D0E7D2"),
        StrokeShape = new RoundRectangle { CornerRadius = 8 },
        BackgroundColor = Color.FromArgb("#F9FBF9"),
        Padding = new Thickness(10, 2),
        Content = content
    };

    private async Task SaveDeviceAsync()
    {
        if (_isSaving) return;

        var code = _codeEntry.Text?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code))
        {
            await DisplayAlert("Lỗi nhập liệu", "Vui lòng nhập mã thiết bị IoT (Ví dụ: ESP32_ZONE_A_01).", "Đóng");
            return;
        }

        if (_gardenPicker.SelectedIndex < 0 || _gardenPicker.SelectedIndex >= _gardens.Count)
        {
            await DisplayAlert("Lỗi nhập liệu", "Vui lòng chọn Vườn sâm trực thuộc cho thiết bị.", "Đóng");
            return;
        }
        var selectedGarden = _gardens[_gardenPicker.SelectedIndex];

        int? parcelId = null;
        if (_parcelPicker.SelectedIndex > 0)
        {
            var filteredParcels = _allParcels.Where(p => p.GardenId == selectedGarden.Id).ToList();
            var parcelIndex = _parcelPicker.SelectedIndex - 1;
            if (parcelIndex >= 0 && parcelIndex < filteredParcels.Count)
            {
                parcelId = filteredParcels[parcelIndex].Id;
            }
        }

        var deviceType = _existing?.DeviceType ?? "ESP32";
        var status = _statusPicker.SelectedIndex switch
        {
            1 => "Inactive",
            2 => "Maintenance",
            _ => "Active"
        };
        var firmware = _firmwareEntry.Text?.Trim();
        var description = _descriptionEditor.Text?.Trim();

        _isSaving = true;
        try
        {
            var device = new ManagedDevice
            {
                Id = _existing?.Id ?? 0,
                DeviceCode = code,
                DeviceType = deviceType,
                Status = status,
                GardenId = selectedGarden.Id,
                ParcelId = parcelId,
                FirmwareVersion = string.IsNullOrWhiteSpace(firmware) ? "v1.2.4-esp32" : firmware,
                Description = description
            };

            if (_existing == null)
            {
                await _management.CreateDeviceAsync(device);
                await DisplayAlert("Thành công", $"Đã đăng ký thiết bị '{code}' thành công.", "OK");
            }
            else
            {
                await _management.UpdateDeviceAsync(_existing.Id, device);
                await DisplayAlert("Thành công", $"Đã cập nhật thiết bị '{code}' thành công.", "OK");
            }

            if (_onSaved != null)
            {
                await _onSaved();
            }

            await Navigation.PopAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Lỗi lưu dữ liệu", $"Không thể lưu thiết bị IoT: {ex.Message}", "Đóng");
        }
        finally
        {
            _isSaving = false;
        }
    }
}

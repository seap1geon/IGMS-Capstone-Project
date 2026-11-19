using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmGardenFormPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly GardenSummary? _existing;
    private readonly Func<Task>? _onSaved;

    private readonly Entry _nameEntry;
    private readonly Entry _locationEntry;
    private readonly Entry _elevationEntry;
    private readonly Editor _descriptionEditor;
    private readonly Entry _latitudeEntry;
    private readonly Entry _longitudeEntry;
    private readonly Label _locationStatusLabel;
    private readonly Image _imagePreview;
    private readonly Label _imagePathLabel;
    private readonly Border _imagePreviewContainer;
    private string? _selectedMediaPath;
    private bool _isSaving;

    public FarmGardenFormPage(ManagementService management, GardenSummary? existingGarden = null, Func<Task>? onSaved = null)
    {
        _management = management;
        _existing = existingGarden;
        _onSaved = onSaved;

        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        var isEdit = existingGarden != null;
        Title = isEdit ? "Chỉnh Sửa Vườn Sâm" : "Thêm Vườn Sâm Mới";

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
                        Text = isEdit ? "Chỉnh Sửa Vườn Sâm" : "Thêm Vườn Sâm Mới",
                        FontSize = 15,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Colors.White,
                        VerticalOptions = LayoutOptions.Center
                    }
                }
            }
        };

        // Form Fields
        _nameEntry = new Entry
        {
            Placeholder = "Ví dụ: Vườn Đỉnh Tu Mơ Rông 1",
            Text = existingGarden?.Name ?? string.Empty,
            FontSize = 14
        };

        _locationEntry = new Entry
        {
            Placeholder = "Ví dụ: Xã Tê Xăng, Tu Mơ Rông, Kon Tum",
            Text = existingGarden?.Location ?? string.Empty,
            FontSize = 14
        };

        _elevationEntry = new Entry
        {
            Placeholder = "Ví dụ: 1800",
            Text = existingGarden?.ElevationMeters?.ToString() ?? "1800",
            Keyboard = Keyboard.Numeric,
            FontSize = 14
        };

        _latitudeEntry = new Entry
        {
            Placeholder = "Vĩ độ, ví dụ 15.062400",
            Text = existingGarden?.Latitude is double savedLatitude ? GardenLocationHelper.Format(savedLatitude) : string.Empty,
            Keyboard = Keyboard.Numeric,
            FontSize = 14
        };

        _longitudeEntry = new Entry
        {
            Placeholder = "Kinh độ, ví dụ 107.978100",
            Text = existingGarden?.Longitude is double savedLongitude ? GardenLocationHelper.Format(savedLongitude) : string.Empty,
            Keyboard = Keyboard.Numeric,
            FontSize = 14
        };

        var savedCoordinates = GardenLocationHelper.Format(existingGarden?.Latitude, existingGarden?.Longitude);
        _locationStatusLabel = new Label
        {
            Text = savedCoordinates != null
                ? $"Vị trí đã lưu: {savedCoordinates}."
                : "Chưa có tọa độ. Khi đứng tại vườn, bấm “Lấy vị trí hiện tại” để ghim chính xác.",
            FontSize = 11,
            TextColor = Color.FromArgb("#757575")
        };

        var gpsButton = CreateLocationButton("📍 Lấy vị trí hiện tại", async () => await UseCurrentLocationAsync());
        var verifyAddressButton = CreateLocationButton("🔎 Kiểm tra địa chỉ", async () => await VerifyAddressAsync());
        var openMapButton = CreateLocationButton("🗺️ Xem bản đồ", async () => await OpenMapAsync());

        var latitudeWrapper = CreateInputWrapper(_latitudeEntry);
        var longitudeWrapper = CreateInputWrapper(_longitudeEntry);
        var coordinatesGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            ColumnSpacing = 8,
            Children = { latitudeWrapper, longitudeWrapper }
        };
        Grid.SetColumn(latitudeWrapper, 0);
        Grid.SetColumn(longitudeWrapper, 1);

        var locationActionsGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            ColumnSpacing = 8,
            Children = { verifyAddressButton, openMapButton }
        };
        Grid.SetColumn(verifyAddressButton, 0);
        Grid.SetColumn(openMapButton, 1);

        _descriptionEditor = new Editor
        {
            Placeholder = "Mô tả đặc điểm thổ nhưỡng, độ ẩm tán rừng...",
            Text = existingGarden?.Description ?? "Khu bảo tồn và trồng sâm Ngọc Linh chuẩn GACP-WHO dưới tán rừng tự nhiên.",
            HeightRequest = 80,
            FontSize = 14
        };

        // Image Selection & Preview
        _selectedMediaPath = existingGarden?.MediaPath;
        _imagePreview = new Image
        {
            Aspect = Aspect.AspectFill,
            HeightRequest = 140,
            HorizontalOptions = LayoutOptions.Fill
        };

        _imagePathLabel = new Label
        {
            Text = string.IsNullOrEmpty(_selectedMediaPath) ? "Chưa chọn ảnh nào" : _selectedMediaPath,
            FontSize = 11,
            TextColor = Color.FromArgb("#757575"),
            LineBreakMode = LineBreakMode.TailTruncation
        };

        _imagePreviewContainer = new Border
        {
            Stroke = Color.FromArgb("#D0E7D2"),
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Color.FromArgb("#F0F4F0"),
            IsVisible = !string.IsNullOrEmpty(_selectedMediaPath),
            Content = _imagePreview
        };

        if (!string.IsNullOrEmpty(_selectedMediaPath))
        {
            UpdateImagePreview(_selectedMediaPath);
        }

        var pickImageButton = new Button
        {
            Text = "📷 Chọn hình ảnh từ thiết bị",
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Color.FromArgb("#E8F5E9"),
            TextColor = Color.FromArgb("#1B5E20"),
            BorderColor = Color.FromArgb("#81C784"),
            BorderWidth = 1,
            CornerRadius = 10,
            HeightRequest = 42
        };
        pickImageButton.Clicked += async (_, _) => await PickImageAsync();

        // Save Button
        var saveButton = new Button
        {
            Text = isEdit ? "💾 Cập Nhật Vườn Sâm" : "➕ Lưu Vườn Sâm Mới",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            TextColor = Colors.White,
            CornerRadius = 10,
            HeightRequest = 48
        };
        saveButton.Clicked += async (_, _) => await SaveGardenAsync();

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
                    CreateFieldLabel("TÊN VƯỜN SÂM *"),
                    CreateInputWrapper(_nameEntry),

                    CreateFieldLabel("VỊ TRÍ ĐỊA LÝ / XÃ HUYỆN *"),
                    CreateInputWrapper(_locationEntry),

                    CreateFieldLabel("TỌA ĐỘ VƯỜN (VĨ ĐỘ · KINH ĐỘ)"),
                    coordinatesGrid,
                    gpsButton,
                    locationActionsGrid,
                    _locationStatusLabel,

                    CreateFieldLabel("ĐỘ CAO SO VỚI MỰC NƯỚC BIỂN (MÉT)"),
                    CreateInputWrapper(_elevationEntry),

                    CreateFieldLabel("MÔ TẢ CHI TIẾT"),
                    CreateInputWrapper(_descriptionEditor),

                    CreateFieldLabel("HÌNH ẢNH VƯỜN SÂM (GACP-WHO)"),
                    pickImageButton,
                    _imagePathLabel,
                    _imagePreviewContainer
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

    private static Label CreateFieldLabel(string title) => new()
    {
        Text = title,
        FontSize = 11,
        FontAttributes = FontAttributes.Bold,
        TextColor = Color.FromArgb("#2E7D32"),
        CharacterSpacing = .6
    };

    private static Button CreateLocationButton(string text, Func<Task> action) => new()
    {
        Text = text,
        FontSize = 12,
        FontAttributes = FontAttributes.Bold,
        BackgroundColor = Color.FromArgb("#E3F2FD"),
        TextColor = Color.FromArgb("#0D47A1"),
        BorderColor = Color.FromArgb("#90CAF9"),
        BorderWidth = 1,
        CornerRadius = 10,
        HeightRequest = 40,
        Command = new Command(async () => await action())
    };

    private void SetLocationStatus(string text, bool isError = false, bool isWarning = false)
    {
        _locationStatusLabel.Text = text;
        _locationStatusLabel.TextColor = Color.FromArgb(isError ? "#C62828" : isWarning ? "#E65100" : "#2E7D32");
    }

    private bool TryReadCoordinates(out double? latitude, out double? longitude, out string? error)
    {
        longitude = null;
        if (!GardenLocationHelper.TryParseCoordinate(_latitudeEntry.Text, out latitude)
            || !GardenLocationHelper.TryParseCoordinate(_longitudeEntry.Text, out longitude))
        {
            error = "Tọa độ phải là số thập phân, ví dụ 15.0624 và 107.9781.";
            return false;
        }

        error = GardenLocationHelper.Validate(latitude, longitude);
        return error == null;
    }

    private async Task UseCurrentLocationAsync()
    {
        SetLocationStatus("Đang lấy vị trí hiện tại…");
        var (location, error) = await GardenLocationHelper.GetCurrentLocationAsync();
        if (location == null)
        {
            SetLocationStatus(error ?? "Không lấy được vị trí hiện tại.", isError: true);
            return;
        }

        var validation = GardenLocationHelper.Validate(location.Latitude, location.Longitude);
        if (validation != null)
        {
            SetLocationStatus($"Vị trí hiện tại {GardenLocationHelper.Format(location.Latitude, location.Longitude)}: {validation}", isError: true);
            return;
        }

        _latitudeEntry.Text = GardenLocationHelper.Format(location.Latitude);
        _longitudeEntry.Text = GardenLocationHelper.Format(location.Longitude);

        var accuracy = location.Accuracy.HasValue ? $" (sai số khoảng ±{Math.Round(location.Accuracy.Value)} m)" : string.Empty;
        var message = $"Đã ghim vị trí hiện tại{accuracy}.";
        if (string.IsNullOrWhiteSpace(_locationEntry.Text))
        {
            var address = await GardenLocationHelper.ReverseGeocodeAsync(location.Latitude, location.Longitude);
            if (!string.IsNullOrWhiteSpace(address))
            {
                _locationEntry.Text = address;
                message += " Đã điền địa chỉ gợi ý, bạn có thể sửa lại.";
            }
        }

        SetLocationStatus(message, isWarning: location.Accuracy > 100);
    }

    private async Task VerifyAddressAsync()
    {
        var address = _locationEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(address))
        {
            SetLocationStatus("Hãy nhập địa chỉ trước khi kiểm tra.", isError: true);
            return;
        }

        SetLocationStatus("Đang kiểm tra địa chỉ…");
        var (location, error) = await GardenLocationHelper.GeocodeAddressAsync(address);
        if (location == null)
        {
            SetLocationStatus(error ?? "Không tìm thấy địa chỉ.", isError: true);
            return;
        }

        var found = GardenLocationHelper.Format(location.Latitude, location.Longitude);
        if (TryReadCoordinates(out var currentLatitude, out var currentLongitude, out _)
            && currentLatitude.HasValue && currentLongitude.HasValue)
        {
            var replace = await DisplayAlert(
                "Địa chỉ hợp lệ",
                $"Địa chỉ được tìm thấy tại {found}. Vườn đang có tọa độ {GardenLocationHelper.Format(currentLatitude, currentLongitude)}.\n\n"
                + "Vị trí theo địa chỉ thường chỉ là tâm xã. Thay tọa độ hiện tại bằng vị trí này?",
                "Thay tọa độ", "Giữ nguyên");
            if (!replace)
            {
                SetLocationStatus($"Địa chỉ hợp lệ ({found}). Đã giữ nguyên tọa độ hiện tại.");
                return;
            }
        }

        _latitudeEntry.Text = GardenLocationHelper.Format(location.Latitude);
        _longitudeEntry.Text = GardenLocationHelper.Format(location.Longitude);
        SetLocationStatus($"Địa chỉ hợp lệ. Tọa độ gần đúng {found} (thường là tâm xã). Khi đứng tại vườn, hãy bấm “Lấy vị trí hiện tại” để chính xác hơn.", isWarning: true);
    }

    private async Task OpenMapAsync()
    {
        if (!TryReadCoordinates(out var latitude, out var longitude, out var error))
        {
            SetLocationStatus(error ?? "Tọa độ không hợp lệ.", isError: true);
            return;
        }

        var uri = GardenLocationHelper.SearchUri(latitude, longitude, _locationEntry.Text);
        if (uri == null)
        {
            SetLocationStatus("Chưa có tọa độ hoặc địa chỉ để mở bản đồ.", isError: true);
            return;
        }

        try
        {
            await GardenLocationHelper.OpenAsync(uri);
        }
        catch (Exception ex)
        {
            await DisplayAlert("Không mở được bản đồ", ex.Message, "Đóng");
        }
    }

    private static Border CreateInputWrapper(View content) => new()
    {
        Stroke = Color.FromArgb("#D0E7D2"),
        StrokeShape = new RoundRectangle { CornerRadius = 8 },
        BackgroundColor = Color.FromArgb("#F9FBF9"),
        Padding = new Thickness(10, 2),
        Content = content
    };

    private async Task PickImageAsync()
    {
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Chọn hình ảnh vườn sâm",
                FileTypes = FilePickerFileType.Images
            });

            if (result != null)
            {
                _selectedMediaPath = result.FullPath;
                _imagePathLabel.Text = $"Đã chọn: {result.FileName}";
                UpdateImagePreview(result.FullPath);
            }
        }
        catch (Exception ex)
        {
            await DisplayAlert("Lỗi chọn ảnh", ex.Message, "Đóng");
        }
    }

    private void UpdateImagePreview(string path)
    {
        try
        {
            _imagePreview.Source = ImageSource.FromFile(path);
            _imagePreviewContainer.IsVisible = true;
        }
        catch
        {
            _imagePreviewContainer.IsVisible = false;
        }
    }

    private async Task SaveGardenAsync()
    {
        if (_isSaving) return;

        var name = _nameEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            await DisplayAlert("Lỗi nhập liệu", "Vui lòng nhập tên vườn sâm.", "Đóng");
            return;
        }

        var location = _locationEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(location))
        {
            await DisplayAlert("Lỗi nhập liệu", "Vui lòng nhập vị trí địa lý / xã huyện của vườn sâm.", "Đóng");
            return;
        }

        if (!TryReadCoordinates(out var latitude, out var longitude, out var coordinateError))
        {
            await DisplayAlert("Lỗi tọa độ", coordinateError ?? "Tọa độ không hợp lệ.", "Đóng");
            return;
        }

        double.TryParse(_elevationEntry.Text, out var elevation);
        var description = _descriptionEditor.Text?.Trim();

        _isSaving = true;
        try
        {
            var dto = new GardenUpsertDto
            {
                Name = name,
                Location = location,
                Latitude = latitude,
                Longitude = longitude,
                ElevationMeters = elevation > 0 ? elevation : 1800,
                Description = description,
                MediaPath = _selectedMediaPath
            };

            if (_existing == null)
            {
                await _management.CreateGardenAsync(dto);
                await DisplayAlert("Thành công", $"Đã khởi tạo vườn sâm '{name}' thành công.", "OK");
            }
            else
            {
                await _management.UpdateGardenAsync(_existing.Id, dto);
                await DisplayAlert("Thành công", $"Đã cập nhật vườn sâm '{name}' thành công.", "OK");
            }

            if (_onSaved != null)
            {
                await _onSaved();
            }

            await Navigation.PopAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Lỗi lưu dữ liệu", $"Không thể lưu vườn sâm: {ex.Message}", "Đóng");
        }
        finally
        {
            _isSaving = false;
        }
    }
}

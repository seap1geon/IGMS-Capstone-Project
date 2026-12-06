using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmParcelFormPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly List<GardenSummary> _gardens;
    private readonly ParcelSummary? _existing;
    private readonly Func<Task>? _onSaved;

    private readonly OptionSelector _gardenPicker;
    private readonly Entry _nameEntry;
    private readonly Entry _areaEntry;
    private readonly Entry _soilTypeEntry;
    private readonly OptionSelector _statusPicker;
    private readonly Entry _thresholdEntry;
    private readonly Editor _descriptionEditor;
    private readonly Image _imagePreview;
    private readonly Label _imagePathLabel;
    private readonly Border _imagePreviewContainer;
    private string? _selectedMediaPath;
    private bool _isSaving;

    public FarmParcelFormPage(ManagementService management, List<GardenSummary> gardens, ParcelSummary? existingParcel = null, int? preselectedGardenId = null, Func<Task>? onSaved = null)
    {
        _management = management;
        _gardens = gardens;
        _existing = existingParcel;
        _onSaved = onSaved;

        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        var isEdit = existingParcel != null;
        Title = isEdit ? "Chỉnh Sửa Lô Sâm" : "Thêm Lô Sâm Mới";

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
                        Text = isEdit ? "Chỉnh Sửa Lô Sâm" : "Thêm Lô Sâm Mới",
                        FontSize = 15,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Colors.White,
                        VerticalOptions = LayoutOptions.Center
                    }
                }
            }
        };

        // Garden Picker
        _gardenPicker = new OptionSelector
        {
            Title = "Chọn Vườn sâm",
            ItemsSource = _gardens.Select(g => g.Name).ToList(),
            FontSize = 14
        };
        if (_gardens.Count > 0)
        {
            var targetGardenId = existingParcel?.GardenId ?? preselectedGardenId;
            var matchedIndex = _gardens.FindIndex(g => g.Id == targetGardenId);
            _gardenPicker.SelectedIndex = matchedIndex >= 0 ? matchedIndex : 0;
        }

        // Form Fields
        _nameEntry = new Entry
        {
            Placeholder = "Ví dụ: Lô A1 - Sâm 4 Năm",
            Text = existingParcel?.Name ?? string.Empty,
            FontSize = 14
        };

        _areaEntry = new Entry
        {
            Placeholder = "Ví dụ: 500",
            Text = existingParcel?.AreaSquareMeters?.ToString() ?? "500",
            Keyboard = Keyboard.Numeric,
            FontSize = 14
        };

        _soilTypeEntry = new Entry
        {
            Placeholder = "Ví dụ: Đất mùn hữu cơ thảm mục rừng sương mù",
            Text = existingParcel?.SoilType ?? "Đất mùn hữu cơ thảm mục",
            FontSize = 14
        };

        _statusPicker = new OptionSelector
        {
            Title = "Chọn trạng thái sinh trưởng",
            ItemsSource = new List<string> { "Growing (Đang sinh trưởng)", "Dormant (Ngủ đông)", "Harvested (Đã thu hoạch)" },
            SelectedIndex = existingParcel?.CultivationStatus switch
            {
                "Dormant" => 1,
                "Harvested" => 2,
                _ => 0
            },
            FontSize = 14
        };
        _gardenPicker.Borderless = true;
        _statusPicker.Borderless = true;

        _thresholdEntry = new Entry
        {
            Placeholder = "Ví dụ: 65",
            Text = (existingParcel?.IrrigationThreshold ?? 65).ToString("F0"),
            Keyboard = Keyboard.Numeric,
            FontSize = 14
        };

        _descriptionEditor = new Editor
        {
            Placeholder = "Mô tả nguồn giống, mật độ trồng, vi lượng đất...",
            Text = existingParcel?.Description ?? "Phân khu sâm Ngọc Linh sinh trưởng tự nhiên dưới tán rừng.",
            HeightRequest = 70,
            FontSize = 14
        };

        // Image Selection & Preview
        _selectedMediaPath = existingParcel?.MediaPath;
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
            Text = "📷 Chọn hình ảnh lô sâm",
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
            Text = isEdit ? "💾 Cập Nhật Lô Sâm" : "➕ Lưu Lô Sâm Mới",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            TextColor = Colors.White,
            CornerRadius = 10,
            HeightRequest = 48
        };
        saveButton.Clicked += async (_, _) => await SaveParcelAsync();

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
                    CreateFieldLabel("VƯỜN SÂM TRỰC THUỘC *"),
                    CreateInputWrapper(_gardenPicker),

                    CreateFieldLabel("TÊN LÔ CANH TÁC *"),
                    CreateInputWrapper(_nameEntry),

                    CreateFieldLabel("DIỆN TÍCH (M²) *"),
                    CreateInputWrapper(_areaEntry),

                    CreateFieldLabel("LOẠI ĐẤT CANH TÁC"),
                    CreateInputWrapper(_soilTypeEntry),

                    CreateFieldLabel("GIAI ĐOẠN SINH TRƯỞNG"),
                    CreateInputWrapper(_statusPicker),

                    CreateFieldLabel("NGƯỠNG ĐỘ ẨM KÍCH HOẠT TƯỚI TỰ ĐỘNG (%)"),
                    CreateInputWrapper(_thresholdEntry),

                    CreateFieldLabel("MÔ TẢ CHI TIẾT"),
                    CreateInputWrapper(_descriptionEditor),

                    CreateFieldLabel("HÌNH ẢNH LÔ SÂM"),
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
                PickerTitle = "Chọn hình ảnh lô sâm",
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

    private async Task SaveParcelAsync()
    {
        if (_isSaving) return;

        var name = _nameEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            await DisplayAlert("Lỗi nhập liệu", "Vui lòng nhập tên lô sâm canh tác.", "Đóng");
            return;
        }

        if (_gardenPicker.SelectedIndex < 0 || _gardenPicker.SelectedIndex >= _gardens.Count)
        {
            await DisplayAlert("Lỗi nhập liệu", "Vui lòng chọn Vườn sâm trực thuộc.", "Đóng");
            return;
        }
        var selectedGarden = _gardens[_gardenPicker.SelectedIndex];

        if (!double.TryParse(_areaEntry.Text, out var area) || area <= 0)
        {
            await DisplayAlert("Lỗi nhập liệu", "Diện tích lô sâm phải là số lớn hơn 0 (m²).", "Đóng");
            return;
        }

        if (!double.TryParse(_thresholdEntry.Text, out var threshold) || threshold < 10 || threshold > 95)
        {
            await DisplayAlert("Lỗi nhập liệu", "Ngưỡng độ ẩm kích hoạt tưới phải nằm trong khoảng từ 10% đến 95%.", "Đóng");
            return;
        }

        var soilType = _soilTypeEntry.Text?.Trim();
        var description = _descriptionEditor.Text?.Trim();

        var cultivationStatus = _statusPicker.SelectedIndex switch
        {
            1 => "Dormant",
            2 => "Harvested",
            _ => "Growing"
        };

        _isSaving = true;
        try
        {
            var dto = new ParcelUpsertDto
            {
                GardenId = selectedGarden.Id,
                Name = name,
                AreaSquareMeters = area,
                SoilType = string.IsNullOrWhiteSpace(soilType) ? "Đất mùn hữu cơ thảm mục" : soilType,
                CultivationStatus = cultivationStatus,
                IrrigationThreshold = threshold,
                Description = description,
                MediaPath = _selectedMediaPath
            };

            if (_existing == null)
            {
                await _management.CreateParcelAsync(dto);
                await DisplayAlert("Thành công", $"Đã thêm lô sâm '{name}' (diện tích {area:N0} m²) vào vườn '{selectedGarden.Name}'.", "OK");
            }
            else
            {
                await _management.UpdateParcelAsync(_existing.Id, dto);
                await DisplayAlert("Thành công", $"Đã cập nhật lô sâm '{name}' (diện tích {area:N0} m²) thành công.", "OK");
            }

            if (_onSaved != null)
            {
                await _onSaved();
            }

            await Navigation.PopAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Lỗi lưu dữ liệu", $"Không thể lưu lô sâm: {ex.Message}", "Đóng");
        }
        finally
        {
            _isSaving = false;
        }
    }
}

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

        double.TryParse(_elevationEntry.Text, out var elevation);
        var description = _descriptionEditor.Text?.Trim();

        _isSaving = true;
        try
        {
            var dto = new GardenUpsertDto
            {
                Name = name,
                Location = location,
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

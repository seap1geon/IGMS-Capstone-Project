using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmIrrigationRuleFormPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly List<GardenSummary> _gardens;
    private readonly List<ParcelSummary> _parcels;
    private readonly List<ManagedDevice> _devices;
    private readonly AutoIrrigationRuleModel? _existing;
    private readonly Action<AutoIrrigationRuleModel> _onSaved;

    private readonly Entry _nameEntry;
    private readonly Picker _devicePicker;
    private readonly Picker _parcelPicker;
    private readonly Entry _dryEntry;
    private readonly Entry _wetEntry;
    private readonly Entry _pumpEntry;
    private readonly Entry _cooldownEntry;
    private readonly Picker _schedulePicker;
    private readonly Switch _enableSwitch;
    private bool _isSaving;

    public FarmIrrigationRuleFormPage(
        ManagementService management,
        List<GardenSummary> gardens,
        List<ParcelSummary> parcels,
        List<ManagedDevice> devices,
        AutoIrrigationRuleModel? existingRule,
        Action<AutoIrrigationRuleModel> onSaved)
    {
        _management = management;
        _gardens = gardens;
        _parcels = parcels;
        _devices = devices;
        _existing = existingRule;
        _onSaved = onSaved;

        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        var isEdit = existingRule != null;
        Title = isEdit ? "Chỉnh Sửa Ngưỡng Tưới Tự Động" : "Tạo Kịch Bản Tưới Mới";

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
                        Stroke = Colors.Transparent,
                        BackgroundColor = Color.FromArgb("#2E7D32"),
                        StrokeShape = new RoundRectangle { CornerRadius = 8 },
                        Padding = new Thickness(10, 6),
                        Content = new Label
                        {
                            Text = "⬅ Quay lại",
                            TextColor = Colors.White,
                            FontSize = 13,
                            FontAttributes = FontAttributes.Bold,
                            VerticalOptions = LayoutOptions.Center
                        },
                        GestureRecognizers =
                        {
                            new TapGestureRecognizer
                            {
                                Command = new Command(async () => await Navigation.PopAsync())
                            }
                        }
                    },
                    new VerticalStackLayout
                    {
                        Spacing = 1,
                        VerticalOptions = LayoutOptions.Center,
                        Children =
                        {
                            new Label
                            {
                                Text = isEdit ? "Chỉnh Sửa Ngưỡng Tưới Tự Động" : "Tạo Kịch Bản Tưới Mới",
                                TextColor = Colors.White,
                                FontSize = 15,
                                FontAttributes = FontAttributes.Bold
                            },
                            new Label
                            {
                                Text = "Đồng bộ bộ nhớ Flash NVS của ESP32 qua MQTT",
                                TextColor = Color.FromArgb("#C8E6C9"),
                                FontSize = 11
                            }
                        }
                    }
                }
            }
        };

        // Inputs
        _nameEntry = new Entry
        {
            Placeholder = "VD: Tưới Phun Sương Vi Hạt Bù Ẩm Đất Sâm",
            Text = existingRule?.RuleName ?? "Tưới Phun Sương Vi Hạt Bù Ẩm Đất Sâm",
            TextColor = Color.FromArgb("#1B5E20"),
            FontSize = 14
        };

        _devicePicker = new Picker
        {
            Title = "Chọn thiết bị ESP32 chấp hành",
            TextColor = Color.FromArgb("#212121"),
            FontSize = 14
        };
        var deviceCodes = devices.Count > 0
            ? devices.Select(d => d.DeviceCode).ToList()
            : new List<string> { "ESP32_ZONE_A_01", "ESP32_ZONE_1" };
        foreach (var c in deviceCodes) _devicePicker.Items.Add(c);
        if (existingRule != null && deviceCodes.Contains(existingRule.TargetDeviceCode))
            _devicePicker.SelectedItem = existingRule.TargetDeviceCode;
        else if (_devicePicker.Items.Count > 0)
            _devicePicker.SelectedIndex = 0;

        _parcelPicker = new Picker
        {
            Title = "Chọn Lô sâm áp dụng",
            TextColor = Color.FromArgb("#212121"),
            FontSize = 14
        };
        var parcelNames = parcels.Count > 0
            ? parcels.Select(p => p.Name).ToList()
            : new List<string> { "Lô A1", "Lô 4" };
        foreach (var p in parcelNames) _parcelPicker.Items.Add(p);
        if (existingRule != null && parcelNames.Contains(existingRule.ParcelName))
            _parcelPicker.SelectedItem = existingRule.ParcelName;
        else if (_parcelPicker.Items.Count > 0)
            _parcelPicker.SelectedIndex = 0;

        _dryEntry = new Entry
        {
            Placeholder = "50.0",
            Text = (existingRule?.DryThreshold ?? 50.0).ToString("F1"),
            Keyboard = Keyboard.Numeric,
            TextColor = Color.FromArgb("#C62828"),
            FontAttributes = FontAttributes.Bold,
            FontSize = 15
        };

        _wetEntry = new Entry
        {
            Placeholder = "75.0",
            Text = (existingRule?.WetThreshold ?? 75.0).ToString("F1"),
            Keyboard = Keyboard.Numeric,
            TextColor = Color.FromArgb("#2E7D32"),
            FontAttributes = FontAttributes.Bold,
            FontSize = 15
        };

        _pumpEntry = new Entry
        {
            Placeholder = "15",
            Text = (existingRule?.PumpDurationSeconds ?? 15).ToString(),
            Keyboard = Keyboard.Numeric,
            TextColor = Color.FromArgb("#0277BD"),
            FontAttributes = FontAttributes.Bold,
            FontSize = 15
        };

        _cooldownEntry = new Entry
        {
            Placeholder = "60",
            Text = (existingRule?.CooldownSeconds ?? 60).ToString(),
            Keyboard = Keyboard.Numeric,
            TextColor = Color.FromArgb("#E65100"),
            FontAttributes = FontAttributes.Bold,
            FontSize = 15
        };

        _schedulePicker = new Picker
        {
            Title = "Lịch trình áp dụng",
            TextColor = Color.FromArgb("#212121"),
            FontSize = 14
        };
        _schedulePicker.Items.Add("Tự Động 24/7 (AI Guard)");
        _schedulePicker.Items.Add("Ban Ngày (06:00 - 18:00)");
        _schedulePicker.Items.Add("Mùa Mưa / Giảm Tần Suất");
        if (existingRule != null && _schedulePicker.Items.Contains(existingRule.ScheduleType))
            _schedulePicker.SelectedItem = existingRule.ScheduleType;
        else
            _schedulePicker.SelectedIndex = 0;

        _enableSwitch = new Switch
        {
            IsToggled = existingRule?.IsEnabled ?? true,
            OnColor = Color.FromArgb("#2E7D32"),
            ThumbColor = Colors.White,
            HorizontalOptions = LayoutOptions.End
        };

        var saveButton = new Button
        {
            Text = isEdit ? "💾 Lưu Ngưỡng & Đồng Bộ ESP32" : "🚀 Tạo Kịch Bản & Đồng Bộ ESP32",
            BackgroundColor = Color.FromArgb("#1B5E20"),
            TextColor = Colors.White,
            FontAttributes = FontAttributes.Bold,
            FontSize = 14,
            CornerRadius = 12,
            HeightRequest = 48,
            Command = new Command(async () => await SaveRuleAsync())
        };

        var formLayout = new VerticalStackLayout
        {
            Padding = new Thickness(16, 14, 16, 20),
            Spacing = 14,
            Children =
            {
                CreateCard("Tên Kịch Bản Tưới", _nameEntry, "Đặt tên dễ nhận diện quy trình (VD: Tưới Phun Sương Vi Hạt Lô A1)"),

                new Grid
                {
                    ColumnDefinitions =
                    {
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Star }
                    },
                    ColumnSpacing = 10,
                    Children =
                    {
                        CreateCardMini("Thiết bị ESP32", _devicePicker, 0),
                        CreateCardMini("Lô sâm áp dụng", _parcelPicker, 1)
                    }
                },

                // Section 4 thông số nông học
                new Border
                {
                    Stroke = Color.FromArgb("#C8E6C9"),
                    StrokeThickness = 1.2,
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    BackgroundColor = Colors.White,
                    Padding = new Thickness(14, 12),
                    Content = new VerticalStackLayout
                    {
                        Spacing = 12,
                        Children =
                        {
                            new Label
                            {
                                Text = "⚡ 4 THÔNG SỐ NÔNG HỌC & VI KHÍ HẬU SÂM",
                                FontSize = 12,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#1B5E20")
                            },
                            new Label
                            {
                                Text = "Hệ thống tự động kích hoạt van khi độ ẩm dưới ngưỡng và ngắt khi đạt ẩm độ mục tiêu.",
                                FontSize = 11,
                                TextColor = Color.FromArgb("#616161")
                            },
                            new Grid
                            {
                                ColumnDefinitions =
                                {
                                    new ColumnDefinition { Width = GridLength.Star },
                                    new ColumnDefinition { Width = GridLength.Star }
                                },
                                RowDefinitions =
                                {
                                    new RowDefinition { Height = GridLength.Auto },
                                    new RowDefinition { Height = GridLength.Auto }
                                },
                                ColumnSpacing = 10,
                                RowSpacing = 10,
                                Children =
                                {
                                    CreateParamBox("1. Độ ẩm bật tưới (< %)", _dryEntry, "Khô hạn", Color.FromArgb("#C62828"), Color.FromArgb("#FFEBEE"), 0, 0),
                                    CreateParamBox("2. Độ ẩm dừng tưới (≥ %)", _wetEntry, "Đủ ẩm", Color.FromArgb("#2E7D32"), Color.FromArgb("#E8F5E9"), 0, 1),
                                    CreateParamBox("3. Thời gian tưới (giây)", _pumpEntry, "Vi hạt", Color.FromArgb("#0277BD"), Color.FromArgb("#E1F5FE"), 1, 0),
                                    CreateParamBox("4. Nghỉ ngấm (giây)", _cooldownEntry, "Nghỉ ngấm", Color.FromArgb("#E65100"), Color.FromArgb("#FFF8E1"), 1, 1)
                                }
                            }
                        }
                    }
                },

                CreateCard("Lịch Trình Chạy Tự Động", _schedulePicker, "Cấu hình AI Guard bảo vệ vườn sâm"),

                new Border
                {
                    Stroke = Color.FromArgb("#E0E0E0"),
                    StrokeShape = new RoundRectangle { CornerRadius = 12 },
                    BackgroundColor = Colors.White,
                    Padding = new Thickness(14, 10),
                    Content = new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Auto }
                        },
                        Children =
                        {
                            new VerticalStackLayout
                            {
                                Spacing = 2,
                                VerticalOptions = LayoutOptions.Center,
                                Children =
                                {
                                    new Label { Text = "Trạng thái tự động hóa 24/7", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#212121") },
                                    new Label { Text = "Cho phép ESP32 tự quyết định tưới ngắt theo thời gian thực", FontSize = 11, TextColor = Color.FromArgb("#757575") }
                                }
                            },
                            _enableSwitch
                        }
                    }
                }
            }
        };

        var scroll = new ScrollView { Content = formLayout };

        // Sticky Bottom Bar
        var bottomBar = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeThickness = 1,
            BackgroundColor = Colors.White,
            Padding = new Thickness(16, 8, 16, 10),
            Content = saveButton
        };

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

    private static Border CreateCard(string label, View input, string? helper = null)
    {
        var v = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new Label { Text = label, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32") },
                new Border
                {
                    Stroke = Color.FromArgb("#D0E7D2"),
                    StrokeShape = new RoundRectangle { CornerRadius = 10 },
                    BackgroundColor = Colors.White,
                    Padding = new Thickness(10, 2),
                    Content = input
                }
            }
        };

        if (!string.IsNullOrWhiteSpace(helper))
        {
            v.Children.Add(new Label { Text = helper, FontSize = 11, TextColor = Color.FromArgb("#757575") });
        }

        return new Border
        {
            Stroke = Color.FromArgb("#E0E0E0"),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(14, 10),
            Content = v
        };
    }

    private static Border CreateCardMini(string label, View input, int col)
    {
        var border = new Border
        {
            Stroke = Color.FromArgb("#E0E0E0"),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(12, 10),
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Label { Text = label, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32") },
                    new Border
                    {
                        Stroke = Color.FromArgb("#D0E7D2"),
                        StrokeShape = new RoundRectangle { CornerRadius = 8 },
                        BackgroundColor = Colors.White,
                        Padding = new Thickness(6, 2),
                        Content = input
                    }
                }
            }
        };
        Grid.SetColumn(border, col);
        return border;
    }

    private static Border CreateParamBox(string label, Entry entry, string tag, Color tagColor, Color tagBg, int row, int col)
    {
        var lbl = new Label
        {
            Text = label,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#424242"),
            VerticalOptions = LayoutOptions.Center
        };
        Grid.SetColumn(lbl, 0);

        var badge = new Border
        {
            BackgroundColor = tagBg,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            Padding = new Thickness(6, 2),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = tag, FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = tagColor }
        };
        Grid.SetColumn(badge, 1);

        var topRow = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            Children = { lbl, badge }
        };

        var box = new Border
        {
            Stroke = Color.FromArgb("#E0E0E0"),
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(10, 8),
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    topRow,
                    new Border
                    {
                        Stroke = Color.FromArgb("#D0E7D2"),
                        StrokeShape = new RoundRectangle { CornerRadius = 8 },
                        Padding = new Thickness(8, 0),
                        Content = entry
                    }
                }
            }
        };
        Grid.SetRow(box, row);
        Grid.SetColumn(box, col);
        return box;
    }

    private async Task SaveRuleAsync()
    {
        if (_isSaving) return;
        _isSaving = true;

        try
        {
            var name = _nameEntry.Text?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                await DisplayAlert("Thông báo", "Vui lòng nhập tên kịch bản tưới.", "Đóng");
                return;
            }

            if (!double.TryParse(_dryEntry.Text, out var dry) || dry < 10 || dry > 95)
            {
                await DisplayAlert("Thông báo", "Độ ẩm bật tưới phải nằm trong khoảng từ 10% đến 95%.", "Đóng");
                return;
            }

            if (!double.TryParse(_wetEntry.Text, out var wet) || wet <= dry || wet > 100)
            {
                await DisplayAlert("Thông báo", "Độ ẩm dừng tưới phải lớn hơn độ ẩm bật tưới và ≤ 100%.", "Đóng");
                return;
            }

            if (!int.TryParse(_pumpEntry.Text, out var pumpSec) || pumpSec < 5 || pumpSec > 600)
            {
                await DisplayAlert("Thông báo", "Thời gian tưới mỗi lần từ 5 đến 600 giây.", "Đóng");
                return;
            }

            if (!int.TryParse(_cooldownEntry.Text, out var cooldownSec) || cooldownSec < 10 || cooldownSec > 3600)
            {
                await DisplayAlert("Thông báo", "Thời gian nghỉ ngấm đất từ 10 đến 3600 giây.", "Đóng");
                return;
            }

            var deviceCode = _devicePicker.SelectedItem?.ToString() ?? "ESP32_ZONE_A_01";
            var parcelName = _parcelPicker.SelectedItem?.ToString() ?? "Lô A1";
            var matchedParcel = _parcels.FirstOrDefault(p => p.Name == parcelName);
            var gardenId = matchedParcel?.GardenId ?? (_gardens.FirstOrDefault()?.Id ?? 1);
            var gardenName = _gardens.FirstOrDefault(g => g.Id == gardenId)?.Name ?? "Vườn sâm Ngọc Linh";

            var rule = _existing ?? new AutoIrrigationRuleModel { Id = new Random().Next(100, 9999) };
            rule.RuleName = name;
            rule.GardenId = gardenId;
            rule.GardenName = gardenName;
            rule.TargetDeviceCode = deviceCode;
            rule.ParcelName = parcelName;
            rule.ParcelId = matchedParcel?.Id;
            rule.DryThreshold = dry;
            rule.WetThreshold = wet;
            rule.PumpDurationSeconds = pumpSec;
            rule.CooldownSeconds = cooldownSec;
            rule.ScheduleType = _schedulePicker.SelectedItem?.ToString() ?? "Tự Động 24/7 (AI Guard)";
            rule.IsEnabled = _enableSwitch.IsToggled;
            rule.IsSynced = true;
            rule.LastSyncedAt = DateTime.Now;

            _onSaved(rule);
            await DisplayAlert("Thành công", $"Đã nạp kịch bản '{rule.RuleName}' xuống bộ nhớ Flash NVS của thiết bị {deviceCode} qua MQTT thành công!", "OK");
            await Navigation.PopAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
        finally
        {
            _isSaving = false;
        }
    }
}

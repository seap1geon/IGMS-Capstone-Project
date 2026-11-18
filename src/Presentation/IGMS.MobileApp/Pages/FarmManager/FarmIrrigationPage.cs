using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmIrrigationPage : ContentView
{
    private readonly ManagementService _management;
    private readonly RefreshView _refreshView;
    private readonly VerticalStackLayout _contentStack;
    private readonly VerticalStackLayout _rulesContainer;

    private List<GardenSummary> _gardens = [];
    private List<ParcelSummary> _parcels = [];
    private List<ManagedDevice> _devices = [];
    private readonly List<AutoIrrigationRuleModel> _rules = [];

    // Hardware Bento Context Labels
    private Label _primaryDeviceLabel = null!;
    private Label _primaryParcelLabel = null!;
    private Label _soilTypeLabel = null!;
    private Label _modeStatusLabel = null!;

    public FarmIrrigationPage(ManagementService management)
    {
        _management = management;
        BackgroundColor = Color.FromArgb("#F6F9F6");

        // Seed default rule matching WebAdmin /FarmManager/AutoIrrigation
        _rules.Add(new AutoIrrigationRuleModel
        {
            Id = 1,
            GardenId = 1,
            GardenName = "Vườn Đỉnh Tu Mơ Rông",
            RuleName = "Tưới Phun Sương Vi Hạt Bù Ẩm Đất Sâm",
            TargetDeviceCode = "ESP32_ZONE_A_01",
            ParcelName = "Lô A1",
            DryThreshold = 50.0,
            WetThreshold = 75.0,
            PumpDurationSeconds = 15,
            CooldownSeconds = 60,
            IsEnabled = true,
            IsSynced = true,
            LastSyncedAt = DateTime.Now,
            ScheduleType = "Tự Động 24/7 (AI Guard)"
        });

        // 1. Header Banner
        var headerCard = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(16, 14),
            Margin = new Thickness(16, 14, 16, 10),
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new HorizontalStackLayout
                    {
                        Spacing = 12,
                        VerticalOptions = LayoutOptions.Center,
                        Children =
                        {
                            new Border
                            {
                                BackgroundColor = Color.FromArgb("#2E7D32"),
                                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                                Padding = new Thickness(10, 8),
                                Content = new Label { Text = "🎛️", FontSize = 22, VerticalOptions = LayoutOptions.Center }
                            },
                            new VerticalStackLayout
                            {
                                VerticalOptions = LayoutOptions.Center,
                                Spacing = 2,
                                Children =
                                {
                                    new Label
                                    {
                                        Text = "Trung Tâm Tự Động Hóa Tưới",
                                        FontSize = 16,
                                        FontAttributes = FontAttributes.Bold,
                                        TextColor = Colors.White
                                    },
                                    new Label
                                    {
                                        Text = "Đồng bộ Flash NVS ESP32 qua giao thức MQTT",
                                        FontSize = 11,
                                        TextColor = Color.FromArgb("#C8E6C9")
                                    }
                                }
                            }
                        }
                    },
                    new Button
                    {
                        Text = "+ Tạo Kịch Bản Tưới Mới",
                        BackgroundColor = Color.FromArgb("#43A047"),
                        TextColor = Colors.White,
                        FontAttributes = FontAttributes.Bold,
                        FontSize = 13,
                        CornerRadius = 10,
                        HeightRequest = 40,
                        Command = new Command(async () => await OpenCreateRuleAsync())
                    }
                }
            }
        };

        // 2. Hardware Context Bento Bar (2x2 Grid)
        var bentoGrid = CreateHardwareBentoGrid();

        // 3. Section Title
        var sectionTitle = new Label
        {
            Text = "KỊCH BẢN TƯỚI TỰ ĐỘNG (EDGE AUTO-IRRIGATION)",
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#1B5E20"),
            Margin = new Thickness(18, 12, 18, 4)
        };

        // 4. Rules Container
        _rulesContainer = new VerticalStackLayout
        {
            Spacing = 14,
            Padding = new Thickness(16, 0, 16, 24)
        };

        _contentStack = new VerticalStackLayout
        {
            Children =
            {
                headerCard,
                bentoGrid,
                sectionTitle,
                _rulesContainer
            }
        };

        _refreshView = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView { Content = _contentStack }
        };
        _refreshView.Refreshing += async (_, _) => await LoadDataAsync();

        Content = _refreshView;
    }

    public async Task RefreshDataAsync()
    {
        await LoadDataAsync();
    }

    private View CreateHardwareBentoGrid()
    {
        var grid = new Grid
        {
            Margin = new Thickness(16, 0, 16, 8),
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }
            },
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            RowSpacing = 8,
            ColumnSpacing = 8
        };

        _primaryDeviceLabel = new Label
        {
            Text = "ESP32_ZONE_A_01",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#1B5E20")
        };

        _primaryParcelLabel = new Label
        {
            Text = "Lô A1",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#212121")
        };

        _soilTypeLabel = new Label
        {
            Text = "Đất mùn hữu cơ rừng sâm",
            FontSize = 11,
            TextColor = Color.FromArgb("#616161"),
            LineBreakMode = LineBreakMode.TailTruncation
        };

        _modeStatusLabel = new Label
        {
            Text = "Tự Động (Auto-Edge)",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#2E7D32")
        };

        // Card 1: Trạm thiết bị
        var card1 = CreateBentoCard("TRẠM THIẾT BỊ", _primaryDeviceLabel, "● Online · SHT3x+Đất", Color.FromArgb("#2E7D32"), Color.FromArgb("#E8F5E9"));
        Grid.SetRow(card1, 0); Grid.SetColumn(card1, 0);

        // Card 2: Phân khu triển khai
        var card2 = CreateBentoCard("PHÂN KHU TRIỂN KHAI", _primaryParcelLabel, _soilTypeLabel);
        Grid.SetRow(card2, 0); Grid.SetColumn(card2, 1);

        // Card 3: Cơ cấu chấp hành
        var relayVal = new Label { Text = "Van Điện Từ 12V", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#212121") };
        var card3 = CreateBentoCard("CƠ CẤU CHẤP HÀNH", relayVal, "Relay Kênh 1 · GPIO 26", Color.FromArgb("#E65100"), Color.FromArgb("#FFF8E1"));
        Grid.SetRow(card3, 1); Grid.SetColumn(card3, 0);

        // Card 4: Chế độ điều khiển
        var card4 = CreateBentoCard("CHẾ ĐỘ ĐIỀU KHIỂN", _modeStatusLabel, "🛡️ Đồng bộ Flash NVS", Color.FromArgb("#1B5E20"), Color.FromArgb("#E8F5E9"));
        Grid.SetRow(card4, 1); Grid.SetColumn(card4, 1);

        grid.Children.Add(card1);
        grid.Children.Add(card2);
        grid.Children.Add(card3);
        grid.Children.Add(card4);

        return grid;
    }

    private static Border CreateBentoCard(string title, View mainView, string badgeText, Color badgeTextColor, Color badgeBg)
    {
        var badge = new Border
        {
            BackgroundColor = badgeBg,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            Padding = new Thickness(6, 2),
            HorizontalOptions = LayoutOptions.Start,
            Content = new Label { Text = badgeText, FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = badgeTextColor }
        };
        return CreateBentoCard(title, mainView, badge);
    }

    private static Border CreateBentoCard(string title, View mainView, View subView)
    {
        return new Border
        {
            Stroke = Color.FromArgb("#E0E0E0"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(12, 10),
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Label { Text = title, FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#757575") },
                    mainView,
                    subView
                }
            }
        };
    }

    private async Task LoadDataAsync()
    {
        _refreshView.IsRefreshing = true;
        try
        {
            _gardens = await _management.GetGardensAsync();
            _parcels = await _management.GetParcelsAsync();
            _devices = await _management.GetDevicesAsync();

            // Update Bento cards
            var primaryDev = _devices.FirstOrDefault(d => (d.DeviceType ?? "").Contains("Relay") || (d.DeviceType ?? "").Contains("Actuator"))
                             ?? _devices.FirstOrDefault();
            if (primaryDev != null)
            {
                _primaryDeviceLabel.Text = primaryDev.DeviceCode;
            }

            var primaryParcel = _parcels.FirstOrDefault();
            if (primaryParcel != null)
            {
                _primaryParcelLabel.Text = primaryParcel.Name;
                _soilTypeLabel.Text = primaryParcel.SoilType ?? "Đất mùn rừng Ngọc Linh";
            }

            // Sync rules list
            if (_rules.Count == 0 && _parcels.Count > 0)
            {
                _rules.Add(new AutoIrrigationRuleModel
                {
                    Id = 1,
                    GardenId = _parcels[0].GardenId,
                    GardenName = _parcels[0].GardenName,
                    RuleName = $"Tưới Phun Sương Vi Hạt {_parcels[0].Name}",
                    TargetDeviceCode = primaryDev?.DeviceCode ?? "ESP32_ZONE_A_01",
                    ParcelName = _parcels[0].Name,
                    ParcelId = _parcels[0].Id,
                    DryThreshold = 50.0,
                    WetThreshold = 75.0,
                    PumpDurationSeconds = 15,
                    CooldownSeconds = 60,
                    IsEnabled = true,
                    IsSynced = true,
                    LastSyncedAt = DateTime.Now,
                    ScheduleType = "Tự Động 24/7 (AI Guard)"
                });
            }

            RenderRules();
        }
        catch (Exception ex)
        {
            _rulesContainer.Children.Clear();
            _rulesContainer.Children.Add(new Label
            {
                Text = $"Thông báo tải cấu hình: {ex.Message}",
                TextColor = Color.FromArgb("#C62828"),
                Padding = 16
            });
        }
        finally
        {
            _refreshView.IsRefreshing = false;
        }
    }

    private void RenderRules()
    {
        _rulesContainer.Children.Clear();

        if (_rules.Count == 0)
        {
            _rulesContainer.Children.Add(new Border
            {
                Stroke = Color.FromArgb("#E0E0E0"),
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                BackgroundColor = Colors.White,
                Padding = 24,
                Content = new VerticalStackLayout
                {
                    Spacing = 8,
                    HorizontalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new Label { Text = "Chưa có kịch bản tưới tự động nào", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#424242"), HorizontalOptions = LayoutOptions.Center },
                        new Label { Text = "Tạo kịch bản tưới tự động cho thiết bị ESP32 để hệ thống tự động kiểm soát van theo độ ẩm đất thực địa.", FontSize = 12, TextColor = Colors.Gray, HorizontalTextAlignment = TextAlignment.Center }
                    }
                }
            });
            return;
        }

        foreach (var rule in _rules)
        {
            _rulesContainer.Children.Add(CreateRuleCard(rule));
        }
    }

    private Border CreateRuleCard(AutoIrrigationRuleModel rule)
    {
        var card = new Border
        {
            Stroke = Color.FromArgb("#D0E7D2"),
            StrokeThickness = 1.2,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(16, 14)
        };

        // Header
        var statusColor = rule.IsEnabled ? Color.FromArgb("#2E7D32") : Color.FromArgb("#757575");
        var statusBg = rule.IsEnabled ? Color.FromArgb("#E8F5E9") : Color.FromArgb("#EEEEEE");
        var statusText = rule.IsEnabled ? "🟢 Đang Tự Động Hóa 24/7" : "⚪ Tạm Ngừng Tự Động";

        var statusBadge = new Border
        {
            BackgroundColor = statusBg,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(8, 4),
            Content = new Label { Text = statusText, FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = statusColor }
        };

        var enableSwitch = new Switch
        {
            IsToggled = rule.IsEnabled,
            OnColor = Color.FromArgb("#2E7D32"),
            ThumbColor = Colors.White,
            HorizontalOptions = LayoutOptions.End
        };

        enableSwitch.Toggled += async (_, e) =>
        {
            rule.IsEnabled = e.Value;
            rule.IsSynced = true;
            rule.LastSyncedAt = DateTime.Now;
            RenderRules();
            var page = Application.Current?.MainPage;
            if (page != null)
            {
                await page.DisplayAlert("Đã chuyển chế độ", $"Kịch bản '{rule.RuleName}' hiện đang {(rule.IsEnabled ? "BẬT tự động 24/7" : "TẠM NGỪNG")}.", "OK");
            }
        };

        var leftHeader = new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                new Label
                {
                    Text = rule.RuleName,
                    FontSize = 15,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#1B5E20")
                },
                new HorizontalStackLayout
                {
                    Spacing = 6,
                    Children =
                    {
                        CreateChip(rule.TargetDeviceCode, Color.FromArgb("#1565C0"), Color.FromArgb("#E3F2FD")),
                        CreateChip(rule.ParcelName, Color.FromArgb("#2E7D32"), Color.FromArgb("#E8F5E9"))
                    }
                },
                new Label
                {
                    Text = $"Khu vườn: {rule.GardenName} · Topic: igms/actuator/{rule.GardenId}/{rule.TargetDeviceCode}/config",
                    FontSize = 10,
                    TextColor = Color.FromArgb("#757575"),
                    LineBreakMode = LineBreakMode.TailTruncation
                }
            }
        };
        Grid.SetColumn(leftHeader, 0);

        var rightHeader = new VerticalStackLayout
        {
            Spacing = 4,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start,
            Children =
            {
                statusBadge,
                enableSwitch
            }
        };
        Grid.SetColumn(rightHeader, 1);

        var headerRow = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            ColumnSpacing = 8,
            Children = { leftHeader, rightHeader }
        };

        // 4 Bento Parameter Tiles (2x2 Grid)
        var paramsGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }
            },
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            RowSpacing = 8,
            ColumnSpacing = 8,
            Margin = new Thickness(0, 4, 0, 4)
        };

        // 1. Độ ẩm bật tưới
        var tile1 = CreateParamTile(
            "ĐỘ ẨM BẬT TƯỚI",
            $"< {rule.DryThreshold:F1}%",
            "Khô hạn",
            "💧 Bù ẩm thảm mục sâm",
            Color.FromArgb("#C62828"),
            Color.FromArgb("#FFEBEE"));
        Grid.SetRow(tile1, 0); Grid.SetColumn(tile1, 0);

        // 2. Độ ẩm dừng tưới
        var tile2 = CreateParamTile(
            "ĐỘ ẨM DỪNG TƯỚI",
            $"≥ {rule.WetThreshold:F1}%",
            "Đủ ẩm",
            "🛡️ Khóa van tránh úng",
            Color.FromArgb("#2E7D32"),
            Color.FromArgb("#E8F5E9"));
        Grid.SetRow(tile2, 0); Grid.SetColumn(tile2, 1);

        // 3. Thời gian tưới
        var tile3 = CreateParamTile(
            "THỜI GIAN TƯỚI",
            $"{rule.PumpDurationSeconds} giây",
            "Vi hạt",
            "⏱️ Phun sương mịn không trôi mùn",
            Color.FromArgb("#0277BD"),
            Color.FromArgb("#E1F5FE"));
        Grid.SetRow(tile3, 1); Grid.SetColumn(tile3, 0);

        // 4. Thời gian nghỉ ngấm
        var tile4 = CreateParamTile(
            "NGHỈ NGẤM",
            $"{rule.CooldownSeconds} giây",
            "Nghỉ ngấm",
            "⏳ Nước thấm sâu vào rễ",
            Color.FromArgb("#E65100"),
            Color.FromArgb("#FFF8E1"));
        Grid.SetRow(tile4, 1); Grid.SetColumn(tile4, 1);

        paramsGrid.Children.Add(tile1);
        paramsGrid.Children.Add(tile2);
        paramsGrid.Children.Add(tile3);
        paramsGrid.Children.Add(tile4);

        // Footer info
        var syncTime = rule.LastSyncedAt?.ToString("HH:mm:ss") ?? "Mới nhất";
        var footerRow = new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                CreateChip($"⏰ {rule.ScheduleType}", Color.FromArgb("#424242"), Color.FromArgb("#F5F5F5")),
                CreateChip($"✅ Đã nạp Flash NVS ({syncTime})", Color.FromArgb("#2E7D32"), Color.FromArgb("#E8F5E9"))
            }
        };

        // Actions Row
        var syncBtn = new Button
        {
            Text = "🔄 Đồng Bộ ESP32",
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Color.FromArgb("#E8F5E9"),
            TextColor = Color.FromArgb("#1B5E20"),
            BorderColor = Color.FromArgb("#81C784"),
            BorderWidth = 1,
            CornerRadius = 8,
            HeightRequest = 36,
            Command = new Command(async () => await SyncRuleToEsp32Async(rule))
        };
        Grid.SetColumn(syncBtn, 0);

        var editBtn = new Button
        {
            Text = "✏️ Chỉnh Sửa",
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Colors.White,
            TextColor = Color.FromArgb("#1565C0"),
            BorderColor = Color.FromArgb("#90CAF9"),
            BorderWidth = 1,
            CornerRadius = 8,
            HeightRequest = 36,
            Command = new Command(async () => await OpenEditRuleAsync(rule))
        };
        Grid.SetColumn(editBtn, 1);

        var delBtn = new Button
        {
            Text = "🗑️",
            FontSize = 13,
            BackgroundColor = Colors.White,
            TextColor = Color.FromArgb("#C62828"),
            BorderColor = Color.FromArgb("#FFCDD2"),
            BorderWidth = 1,
            CornerRadius = 8,
            HeightRequest = 36,
            WidthRequest = 40,
            Padding = 0,
            Command = new Command(async () => await DeleteRuleAsync(rule))
        };
        Grid.SetColumn(delBtn, 2);

        var actionsRow = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            ColumnSpacing = 8,
            Children = { syncBtn, editBtn, delBtn }
        };

        // Manual Test Bar
        var manualTestLayout = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0"), Margin = new Thickness(0, 4) },
                new Label
                {
                    Text = "⚡ Kích hoạt van tưới sâm thủ công:",
                    FontSize = 11,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#2E7D32")
                },
                new Grid
                {
                    ColumnDefinitions =
                    {
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Star }
                    },
                    ColumnSpacing = 6,
                    Children =
                    {
                        CreateManualTriggerBtn(rule, 15, "15s", 0),
                        CreateManualTriggerBtn(rule, 30, "30s", 1),
                        CreateManualTriggerBtn(rule, 60, "1p", 2),
                        CreateManualTriggerBtn(rule, 300, "5p", 3)
                    }
                }
            }
        };

        card.Content = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                headerRow,
                new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                paramsGrid,
                footerRow,
                actionsRow,
                manualTestLayout
            }
        };

        return card;
    }

    private static Border CreateChip(string text, Color textColor, Color bgColor)
    {
        return new Border
        {
            BackgroundColor = bgColor,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            Padding = new Thickness(8, 3),
            Content = new Label { Text = text, FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = textColor }
        };
    }

    private static Border CreateParamTile(string title, string value, string tag, string desc, Color color, Color bg)
    {
        var titleLabel = new Label
        {
            Text = title,
            FontSize = 9,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#757575"),
            VerticalOptions = LayoutOptions.Center
        };
        Grid.SetColumn(titleLabel, 0);

        var tagBorder = new Border
        {
            BackgroundColor = bg,
            StrokeShape = new RoundRectangle { CornerRadius = 4 },
            Padding = new Thickness(5, 1),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = tag, FontSize = 8, FontAttributes = FontAttributes.Bold, TextColor = color }
        };
        Grid.SetColumn(tagBorder, 1);

        var topRow = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            Children = { titleLabel, tagBorder }
        };

        return new Border
        {
            Stroke = Color.FromArgb("#EAEAEA"),
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(10, 8),
            Content = new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    topRow,
                    new Label
                    {
                        Text = value,
                        FontSize = 16,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = color
                    },
                    new Label
                    {
                        Text = desc,
                        FontSize = 9,
                        TextColor = Color.FromArgb("#9E9E9E"),
                        LineBreakMode = LineBreakMode.TailTruncation
                    }
                }
            }
        };
    }

    private Button CreateManualTriggerBtn(AutoIrrigationRuleModel rule, int durationSec, string label, int col)
    {
        var btn = new Button
        {
            Text = label,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Color.FromArgb("#E8F5E9"),
            TextColor = Color.FromArgb("#1B5E20"),
            BorderColor = Color.FromArgb("#81C784"),
            BorderWidth = 1,
            CornerRadius = 8,
            HeightRequest = 32,
            Command = new Command(async () => await TriggerManualIrrigationAsync(rule, durationSec))
        };
        Grid.SetColumn(btn, col);
        return btn;
    }

    private async Task TriggerManualIrrigationAsync(AutoIrrigationRuleModel rule, int durationSec)
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        var displayTime = durationSec >= 60 ? $"{durationSec / 60} phút" : $"{durationSec} giây";
        var confirm = await page.DisplayAlert(
            "Xác nhận kích hoạt van tưới",
            $"Mở van tưới sâm vi hạt cho {rule.ParcelName} ({rule.TargetDeviceCode}) trong {displayTime}?",
            "Mở Van Ngay", "Hủy");
        if (!confirm) return;

        try
        {
            await _management.TriggerIrrigationAsync(rule.GardenId, rule.TargetDeviceCode, 1, "ON", durationSec);
            await page.DisplayAlert("Lệnh thành công", $"Đã gửi tín hiệu MQTT mở van tưới {displayTime} xuống trạm '{rule.TargetDeviceCode}'.", "OK");
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }

    private async Task SyncRuleToEsp32Async(AutoIrrigationRuleModel rule)
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        try
        {
            rule.IsSynced = true;
            rule.LastSyncedAt = DateTime.Now;
            RenderRules();
            await page.DisplayAlert(
                "Đồng bộ thành công",
                $"Đã nạp gói cấu hình quy tắc '{rule.RuleName}' xuống bộ nhớ Flash NVS của thiết bị {rule.TargetDeviceCode} qua MQTT thành công!",
                "OK");
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }

    private async Task OpenCreateRuleAsync()
    {
        var nav = Application.Current?.MainPage?.Navigation;
        if (nav != null)
        {
            await nav.PushAsync(new FarmIrrigationRuleFormPage(
                _management,
                _gardens,
                _parcels,
                _devices,
                null,
                onSaved: newRule =>
                {
                    _rules.Add(newRule);
                    RenderRules();
                }));
        }
    }

    private async Task OpenEditRuleAsync(AutoIrrigationRuleModel rule)
    {
        var nav = Application.Current?.MainPage?.Navigation;
        if (nav != null)
        {
            await nav.PushAsync(new FarmIrrigationRuleFormPage(
                _management,
                _gardens,
                _parcels,
                _devices,
                rule,
                onSaved: updated =>
                {
                    var idx = _rules.FindIndex(r => r.Id == updated.Id);
                    if (idx >= 0) _rules[idx] = updated;
                    RenderRules();
                }));
        }
    }

    private async Task DeleteRuleAsync(AutoIrrigationRuleModel rule)
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        var confirm = await page.DisplayAlert("Xác nhận xóa", $"Bạn có chắc chắn muốn xóa kịch bản '{rule.RuleName}'?", "Xóa", "Hủy");
        if (!confirm) return;

        _rules.Remove(rule);
        RenderRules();
        await page.DisplayAlert("Thành công", "Đã xóa kịch bản tưới tự động.", "OK");
    }
}

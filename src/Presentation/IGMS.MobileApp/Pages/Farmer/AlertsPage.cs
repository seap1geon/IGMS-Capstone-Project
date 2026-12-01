using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class AlertsPage : WorkspaceTabView
{
    private const string CleanupKey = "farmer-alerts-cleanup-utc";
    private const string SnoozesKey = "farmer-alerts-snoozes";
    private const int PageSize = 8;
    private readonly FarmerService _farmerService;
    private readonly List<FarmerAlert> _alerts = [];
    private readonly CollectionView _list;
    private readonly RefreshView _refresh;
    private readonly Label _summary;
    private readonly Label _allCount;
    private readonly Label _openCount;
    private readonly Label _resolvedCount;
    private readonly Picker _filter;
    private readonly SearchBar _search;
    private readonly Switch _grouping;
    private readonly Button _resolveAll;
    private readonly Button _cleanup;
    private readonly Label _pageLabel;
    private readonly Button _previous;
    private readonly Button _next;
    private CancellationTokenSource? _refreshCts;
    private string _searchText = string.Empty;
    private int _page = 1;
    private bool _loading;

    public AlertsPage(FarmerService farmerService)
    {
        _farmerService = farmerService;
        BackgroundColor = FarmerUi.Surface;
        _summary = FarmerUi.Label("Đang tải cảnh báo...", 12, FarmerUi.Muted);
        _allCount = CountBadge("0", "#667085", "#F2F4F7");
        _openCount = CountBadge("0", "#B42318", "#FEE4E2");
        _resolvedCount = CountBadge("0", "#15803D", "#DCFCE7");
        _filter = new Picker { Title = "Tất cả trạng thái", FontSize = 13, BackgroundColor = Colors.White };
        _filter.Items.Add("Tất cả trạng thái");
        _filter.Items.Add("Chưa xử lý");
        _filter.Items.Add("Đã xử lý");
        _filter.SelectedIndex = 0;
        _filter.SelectedIndexChanged += (_, _) => { _page = 1; Render(); };
        _grouping = new Switch { IsToggled = true, OnColor = FarmerUi.Green, VerticalOptions = LayoutOptions.Center };
        _grouping.Toggled += (_, _) => { _page = 1; Render(); };
        _search = new SearchBar { Placeholder = "Lọc nhanh sự cố...", FontSize = 13, BackgroundColor = Colors.White };
        _search.TextChanged += (_, e) => { _searchText = e.NewTextValue?.Trim() ?? string.Empty; _page = 1; Render(); };

        _resolveAll = ActionButton("Xử lý tất cả", FarmerUi.GreenSoft, FarmerUi.GreenDark);
        _resolveAll.Clicked += OnResolveAllClicked;
        _cleanup = ActionButton("Dọn dẹp đã xử lý", Colors.White, FarmerUi.Muted);
        _cleanup.Clicked += OnCleanupClicked;
        var reload = ActionButton("Làm mới", Colors.White, FarmerUi.GreenDark);
        reload.Clicked += async (_, _) => await LoadAsync();

        var filters = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _filter, new HorizontalStackLayout { Spacing = 5, VerticalOptions = LayoutOptions.Center, Children = { FarmerUi.Label("Gom nhóm", 12, FarmerUi.Text), _grouping } } }
        };
        filters.SetColumn(filters.Children[1], 1);

        var resetFilters = ActionButton("Xóa bộ lọc", Colors.White, FarmerUi.GreenDark);
        resetFilters.BorderColor = Color.FromArgb("#D7E3D8");
        resetFilters.BorderWidth = 1;
        resetFilters.Clicked += (_, _) =>
        {
            _filter.SelectedIndex = 0;
            _search.Text = string.Empty;
            _grouping.IsToggled = true;
            _page = 1;
            Render();
        };
        var filterPanel = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 9,
            Children = { filters, _search, resetFilters }
        }, padding: 12);
        filterPanel.IsVisible = false;
        var filterButton = ActionButton("Bộ lọc  ▾", Colors.White, FarmerUi.GreenDark);
        filterButton.BorderColor = Color.FromArgb("#D7E3D8");
        filterButton.BorderWidth = 1;
        filterButton.HorizontalOptions = LayoutOptions.Start;
        filterButton.Clicked += (_, _) =>
        {
            filterPanel.IsVisible = !filterPanel.IsVisible;
            filterButton.Text = filterPanel.IsVisible ? "Bộ lọc  ▴" : "Bộ lọc  ▾";
        };

        _previous = ActionButton("‹", Colors.White, FarmerUi.Text);
        _previous.Clicked += (_, _) => { _page = Math.Max(1, _page - 1); Render(); };
        _next = ActionButton("›", Colors.White, FarmerUi.Text);
        _next.Clicked += (_, _) => { _page++; Render(); };
        _pageLabel = FarmerUi.Label("", 12, FarmerUi.Muted);
        var paging = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _previous, _pageLabel, _next }
        };
        Grid.SetColumn(_pageLabel, 1);
        Grid.SetColumn(_next, 2);

        _list = new CollectionView
        {
            SelectionMode = SelectionMode.None,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 10 },
            ItemTemplate = MobileThemeStyler.CreateAdaptiveTemplate(CreateIncidentCard),
            EmptyView = new VerticalStackLayout
            {
                Padding = 24,
                Spacing = 8,
                Children =
                {
                    new Label { Text = "✓", FontSize = 34, TextColor = FarmerUi.Green, HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = "Không có cảnh báo phù hợp", FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = FarmerUi.GreenDark, HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = "Thử đổi trạng thái hoặc từ khóa lọc.", FontSize = 13, TextColor = FarmerUi.Muted, HorizontalTextAlignment = TextAlignment.Center }
                }
            }
        };

        var header = new VerticalStackLayout
        {
            Padding = new Thickness(20, 18, 20, 10),
            Spacing = 10,
            Children =
            {
                new VerticalStackLayout { Spacing = 2, Children = { new Label { Text = "CẢNH BÁO", FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = FarmerUi.GreenDark }, _summary } },
                new HorizontalStackLayout
                {
                    Spacing = 6,
                    Children =
                    {
                        FilterChip("Tất cả", _allCount),
                        FilterChip("Chưa xử lý", _openCount),
                        FilterChip("Đã xử lý", _resolvedCount)
                    }
                },
                filterButton,
                filterPanel,
                new HorizontalStackLayout { Spacing = 8, Children = { _resolveAll, _cleanup, reload } },
                FarmerUi.Card(FarmerUi.Label("Xác nhận cảnh báo sau khi đã kiểm tra. Thao tác này không tự gửi lệnh đến thiết bị.", 12, Color.FromArgb("#7A271A")), Color.FromArgb("#F6C5BF"), 12)
            }
        };
        _list.Header = header;
        _list.Footer = new VerticalStackLayout { Padding = new Thickness(20, 8, 20, 22), Children = { paging } };
        _list.Margin = new Thickness(0);
        _refresh = FarmerUi.Refresh(_list, OnRefreshing);
        Content = _refresh;
    }

    private static Label CountBadge(string text, string foreground, string background) => new()
    {
        Text = text, FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb(foreground),
        BackgroundColor = Color.FromArgb(background), Padding = new Thickness(8, 4), VerticalTextAlignment = TextAlignment.Center
    };

    private static Button ActionButton(string text, Color background, Color foreground) => new()
    {
        Text = text, FontSize = 11, FontAttributes = FontAttributes.Bold, BackgroundColor = background,
        TextColor = foreground, CornerRadius = 18, Padding = new Thickness(10, 7), MinimumHeightRequest = 34
    };

    private View FilterChip(string title, Label badge) => new HorizontalStackLayout { Spacing = 5, VerticalOptions = LayoutOptions.Center, Children = { FarmerUi.Label(title, 11, FarmerUi.Muted, FontAttributes.Bold), badge } };

    private View CreateIncidentCard()
    {
        var title = FarmerUi.Label("", 15, FarmerUi.Text, FontAttributes.Bold);
        title.SetBinding(Label.TextProperty, nameof(AlertIncident.Title));
        var severity = new Label { FontSize = 10, FontAttributes = FontAttributes.Bold, Padding = new Thickness(8, 4), HorizontalOptions = LayoutOptions.End };
        severity.SetBinding(Label.TextProperty, nameof(AlertIncident.SeverityText));
        severity.SetBinding(Label.TextColorProperty, nameof(AlertIncident.SeverityColor));
        severity.SetBinding(Label.BackgroundColorProperty, nameof(AlertIncident.SeverityBackground));
        MobileThemeStyler.ExcludeFromThemeStyling(severity, Label.TextColorProperty);
        MobileThemeStyler.ExcludeFromThemeStyling(severity, Label.BackgroundColorProperty);
        var message = FarmerUi.Label("", 13, FarmerUi.Text);
        message.SetBinding(Label.TextProperty, nameof(AlertIncident.Message));
        var metadata = FarmerUi.Label("", 11, FarmerUi.Muted);
        metadata.SetBinding(Label.TextProperty, nameof(AlertIncident.Metadata));
        var status = FarmerUi.Label("", 11, FarmerUi.Muted, FontAttributes.Bold);
        status.SetBinding(Label.TextProperty, nameof(AlertIncident.StatusText));
        var details = ActionButton("Chi tiết", Colors.White, FarmerUi.GreenDark);
        details.BorderColor = Color.FromArgb("#B6E2CE"); details.BorderWidth = 1;
        details.SetBinding(Button.CommandParameterProperty, ".");
        details.Clicked += OnIncidentDetailsClicked;
        var resolve = ActionButton("Xác nhận đã xử lý", FarmerUi.GreenSoft, FarmerUi.GreenDark);
        resolve.SetBinding(Button.CommandParameterProperty, ".");
        resolve.SetBinding(IsVisibleProperty, nameof(AlertIncident.IsOpen));
        resolve.Clicked += OnIncidentResolveClicked;
        var reopen = ActionButton("Mở lại", Color.FromArgb("#F2F4F7"), FarmerUi.Muted);
        reopen.SetBinding(Button.CommandParameterProperty, ".");
        reopen.SetBinding(IsVisibleProperty, nameof(AlertIncident.IsResolved));
        reopen.Clicked += OnIncidentReopenClicked;
        var titleRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { title, severity }
        };
        Grid.SetColumn(severity, 1);
        return FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                titleRow,
                message, metadata, status,
                new HorizontalStackLayout { Spacing = 7, Children = { details, resolve, reopen } }
            }
        }, Color.FromArgb("#E0ECE0"), 14);
    }

    public override async Task OnTabSelectedAsync()
    {
        await LoadAsync();
        if (_refreshCts is not null) return;
        _refreshCts = new CancellationTokenSource();
        _ = RefreshLoopAsync(_refreshCts.Token);
    }

    public override void OnTabDeselected()
    {
        _refreshCts?.Cancel();
        _refreshCts?.Dispose();
        _refreshCts = null;
    }

    private async Task RefreshLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
                await MainThread.InvokeOnMainThreadAsync(LoadAsync);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            _alerts.Clear();
            _alerts.AddRange(await _farmerService.GetAlertsAsync(null));
            Render();
        }
        catch (Exception ex) { await WorkspaceDialogs.DisplayAlertAsync("Cảnh báo", ex.Message, "Đóng"); }
        finally { _refresh.IsRefreshing = false; _loading = false; }
    }

    private void Render()
    {
        var cleanedAt = Preferences.Get(CleanupKey, 0L);
        var displayed = _filter.SelectedIndex == 0
            ? _alerts.Where(alert => !alert.IsAcknowledged ||
                (new DateTimeOffset(alert.TriggeredAt.ToUniversalTime()).ToUnixTimeMilliseconds() > cleanedAt &&
                 new DateTimeOffset((alert.AcknowledgedAt ?? alert.TriggeredAt).ToUniversalTime()).ToUnixTimeMilliseconds() > cleanedAt)).ToList()
            : _alerts.ToList();
        _allCount.Text = _alerts.Count.ToString();
        _openCount.Text = _alerts.Count(alert => !alert.IsAcknowledged).ToString();
        _resolvedCount.Text = _alerts.Count(alert => alert.IsAcknowledged).ToString();
        _summary.Text = $"{_alerts.Count(alert => !alert.IsAcknowledged)} chưa xử lý · {_alerts.Count(alert => alert.IsAcknowledged)} đã xử lý";
        _resolveAll.IsEnabled = _alerts.Any(alert => !alert.IsAcknowledged);
        var resolvedCount = _alerts.Count(alert => alert.IsAcknowledged);
        _cleanup.Text = $"Dọn dẹp đã xử lý ({resolvedCount})";
        _cleanup.IsEnabled = resolvedCount > 0;

        var statusIndex = _filter.SelectedIndex;
        var filtered = displayed.Where(alert => statusIndex switch
        {
            1 => !alert.IsAcknowledged,
            2 => alert.IsAcknowledged,
            _ => true
        }).Where(alert => string.IsNullOrWhiteSpace(_searchText) ||
              FarmerUi.ContainsVietnamese(AlertLocalization.TranslateTitle(alert.AlertType), _searchText) ||
              FarmerUi.ContainsVietnamese(AlertLocalization.TranslateMessage(alert.Message), _searchText) ||
              FarmerUi.ContainsVietnamese(alert.DeviceId, _searchText)).ToList();
        var incidents = BuildIncidents(filtered, _grouping.IsToggled);
        var pageCount = Math.Max(1, (int)Math.Ceiling(incidents.Count / (double)PageSize));
        _page = Math.Clamp(_page, 1, pageCount);
        _pageLabel.Text = incidents.Count == 0 ? "Không có kết quả" : $"Trang {_page}/{pageCount} · {incidents.Count} sự cố";
        _previous.IsEnabled = _page > 1;
        _next.IsEnabled = _page < pageCount;
        _list.ItemsSource = incidents.Skip((_page - 1) * PageSize).Take(PageSize).ToList();
    }

    private static List<AlertIncident> BuildIncidents(List<FarmerAlert> alerts, bool grouped)
    {
        IEnumerable<List<FarmerAlert>> groups = grouped
            ? alerts.GroupBy(alert => $"{alert.DeviceId ?? "ESP32"}|{alert.AlertType}|{alert.IsAcknowledged}")
                .Select(group => group.OrderByDescending(alert => alert.TriggeredAt).ToList())
            : alerts.Select(alert => new List<FarmerAlert> { alert });
        return groups.Select(items =>
        {
            var latest = items.OrderByDescending(alert => alert.TriggeredAt).First();
            var highest = items.OrderByDescending(alert => SeverityRank(alert.Severity)).First();
            return new AlertIncident(latest, items, highest.Severity);
        }).OrderBy(incident => incident.IsOpen ? 0 : 1).ThenByDescending(incident => incident.Latest.TriggeredAt).ToList();
    }

    private async void OnIncidentDetailsClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.CommandParameter is not AlertIncident incident) return;
        await ShowIncidentDetailsAsync(incident);
    }

    public async Task OpenAlertAsync(long alertId)
    {
        try
        {
            await LoadAsync();
            var incident = BuildIncidents(_alerts, grouped: true)
                .FirstOrDefault(item => item.Items.Any(alert => alert.Id == alertId));
            if (incident is null)
            {
                await WorkspaceDialogs.DisplayAlertAsync("Cảnh báo", "Cảnh báo không còn khả dụng hoặc bạn không có quyền xem.", "Đóng");
                return;
            }
            await ShowIncidentDetailsAsync(incident);
        }
        catch (Exception ex)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Cảnh báo", ex.Message, "Đóng");
        }
    }

    private async Task ShowIncidentDetailsAsync(AlertIncident incident)
    {
        var dateText = incident.Items.Count > 1
            ? $"Ghi nhận: {incident.Items.Min(a => a.TriggeredAt).ToLocalTime():dd/MM/yyyy HH:mm} – {incident.Latest.TriggeredAt.ToLocalTime():dd/MM/yyyy HH:mm} ({incident.Items.Count} lần)"
            : $"Phát sinh: {incident.Latest.TriggeredAt.ToLocalTime():dd/MM/yyyy HH:mm:ss}";
        var autoResolved = incident.Latest.AcknowledgedByUserId?.Contains("AutoResolve", StringComparison.OrdinalIgnoreCase) == true;
        var tip = GetTroubleshootingTip(incident.Latest.AlertType);
        var history = incident.Items.OrderByDescending(a => a.TriggeredAt).Take(6)
            .Select(alert => $"• {alert.TriggeredAt.ToLocalTime():dd/MM HH:mm} · {AlertLocalization.TranslateSeverity(alert.Severity)}")
            .ToList();
        var status = incident.IsResolved ? autoResolved ? "Tự động xử lý" : "Đã xử lý" : "Chưa xử lý";
        await WorkspaceDialogs.PushPageAsync(new FarmerAlertDetailsPage(
            incident.Title,
            AlertLocalization.TranslateMessage(incident.Latest.Message),
            AlertLocalization.TranslateSeverity(incident.Severity),
            incident.SeverityColor,
            incident.SeverityBackground,
            status,
            incident.Latest.DeviceId ?? "ESP32",
            dateText,
            history,
            tip,
            incident.IsOpen,
            resolve: incident.IsOpen ? async () => await UpdateIncidentAsync(incident, true) : null,
            snooze: incident.IsOpen ? () => { ToggleSnooze(incident); Render(); return Task.CompletedTask; } : null,
            reopen: incident.IsResolved ? async () => await UpdateIncidentAsync(incident, false) : null));
    }

    private async void OnIncidentResolveClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.CommandParameter is AlertIncident incident) await UpdateIncidentAsync(incident, true);
    }

    private async void OnIncidentReopenClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.CommandParameter is AlertIncident incident) await UpdateIncidentAsync(incident, false);
    }

    private async Task UpdateIncidentAsync(AlertIncident incident, bool resolved)
    {
        try
        {
            foreach (var alert in incident.Items.Where(alert => alert.IsAcknowledged != resolved))
                await _farmerService.AcknowledgeAlertAsync(alert.Id, unresolve: !resolved);
            foreach (var alert in incident.Items) alert.IsAcknowledged = resolved;
            Render();
        }
        catch (Exception ex) { await WorkspaceDialogs.DisplayAlertAsync("Không thể cập nhật", ex.Message, "Đóng"); }
    }

    private async void OnResolveAllClicked(object? sender, EventArgs e)
    {
        var open = _alerts.Where(alert => !alert.IsAcknowledged).ToList();
        if (open.Count == 0 || !await WorkspaceDialogs.DisplayAlertAsync("Xử lý tất cả", $"Xác nhận đã kiểm tra hoặc xử lý {open.Count} cảnh báo?", "Xác nhận tất cả", "Hủy")) return;
        try
        {
            foreach (var alert in open) await _farmerService.AcknowledgeAlertAsync(alert.Id);
            foreach (var alert in open) alert.IsAcknowledged = true;
            Render();
        }
        catch (Exception ex) { await WorkspaceDialogs.DisplayAlertAsync("Một số cảnh báo chưa được cập nhật", ex.Message, "Đóng"); await LoadAsync(); }
    }

    private async void OnCleanupClicked(object? sender, EventArgs e)
    {
        var count = _alerts.Count(alert => alert.IsAcknowledged);
        if (count == 0 || !await WorkspaceDialogs.DisplayAlertAsync("Dọn dẹp cảnh báo", $"Ẩn {count} cảnh báo đã xử lý khỏi màn hình này? Lịch sử vẫn được giữ cho báo cáo.", "Dọn dẹp", "Hủy")) return;
        Preferences.Set(CleanupKey, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _page = 1;
        Render();
    }

    private static void ToggleSnooze(AlertIncident incident)
    {
        var values = Preferences.Get(SnoozesKey, string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries).ToDictionarySafe();
        var key = $"{incident.Latest.DeviceId}|{incident.Latest.AlertType}";
        if (values.TryGetValue(key, out var until) && long.TryParse(until, out var timestamp) && timestamp > DateTimeOffset.UtcNow.ToUnixTimeSeconds()) values.Remove(key);
        else values[key] = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds().ToString();
        Preferences.Set(SnoozesKey, string.Join(';', values.Select(item => $"{item.Key}={item.Value}")));
    }

    private static string GetTroubleshootingTip(string type) => type switch
    {
        "SoilMoistureLow" => "Kiểm tra độ ẩm đất tại lô và hệ thống tưới trước khi tưới bổ sung.",
        "SoilMoistureHigh" => "Kiểm tra rò rỉ van tưới và khả năng thoát nước của luống.",
        "AirTemperatureLow" => "Kiểm tra mái che và điều kiện giữ ấm tại vườn.",
        "AirTemperatureHigh" => "Tăng thông gió, che nắng hoặc làm mát khu vực trồng.",
        "AirHumidityLow" => "Kiểm tra độ ẩm tán lá và cân nhắc bổ sung phun sương.",
        "AirHumidityHigh" => "Tăng thông gió để giảm độ ẩm kéo dài.",
        "LightLow" => "Kiểm tra độ che phủ và vị trí cảm biến ánh sáng.",
        "LightHigh" => "Kiểm tra mức che nắng để tránh bức xạ quá mạnh.",
        "BatteryLow" => "Kiểm tra nguồn điện và tấm pin của trạm.",
        "RssiWeak" => "Kiểm tra vị trí ăng-ten và vật cản giữa thiết bị với bộ thu.",
        _ => "Kiểm tra thiết bị và điều kiện thực địa tại khu vực được ghi nhận."
    };

    private static int SeverityRank(string severity) => severity.ToLowerInvariant() switch { "critical" or "criticalseverity" or "nguy cấp" => 4, "high" or "cao" => 3, "warning" or "medium" or "cảnh báo" => 2, _ => 1 };
    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private sealed class AlertIncident : IThemeAware, System.ComponentModel.INotifyPropertyChanged
    {
        public FarmerAlert Latest { get; }
        public List<FarmerAlert> Items { get; }
        public string Severity { get; }
        public bool IsOpen => !Latest.IsAcknowledged;
        public bool IsResolved => Latest.IsAcknowledged;
        public string Title => AlertLocalization.TranslateTitle(Latest.AlertType);
        public string Message => AlertLocalization.TranslateMessage(Latest.Message);
        public string SeverityText => AlertLocalization.TranslateSeverity(Severity);
        public Color SeverityColor => MobileThemeStyler.IsDarkMode
            ? SeverityRank(Severity) >= 3 ? Color.FromArgb("#F28B82") : Color.FromArgb("#FFB36B")
            : SeverityRank(Severity) >= 3 ? Color.FromArgb("#B42318") : Color.FromArgb("#A04B00");
        public Color SeverityBackground => MobileThemeStyler.IsDarkMode
            ? SeverityRank(Severity) >= 3 ? Color.FromArgb("#3B2726") : Color.FromArgb("#3A3022")
            : SeverityRank(Severity) >= 3 ? Color.FromArgb("#FEE4E2") : Color.FromArgb("#FFF7E8");
        public string StatusText => IsOpen ? "● Chưa xử lý" : "✓ Đã xử lý";
        public string Metadata
        {
            get
            {
                var snoozes = Preferences.Get(SnoozesKey, string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries).ToDictionarySafe();
                var key = $"{Latest.DeviceId}|{Latest.AlertType}";
                var snoozed = snoozes.TryGetValue(key, out var value) && long.TryParse(value, out var until) && until > DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                return $"{Latest.DeviceId ?? "ESP32"} · {Latest.TriggeredAt.ToLocalTime():dd/MM/yyyy HH:mm}{(Items.Count > 1 ? $" · {Items.Count} lần" : string.Empty)}{(snoozed ? " · Đang tạm ẩn 15 phút" : string.Empty)}";
            }
        }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public void OnThemeChanged(bool isDarkMode)
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(SeverityColor)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(SeverityBackground)));
        }

        public AlertIncident(FarmerAlert latest, List<FarmerAlert> items, string severity) { Latest = latest; Items = items; Severity = severity; }
    }
}

internal static class AlertDictionaryExtensions
{
    public static Dictionary<string, string> ToDictionarySafe(this IEnumerable<string> entries)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var separator = entry.IndexOf('=');
            if (separator > 0) result[entry[..separator]] = entry[(separator + 1)..];
        }
        return result;
    }
}

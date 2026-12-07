using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>Thông báo của các vườn đang quản lý và cảnh báo theo lô (xác nhận đã xử lý), giống WebAdmin.</summary>
public sealed class FarmAlertsPage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly NotificationHubService _notificationHub;
    private readonly SegmentedControl _tabs = new(["Thông báo", "Cảnh báo theo lô"]);
    private readonly SegmentedControl _filter = new(["Chưa xử lý", "Đã xử lý", "Tất cả"]);
    private readonly Border _gardenSelector;
    private readonly Label _gardenLabel = ManagerUi.Body("", 14);
    private readonly Border _parcelSelector;
    private readonly Label _parcelLabel = ManagerUi.Body("", 14);
    private readonly VerticalStackLayout _list = new() { Spacing = 10 };
    private readonly VerticalStackLayout _parcelFilters = new() { Spacing = 10 };
    private readonly List<ReportGardenOption> _gardens = [];
    private int _selectedGardenIndex = -1;
    private int? _selectedParcelId;
    private bool _ready;
    private bool _isVisible;
    private bool _reloading;
    private bool _reloadRequested;
    private DateTime _lastSignalRRefreshUtc = DateTime.MinValue;
    private CancellationTokenSource? _notificationRetryCts;

    public FarmAlertsPage(FarmManagerApi api, NotificationHubService notificationHub)
        : base("Cảnh báo và thông báo", "Các vườn bạn đang quản lý")
    {
        _api = api;
        _notificationHub = notificationHub;
        _gardenSelector = ManagerUi.SelectionField("Vườn", _gardenLabel, SelectGardenAsync);
        _parcelSelector = ManagerUi.SelectionField("Lô", _parcelLabel, SelectParcelAsync);
        _parcelFilters.Children.Add(ManagerUi.Card(_gardenSelector, 12));
        _parcelFilters.Children.Add(ManagerUi.Card(_parcelSelector, 12));
        _parcelFilters.Children.Add(_filter);
        _tabs.SelectionChanged += async (_, _) => await ReloadListAsync();
        _filter.SelectionChanged += async (_, _) => await ReloadListAsync();
    }

    protected override void OnAppearing()
    {
        _isVisible = true;
        _notificationHub.NotificationsChanged += OnNotificationsChanged;
        _notificationRetryCts?.Cancel();
        _notificationRetryCts?.Dispose();
        _notificationRetryCts = new CancellationTokenSource();
        _ = MaintainNotificationConnectionAsync(_notificationRetryCts.Token);
        base.OnAppearing();
    }

    protected override void OnDisappearing()
    {
        _isVisible = false;
        _notificationHub.NotificationsChanged -= OnNotificationsChanged;
        _notificationRetryCts?.Cancel();
        _notificationRetryCts?.Dispose();
        _notificationRetryCts = null;
        _ = StopNotificationHubAsync();
        base.OnDisappearing();
    }

    private async Task MaintainNotificationConnectionAsync(CancellationToken cancellationToken)
    {
        var nextFallbackRefreshUtc = DateTime.UtcNow.AddSeconds(30);
        while (_isVisible && !cancellationToken.IsCancellationRequested)
        {
            if (!_notificationHub.IsConnected)
            {
                try { await _notificationHub.StartAsync(cancellationToken); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
                catch (Exception) { /* The periodic API refresh remains the fallback. */ }
            }

            if (DateTime.UtcNow >= nextFallbackRefreshUtc)
            {
                await MainThread.InvokeOnMainThreadAsync(ReloadListAsync);
                nextFallbackRefreshUtc = DateTime.UtcNow.AddSeconds(30);
            }

            try { await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
        }
    }

    private void OnNotificationsChanged()
    {
        if (!_isVisible) return;
        var now = DateTime.UtcNow;
        if (now - _lastSignalRRefreshUtc < TimeSpan.FromSeconds(1)) return;
        _lastSignalRRefreshUtc = now;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (_isVisible) await ReloadListAsync();
        });
    }

    private async Task StopNotificationHubAsync()
    {
        try { await _notificationHub.StopAsync(); }
        catch (Exception) { /* The next visit will reconnect. */ }
    }

    protected override async Task LoadAsync()
    {
        _ready = false;
        var scope = await _api.GetReportScopeAsync();
        var selectedId = _selectedGardenIndex >= 0 && _selectedGardenIndex < _gardens.Count
            ? _gardens[_selectedGardenIndex].Id
            : (int?)null;
        _gardens.Clear();
        _gardens.AddRange(scope.Gardens);
        _selectedGardenIndex = selectedId.HasValue ? _gardens.FindIndex(garden => garden.Id == selectedId.Value) : -1;
        if (_selectedGardenIndex < 0 || !_gardens[_selectedGardenIndex].Parcels.Any(parcel => parcel.Id == _selectedParcelId))
            _selectedParcelId = null;
        UpdateFilterLabels();

        if (Body.Children.Count != 3 || Body.Children[0] != _tabs)
        {
            Body.Children.Clear();
            Body.Children.Add(_tabs);
            Body.Children.Add(_parcelFilters);
            Body.Children.Add(_list);
        }
        _ready = true;
        await ReloadListAsync();
    }

    private async Task ReloadListAsync()
    {
        if (!_ready) return;
        if (_reloading)
        {
            _reloadRequested = true;
            return;
        }

        _reloading = true;
        try
        {
            do
            {
                _reloadRequested = false;
                _parcelFilters.IsVisible = _tabs.SelectedIndex == 1;
                _list.Children.Clear();
                try
                {
                    if (_tabs.SelectedIndex == 0) await RenderNotificationsAsync();
                    else await RenderParcelAlertsAsync();
                }
                catch (Exception exception)
                {
                    _list.Children.Add(ManagerUi.Empty("Không tải được dữ liệu", exception.Message));
                }
            } while (_reloadRequested && _isVisible);
        }
        finally
        {
            _reloading = false;
        }
    }

    private async Task RenderNotificationsAsync()
    {
        var page = await _api.GetNotificationsAsync(1, 30);
        var markAll = ManagerUi.LinkLabel("Đọc tất cả", async () =>
        {
            await _api.MarkAllNotificationsReadAsync();
            await ReloadListAsync();
        });
        _list.Children.Add(ManagerUi.TitleRow(
            ManagerUi.Caption($"Hiển thị {page.Items.Count} trên {page.TotalCount} thông báo. Chạm vào thông báo để đánh dấu đã đọc.", 12),
            markAll));
        if (page.Items.Count == 0)
        {
            _list.Children.Add(ManagerUi.Empty("Không có thông báo", "Cảnh báo từ cảm biến của các vườn sẽ hiện ở đây."));
            return;
        }

        foreach (var item in page.Items)
        {
            var unread = item.ReadAt == null;
            var stack = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    ManagerUi.ChipRow(
                        ManagerUi.Chip(SeverityText(item.Severity), SeverityTone(item.Severity)),
                        item.IsAcknowledged ? ManagerUi.Chip("Đã xử lý", ManagerUi.Tone.Ok) : ManagerUi.Chip("Chưa xử lý", ManagerUi.Tone.Danger),
                        unread ? (View)ManagerUi.Chip("Chưa đọc", ManagerUi.Tone.Info) : new ContentView()),
                    ManagerUi.Body(item.Message, 14),
                    ManagerUi.Caption($"{item.GardenName}{(string.IsNullOrWhiteSpace(item.DeviceCode) ? "" : $" · {item.DeviceCode}")} · {ManagerUi.LocalTime(item.TriggeredAt)}", 12)
                }
            };
            var card = ManagerUi.Card(stack, 12);
            if (unread)
            {
                var tap = new TapGestureRecognizer();
                tap.Tapped += async (_, _) =>
                {
                    try
                    {
                        await _api.MarkNotificationReadAsync(item.Id);
                        await ReloadListAsync();
                    }
                    catch (Exception exception) { await ManagerUi.ShowErrorAsync(exception); }
                };
                card.GestureRecognizers.Add(tap);
            }
            _list.Children.Add(card);
        }
    }

    private async Task RenderParcelAlertsAsync()
    {
        var parcels = _selectedGardenIndex >= 0
            ? _gardens[_selectedGardenIndex].Parcels
            : _gardens.SelectMany(garden => garden.Parcels).ToList();
        if (_selectedParcelId.HasValue)
            parcels = parcels.Where(parcel => parcel.Id == _selectedParcelId.Value).ToList();
        if (parcels.Count == 0)
        {
            _list.Children.Add(ManagerUi.Empty("Chưa có lô", "Tạo lô trong vườn để theo dõi cảnh báo."));
            return;
        }

        bool? acknowledged = _filter.SelectedIndex switch { 0 => false, 1 => true, _ => null };
        var pages = await Task.WhenAll(parcels.Select(async parcel =>
            (Parcel: parcel, Garden: _gardens.First(garden => garden.Parcels.Any(item => item.Id == parcel.Id)),
                Page: await _api.GetParcelAlertsAsync(parcel.Id, acknowledged, null, 1, 30))));
        var openCount = pages.Sum(item => item.Page.OpenCount);
        var acknowledgedCount = pages.Sum(item => item.Page.AcknowledgedCount);
        var allCount = pages.Sum(item => item.Page.AllCount);
        var alertCount = pages.Sum(item => item.Page.TotalCount);
        var alerts = pages.SelectMany(item => item.Page.Items.Select(alert =>
                (Alert: alert, ParcelId: item.Parcel.Id, GardenName: item.Garden.Name, ParcelName: item.Parcel.Name)))
            .OrderByDescending(item => item.Alert.TriggeredAt)
            .Take(30)
            .ToList();
        _list.Children.Add(ManagerUi.Caption($"Chưa xử lý {openCount} · Đã xử lý {acknowledgedCount} · Tổng {allCount} · Đang hiển thị {alerts.Count} trên {alertCount}", 12));
        if (alerts.Count == 0)
        {
            _list.Children.Add(ManagerUi.Empty("Không có cảnh báo", "Không có cảnh báo phù hợp bộ lọc."));
            return;
        }

        foreach (var (alert, parcelId, gardenName, parcelName) in alerts)
        {
            var chips = ManagerUi.ChipRow(
                ManagerUi.Chip(SeverityText(alert.Severity), SeverityTone(alert.Severity)),
                alert.IsAcknowledged ? ManagerUi.Chip("Đã xử lý", ManagerUi.Tone.Ok) : ManagerUi.Chip("Chưa xử lý", ManagerUi.Tone.Danger),
                alert.RecoveredAt.HasValue ? (View)ManagerUi.Chip("Đã hồi phục", ManagerUi.Tone.Info) : new ContentView());
            View header = alert.IsAcknowledged
                ? chips
                : ManagerUi.TitleRow(chips, ManagerUi.MoreButton("Cảnh báo", () =>
                [
                    new ManagerUi.MenuAction("Đánh dấu đã xử lý", async () =>
                    {
                        await _api.AcknowledgeParcelAlertAsync(parcelId, alert.Id);
                        await ReloadListAsync();
                    })
                ]));
            var stack = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    header,
                    ManagerUi.Body(alert.Message, 14),
                    ManagerUi.Caption($"{gardenName} · {parcelName} · {alert.AlertType}{(string.IsNullOrWhiteSpace(alert.DeviceId) ? "" : $" · {alert.DeviceId}")} · {ManagerUi.LocalTime(alert.TriggeredAt)}", 12)
                }
            };
            _list.Children.Add(ManagerUi.Card(stack, 12));
        }
    }

    private async Task SelectGardenAsync()
    {
        var choices = new List<string> { "Tất cả vườn đang quản lý" };
        choices.AddRange(_gardens.Select(garden => garden.Name));
        var choice = await ManagerUi.ChooseAsync("Chọn vườn", choices);
        if (choice is null) return;
        var index = choice == choices[0] ? -1 : _gardens.FindIndex(garden => garden.Name == choice);
        if (index == _selectedGardenIndex) return;
        _selectedGardenIndex = index;
        _selectedParcelId = null;
        UpdateFilterLabels();
        await ReloadListAsync();
    }

    private async Task SelectParcelAsync()
    {
        if (_selectedGardenIndex < 0) return;
        var garden = _gardens[_selectedGardenIndex];
        var choices = new List<string> { "Tất cả lô trong vườn" };
        choices.AddRange(garden.Parcels.Select(parcel => parcel.Name));
        var choice = await ManagerUi.ChooseAsync("Chọn lô", choices);
        if (choice is null) return;
        var selectedParcel = choice == choices[0] ? null : garden.Parcels.FirstOrDefault(parcel => parcel.Name == choice);
        if (selectedParcel?.Id == _selectedParcelId) return;
        _selectedParcelId = selectedParcel?.Id;
        UpdateFilterLabels();
        await ReloadListAsync();
    }

    private void UpdateFilterLabels()
    {
        var gardenSelected = _selectedGardenIndex >= 0;
        _gardenLabel.Text = gardenSelected ? _gardens[_selectedGardenIndex].Name : "Tất cả vườn đang quản lý";
        _parcelSelector.IsEnabled = gardenSelected;
        _parcelSelector.Opacity = gardenSelected ? 1 : 0.55;
        _parcelLabel.Text = !gardenSelected
            ? "Chọn vườn trước"
            : _selectedParcelId.HasValue
                ? _gardens[_selectedGardenIndex].Parcels.First(parcel => parcel.Id == _selectedParcelId.Value).Name
                : "Tất cả lô trong vườn";
    }

    public static string SeverityText(string severity) => severity switch
    {
        "Critical" => "Nguy cấp",
        "Warning" => "Cảnh báo",
        "Info" => "Thông tin",
        _ => severity
    };

    public static ManagerUi.Tone SeverityTone(string severity) => severity switch
    {
        "Critical" => ManagerUi.Tone.Danger,
        "Warning" => ManagerUi.Tone.Warn,
        "Info" => ManagerUi.Tone.Info,
        _ => ManagerUi.Tone.Gray
    };
}

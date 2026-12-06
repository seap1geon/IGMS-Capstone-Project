using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>Thông báo của các vườn đang quản lý và cảnh báo theo lô (xác nhận đã xử lý), giống WebAdmin.</summary>
public sealed class FarmAlertsPage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly SegmentedControl _tabs = new(["Thông báo", "Cảnh báo theo lô"]);
    private readonly SegmentedControl _filter = new(["Chưa xử lý", "Đã xử lý", "Tất cả"]);
    private readonly Border _parcelSelector;
    private readonly Label _parcelLabel = ManagerUi.Body("", 14);
    private readonly VerticalStackLayout _list = new() { Spacing = 10 };
    private readonly VerticalStackLayout _parcelFilters = new() { Spacing = 10 };
    private readonly List<(int Id, string Name)> _parcels = [];
    private int _selectedParcelIndex = -1;
    private bool _ready;

    public FarmAlertsPage(FarmManagerApi api) : base("Cảnh báo và thông báo", "Các vườn bạn đang quản lý")
    {
        _api = api;
        _parcelSelector = ManagerUi.SelectionField("Lô", _parcelLabel, SelectParcelAsync);
        _parcelFilters.Children.Add(ManagerUi.Card(_parcelSelector, 12));
        _parcelFilters.Children.Add(_filter);
        _tabs.SelectionChanged += async (_, _) => await ReloadListAsync();
        _filter.SelectionChanged += async (_, _) => await ReloadListAsync();
    }

    protected override async Task LoadAsync()
    {
        _ready = false;
        var scope = await _api.GetReportScopeAsync();
        var selectedId = _selectedParcelIndex >= 0 && _selectedParcelIndex < _parcels.Count
            ? _parcels[_selectedParcelIndex].Id
            : (int?)null;
        _parcels.Clear();
        foreach (var garden in scope.Gardens)
            foreach (var parcel in garden.Parcels)
                _parcels.Add((parcel.Id, $"{garden.Name} · {parcel.Name}"));
        var index = selectedId.HasValue ? _parcels.FindIndex(item => item.Id == selectedId.Value) : -1;
        _selectedParcelIndex = index >= 0 ? index : (_parcels.Count > 0 ? 0 : -1);
        _parcelLabel.Text = _selectedParcelIndex >= 0 ? _parcels[_selectedParcelIndex].Name : "Chưa có lô";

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
        if (_parcels.Count == 0)
        {
            _list.Children.Add(ManagerUi.Empty("Chưa có lô", "Tạo lô sâm trong vườn để theo dõi cảnh báo theo lô."));
            return;
        }
        if (_selectedParcelIndex < 0 || _selectedParcelIndex >= _parcels.Count) return;

        var parcelId = _parcels[_selectedParcelIndex].Id;
        bool? acknowledged = _filter.SelectedIndex switch { 0 => false, 1 => true, _ => null };
        var page = await _api.GetParcelAlertsAsync(parcelId, acknowledged, null, 1, 30);
        _list.Children.Add(ManagerUi.Caption($"Chưa xử lý {page.OpenCount} · Đã xử lý {page.AcknowledgedCount} · Tổng {page.AllCount}", 12));
        if (page.Items.Count == 0)
        {
            _list.Children.Add(ManagerUi.Empty("Không có cảnh báo", "Lô này không có cảnh báo phù hợp bộ lọc."));
            return;
        }

        foreach (var alert in page.Items)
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
                    ManagerUi.Caption($"{alert.AlertType}{(string.IsNullOrWhiteSpace(alert.DeviceId) ? "" : $" · {alert.DeviceId}")} · {ManagerUi.LocalTime(alert.TriggeredAt)}", 12)
                }
            };
            _list.Children.Add(ManagerUi.Card(stack, 12));
        }
    }

    private async Task SelectParcelAsync()
    {
        if (_parcels.Count == 0) return;
        var choice = await ManagerUi.ChooseAsync("Chọn lô", _parcels.Select(parcel => parcel.Name).ToList());
        if (choice is null) return;
        var index = _parcels.FindIndex(parcel => parcel.Name == choice);
        if (index < 0 || index == _selectedParcelIndex) return;
        _selectedParcelIndex = index;
        _parcelLabel.Text = _parcels[index].Name;
        await ReloadListAsync();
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

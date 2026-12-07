using System.Globalization;
using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminDevicesPage : WorkspaceTabView
{
    private readonly ManagementService _management;
    private readonly RefreshView _refresh;
    private readonly VerticalStackLayout _items = new() { Spacing = 12 };
    private readonly StyledSearchField _search = new() { Placeholder = "Tìm mã, loại thiết bị hoặc vườn" };
    private readonly OptionSelector _statusFilter = new() { Title = "Lọc trạng thái", BackgroundColor = Colors.White };
    private readonly Label _total = MetricValue();
    private readonly Label _pending = MetricValue();
    private readonly Label _disabled = MetricValue();
    private readonly Label _status = new() { FontSize = 12, TextColor = Color.FromArgb("#66756B") };
    private List<ManagedDevice> _devices = [];
    private List<GardenSummary> _gardens = [];
    private List<TelemetryReading> _latest = [];

    public AdminDevicesPage(ManagementService management)
    {
        _management = management;
        BackgroundColor = Color.FromArgb("#F6F9F6");
        _statusFilter.ItemsSource = new List<string> { "Tất cả trạng thái", "Chờ kết nối", "Đang hoạt động", "Ngừng sử dụng" };
        _statusFilter.SelectedIndex = 0;
        _search.TextChanged += (_, _) => RenderDevices();
        _statusFilter.SelectedIndexChanged += (_, _) => RenderDevices();

        var add = new Button
        {
            Text = "+ Đăng ký thiết bị",
            BackgroundColor = Color.FromArgb("#2E7D32"),
            TextColor = Colors.White,
            CornerRadius = 10,
            FontAttributes = FontAttributes.Bold
        };
        add.Clicked += async (_, _) => await OpenFormAsync();

        var header = new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                Eyebrow("QUẢN TRỊ HỆ THỐNG · THIẾT BỊ"),
                new Label { Text = "Quản lý thiết bị", FontSize = 23, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                new Label { Text = "Đăng ký và cấu hình thiết bị trên tất cả vườn.", FontSize = 12, TextColor = Color.FromArgb("#66756B") },
                _status
            }
        };

        var filters = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(new GridLength(1.7, GridUnitType.Star)), new ColumnDefinition(new GridLength(1, GridUnitType.Star)) },
            ColumnSpacing = 10,
            VerticalOptions = LayoutOptions.Center,
            Children = { _search, _statusFilter }
        };
        filters.SetColumn(_statusFilter, 1);

        _refresh = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(18, 16, 18, 26),
                    Spacing = 14,
                    Children = { header, add, Metrics(), filters, _items }
                }
            }
        };
        _refresh.Refreshing += async (_, _) => await LoadAsync();
        Content = _refresh;
    }

    public override Task OnTabSelectedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _refresh.IsRefreshing = true;
        _status.Text = "Đang tải danh sách thiết bị…";
        try
        {
            var devicesTask = _management.GetDevicesAsync();
            var gardensTask = _management.GetGardensAsync();
            var telemetryTask = _management.GetLatestTelemetryAsync();
            await Task.WhenAll(devicesTask, gardensTask, telemetryTask);
            _devices = await devicesTask;
            _gardens = await gardensTask;
            _latest = await telemetryTask;
            _total.Text = _devices.Count.ToString(CultureInfo.InvariantCulture);
            _pending.Text = _devices.Count(d => d.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase)).ToString(CultureInfo.InvariantCulture);
            _disabled.Text = _devices.Count(d => d.Status.Equals("Disabled", StringComparison.OrdinalIgnoreCase)).ToString(CultureInfo.InvariantCulture);
            _status.Text = $"Cập nhật lúc {DateTime.Now:HH:mm} · hiển thị thời điểm nhận dữ liệu cảm biến gần nhất";
            RenderDevices();
        }
        catch (Exception)
        {
            _status.Text = "Không tải được thiết bị. Kiểm tra kết nối rồi thử lại.";
            _items.Children.Clear();
            _items.Children.Add(EmptyState("Danh sách thiết bị hiện không khả dụng."));
        }
        finally
        {
            _refresh.IsRefreshing = false;
        }
    }

    private void RenderDevices()
    {
        _items.Children.Clear();
        var gardenNames = _gardens.ToDictionary(g => g.Id, g => g.Name);
        var query = _search.Text?.Trim();
        var status = _statusFilter.SelectedIndex switch { 1 => "Pending", 2 => "Active", 3 => "Disabled", _ => null };
        var visible = _devices.Where(d =>
        {
            var garden = gardenNames.GetValueOrDefault(d.GardenId, $"Vườn #{d.GardenId}");
            var matchesQuery = string.IsNullOrWhiteSpace(query) || $"{d.DeviceCode} {d.DeviceType} {garden}".Contains(query, StringComparison.OrdinalIgnoreCase);
            var matchesStatus = string.IsNullOrWhiteSpace(status) || d.Status.Equals(status, StringComparison.OrdinalIgnoreCase);
            return matchesQuery && matchesStatus;
        }).OrderBy(d => d.DeviceCode, StringComparer.OrdinalIgnoreCase).ToList();

        if (visible.Count == 0)
        {
            _items.Children.Add(EmptyState(_devices.Count == 0 ? "Chưa có thiết bị nào được đăng ký." : "Không tìm thấy thiết bị phù hợp."));
            return;
        }

        foreach (var device in visible)
            _items.Children.Add(CreateDeviceCard(device, gardenNames.GetValueOrDefault(device.GardenId, $"Vườn #{device.GardenId}")));
    }

    private View CreateDeviceCard(ManagedDevice device, string gardenName)
    {
        var reading = _latest.FirstOrDefault(t => string.Equals(t.DeviceId, device.DeviceCode, StringComparison.OrdinalIgnoreCase));
        var statusColor = device.Status.Equals("Disabled", StringComparison.OrdinalIgnoreCase)
            ? Color.FromArgb("#66756B")
            : device.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase)
                ? Color.FromArgb("#A04B00")
                : Color.FromArgb("#1B5E20");
        var edit = SmallButton("Chỉnh sửa", Color.FromArgb("#2E7D32"));
        edit.Clicked += async (_, _) => await OpenFormAsync(device);
        var remove = SmallButton("Xóa", Color.FromArgb("#B3261E"));
        remove.Clicked += async (_, _) => await DeleteAsync(device);
        var actions = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children = { edit, remove }
        };
        actions.SetColumn(remove, 1);

        var code = new Label { Text = device.DeviceCode, FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20"), FontFamily = "monospace", LineBreakMode = LineBreakMode.TailTruncation };
        var status = new Border
        {
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            BackgroundColor = Color.FromArgb("#F6F9F6"),
            Padding = new Thickness(8, 4),
            Content = new Label { Text = StatusLabel(device.Status), FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = statusColor }
        };
        var header = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { code, status }
        };
        Grid.SetColumn(status, 1);

        return new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = 14,
            Content = new VerticalStackLayout
            {
                Spacing = 7,
                Children =
                {
                    header,
                    new Label { Text = $"{device.DeviceType ?? "Thiết bị"} · {gardenName}", FontSize = 12, TextColor = Color.FromArgb("#556B58") },
                    new Label { Text = reading == null ? "Chưa nhận dữ liệu cảm biến" : $"Lần nhận dữ liệu gần nhất · {reading.Timestamp.ToLocalTime():dd/MM/yyyy HH:mm}", FontSize = 11, TextColor = Color.FromArgb("#66756B") },
                    actions
                }
            }
        };
    }

    private async Task OpenFormAsync(ManagedDevice? device = null)
    {
        try
        {
            if (_gardens.Count == 0) _gardens = await _management.GetGardensAsync();
            if (_gardens.Count == 0)
            {
                await WorkspaceDialogs.DisplayAlertAsync("Hãy tạo vườn trước", "Mỗi thiết bị phải thuộc một vườn đang hoạt động.", "Đóng");
                return;
            }
            await WorkspaceDialogs.PushPageAsync(new AdminDeviceFormPage(_management, _gardens, device, LoadAsync));
        }
        catch (Exception ex)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Không mở được biểu mẫu", ex.Message, "Đóng");
        }
    }

    private async Task DeleteAsync(ManagedDevice device)
    {
        if (!await WorkspaceDialogs.DisplayAlertAsync("Xóa thiết bị?", $"Xóa {device.DeviceCode}? Lịch sử cảm biến vẫn được giữ lại trong hệ thống.", "Xóa", "Hủy"))
            return;
        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync("Đang xóa thiết bị…", async () =>
            {
                await _management.DeleteDeviceAsync(device.Id);
                await LoadAsync();
            });
            await WorkspaceDialogs.DisplayAlertAsync("Đã xóa thiết bị", "Thiết bị đã được ẩn khỏi danh sách.", "Đóng");
        }
        catch (Exception ex)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Không thể xóa thiết bị", ex.Message, "Đóng");
        }
    }

    private View Metrics()
    {
        var total = MetricCard("THIẾT BỊ", _total, 0);
        var pending = MetricCard("CHỜ KẾT NỐI", _pending, 1);
        var disabled = MetricCard("ĐÃ NGỪNG", _disabled, 2);
        return new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children = { total, pending, disabled }
        };
    }

    private static Border MetricCard(string title, Label value, int column)
    {
        var card = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = 10,
            Content = new VerticalStackLayout { Spacing = 2, Children = { Eyebrow(title), value } }
        };
        Grid.SetColumn(card, column);
        return card;
    }

    private static Label MetricValue() => new() { Text = "—", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") };
    private static string StatusLabel(string status) => status switch
    {
        "Pending" => "Chờ kết nối",
        "Active" => "Đang hoạt động",
        "Disabled" => "Ngừng sử dụng",
        _ => status
    };
    private static Label Eyebrow(string text) => new() { Text = text, FontSize = 9, FontAttributes = FontAttributes.Bold, CharacterSpacing = .4, TextColor = Color.FromArgb("#66756B") };
    private static Border EmptyState(string text) => new() { Stroke = Color.FromArgb("#E0ECE0"), StrokeShape = new RoundRectangle { CornerRadius = 14 }, BackgroundColor = Colors.White, Padding = 18, Content = new Label { Text = text, TextColor = Color.FromArgb("#66756B"), HorizontalTextAlignment = TextAlignment.Center } };
    private static Button SmallButton(string text, Color color) => new() { Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = color, BackgroundColor = Color.FromArgb("#F6F9F6"), BorderColor = Color.FromArgb("#E0ECE0"), BorderWidth = 1, CornerRadius = 9, HeightRequest = 38 };
}

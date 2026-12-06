using System.Globalization;
using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminGardensPage : WorkspaceTabView
{
    private readonly ManagementService _management;
    private readonly RefreshView _refresh;
    private readonly VerticalStackLayout _items = new() { Spacing = 12 };
    private readonly StyledSearchField _search = new() { Placeholder = "Tìm tên vườn hoặc vị trí" };
    private readonly Label _count = new() { FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") };
    private readonly Label _area = new() { FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") };
    private readonly Label _status = new() { FontSize = 12, TextColor = Color.FromArgb("#66756B") };
    private List<GardenSummary> _gardens = [];

    public AdminGardensPage(ManagementService management)
    {
        _management = management;
        BackgroundColor = Color.FromArgb("#F6F9F6");

        var add = new Button
        {
            Text = "+ Tạo vườn mới",
            BackgroundColor = Color.FromArgb("#2E7D32"),
            TextColor = Colors.White,
            CornerRadius = 10,
            FontAttributes = FontAttributes.Bold
        };
        add.Clicked += async (_, _) => await OpenFormAsync();
        _search.TextChanged += (_, _) => RenderGardens();

        var content = new VerticalStackLayout
        {
            Padding = new Thickness(18, 16, 18, 26),
            Spacing = 14,
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        Eyebrow("QUẢN TRỊ HỆ THỐNG · VÙNG TRỒNG"),
                        new Label { Text = "Quản lý vườn sâm", FontSize = 23, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                        new Label { Text = "Xem, tạo, cập nhật hoặc xóa thông tin vùng trồng.", FontSize = 12, TextColor = Color.FromArgb("#66756B") },
                        _status
                    }
                },
                add,
                Metrics(),
                _search,
                _items
            }
        };

        _refresh = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView { Content = content }
        };
        _refresh.Refreshing += async (_, _) => await LoadAsync();
        Content = _refresh;
    }

    public override Task OnTabSelectedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _refresh.IsRefreshing = true;
        _status.Text = "Đang tải danh sách vườn…";
        try
        {
            _gardens = await _management.GetGardensAsync();
            _count.Text = _gardens.Count.ToString(CultureInfo.InvariantCulture);
            _area.Text = $"{_gardens.Sum(g => g.TotalParcelAreaSquareMeters) / 10_000d:N1} ha";
            _status.Text = $"Cập nhật lúc {DateTime.Now:HH:mm}";
            RenderGardens();
        }
        catch (Exception)
        {
            _status.Text = "Không tải được danh sách vườn. Kiểm tra kết nối rồi thử lại.";
            _items.Children.Clear();
            _items.Children.Add(EmptyState("Danh sách vườn hiện không khả dụng."));
        }
        finally
        {
            _refresh.IsRefreshing = false;
        }
    }

    private void RenderGardens()
    {
        _items.Children.Clear();
        var query = _search.Text?.Trim();
        var visible = string.IsNullOrWhiteSpace(query)
            ? _gardens
            : _gardens.Where(g => $"{g.Name} {g.Location}".Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        if (visible.Count == 0)
        {
            _items.Children.Add(EmptyState(_gardens.Count == 0 ? "Chưa có vùng trồng. Hãy tạo vườn để bắt đầu." : "Không tìm thấy vườn phù hợp."));
            return;
        }

        foreach (var garden in visible.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase))
            _items.Children.Add(CreateGardenCard(garden));
    }

    private View CreateGardenCard(GardenSummary garden)
    {
        var edit = SmallButton("Chỉnh sửa", Color.FromArgb("#2E7D32"));
        edit.Clicked += async (_, _) => await OpenFormAsync(garden);
        var remove = SmallButton("Xóa vườn", Color.FromArgb("#B3261E"));
        remove.Clicked += async (_, _) => await DeleteAsync(garden);

        var actions = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children = { edit, remove }
        };
        actions.SetColumn(remove, 1);

        var name = new Label { Text = garden.Name, FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20"), LineBreakMode = LineBreakMode.TailTruncation };
        var gardenId = new Label { Text = $"GD-{garden.Id:D2}", FontSize = 10, TextColor = Color.FromArgb("#66756B"), VerticalTextAlignment = TextAlignment.Center };
        var header = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { name, gardenId }
        };
        Grid.SetColumn(gardenId, 1);

        return new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = 14,
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    header,
                    new Label { Text = garden.Location ?? "Chưa cập nhật vị trí", FontSize = 12, TextColor = Color.FromArgb("#556B58") },
                    new Label { Text = $"Cao độ {garden.ElevationMeters?.ToString("N0", CultureInfo.InvariantCulture) ?? "—"} m · {garden.ParcelCount} lô · {garden.TotalParcelAreaSquareMeters:N0} m²", FontSize = 11, TextColor = Color.FromArgb("#66756B") },
                    actions
                }
            }
        };
    }

    private async Task OpenFormAsync(GardenSummary? garden = null)
    {
        await WorkspaceDialogs.PushPageAsync(new AdminGardenFormPage(_management, garden, LoadAsync));
    }

    private async Task DeleteAsync(GardenSummary garden)
    {
        var confirm = await WorkspaceDialogs.DisplayAlertAsync(
            "Xóa vườn?",
            $"Xóa {garden.Name} sẽ ẩn {garden.ParcelCount} lô và các thiết bị thuộc vườn này.",
            "Xóa vườn", "Hủy");
        if (!confirm) return;

        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync("Đang xóa vườn…", () => _management.DeleteGardenAsync(garden.Id));
            await WorkspaceDialogs.DisplayAlertAsync("Đã xóa vườn", "Vườn, lô và thiết bị trực thuộc đã được ẩn khỏi danh sách.", "Đóng");
            await WorkspaceDialogs.RunWithLoadingAsync("Đang tải danh sách vườn…", LoadAsync);
        }
        catch (Exception ex)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Không thể xóa vườn", ex.Message, "Đóng");
        }
    }

    private View Metrics()
    {
        var gardens = MetricCard("SỐ VƯỜN", _count);
        var area = MetricCard("DIỆN TÍCH LÔ", _area);
        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10,
            Children = { gardens, area }
        };
        grid.SetColumn(area, 1);
        return grid;
    }

    private static Border MetricCard(string title, Label value) => new()
    {
        Stroke = Color.FromArgb("#E0ECE0"),
        StrokeShape = new RoundRectangle { CornerRadius = 12 },
        BackgroundColor = Colors.White,
        Padding = 12,
        Content = new VerticalStackLayout
        {
            Spacing = 3,
            Children = { Eyebrow(title), value }
        }
    };

    private static Border EmptyState(string message) => new()
    {
        Stroke = Color.FromArgb("#E0ECE0"),
        StrokeShape = new RoundRectangle { CornerRadius = 14 },
        BackgroundColor = Colors.White,
        Padding = 20,
        Content = new Label { Text = message, TextColor = Color.FromArgb("#66756B"), HorizontalTextAlignment = TextAlignment.Center }
    };

    private static Button SmallButton(string text, Color color) => new()
    {
        Text = text,
        FontSize = 12,
        FontAttributes = FontAttributes.Bold,
        TextColor = color,
        BackgroundColor = Color.FromArgb("#F6F9F6"),
        BorderColor = Color.FromArgb("#E0ECE0"),
        BorderWidth = 1,
        CornerRadius = 9,
        HeightRequest = 38
    };

    private static Label Eyebrow(string text) => new()
    {
        Text = text,
        FontSize = 10,
        FontAttributes = FontAttributes.Bold,
        CharacterSpacing = .7,
        TextColor = Color.FromArgb("#2E7D32")
    };
}

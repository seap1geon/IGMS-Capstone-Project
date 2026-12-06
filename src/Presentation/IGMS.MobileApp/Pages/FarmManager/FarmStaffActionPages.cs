using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

/// <summary>Search and choose an existing farmer who is available to join this garden.</summary>
public sealed class FarmStaffCandidatesPage : ContentPage
{
    private readonly FarmManagerApi _api;
    private readonly int _gardenId;
    private readonly Func<Task> _onChanged;
    private readonly StyledSearchField _search = new() { Placeholder = "Tìm theo tên hoặc email" };
    private readonly VerticalStackLayout _results = new() { Spacing = 10 };
    private readonly Label _status = FarmStaffPageStyle.StatusLabel();
    private readonly Button _searchButton = FarmStaffPageStyle.PrimaryButton("Tìm nông hộ");
    private bool _busy;

    public FarmStaffCandidatesPage(FarmManagerApi api, int gardenId, string gardenName, Func<Task> onChanged)
    {
        _api = api;
        _gardenId = gardenId;
        _onChanged = onChanged;
        FarmStaffPageStyle.Initialize(this, "Nông hộ có sẵn", gardenName);
        _searchButton.Clicked += async (_, _) => await SearchAsync();
        var searchRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _search, _searchButton }
        };
        searchRow.SetColumn(_searchButton, 1);
        var body = new VerticalStackLayout
        {
            Padding = new Thickness(18, 16, 18, 28),
            Spacing = 12,
            Children =
            {
                new Label { Text = "Chọn nông hộ đang hoạt động và chưa thuộc vườn nào.", FontSize = 13, TextColor = FarmStaffPageStyle.Muted },
                searchRow,
                _status,
                _results
            }
        };
        Content = FarmStaffPageStyle.Content(this, body);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_results.Children.Count == 0) await SearchAsync();
    }

    private async Task SearchAsync()
    {
        if (_busy) return;
        _busy = true;
        _searchButton.IsEnabled = false;
        _status.Text = "Đang tìm nông hộ…";
        _results.Children.Clear();
        try
        {
            var candidates = await WorkspaceDialogs.RunWithLoadingAsync("Đang tìm nông hộ…", async () =>
                (await _api.GetFarmerCandidatesAsync(_gardenId, _search.Text?.Trim()))
                    .Where(candidate => candidate.Available)
                    .ToList());
            _status.Text = candidates.Count == 0 ? "" : $"Tìm thấy {candidates.Count} nông hộ.";
            if (candidates.Count == 0)
            {
                _results.Children.Add(FarmStaffPageStyle.Empty("Không có nông hộ phù hợp", "Bạn có thể mời nông hộ mới qua email."));
                return;
            }

            foreach (var candidate in candidates) _results.Children.Add(CandidateCard(candidate));
        }
        catch (Exception exception)
        {
            _status.Text = $"Không thể tìm nông hộ: {exception.Message}";
        }
        finally
        {
            _busy = false;
            _searchButton.IsEnabled = true;
        }
    }

    private View CandidateCard(StaffCandidateItem candidate)
    {
        var add = FarmStaffPageStyle.PrimaryButton("Thêm");
        add.Clicked += async (_, _) => await AddAsync(candidate, add);
        return FarmStaffPageStyle.Card(new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 3,
                    Children =
                    {
                        new Label { Text = candidate.FullName, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = FarmStaffPageStyle.Text },
                        new Label { Text = candidate.Email, FontSize = 12, TextColor = FarmStaffPageStyle.Muted }
                    }
                },
                add
            }
        }.AlsoSetColumn(add, 1));
    }

    private async Task AddAsync(StaffCandidateItem candidate, Button button)
    {
        if (_busy) return;
        _busy = true;
        button.IsEnabled = false;
        try
        {
            var result = await WorkspaceDialogs.RunWithLoadingAsync(
                "Đang thêm nông hộ…",
                () => _api.AddFarmerAsync(_gardenId, candidate.UserId));
            await Navigation.PopAsync();
            await WorkspaceDialogs.RunWithLoadingAsync("Đang tải danh sách nhân sự…", _onChanged);
            await WorkspaceDialogs.DisplayAlertAsync("Đã thêm nông hộ", result.Message ?? $"Đã thêm {candidate.FullName} vào vườn.", "Đóng");
        }
        catch (Exception exception)
        {
            _status.Text = $"Không thể thêm nông hộ: {exception.Message}";
            button.IsEnabled = true;
        }
        finally { _busy = false; }
    }
}

/// <summary>Dedicated invitation form for a new farmer account.</summary>
public sealed class FarmStaffInvitePage : ContentPage
{
    private readonly FarmManagerApi _api;
    private readonly int _gardenId;
    private readonly Func<Task> _onChanged;
    private readonly Entry _name = new() { Placeholder = "Họ và tên", FontSize = 14, BackgroundColor = Colors.White };
    private readonly Entry _email = new() { Placeholder = "Email nhận lời mời", FontSize = 14, Keyboard = Keyboard.Email, BackgroundColor = Colors.White };
    private readonly Label _status = FarmStaffPageStyle.StatusLabel();
    private readonly Button _send = FarmStaffPageStyle.PrimaryButton("Gửi lời mời");
    private bool _busy;

    public FarmStaffInvitePage(FarmManagerApi api, int gardenId, string gardenName, Func<Task> onChanged)
    {
        _api = api;
        _gardenId = gardenId;
        _onChanged = onChanged;
        FarmStaffPageStyle.Initialize(this, "Mời nông hộ", gardenName);
        _send.Clicked += async (_, _) => await SendAsync();
        var form = FarmStaffPageStyle.Card(new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                new Label { Text = "Nhập thông tin nông hộ. Họ sẽ nhận email để kích hoạt tài khoản.", FontSize = 13, TextColor = FarmStaffPageStyle.Muted },
                FarmStaffPageStyle.Field("HỌ VÀ TÊN", _name),
                FarmStaffPageStyle.Field("EMAIL", _email),
                _status,
                _send
            }
        });
        Content = FarmStaffPageStyle.Content(this, new VerticalStackLayout
        {
            Padding = new Thickness(18, 16, 18, 28),
            Children = { form }
        });
    }

    private async Task SendAsync()
    {
        if (_busy) return;
        var name = _name.Text?.Trim();
        var email = _email.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email))
        {
            SetStatus("Nhập họ tên và email để tiếp tục.", Color.FromArgb("#A04B00"));
            return;
        }

        _busy = true;
        _send.IsEnabled = false;
        _send.Text = "Đang gửi…";
        try
        {
            var result = await WorkspaceDialogs.RunWithLoadingAsync(
                "Đang gửi lời mời…",
                () => _api.InviteFarmerAsync(_gardenId, name, email));
            await Navigation.PopAsync();
            await WorkspaceDialogs.RunWithLoadingAsync("Đang tải danh sách nhân sự…", _onChanged);
            await WorkspaceDialogs.DisplayAlertAsync("Kết quả lời mời", result.Message ?? $"Đã gửi lời mời tới {email}.", "Đóng");
        }
        catch (Exception exception)
        {
            SetStatus($"Không thể gửi lời mời: {exception.Message}", Color.FromArgb("#B3261E"));
        }
        finally
        {
            _busy = false;
            _send.IsEnabled = true;
            _send.Text = "Gửi lời mời";
        }
    }

    private void SetStatus(string message, Color color)
    {
        _status.Text = message;
        _status.TextColor = color;
        _status.IsVisible = true;
    }
}

/// <summary>Choose a farmer for a parcel or remove its current assignment.</summary>
public sealed class FarmParcelAssignmentPage : ContentPage
{
    private readonly FarmManagerApi _api;
    private readonly int _gardenId;
    private readonly ParcelWithAssignment _parcel;
    private readonly ParcelAssignmentItem? _current;
    private readonly List<EligibleFarmerItem> _eligible;
    private readonly Func<Task> _onChanged;
    private readonly Label _status = FarmStaffPageStyle.StatusLabel();
    private bool _busy;

    public FarmParcelAssignmentPage(FarmManagerApi api, int gardenId, string gardenName, ParcelWithAssignment parcel,
        ParcelAssignmentItem? current, List<EligibleFarmerItem> eligible, Func<Task> onChanged)
    {
        _api = api;
        _gardenId = gardenId;
        _parcel = parcel;
        _current = current;
        _eligible = eligible.Where(farmer => farmer.GardenId == gardenId).OrderBy(farmer => farmer.Name).ToList();
        _onChanged = onChanged;
        FarmStaffPageStyle.Initialize(this, $"Phân công lô {parcel.Name}", gardenName);

        var body = new VerticalStackLayout { Padding = new Thickness(18, 16, 18, 28), Spacing = 12 };
        if (current is not null)
        {
            body.Children.Add(FarmStaffPageStyle.Card(new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Label { Text = "NÔNG HỘ ĐANG ĐƯỢC GIAO", FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = FarmStaffPageStyle.Muted },
                    new Label { Text = current.FarmerName, FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = FarmStaffPageStyle.Text },
                    new Label { Text = $"Từ {ManagerUi.LocalTime(current.StartedAt, "dd/MM/yyyy")}", FontSize = 12, TextColor = FarmStaffPageStyle.Muted }
                }
            }));
            var remove = FarmStaffPageStyle.DangerButton("Bỏ phân công nông hộ");
            remove.Clicked += async (_, _) => await RemoveAsync(remove);
            body.Children.Add(remove);
        }

        body.Children.Add(new Label
        {
            Text = current is null ? "Chọn nông hộ của vườn này để giao cho lô." : "Chọn nông hộ khác để đổi người phụ trách.",
            FontSize = 13,
            TextColor = FarmStaffPageStyle.Muted
        });
        body.Children.Add(ManagerUi.SectionLabel("NÔNG HỘ CỦA VƯỜN"));
        body.Children.Add(_status);
        if (_eligible.Count == 0)
            body.Children.Add(FarmStaffPageStyle.Empty("Chưa có nông hộ khả dụng", "Thêm hoặc mời nông hộ vào vườn trước khi giao lô."));
        else
            foreach (var farmer in _eligible) body.Children.Add(FarmerCard(farmer));
        Content = FarmStaffPageStyle.Content(this, body);
    }

    private View FarmerCard(EligibleFarmerItem farmer)
    {
        var alreadyAssigned = _current?.FarmerId == farmer.Id;
        var assign = FarmStaffPageStyle.PrimaryButton(alreadyAssigned ? "Đang phụ trách" : "Giao lô");
        assign.IsEnabled = !alreadyAssigned;
        if (alreadyAssigned) { assign.BackgroundColor = Color.FromArgb("#E8F5E9"); assign.TextColor = FarmStaffPageStyle.Primary; }
        assign.Clicked += async (_, _) => await AssignAsync(farmer, assign);
        return FarmStaffPageStyle.Card(new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
            Children = { new Label { Text = farmer.Name, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = FarmStaffPageStyle.Text, VerticalOptions = LayoutOptions.Center }, assign }
        }.AlsoSetColumn(assign, 1));
    }

    private async Task AssignAsync(EligibleFarmerItem farmer, Button button)
    {
        if (_busy) return;
        _busy = true;
        button.IsEnabled = false;
        _status.Text = "Đang lưu phân công…";
        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync(
                "Đang lưu phân công…",
                () => _api.SetParcelFarmerAsync(_parcel.Id, farmer.Id, _current?.Id));
            await Navigation.PopAsync();
            await WorkspaceDialogs.RunWithLoadingAsync("Đang tải phân công…", _onChanged);
            await WorkspaceDialogs.DisplayAlertAsync("Đã lưu", $"Đã giao lô {_parcel.Name} cho {farmer.Name}.", "Đóng");
        }
        catch (Exception exception)
        {
            _status.Text = $"Không thể lưu phân công: {exception.Message}";
            button.IsEnabled = true;
        }
        finally { _busy = false; }
    }

    private async Task RemoveAsync(Button button)
    {
        if (_busy || _current is null) return;
        if (!await DisplayAlert("Bỏ phân công", $"Bỏ giao lô {_parcel.Name} cho {_current.FarmerName}?", "Bỏ giao", "Hủy")) return;
        _busy = true;
        button.IsEnabled = false;
        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync(
                "Đang bỏ phân công…",
                () => _api.SetParcelFarmerAsync(_parcel.Id, null, _current.Id));
            await Navigation.PopAsync();
            await WorkspaceDialogs.RunWithLoadingAsync("Đang tải phân công…", _onChanged);
            await WorkspaceDialogs.DisplayAlertAsync("Đã bỏ phân công", $"Lô {_parcel.Name} hiện chưa được giao.", "Đóng");
        }
        catch (Exception exception)
        {
            _status.Text = $"Không thể bỏ phân công: {exception.Message}";
            button.IsEnabled = true;
        }
        finally { _busy = false; }
    }
}

internal static class FarmStaffPageStyle
{
    public static readonly Color Primary = Color.FromArgb("#2E7D32");
    public static readonly Color PrimaryDark = Color.FromArgb("#1B5E20");
    public static readonly Color Text = Color.FromArgb("#24352A");
    public static readonly Color Muted = Color.FromArgb("#66756B");
    private static readonly Color Line = Color.FromArgb("#E0ECE0");

    public static void Initialize(ContentPage page, string title, string gardenName)
    {
        page.Title = title;
        page.BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(page, false);
        var back = new Button { Text = "‹  Quay lại", FontSize = 12, TextColor = Colors.White, BackgroundColor = Primary, CornerRadius = 9, Padding = new Thickness(12, 7), HorizontalOptions = LayoutOptions.Start };
        back.Clicked += async (_, _) => await page.Navigation.PopAsync();
        var header = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = PrimaryDark,
            Padding = new Thickness(16, 12),
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    back,
                    new Label { Text = title, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = gardenName, FontSize = 13, TextColor = Color.FromArgb("#C8E6C9") }
                }
            }
        };
        var root = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children = { header, new ContentView() }
        };
        root.SetRow(root.Children[1], 1);
        page.Content = root;
    }

    public static View Content(ContentPage page, View body)
    {
        var root = (Grid)page.Content!;
        var scroll = new ScrollView { Content = body };
        root.Children.RemoveAt(1);
        root.Add(scroll, 0, 1);
        return root;
    }

    public static Border Card(View content) => new()
    {
        Stroke = Line,
        StrokeShape = new RoundRectangle { CornerRadius = 12 },
        BackgroundColor = Colors.White,
        Padding = 13,
        Content = content
    };

    public static Border Field(string label, Entry entry) => new()
    {
        Stroke = Line,
        StrokeShape = new RoundRectangle { CornerRadius = 10 },
        BackgroundColor = Colors.White,
        Padding = new Thickness(11, 7),
        Content = new VerticalStackLayout { Spacing = 2, Children = { new Label { Text = label, FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = Muted }, entry } }
    };

    public static Label StatusLabel() => new() { FontSize = 12, TextColor = Muted, IsVisible = true };
    public static Button PrimaryButton(string text) => new() { Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, BackgroundColor = Primary, CornerRadius = 9, Padding = new Thickness(12, 6), VerticalOptions = LayoutOptions.Center };
    public static Button DangerButton(string text) => new() { Text = text, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#B3261E"), BackgroundColor = Color.FromArgb("#FDECEA"), CornerRadius = 10 };

    public static Border Empty(string title, string message) => Card(new VerticalStackLayout
    {
        Spacing = 5,
        Children = { new Label { Text = title, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Text, HorizontalTextAlignment = TextAlignment.Center }, new Label { Text = message, FontSize = 12, TextColor = Muted, HorizontalTextAlignment = TextAlignment.Center } }
    });
}

internal static class FarmStaffGridExtensions
{
    public static Grid AlsoSetColumn(this Grid grid, View view, int column)
    {
        grid.SetColumn(view, column);
        return grid;
    }
}

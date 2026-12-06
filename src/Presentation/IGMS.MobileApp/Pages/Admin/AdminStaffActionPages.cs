using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminAssignManagerPage : AdminStaffCandidatePage
{
    public AdminAssignManagerPage(ManagementService management, int gardenId, string gardenName, Func<Task> onAssigned)
        : base(management, gardenId, gardenName, manager: true, onAssigned) { }
}

public sealed class AdminAddFarmerPage : AdminStaffCandidatePage
{
    public AdminAddFarmerPage(ManagementService management, int gardenId, string gardenName, Func<Task> onAssigned)
        : base(management, gardenId, gardenName, manager: false, onAssigned) { }
}

public abstract class AdminStaffCandidatePage : ContentPage
{
    private const int PageSize = 10;
    private static readonly Color Primary = Color.FromArgb("#2E7D32");
    private static readonly Color PrimaryDark = Color.FromArgb("#1B5E20");
    private static readonly Color Text = Color.FromArgb("#24352A");
    private static readonly Color Muted = Color.FromArgb("#66756B");
    private static readonly Color Line = Color.FromArgb("#E0ECE0");

    private readonly ManagementService _management;
    private readonly int _gardenId;
    private readonly string _gardenName;
    private readonly bool _manager;
    private readonly Func<Task> _onAssigned;
    private readonly StyledSearchField _search = new() { Placeholder = "Tìm theo tên hoặc email" };
    private readonly Button _searchButton = new() { Text = "Tìm", BackgroundColor = Color.FromArgb("#E8F5E9"), TextColor = Color.FromArgb("#1B5E20"), CornerRadius = 10, FontAttributes = FontAttributes.Bold };
    private readonly VerticalStackLayout _results = new() { Spacing = 10 };
    private readonly Label _status = new() { FontSize = 12, TextColor = Color.FromArgb("#66756B") };
    private readonly Button _previousPage = new() { Text = "‹ Trước", FontSize = 12, TextColor = Primary, BackgroundColor = Color.FromArgb("#E8F5E9"), CornerRadius = 9, Padding = new Thickness(12, 6), HorizontalOptions = LayoutOptions.Start };
    private readonly Button _nextPage = new() { Text = "Tiếp ›", FontSize = 12, TextColor = Primary, BackgroundColor = Color.FromArgb("#E8F5E9"), CornerRadius = 9, Padding = new Thickness(12, 6), HorizontalOptions = LayoutOptions.End };
    private readonly Label _pageLabel = new() { FontSize = 12, TextColor = Muted, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
    private readonly Grid _pagination = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, IsVisible = false };
    private List<StaffCandidate> _candidates = [];
    private int _page = 1;
    private bool _loading;
    private bool _hasLoadedCandidates;

    protected AdminStaffCandidatePage(ManagementService management, int gardenId, string gardenName, bool manager, Func<Task> onAssigned)
    {
        _management = management;
        _gardenId = gardenId;
        _gardenName = gardenName;
        _manager = manager;
        _onAssigned = onAssigned;
        Title = manager ? "Giao quản lý" : "Thêm nông hộ có sẵn";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        var back = new Button { Text = "‹  Quay lại", FontSize = 12, TextColor = Colors.White, BackgroundColor = Primary, CornerRadius = 9, Padding = new Thickness(12, 7), HorizontalOptions = LayoutOptions.Start };
        back.Clicked += async (_, _) => await Navigation.PopAsync();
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
                    new Label { Text = Title, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = gardenName, FontSize = 13, TextColor = Color.FromArgb("#C8E6C9") }
                }
            }
        };

        var searchRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _search, _searchButton }
        };
        searchRow.SetColumn(_searchButton, 1);
        _searchButton.Clicked += async (_, _) => await SearchCandidatesAsync();
        _search.TextChanged += (_, _) => { _status.Text = "Nhập tên hoặc email rồi nhấn Tìm."; };
        _previousPage.Clicked += (_, _) => ChangePage(-1);
        _nextPage.Clicked += (_, _) => ChangePage(1);
        _pagination.Children.Add(_previousPage);
        _pagination.Children.Add(_pageLabel);
        _pagination.Children.Add(_nextPage);
        Grid.SetColumn(_pageLabel, 1);
        Grid.SetColumn(_nextPage, 2);

        var instructions = new Label
        {
            Text = manager
                ? "Tìm tài khoản FarmManager để giao quản lý vườn này."
                : "Tìm nông hộ hiện có chưa thuộc vườn nào để thêm vào vườn này.",
            FontSize = 13,
            TextColor = Muted
        };
        var body = new VerticalStackLayout
        {
            Padding = new Thickness(18, 16, 18, 28),
            Spacing = 12,
            Children = { instructions, searchRow, _status, _results, _pagination }
        };

        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children = { header, new ScrollView { Content = body } }
        };
        ((Grid)Content).SetRow(((Grid)Content).Children[1], 1);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_hasLoadedCandidates) return;
        _hasLoadedCandidates = true;
        await SearchCandidatesAsync();
    }

    private async Task SearchCandidatesAsync()
    {
        if (_loading) return;
        _loading = true;
        _searchButton.IsEnabled = false;
        _status.Text = "Đang tìm tài khoản…";
        _results.Children.Clear();
        try
        {
            var query = _search.Text?.Trim();
            var candidates = await WorkspaceDialogs.RunWithLoadingAsync("Đang tìm tài khoản…", async () =>
                _manager
                    ? await _management.GetManagerCandidatesAsync(_gardenId, query)
                    : (await _management.GetFarmerCandidatesAsync(_gardenId, query)).Where(candidate => candidate.Available).ToList());
            _candidates = candidates;
            _page = 1;
            RenderCandidates();
        }
        catch (Exception exception)
        {
            _status.Text = $"Không thể tìm tài khoản: {exception.Message}";
        }
        finally
        {
            _loading = false;
            _searchButton.IsEnabled = true;
        }
    }

    private void ChangePage(int offset)
    {
        var pageCount = (int)Math.Ceiling(_candidates.Count / (double)PageSize);
        var nextPage = _page + offset;
        if (nextPage < 1 || nextPage > pageCount) return;
        _page = nextPage;
        RenderCandidates();
    }

    private void RenderCandidates()
    {
        _results.Children.Clear();
        if (_candidates.Count == 0)
        {
            _status.Text = string.Empty;
            _pagination.IsVisible = false;
            _results.Children.Add(new Border
            {
                Stroke = Line,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                BackgroundColor = Colors.White,
                Padding = 18,
                Content = new Label
                {
                    Text = "Không có người phù hợp.",
                    FontSize = 14,
                    TextColor = Muted,
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });
            return;
        }

        var pageCount = (int)Math.Ceiling(_candidates.Count / (double)PageSize);
        _page = Math.Clamp(_page, 1, pageCount);
        _status.Text = $"Tìm thấy {_candidates.Count} tài khoản.";
        foreach (var candidate in _candidates.Skip((_page - 1) * PageSize).Take(PageSize))
            _results.Children.Add(CandidateCard(candidate));

        _pageLabel.Text = $"Trang {_page}/{pageCount}";
        _previousPage.IsEnabled = _page > 1;
        _nextPage.IsEnabled = _page < pageCount;
        _pagination.IsVisible = pageCount > 1;
    }

    private View CandidateCard(StaffCandidate candidate)
    {
        var info = new VerticalStackLayout
        {
            Spacing = 3,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = candidate.FullName, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Text, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = candidate.Email, FontSize = 12, TextColor = Muted, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation }
            }
        };
        if (!string.IsNullOrWhiteSpace(candidate.CurrentGardenName))
            info.Children.Add(new Label { Text = $"Hiện thuộc: {candidate.CurrentGardenName}", FontSize = 11, TextColor = Muted, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });

        var assign = new Button
        {
            Text = _manager ? "Giao" : "Thêm",
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            BackgroundColor = Primary,
            CornerRadius = 9,
            Padding = new Thickness(12, 6),
            VerticalOptions = LayoutOptions.Center
        };
        assign.Clicked += async (_, _) => await AssignAsync(candidate, assign);
        var row = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
            Children = { info, assign }
        };
        row.SetColumn(assign, 1);
        return new Border
        {
            Stroke = Line,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = 13,
            Content = row
        };
    }

    private async Task AssignAsync(StaffCandidate candidate, Button button)
    {
        if (_loading) return;
        _loading = true;
        button.IsEnabled = false;
        _status.Text = _manager ? "Đang giao quyền quản lý…" : "Đang thêm nông hộ…";
        try
        {
            var result = await WorkspaceDialogs.RunWithLoadingAsync("Đang cập nhật nhân sự…", () =>
                _manager
                    ? _management.AddManagerToGardenAsync(_gardenId, candidate.UserId)
                    : _management.AddFarmerToGardenAsync(_gardenId, candidate.UserId));
            await Navigation.PopAsync();
            await _onAssigned();
            await WorkspaceDialogs.DisplayAlertAsync(_manager ? "Đã giao quản lý" : "Đã thêm nông hộ", result.Message, "Đóng");
        }
        catch (Exception exception)
        {
            _status.Text = $"Không thể cập nhật nhân sự: {exception.Message}";
            button.IsEnabled = true;
        }
        finally
        {
            _loading = false;
        }
    }
}

public sealed class AdminInviteFarmerPage : ContentPage
{
    private static readonly Color Primary = Color.FromArgb("#2E7D32");
    private static readonly Color PrimaryDark = Color.FromArgb("#1B5E20");
    private static readonly Color Muted = Color.FromArgb("#66756B");
    private readonly ManagementService _management;
    private readonly int _gardenId;
    private readonly Func<Task> _onInvited;
    private readonly Entry _name = new() { Placeholder = "Họ và tên", FontSize = 14, BackgroundColor = Colors.White };
    private readonly Entry _email = new() { Placeholder = "Email nhận lời mời", FontSize = 14, Keyboard = Keyboard.Email, BackgroundColor = Colors.White };
    private readonly Label _status = new() { FontSize = 12, TextColor = Muted, IsVisible = false };
    private readonly Button _send = new() { Text = "Gửi lời mời", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, BackgroundColor = Primary, CornerRadius = 10 };
    private bool _saving;

    public AdminInviteFarmerPage(ManagementService management, int gardenId, string gardenName, Func<Task> onInvited)
    {
        _management = management;
        _gardenId = gardenId;
        _onInvited = onInvited;
        Title = "Mời nông hộ";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        var back = new Button { Text = "‹  Quay lại", FontSize = 12, TextColor = Colors.White, BackgroundColor = Primary, CornerRadius = 9, Padding = new Thickness(12, 7), HorizontalOptions = LayoutOptions.Start };
        back.Clicked += async (_, _) => await Navigation.PopAsync();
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
                    new Label { Text = "Mời nông hộ", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = gardenName, FontSize = 13, TextColor = Color.FromArgb("#C8E6C9") }
                }
            }
        };
        var form = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = 16,
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    new Label { Text = "Nhập thông tin nông hộ. Họ sẽ nhận email để kích hoạt tài khoản.", FontSize = 13, TextColor = Muted },
                    Field("HỌ VÀ TÊN", _name),
                    Field("EMAIL", _email),
                    _status,
                    _send
                }
            }
        };
        _send.Clicked += async (_, _) => await SendInvitationAsync();
        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children = { header, new ScrollView { Content = new VerticalStackLayout { Padding = new Thickness(18, 16, 18, 28), Children = { form } } } }
        };
        ((Grid)Content).SetRow(((Grid)Content).Children[1], 1);
    }

    private static Border Field(string label, Entry entry) => new()
    {
        Stroke = Color.FromArgb("#E0ECE0"),
        StrokeShape = new RoundRectangle { CornerRadius = 10 },
        BackgroundColor = Colors.White,
        Padding = new Thickness(11, 7),
        Content = new VerticalStackLayout
        {
            Spacing = 2,
            Children = { new Label { Text = label, FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = Muted }, entry }
        }
    };

    private async Task SendInvitationAsync()
    {
        if (_saving) return;
        var name = _name.Text?.Trim();
        var email = _email.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email))
        {
            SetStatus("Nhập họ tên và email để tiếp tục.", Color.FromArgb("#A04B00"));
            return;
        }

        _saving = true;
        _send.IsEnabled = false;
        _send.Text = "Đang gửi…";
        SetStatus("Đang gửi lời mời…", Muted);
        try
        {
            var result = await WorkspaceDialogs.RunWithLoadingAsync(
                "Đang gửi lời mời…",
                () => _management.InviteFarmerToGardenAsync(_gardenId, new InviteFarmerRequest { FullName = name, Email = email }));
            await Navigation.PopAsync();
            await _onInvited();
            await WorkspaceDialogs.DisplayAlertAsync("Kết quả lời mời", result.Message, "Đóng");
        }
        catch (Exception exception)
        {
            SetStatus($"Không thể gửi lời mời: {exception.Message}", Color.FromArgb("#B3261E"));
        }
        finally
        {
            _saving = false;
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

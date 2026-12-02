using System.Globalization;
using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminStaffPage : WorkspaceTabView
{
    private readonly ManagementService _management;
    private readonly RefreshView _refresh;
    private readonly Picker _gardenPicker = new() { Title = "Chọn vườn", BackgroundColor = Colors.White };
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };
    private readonly Label _status = new() { FontSize = 12, TextColor = Color.FromArgb("#66756B") };
    private List<GardenStaffSummary> _gardens = [];
    private GardenStaffDetail? _selected;
    private bool _settingGardenPicker;

    public AdminStaffPage(ManagementService management)
    {
        _management = management;
        BackgroundColor = Color.FromArgb("#F6F9F6");
        _gardenPicker.SelectedIndexChanged += async (_, _) =>
        {
            if (!_settingGardenPicker) await LoadSelectedGardenAsync();
        };

        var header = new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                Eyebrow("QUẢN TRỊ HỆ THỐNG · NHÂN SỰ VƯỜN"),
                new Label { Text = "Nhân sự vườn", FontSize = 23, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                new Label { Text = "Phân công FarmManager, thêm hoặc mời Farmer cho từng vườn.", FontSize = 12, TextColor = Color.FromArgb("#66756B") },
                _status
            }
        };

        _refresh = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(18, 16, 18, 26),
                    Spacing = 14,
                    Children =
                    {
                        header,
                        new Border
                        {
                            Stroke = Color.FromArgb("#E0ECE0"),
                            StrokeShape = new RoundRectangle { CornerRadius = 12 },
                            BackgroundColor = Colors.White,
                            Padding = new Thickness(12, 4),
                            Content = _gardenPicker
                        },
                        _body
                    }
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
        _status.Text = "Đang tải nhân sự vườn…";
        try
        {
            _gardens = await _management.GetGardenStaffOverviewAsync();
            _settingGardenPicker = true;
            _gardenPicker.ItemsSource = _gardens;
            _gardenPicker.ItemDisplayBinding = new Binding(nameof(GardenStaffSummary.GardenName));
            var currentIndex = _selected == null ? -1 : _gardens.FindIndex(g => g.GardenId == _selected.GardenId);
            _gardenPicker.SelectedIndex = currentIndex >= 0 ? currentIndex : _gardens.Count > 0 ? 0 : -1;
            _settingGardenPicker = false;

            if (_gardens.Count == 0)
            {
                _selected = null;
                _status.Text = "Hãy tạo vườn trước khi phân công nhân sự.";
                RenderEmpty("Chưa có vườn nào đang hoạt động.");
                return;
            }

            await LoadSelectedGardenAsync();
            _status.Text = $"Cập nhật lúc {DateTime.Now:HH:mm}";
        }
        catch (Exception)
        {
            _settingGardenPicker = false;
            _status.Text = "Không tải được nhân sự vườn. Kiểm tra kết nối rồi thử lại.";
            RenderEmpty("Thông tin nhân sự vườn hiện không khả dụng.");
        }
        finally
        {
            _refresh.IsRefreshing = false;
        }
    }

    private async Task LoadSelectedGardenAsync()
    {
        if (_gardenPicker.SelectedItem is not GardenStaffSummary summary)
        {
            _selected = null;
            RenderEmpty("Chọn một vườn để xem nhân sự.");
            return;
        }

        try
        {
            _selected = await _management.GetGardenStaffAsync(summary.GardenId);
            RenderSelectedGarden();
        }
        catch (Exception ex)
        {
            _selected = null;
            RenderEmpty(ex.Message);
        }
    }

    private void RenderSelectedGarden()
    {
        _body.Children.Clear();
        if (_selected == null) return;
        var garden = _selected;
        var assignedParcels = garden.Farmers.Sum(f => f.Parcels.Count);
        _body.Children.Add(new Border
        {
            Stroke = Color.FromArgb("#1B5E20"),
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Color.FromArgb("#E8F5E9"),
            Padding = 14,
            Content = new VerticalStackLayout
            {
                Spacing = 5,
                Children =
                {
                    new Label { Text = garden.GardenName, FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                    new Label { Text = garden.Location ?? "Chưa cập nhật vị trí", FontSize = 12, TextColor = Color.FromArgb("#556B58") },
                    new Label { Text = $"{garden.Managers.Count} quản lý · {garden.Farmers.Count} nông hộ · {assignedParcels} phân công lô", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32") }
                }
            }
        });

        var managerActions = new Button { Text = "+ Giao quản lý", FontSize = 12, BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White, CornerRadius = 9 };
        managerActions.Clicked += async (_, _) => await AddManagerAsync();
        _body.Children.Add(SectionHeader("QUẢN LÝ VƯỜN", garden.Managers.Count));
        if (garden.CanManageManagers) _body.Children.Add(managerActions);
        if (garden.Managers.Count == 0)
            _body.Children.Add(EmptyInline("Vườn chưa có FarmManager."));
        else
            foreach (var manager in garden.Managers) _body.Children.Add(ManagerCard(manager, garden));

        var farmerActions = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8
        };
        var addFarmer = new Button { Text = "+ Thêm có sẵn", FontSize = 11, BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White, CornerRadius = 9 };
        addFarmer.Clicked += async (_, _) => await AddFarmerAsync();
        var inviteFarmer = new Button { Text = "Mời nông hộ", FontSize = 11, BackgroundColor = Colors.White, TextColor = Color.FromArgb("#2E7D32"), BorderColor = Color.FromArgb("#2E7D32"), BorderWidth = 1, CornerRadius = 9 };
        inviteFarmer.Clicked += async (_, _) => await InviteFarmerAsync();
        farmerActions.Children.Add(addFarmer);
        farmerActions.Children.Add(inviteFarmer);
        farmerActions.SetColumn(inviteFarmer, 1);

        _body.Children.Add(SectionHeader("NÔNG HỘ THUỘC VƯỜN", garden.Farmers.Count));
        _body.Children.Add(farmerActions);
        if (garden.Farmers.Count == 0)
            _body.Children.Add(EmptyInline("Vườn chưa có nông hộ."));
        else
            foreach (var farmer in garden.Farmers) _body.Children.Add(FarmerCard(farmer, garden));
    }

    private View ManagerCard(GardenManagerInfo manager, GardenStaffDetail garden)
    {
        var remove = TextButton("Thu hồi", Color.FromArgb("#B3261E"));
        remove.Clicked += async (_, _) => await RemoveManagerAsync(manager, garden);
        return PersonCard(manager.FullName, manager.Email,
            $"{(manager.Source == "Created" ? "Tự tạo vườn" : "Quản trị viên phân công")} · từ {manager.StartedAt.ToLocalTime():dd/MM/yyyy}", remove);
    }

    private View FarmerCard(GardenFarmerInfo farmer, GardenStaffDetail garden)
    {
        var remove = TextButton("Bỏ khỏi vườn", Color.FromArgb("#B3261E"));
        remove.Clicked += async (_, _) => await RemoveFarmerAsync(farmer, garden);
        var parcelNames = farmer.Parcels.Count == 0 ? "Chưa được giao lô" : $"Lô: {string.Join(", ", farmer.Parcels.Select(p => p.Name))}";
        var activation = farmer.PendingActivation ? " · chờ kích hoạt" : string.Empty;
        return PersonCard(farmer.FullName, farmer.Email, parcelNames + activation, remove);
    }

    private async Task AddFarmerAsync()
    {
        if (_selected == null) return;
        var search = await WorkspaceDialogs.DisplayPromptAsync("Tìm nông hộ", "Tìm theo tên hoặc email. Để trống để xem các tài khoản hiện có.", accept: "Tìm", cancel: "Hủy");
        if (search == null) return;
        try
        {
            var candidates = (await _management.GetFarmerCandidatesAsync(_selected.GardenId, search)).Where(c => c.Available).ToList();
            var selected = await ChooseCandidateAsync("Thêm nông hộ", candidates, "Không tìm thấy tài khoản nông hộ chưa được phân công.");
            if (selected == null) return;
            var result = await _management.AddFarmerToGardenAsync(_selected.GardenId, selected.UserId);
            await LoadAsync();
            await WorkspaceDialogs.DisplayAlertAsync("Đã cập nhật nhân sự", result.Message, "Đóng");
        }
        catch (Exception ex)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Không thể thêm nông hộ", ex.Message, "Đóng");
        }
    }

    private async Task InviteFarmerAsync()
    {
        if (_selected == null) return;
        var name = await WorkspaceDialogs.DisplayPromptAsync("Mời nông hộ", "Nhập họ và tên nông hộ.", accept: "Tiếp tục", cancel: "Hủy", maxLength: 200);
        if (string.IsNullOrWhiteSpace(name)) return;
        var email = await WorkspaceDialogs.DisplayPromptAsync("Mời nông hộ", "Nhập email nhận lời mời.", accept: "Gửi lời mời", cancel: "Hủy", maxLength: 256);
        if (string.IsNullOrWhiteSpace(email)) return;

        try
        {
            var result = await _management.InviteFarmerToGardenAsync(_selected.GardenId, new InviteFarmerRequest { FullName = name.Trim(), Email = email.Trim() });
            await LoadAsync();
            await WorkspaceDialogs.DisplayAlertAsync("Kết quả lời mời", result.Message, "Đóng");
        }
        catch (Exception ex)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Không thể mời nông hộ", ex.Message, "Đóng");
        }
    }

    private async Task AddManagerAsync()
    {
        if (_selected == null) return;
        var search = await WorkspaceDialogs.DisplayPromptAsync("Tìm FarmManager", "Tìm theo tên hoặc email.", accept: "Tìm", cancel: "Hủy");
        if (search == null) return;
        try
        {
            var candidates = await _management.GetManagerCandidatesAsync(_selected.GardenId, search);
            var selected = await ChooseCandidateAsync("Giao FarmManager", candidates, "Không có tài khoản FarmManager phù hợp để phân công.");
            if (selected == null) return;
            var result = await _management.AddManagerToGardenAsync(_selected.GardenId, selected.UserId);
            await LoadAsync();
            await WorkspaceDialogs.DisplayAlertAsync("Kết quả phân công", result.Message, "Đóng");
        }
        catch (Exception ex)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Không thể giao quản lý", ex.Message, "Đóng");
        }
    }

    private static async Task<StaffCandidate?> ChooseCandidateAsync(string title, IReadOnlyList<StaffCandidate> candidates, string emptyMessage)
    {
        if (candidates.Count == 0)
        {
            await WorkspaceDialogs.DisplayAlertAsync(title, emptyMessage, "Đóng");
            return null;
        }
        var labels = candidates.Select(c => $"{c.FullName} · {c.Email}" + (string.IsNullOrWhiteSpace(c.CurrentGardenName) ? string.Empty : $" · {c.CurrentGardenName}")).ToArray();
        var choice = await WorkspaceDialogs.DisplayActionSheetAsync(title, "Hủy", null, labels);
        var index = Array.IndexOf(labels, choice);
        return index >= 0 ? candidates[index] : null;
    }

    private async Task RemoveManagerAsync(GardenManagerInfo manager, GardenStaffDetail garden)
    {
        if (!await WorkspaceDialogs.DisplayAlertAsync("Thu hồi quyền quản lý?", $"{manager.FullName} sẽ không còn quản lý vườn {garden.GardenName}.", "Thu hồi", "Hủy")) return;
        try
        {
            var result = await _management.RemoveManagerFromGardenAsync(garden.GardenId, manager.UserId);
            await LoadAsync();
            await WorkspaceDialogs.DisplayAlertAsync("Đã cập nhật nhân sự", result.Message, "Đóng");
        }
        catch (Exception ex)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Không thể thu hồi quản lý", ex.Message, "Đóng");
        }
    }

    private async Task RemoveFarmerAsync(GardenFarmerInfo farmer, GardenStaffDetail garden)
    {
        var detail = farmer.Parcels.Count > 0 ? $" Phân công {farmer.Parcels.Count} lô của họ cũng sẽ kết thúc." : string.Empty;
        if (!await WorkspaceDialogs.DisplayAlertAsync("Bỏ nông hộ khỏi vườn?", $"{farmer.FullName} sẽ không còn thuộc vườn {garden.GardenName}.{detail}", "Bỏ khỏi vườn", "Hủy")) return;
        try
        {
            var result = await _management.RemoveFarmerFromGardenAsync(garden.GardenId, farmer.UserId);
            await LoadAsync();
            await WorkspaceDialogs.DisplayAlertAsync("Đã cập nhật nhân sự", result.Message, "Đóng");
        }
        catch (Exception ex)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Không thể bỏ nông hộ", ex.Message, "Đóng");
        }
    }

    private static View SectionHeader(string title, int count) => new HorizontalStackLayout
    {
        Spacing = 8,
        VerticalOptions = LayoutOptions.Center,
        Children =
        {
            new Label { Text = title, FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = .7, TextColor = Color.FromArgb("#66756B"), VerticalTextAlignment = TextAlignment.Center },
            new Border { Stroke = Colors.Transparent, StrokeShape = new RoundRectangle { CornerRadius = 7 }, BackgroundColor = Color.FromArgb("#E8F5E9"), Padding = new Thickness(7, 2), Content = new Label { Text = count.ToString(CultureInfo.InvariantCulture), FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") } }
        }
    };

    private static Border PersonCard(string name, string email, string detail, Button action)
    {
        var details = new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = name, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#24352A"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = email, FontSize = 11, TextColor = Color.FromArgb("#66756B"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = detail, FontSize = 10, TextColor = Color.FromArgb("#2E7D32"), LineBreakMode = LineBreakMode.TailTruncation }
            }
        };
        var content = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { details, action }
        };
        Grid.SetColumn(action, 1);

        return new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = 12,
            Content = content
        };
    }

    private void RenderEmpty(string message)
    {
        _body.Children.Clear();
        _body.Children.Add(EmptyInline(message));
    }

    private static Border EmptyInline(string message) => new()
    {
        Stroke = Color.FromArgb("#E0ECE0"),
        StrokeShape = new RoundRectangle { CornerRadius = 12 },
        BackgroundColor = Colors.White,
        Padding = 16,
        Content = new Label { Text = message, FontSize = 12, TextColor = Color.FromArgb("#66756B"), HorizontalTextAlignment = TextAlignment.Center }
    };

    private static Button TextButton(string text, Color color) => new() { Text = text, FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = color, BackgroundColor = Color.FromArgb("#F6F9F6"), CornerRadius = 8, Padding = new Thickness(9, 0), HeightRequest = 34, VerticalOptions = LayoutOptions.Center };
    private static Label Eyebrow(string text) => new() { Text = text, FontSize = 10, FontAttributes = FontAttributes.Bold, CharacterSpacing = .7, TextColor = Color.FromArgb("#2E7D32") };
}

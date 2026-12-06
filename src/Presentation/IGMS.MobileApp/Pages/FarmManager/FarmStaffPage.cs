using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>Nhân sự của vườn (quản lý, Farmer), mời Farmer mới và giao lô cho Farmer, giống WebAdmin.</summary>
public sealed class FarmStaffPage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly Label _gardenLabel = ManagerUi.Body("", 14);
    private readonly Border _gardenSelector;
    private readonly VerticalStackLayout _filters = new() { Spacing = 10 };
    private readonly VerticalStackLayout _content = new() { Spacing = 12 };
    private List<ReportGardenOption> _gardens = [];
    private int _selectedGardenIndex = -1;
    private readonly int? _preselectedGardenId;
    private bool _ready;

    public FarmStaffPage(FarmManagerApi api, int? preselectedGardenId = null) : base("Nhân sự và phân công lô", "Farmer của vườn và lô được giao")
    {
        _api = api;
        _preselectedGardenId = preselectedGardenId;
        _gardenSelector = ManagerUi.SelectionField("Vườn", _gardenLabel, SelectGardenAsync);
        _filters.Children.Add(ManagerUi.Card(_gardenSelector, 12));
        SetFab(() => SelectedGarden is not { } garden
            ? Task.CompletedTask
            : ManagerUi.ShowMenuAsync($"Thêm Farmer vào {garden.Name}",
            [
                new ManagerUi.MenuAction("Thêm Farmer có sẵn", () =>
                    ManagerUi.PushAsync(new FarmStaffCandidatesPage(_api, garden.Id, garden.Name, ReloadAsync))),
                new ManagerUi.MenuAction("Mời tài khoản mới qua email", () =>
                    ManagerUi.PushAsync(new FarmStaffInvitePage(_api, garden.Id, garden.Name, ReloadAsync)))
            ]));
    }

    protected override bool ReloadOnAppearing => false;

    protected override async Task LoadAsync()
    {
        _ready = false;
        var selectedId = SelectedGarden?.Id;
        _gardens = (await _api.GetReportScopeAsync()).Gardens;
        var targetGardenId = selectedId ?? _preselectedGardenId;
        var index = targetGardenId.HasValue ? _gardens.FindIndex(garden => garden.Id == targetGardenId.Value) : -1;
        _selectedGardenIndex = index >= 0 ? index : (_gardens.Count > 0 ? 0 : -1);
        _gardenLabel.Text = SelectedGarden?.Name ?? "Chưa có vườn";

        if (Body.Children.Count != 2 || Body.Children[0] != _filters)
        {
            Body.Children.Clear();
            Body.Children.Add(_filters);
            Body.Children.Add(_content);
        }
        _ready = true;
        await ReloadAsync();
    }

    private ReportGardenOption? SelectedGarden => _selectedGardenIndex >= 0 && _selectedGardenIndex < _gardens.Count
        ? _gardens[_selectedGardenIndex]
        : null;

    private async Task SelectGardenAsync()
    {
        if (_gardens.Count == 0) return;
        var choice = await ManagerUi.ChooseAsync("Chọn vườn", _gardens.Select(garden => garden.Name).ToList());
        if (choice is null) return;
        var index = _gardens.FindIndex(garden => garden.Name == choice);
        if (index < 0 || index == _selectedGardenIndex) return;
        _selectedGardenIndex = index;
        _gardenLabel.Text = _gardens[index].Name;
        await WorkspaceDialogs.RunWithLoadingAsync("Đang tải nhân sự…", ReloadAsync);
    }

    private async Task ReloadAsync()
    {
        if (!_ready) return;
        _content.Children.Clear();
        if (SelectedGarden is not { } garden)
        {
            _content.Children.Add(ManagerUi.Empty("Chưa có vườn", "Bạn chưa được giao quản lý vườn nào."));
            return;
        }

        try
        {
            var staffTask = _api.GetGardenStaffAsync(garden.Id);
            var parcelsTask = _api.GetParcelsWithAssignmentAsync();
            var farmersTask = _api.GetEligibleFarmersAsync();
            var staff = await staffTask;
            var parcels = (await parcelsTask).Where(parcel => parcel.GardenId == garden.Id).OrderBy(parcel => parcel.Name).ToList();
            var eligible = (await farmersTask).Where(farmer => farmer.GardenId == garden.Id).ToList();
            RenderManagers(staff);
            RenderFarmers(garden.Id, staff);
            RenderAssignments(parcels, eligible);
        }
        catch (Exception exception)
        {
            _content.Children.Clear();
            _content.Children.Add(ManagerUi.Empty("Không tải được dữ liệu", exception.Message));
        }
    }

    private void RenderManagers(GardenStaffModel staff)
    {
        _content.Children.Add(ManagerUi.SectionLabel($"Quản lý vườn ({staff.Managers.Count})"));
        var list = new VerticalStackLayout { Spacing = 8 };
        foreach (var manager in staff.Managers)
        {
            list.Children.Add(new VerticalStackLayout
            {
                Spacing = 1,
                Children =
                {
                    ManagerUi.Title(manager.FullName, 14),
                    ManagerUi.Caption($"{manager.Email} · từ {ManagerUi.LocalTime(manager.StartedAt, "dd/MM/yyyy")}", 12)
                }
            });
        }
        if (staff.Managers.Count == 0) list.Children.Add(ManagerUi.Caption("Chưa có quản lý."));
        _content.Children.Add(ManagerUi.Card(list, 12));
    }

    private void RenderFarmers(int gardenId, GardenStaffModel staff)
    {
        _content.Children.Add(ManagerUi.SectionLabel($"Nông hộ ({staff.Farmers.Count})"));
        if (staff.Farmers.Count == 0)
        {
            _content.Children.Add(ManagerUi.Empty("Vườn chưa có nông hộ", "Nhấn nút + để thêm nông hộ có sẵn hoặc mời tài khoản mới qua email."));
            return;
        }

        foreach (var farmer in staff.Farmers)
        {
            var stack = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    ManagerUi.TitleRow(ManagerUi.Title(farmer.FullName, 14),
                        ManagerUi.MoreButton(farmer.FullName, () =>
                        [
                            new ManagerUi.MenuAction("Gỡ khỏi vườn", async () =>
                            {
                                if (!await DisplayAlert("Gỡ Farmer", $"Gỡ {farmer.FullName} khỏi vườn? Các lô đang giao sẽ được bỏ giao.", "Gỡ", "Hủy")) return;
                                var result = await WorkspaceDialogs.RunWithLoadingAsync(
                                    "Đang gỡ nông hộ…",
                                    () => _api.RemoveFarmerAsync(gardenId, farmer.UserId));
                                await ManagerUi.ShowResultAsync(result, "Đã gỡ Farmer.");
                                await WorkspaceDialogs.RunWithLoadingAsync("Đang tải nhân sự…", ReloadAsync);
                            }, Destructive: true)
                        ])),
                    ManagerUi.Caption(farmer.Email, 12),
                    ManagerUi.ChipRow(
                        farmer.PendingActivation ? ManagerUi.Chip("Chờ kích hoạt", ManagerUi.Tone.Warn) : ManagerUi.Chip("Đang hoạt động", ManagerUi.Tone.Ok),
                        ManagerUi.Chip(farmer.Parcels.Count == 0 ? "Chưa giao lô" : $"{farmer.Parcels.Count} lô", farmer.Parcels.Count == 0 ? ManagerUi.Tone.Gray : ManagerUi.Tone.Info))
                }
            };
            if (farmer.Parcels.Count > 0)
                stack.Children.Add(ManagerUi.Caption("Lô: " + string.Join(", ", farmer.Parcels.Select(parcel => parcel.Name)), 12));
            _content.Children.Add(ManagerUi.Card(stack, 12));
        }
    }

    private void RenderAssignments(List<ParcelWithAssignment> parcels, List<EligibleFarmerItem> eligible)
    {
        _content.Children.Add(ManagerUi.SectionLabel($"Phân công lô ({parcels.Count}) · chạm để quản lý phân công"));
        if (parcels.Count == 0)
        {
            _content.Children.Add(ManagerUi.Empty("Vườn chưa có lô", "Tạo lô sâm ở tab Lô trước khi giao cho Farmer."));
            return;
        }

        var list = new VerticalStackLayout { Spacing = 0 };
        for (var i = 0; i < parcels.Count; i++)
        {
            var parcel = parcels[i];
            var assignment = parcel.FarmerAssignment is { IsEffective: true } effective ? effective : parcel.FarmerAssignment;
            var row = new Grid
            {
                BackgroundColor = Colors.White,
                Padding = new Thickness(0, 8),
                ColumnSpacing = 8,
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
            };
            row.Add(new VerticalStackLayout
            {
                Spacing = 2,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    ManagerUi.Title(parcel.Name, 14),
                    ManagerUi.Caption(assignment == null ? "Chưa giao Farmer" : $"{assignment.FarmerName} · từ {ManagerUi.LocalTime(assignment.StartedAt, "dd/MM/yyyy")}", 12)
                }
            }, 0, 0);
            row.Add(new Label { Text = "›", FontSize = 22, TextColor = ManagerUi.Muted, VerticalOptions = LayoutOptions.Center }, 1, 0);
            // Chạm vào dòng lô để giao hoặc đổi Farmer.
            list.Children.Add(ManagerUi.OnTap(row, () => ChangeAssignmentAsync(parcel, assignment, eligible)));
            if (i < parcels.Count - 1) list.Children.Add(new BoxView { HeightRequest = 1, Color = ManagerUi.Line });
        }
        _content.Children.Add(ManagerUi.Card(list, 12));
    }

    private async Task ChangeAssignmentAsync(ParcelWithAssignment parcel, ParcelAssignmentItem? current, List<EligibleFarmerItem> eligible)
    {
        var garden = SelectedGarden;
        if (garden is null) return;
        await MobileThemeStyler.PushAsync(Navigation,
            new FarmParcelAssignmentPage(_api, garden.Id, garden.Name, parcel, current, eligible, ReloadAsync));
    }
}

using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>
/// Sổ bệnh hại theo lô (giống tab "Bệnh hại" của trang Khí hậu và phân tích lô trên WebAdmin).
/// Bệnh rễ/củ làm thiết bị tưới tự động của lô chuyển sang quy tắc "Lô có bệnh" cho đến khi đánh dấu đã xử lý.
/// Ghi nhận bệnh mới bằng nút "+"; đánh dấu đã xử lý trong menu "⋮" của từng bản ghi.
/// </summary>
public sealed class FarmDiseasePage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly Picker _parcelPicker = new() { Title = "Chọn lô", FontSize = 14 };
    private readonly VerticalStackLayout _filters = new() { Spacing = 10 };
    private readonly VerticalStackLayout _list = new() { Spacing = 10 };
    private readonly List<(int Id, string Name)> _parcels = [];
    private List<CodeOption> _diseases = [];
    private List<CodeOption> _severities = [];
    private bool _ready;

    public FarmDiseasePage(FarmManagerApi api) : base("Bệnh hại theo lô", "Ghi nhận và theo dõi xử lý bệnh")
    {
        _api = api;
        _filters.Children.Add(ManagerUi.Card(ManagerUi.Field("Lô", _parcelPicker), 12));
        _parcelPicker.SelectedIndexChanged += async (_, _) => await ReloadListAsync();
        SetFab(OpenAddFormAsync);
    }

    protected override bool ReloadOnAppearing => false;

    protected override async Task LoadAsync()
    {
        _ready = false;
        var scopeTask = _api.GetReportScopeAsync();
        var overviewTask = _api.GetIrrigationOverviewAsync();
        var scope = await scopeTask;
        var overview = await overviewTask;

        var selectedId = SelectedParcelId;
        _parcels.Clear();
        foreach (var garden in scope.Gardens)
            foreach (var parcel in garden.Parcels)
                _parcels.Add((parcel.Id, $"{garden.Name} · {parcel.Name}"));
        _parcelPicker.ItemsSource = _parcels.Select(item => item.Name).ToList();
        var index = selectedId.HasValue ? _parcels.FindIndex(item => item.Id == selectedId.Value) : -1;
        _parcelPicker.SelectedIndex = index >= 0 ? index : (_parcels.Count > 0 ? 0 : -1);

        _diseases = overview.Diseases;
        _severities = overview.Severities;

        if (Body.Children.Count != 2 || Body.Children[0] != _filters)
        {
            Body.Children.Clear();
            Body.Children.Add(_filters);
            Body.Children.Add(_list);
        }
        _ready = true;
        await ReloadListAsync();
    }

    private int? SelectedParcelId => _parcelPicker.SelectedIndex >= 0 && _parcelPicker.SelectedIndex < _parcels.Count
        ? _parcels[_parcelPicker.SelectedIndex].Id
        : null;

    private async Task ReloadListAsync()
    {
        if (!_ready) return;
        _list.Children.Clear();
        if (SelectedParcelId is not int parcelId)
        {
            _list.Children.Add(ManagerUi.Empty("Chưa có lô", "Tạo lô sâm trước khi ghi nhận bệnh hại."));
            return;
        }

        try
        {
            var records = await _api.GetDiseasesAsync(parcelId);
            _list.Children.Add(ManagerUi.SectionLabel($"Lịch sử bệnh của lô ({records.Count})"));
            if (records.Count == 0)
            {
                _list.Children.Add(ManagerUi.Empty("Lô chưa có bệnh", "Nhấn nút + để ghi nhận bệnh hại khi phát hiện."));
                return;
            }
            foreach (var record in records) _list.Children.Add(RecordCard(parcelId, record));
        }
        catch (Exception exception)
        {
            _list.Children.Add(ManagerUi.Empty("Không tải được dữ liệu", exception.Message));
        }
    }

    private View RecordCard(int parcelId, DiseaseRecordItem record)
    {
        var chips = ManagerUi.ChipRow(
            ManagerUi.Chip(record.IsTreating ? "Đang xử lý" : "Đã xử lý", record.IsTreating ? ManagerUi.Tone.Danger : ManagerUi.Tone.Ok),
            ManagerUi.Chip(record.SeverityName, record.Severity == "Severe" ? ManagerUi.Tone.Danger : record.Severity == "Medium" ? ManagerUi.Tone.Warn : ManagerUi.Tone.Gray),
            record.AffectsRoot ? (View)ManagerUi.Chip("Ảnh hưởng tưới", ManagerUi.Tone.Info) : new ContentView());

        View title = ManagerUi.Title(record.DiseaseName, 15);
        if (record.IsTreating)
        {
            title = ManagerUi.TitleRow(title, ManagerUi.MoreButton(record.DiseaseName, () =>
            [
                new ManagerUi.MenuAction("Đánh dấu đã xử lý", async () =>
                {
                    var note = await DisplayPromptAsync("Đã xử lý", "Ghi chú (không bắt buộc)", "Lưu", "Hủy", maxLength: 500);
                    if (note == null) return;
                    var result = await _api.ResolveDiseaseAsync(parcelId, record.Id, note);
                    await ManagerUi.ShowResultAsync(result, "Đã cập nhật.");
                    await ReloadListAsync();
                })
            ]));
        }

        var stack = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                title,
                chips,
                ManagerUi.Caption($"Phát hiện {record.DetectedOn:dd/MM/yyyy}" + (record.AffectedPlants.HasValue ? $" · {record.AffectedPlants} cây" : ""), 12)
            }
        };
        if (!string.IsNullOrWhiteSpace(record.Measures)) stack.Children.Add(ManagerUi.Caption($"Biện pháp: {record.Measures}", 12));
        if (!record.IsTreating && record.ResolvedAtUtc.HasValue)
            stack.Children.Add(ManagerUi.Caption($"Đã xử lý lúc {ManagerUi.LocalTime(record.ResolvedAtUtc.Value)}" + (string.IsNullOrWhiteSpace(record.ResolutionNote) ? "" : $": {record.ResolutionNote}"), 12));
        return ManagerUi.Card(stack, 12);
    }

    private async Task OpenAddFormAsync()
    {
        if (SelectedParcelId is not int parcelId)
        {
            await DisplayAlert("Chưa chọn lô", "Chọn lô cần ghi nhận bệnh.", "Đóng");
            return;
        }
        await MobileThemeStyler.PushAsync(Navigation, new FarmDiseaseFormPage(_api, parcelId, _parcels[_parcelPicker.SelectedIndex].Name,
            _diseases, _severities, ReloadListAsync));
    }
}

/// <summary>Biểu mẫu ghi nhận bệnh hại mới cho một lô.</summary>
public sealed class FarmDiseaseFormPage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly int _parcelId;
    private readonly List<CodeOption> _diseases;
    private readonly List<CodeOption> _severities;
    private readonly Func<Task> _onSaved;
    private readonly Picker _diseasePicker = new() { Title = "Chọn bệnh", FontSize = 14 };
    private readonly Picker _severityPicker = new() { Title = "Mức độ", FontSize = 14 };
    private readonly DatePicker _detectedOn = new() { Format = "dd/MM/yyyy", FontSize = 14 };
    private readonly Entry _affected = new() { Placeholder = "Không bắt buộc", Keyboard = Keyboard.Numeric, FontSize = 14 };
    private readonly Editor _measures = new() { Placeholder = "Biện pháp đã làm (không bắt buộc)", AutoSize = EditorAutoSizeOption.TextChanges, FontSize = 14, MaxLength = 1000 };
    private bool _built;

    public FarmDiseaseFormPage(FarmManagerApi api, int parcelId, string parcelName, List<CodeOption> diseases, List<CodeOption> severities, Func<Task> onSaved)
        : base("Ghi nhận bệnh hại", parcelName)
    {
        _api = api;
        _parcelId = parcelId;
        _diseases = diseases;
        _severities = severities;
        _onSaved = onSaved;
    }

    protected override bool ReloadOnAppearing => false;

    protected override Task LoadAsync()
    {
        if (_built) return Task.CompletedTask;
        _built = true;

        _diseasePicker.ItemsSource = _diseases.Select(item => item.Flag ? $"{item.Name} (rễ, củ)" : item.Name).ToList();
        _severityPicker.ItemsSource = _severities.Select(item => item.Name).ToList();
        _severityPicker.SelectedIndex = Math.Max(0, _severities.FindIndex(item => item.Code == "Medium"));
        _detectedOn.MaximumDate = DateTime.Today;
        _detectedOn.Date = DateTime.Today;

        var dates = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        dates.Add(ManagerUi.Field("Ngày phát hiện", _detectedOn), 0, 0);
        dates.Add(ManagerUi.Field("Số cây bị bệnh", _affected), 1, 0);

        Body.Children.Clear();
        Body.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                ManagerUi.Field("Bệnh", _diseasePicker, "Bệnh rễ, củ làm thiết bị tưới tự động của lô chuyển sang quy tắc \"Lô có bệnh\"."),
                ManagerUi.Field("Mức độ", _severityPicker),
                dates,
                ManagerUi.Field("Biện pháp", _measures)
            }
        }));
        Body.Children.Add(ManagerUi.PrimaryBtn("Ghi nhận bệnh", SaveAsync));
        return Task.CompletedTask;
    }

    private async Task SaveAsync()
    {
        if (_diseasePicker.SelectedIndex < 0 || _severityPicker.SelectedIndex < 0)
        {
            await DisplayAlert("Thiếu thông tin", "Chọn bệnh và mức độ.", "Đóng");
            return;
        }
        int? affected = null;
        if (!string.IsNullOrWhiteSpace(_affected.Text))
        {
            if (!int.TryParse(_affected.Text.Trim(), out var plants) || plants < 0)
            {
                await DisplayAlert("Số cây không hợp lệ", "Nhập số nguyên không âm.", "Đóng");
                return;
            }
            affected = plants;
        }

        var result = await _api.AddDiseaseAsync(_parcelId, new DiseaseRequest
        {
            DiseaseCode = _diseases[_diseasePicker.SelectedIndex].Code,
            Severity = _severities[_severityPicker.SelectedIndex].Code,
            DetectedOn = DateTime.SpecifyKind(_detectedOn.Date.Date, DateTimeKind.Unspecified),
            AffectedPlants = affected,
            Measures = string.IsNullOrWhiteSpace(_measures.Text) ? null : _measures.Text.Trim()
        });
        await DisplayAlert("Đã lưu", result.Message ?? "Đã ghi nhận bệnh.", "Đóng");
        await Navigation.PopAsync();
        await _onSaved();
    }
}

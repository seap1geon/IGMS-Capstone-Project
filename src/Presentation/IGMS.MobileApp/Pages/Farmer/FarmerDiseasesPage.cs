using System.Globalization;
using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Layouts;

namespace IGMS.MobileApp;

/// <summary>Farmer disease register backed by the shared parcel disease records API.</summary>
public sealed class FarmerDiseasesPage : FarmerSubPage
{
    private readonly FarmerService _service;
    private readonly int? _initialParcelId;
    private readonly Label _parcelLabel = FarmerUi.Label("Tất cả lô", 13, FarmerUi.Text);
    private readonly Label _statusLabel = FarmerUi.Label("Tất cả", 13, FarmerUi.Text);
    private readonly SearchBar _search = new() { Placeholder = "Tìm bệnh, lô hoặc người ghi nhận...", FontSize = 13 };
    private readonly Label _treatingSummary = FarmerUi.Label("0", 18, FarmerUi.GreenDark, FontAttributes.Bold);
    private readonly Label _lockedSummary = FarmerUi.Label("0", 18, FarmerUi.GreenDark, FontAttributes.Bold);
    private readonly Label _resolvedSummary = FarmerUi.Label("0", 18, FarmerUi.GreenDark, FontAttributes.Bold);
    private readonly Label _listHeader = FarmerUi.Label("Sổ theo dõi bệnh hại", 15, FarmerUi.GreenDark, FontAttributes.Bold);
    private readonly VerticalStackLayout _recordsList = new() { Spacing = 10 };
    private FarmerDiseaseBoard? _board;
    private bool _loading;
    private int _selectedParcelIndex;
    private int _selectedStatusIndex;

    public FarmerDiseasesPage(FarmerService service, int? initialParcelId = null)
        : base("Sổ bệnh hại", "Theo dõi và xử lý bệnh theo từng lô", "🦠")
    {
        _service = service;
        _initialParcelId = initialParcelId;
        _search.TextChanged += (_, _) => RenderRecords();

        var summary = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children =
            {
                SummaryCard("Đang điều trị", _treatingSummary, "#FEE2E2"),
                SummaryCard("Lô khóa tưới", _lockedSummary, "#FEF3C7"),
                SummaryCard("Đã xử lý", _resolvedSummary, "#DCFCE7")
            }
        };
        summary.SetColumn(summary.Children[1], 1);
        summary.SetColumn(summary.Children[2], 2);

        var addButton = new Button
        {
            Text = "＋  Ghi nhận bệnh",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            BackgroundColor = FarmerUi.Green,
            CornerRadius = 16,
            Padding = new Thickness(16, 10)
        };
        addButton.Clicked += async (_, _) => await OpenCreateFormAsync();
        var reloadButton = new Button
        {
            Text = "Làm mới",
            FontSize = 12,
            TextColor = FarmerUi.GreenDark,
            BackgroundColor = FarmerUi.GreenSoft,
            CornerRadius = 12,
            Padding = new Thickness(12, 7)
        };
        reloadButton.Clicked += async (_, _) => await LoadBoardAsync();
        var controls = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { addButton, reloadButton }
        };
        Grid.SetColumn(reloadButton, 1);

        PageBody.Children.Add(summary);
        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                WorkspaceDialogs.CreateSelectionField("Lô", _parcelLabel, SelectParcelAsync),
                WorkspaceDialogs.CreateSelectionField("Trạng thái", _statusLabel, SelectStatusAsync),
                _search
            }
        }, Color.FromArgb("#E7EEE8"), 12));
        PageBody.Children.Add(controls);
        PageBody.Children.Add(_listHeader);
        PageBody.Children.Add(_recordsList);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_board is null) await LoadBoardAsync();
    }

    private async Task LoadBoardAsync()
    {
        if (_loading) return;
        _loading = true;
        _recordsList.Children.Clear();
        _recordsList.Children.Add(FarmerUi.Label("Đang tải sổ bệnh hại...", 13, FarmerUi.Muted));
        try
        {
            _board = await _service.GetDiseasesAsync();
            var oldSelected = SelectedParcelId;
            var selectedId = _initialParcelId ?? oldSelected;
            var parcelIndex = selectedId.HasValue ? _board.Parcels.FindIndex(parcel => parcel.Id == selectedId.Value) : -1;
            _selectedParcelIndex = parcelIndex >= 0 ? parcelIndex + 1 : 0;
            _parcelLabel.Text = _selectedParcelIndex == 0 ? "Tất cả lô" : _board.Parcels[_selectedParcelIndex - 1].Name;
            RenderRecords();
        }
        catch (Exception exception)
        {
            _board = null;
            _recordsList.Children.Clear();
            _recordsList.Children.Add(FarmerUi.Card(new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    FarmerUi.Label("Không tải được sổ bệnh hại", 14, Color.FromArgb("#B91C1C"), FontAttributes.Bold),
                    FarmerUi.Label(exception.Message, 12, FarmerUi.Muted),
                    FarmerUi.Label("Kiểm tra quyền truy cập và kết nối rồi chọn Làm mới.", 12, FarmerUi.Muted)
                }
            }, Color.FromArgb("#FECACA"), 12));
        }
        finally { _loading = false; }
    }

    private int? SelectedParcelId => _board is not null && _selectedParcelIndex > 0 && _selectedParcelIndex <= _board.Parcels.Count
        ? _board.Parcels[_selectedParcelIndex - 1].Id
        : null;

    private async Task SelectParcelAsync()
    {
        if (_board is null) return;
        var options = new[] { "Tất cả lô" }.Concat(_board.Parcels.Select(parcel => parcel.Name)).ToList();
        var index = await WorkspaceDialogs.DisplayOptionIndexAsync("Chọn lô", options);
        if (index is null || index == _selectedParcelIndex) return;
        _selectedParcelIndex = index.Value;
        _parcelLabel.Text = options[index.Value];
        RenderRecords();
    }

    private async Task SelectStatusAsync()
    {
        var options = new[] { "Tất cả", "Đang điều trị", "Đã xử lý" };
        var index = await WorkspaceDialogs.DisplayOptionIndexAsync("Lọc theo trạng thái", options);
        if (index is null || index == _selectedStatusIndex) return;
        _selectedStatusIndex = index.Value;
        _statusLabel.Text = options[index.Value];
        RenderRecords();
    }

    private void RenderRecords()
    {
        if (_board is null) return;
        _treatingSummary.Text = _board.Records.Count(record => IsTreating(record.Status)).ToString(CultureInfo.InvariantCulture);
        _lockedSummary.Text = _board.Parcels.Count(parcel => parcel.HasDiseaseLock).ToString(CultureInfo.InvariantCulture);
        _resolvedSummary.Text = _board.Records.Count(record => !IsTreating(record.Status)).ToString(CultureInfo.InvariantCulture);

        var selectedParcelId = SelectedParcelId;
        var selectedStatus = _selectedStatusIndex;
        var query = _search.Text?.Trim() ?? string.Empty;
        var records = _board.Records
            .Where(record => !selectedParcelId.HasValue || record.ParcelId == selectedParcelId.Value)
            .Where(record => selectedStatus switch { 1 => IsTreating(record.Status), 2 => !IsTreating(record.Status), _ => true })
            .Where(record => string.IsNullOrWhiteSpace(query) ||
                FarmerUi.ContainsVietnamese(record.DiseaseName, query) ||
                FarmerUi.ContainsVietnamese(record.ParcelName, query) ||
                FarmerUi.ContainsVietnamese(record.RecordedByName, query) ||
                FarmerUi.ContainsVietnamese(record.ResolvedByName, query) ||
                FarmerUi.ContainsVietnamese(record.Measures, query) ||
                FarmerUi.ContainsVietnamese(record.ResolutionNote, query))
            .OrderBy(record => IsTreating(record.Status) ? 0 : 1)
            .ThenByDescending(record => record.DetectedOn)
            .ToList();

        _recordsList.Children.Clear();
        _listHeader.Text = $"Sổ theo dõi bệnh hại · {records.Count}";
        if (records.Count == 0)
        {
            _recordsList.Children.Add(FarmerUi.Card(new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    FarmerUi.Label(_board.Parcels.Count == 0 ? "Chưa có lô được phân công" : "Không có bản ghi phù hợp", 14, FarmerUi.GreenDark, FontAttributes.Bold),
                    FarmerUi.Label(_board.Parcels.Count == 0 ? "Khi được phân công lô, bạn có thể theo dõi bệnh hại tại đây." : "Thử đổi bộ lọc hoặc ghi nhận ca bệnh mới.", 12, FarmerUi.Muted)
                }
            }, Color.FromArgb("#E7EEE8"), 14));
            return;
        }
        foreach (var record in records) _recordsList.Children.Add(RecordCard(record));
    }

    private View RecordCard(FarmerDiseaseRecord record)
    {
        var treating = IsTreating(record.Status);
        var parcel = _board!.Parcels.FirstOrDefault(item => item.Id == record.ParcelId);
        var cardBody = new VerticalStackLayout { Spacing = 6 };
        cardBody.Children.Add(FarmerUi.Label(record.DiseaseName, 16, FarmerUi.GreenDark, FontAttributes.Bold));
        var pills = new FlexLayout { Wrap = FlexWrap.Wrap, Direction = FlexDirection.Row };
        pills.Children.Add(Pill(treating ? "Đang điều trị" : "Đã xử lý", treating ? "#FEE2E2" : "#DCFCE7", treating ? "#B91C1C" : "#166534"));
        pills.Children.Add(Pill(record.AffectsRoot ? "Bệnh ở rễ, củ" : "Bệnh ở lá", "#E0F2FE", "#075985"));
        pills.Children.Add(Pill(record.SeverityLabel, record.Severity == "Severe" ? "#FEE2E2" : record.Severity == "Medium" ? "#FEF3C7" : "#F3F4F6", record.Severity == "Severe" ? "#B91C1C" : "#475569"));
        cardBody.Children.Add(pills);
        cardBody.Children.Add(FarmerUi.Label($"Lô {record.ParcelName} · Phát hiện {record.DetectedOn:dd/MM/yyyy}" + (record.AffectedPlants.HasValue ? $" · {record.AffectedPlants:N0} cây" : string.Empty), 12, FarmerUi.Muted));
        if (!string.IsNullOrWhiteSpace(record.Measures)) cardBody.Children.Add(FarmerUi.Label($"Biện pháp: {record.Measures}", 12, FarmerUi.Text));
        if (treating && record.AffectsRoot)
            cardBody.Children.Add(FarmerUi.Label(parcel?.HasDiseaseLock == true ? "Tưới tự động đang khóa do bệnh hại." : "Bệnh rễ/củ đang được theo dõi; quy tắc tưới có thể đang hạn chế.", 11, Color.FromArgb("#9A3412")));
        cardBody.Children.Add(FarmerUi.Label($"Ghi nhận bởi {Display(record.RecordedByName)} · {record.CreatedAt.ToLocalTime():dd/MM/yyyy HH:mm}", 11, FarmerUi.Muted));
        if (!treating)
        {
            var resolvedText = $"Đã xử lý{(record.ResolvedAt.HasValue ? $" lúc {record.ResolvedAt.Value.ToLocalTime():dd/MM/yyyy HH:mm}" : string.Empty)} · {Display(record.ResolvedByName)}";
            cardBody.Children.Add(FarmerUi.Label(resolvedText, 11, FarmerUi.Muted));
            if (!string.IsNullOrWhiteSpace(record.ResolutionNote)) cardBody.Children.Add(FarmerUi.Label($"Kết quả: {record.ResolutionNote}", 12, FarmerUi.Text));
        }
        else
        {
            var resolve = new Button
            {
                Text = "Đã xử lý",
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White,
                BackgroundColor = FarmerUi.Green,
                CornerRadius = 14,
                HorizontalOptions = LayoutOptions.End,
                Padding = new Thickness(14, 7)
            };
            resolve.Clicked += async (_, _) => await ResolveAsync(record);
            cardBody.Children.Add(resolve);
        }
        return FarmerUi.Card(cardBody, Color.FromArgb("#E0ECE0"), 12);
    }

    private async Task OpenCreateFormAsync()
    {
        if (_board is null || _board.Parcels.Count == 0)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Chưa có lô", "Bạn cần được phân công lô trước khi ghi nhận bệnh hại.", "Đóng");
            return;
        }
        await WorkspaceDialogs.PushPageAsync(new FarmerDiseaseFormPage(_service, _board, SelectedParcelId, LoadBoardAsync));
    }

    private async Task ResolveAsync(FarmerDiseaseRecord record)
    {
        if (_board is null) return;
        var note = await WorkspaceDialogs.DisplayPromptAsync("Đã xử lý bệnh hại", "Ghi chú kết quả xử lý (không bắt buộc)", accept: "Tiếp tục", cancel: "Hủy", maxLength: 500);
        if (note is null) return;
        var parcel = _board.Parcels.FirstOrDefault(item => item.Id == record.ParcelId);
        var canAskResume = parcel is not null && (parcel.HasActiveAutoIrrigation || parcel.HasDiseaseLock);
        var hasOtherRootDisease = parcel is not null && (record.AffectsRoot ? parcel.TreatingRootCount > 1 : parcel.TreatingRootCount > 0);
        var shouldConfirmResume = canAskResume && !hasOtherRootDisease && parcel is not null &&
            ((record.AffectsRoot && parcel.TreatingRootCount == 1) ||
             (!record.AffectsRoot && parcel.TreatingRootCount == 0 && parcel.TreatingCount == 1 && parcel.HasDiseaseLock));
        bool? resumeAuto = null;
        if (shouldConfirmResume)
        {
            var choice = await WorkspaceDialogs.DisplayActionSheetAsync("Bật lại tưới tự động?", "Hủy", null,
                "Có, bật lại tưới tự động", "Không, vẫn giữ tạm dừng tưới");
            if (choice == "Hủy") return;
            resumeAuto = choice == "Có, bật lại tưới tự động";
        }
        else if (hasOtherRootDisease)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Chế độ tưới được giữ nguyên", "Lô vẫn còn bệnh rễ/củ khác đang điều trị nên chế độ hạn chế/tạm dừng tưới được giữ nguyên.", "Tiếp tục");
        }

        try
        {
            var result = await _service.ResolveParcelDiseaseAsync(record.ParcelId, record.Id,
                new ResolveFarmerDiseaseRequest(string.IsNullOrWhiteSpace(note) ? null : note.Trim(), resumeAuto));
            await WorkspaceDialogs.DisplayAlertAsync("Đã cập nhật", result.Message, "Đóng");
            await LoadBoardAsync();
        }
        catch (Exception exception) { await WorkspaceDialogs.DisplayAlertAsync("Không thể cập nhật", exception.Message, "Đóng"); }
    }

    private static Border SummaryCard(string title, Label value, string background)
    {
        var card = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 3,
            Children = { FarmerUi.Label(title, 10, FarmerUi.Muted), value }
        }, Color.FromArgb("#E7EEE8"), 9);
        card.BackgroundColor = Color.FromArgb(background);
        return card;
    }

    private static Border Pill(string text, string background, string foreground) => new()
    {
        StrokeThickness = 0,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        BackgroundColor = Color.FromArgb(background),
        Padding = new Thickness(8, 4),
        Margin = new Thickness(0, 0, 5, 4),
        Content = FarmerUi.Label(text, 10, Color.FromArgb(foreground), FontAttributes.Bold)
    };

    private static bool IsTreating(string status) => string.Equals(status, "Treating", StringComparison.OrdinalIgnoreCase);
    private static string Display(string? value) => string.IsNullOrWhiteSpace(value) ? "Không rõ" : value;
}

/// <summary>Creates a disease record with the backend-provided disease and severity options.</summary>
internal sealed class FarmerDiseaseFormPage : FarmerSubPage
{
    private readonly FarmerService _service;
    private readonly FarmerDiseaseBoard _board;
    private readonly Func<Task> _onSaved;
    private readonly Label _parcelLabel = FarmerUi.Label("Chọn lô", 13, FarmerUi.Text);
    private readonly Label _diseaseLabel = FarmerUi.Label("Chọn bệnh", 13, FarmerUi.Text);
    private readonly Label _severityLabel = FarmerUi.Label("Chọn mức độ", 13, FarmerUi.Text);
    private readonly DatePicker _detectedOn = new() { Format = "dd/MM/yyyy", FontSize = 14 };
    private readonly Entry _affectedPlants = new() { Placeholder = "Không bắt buộc", Keyboard = Keyboard.Numeric, FontSize = 14, MaxLength = 7 };
    private readonly Editor _measures = new() { Placeholder = "Biện pháp xử lý (không bắt buộc)", AutoSize = EditorAutoSizeOption.TextChanges, FontSize = 14, MaxLength = 1000 };
    private readonly VerticalStackLayout _irrigationOptions = new() { Spacing = 6 };
    private string? _irrigationAction;
    private bool _saving;
    private int _selectedParcelIndex = -1;
    private int _selectedDiseaseIndex = -1;
    private int _selectedSeverityIndex = -1;

    public FarmerDiseaseFormPage(FarmerService service, FarmerDiseaseBoard board, int? initialParcelId, Func<Task> onSaved)
        : base("Ghi nhận bệnh hại", "Thông tin ca bệnh và lựa chọn tưới", "🦠")
    {
        _service = service;
        _board = board;
        _onSaved = onSaved;
        var parcelIndex = initialParcelId.HasValue ? board.Parcels.FindIndex(parcel => parcel.Id == initialParcelId.Value) : -1;
        _selectedParcelIndex = parcelIndex >= 0 ? parcelIndex : board.Parcels.Count > 0 ? 0 : -1;
        _parcelLabel.Text = _selectedParcelIndex >= 0 ? board.Parcels[_selectedParcelIndex].Name : "Chọn lô";
        _selectedDiseaseIndex = board.Diseases.Count > 0 ? 0 : -1;
        _diseaseLabel.Text = _selectedDiseaseIndex >= 0 ? board.Diseases[_selectedDiseaseIndex].Name : "Chọn bệnh";
        var mediumIndex = board.Severities.FindIndex(severity => severity.Code == "Medium");
        _selectedSeverityIndex = mediumIndex >= 0 ? mediumIndex : board.Severities.Count > 0 ? 0 : -1;
        _severityLabel.Text = _selectedSeverityIndex >= 0 ? board.Severities[_selectedSeverityIndex].Name : "Chọn mức độ";

        _detectedOn.Date = DateTime.Today;
        _detectedOn.MaximumDate = ParseToday(board.TodayVietnam);
        _detectedOn.MinimumDate = new DateTime(2000, 1, 1);
        RenderIrrigationOptions(resetDefault: true);

        var save = new Button
        {
            Text = "Ghi nhận bệnh",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            BackgroundColor = FarmerUi.Green,
            CornerRadius = 16,
            Padding = new Thickness(16, 11)
        };
        save.Clicked += async (_, _) => await SaveAsync();
        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                WorkspaceDialogs.CreateSelectionField("Lô", _parcelLabel, SelectParcelAsync),
                WorkspaceDialogs.CreateSelectionField("Bệnh", _diseaseLabel, SelectDiseaseAsync),
                WorkspaceDialogs.CreateSelectionField("Mức độ", _severityLabel, SelectSeverityAsync),
                FarmerUi.Label("Ngày phát hiện", 11, FarmerUi.Muted, FontAttributes.Bold), _detectedOn,
                FarmerUi.Label("Số cây bị ảnh hưởng", 11, FarmerUi.Muted, FontAttributes.Bold), _affectedPlants,
                FarmerUi.Label("Biện pháp đã thực hiện", 11, FarmerUi.Muted, FontAttributes.Bold), _measures,
                FarmerUi.Label("Tưới tự động", 11, FarmerUi.Muted, FontAttributes.Bold), _irrigationOptions
            }
        }, Color.FromArgb("#E7EEE8"), 13));
        PageBody.Children.Add(save);
    }

    private FarmerDiseaseParcel? SelectedParcel => _selectedParcelIndex >= 0 && _selectedParcelIndex < _board.Parcels.Count
        ? _board.Parcels[_selectedParcelIndex]
        : null;
    private FarmerDiseaseOption? SelectedDisease => _selectedDiseaseIndex >= 0 && _selectedDiseaseIndex < _board.Diseases.Count
        ? _board.Diseases[_selectedDiseaseIndex]
        : null;

    private async Task SelectParcelAsync()
    {
        var options = _board.Parcels.Select(parcel => parcel.Name).ToList();
        var index = await WorkspaceDialogs.DisplayOptionIndexAsync("Chọn lô", options);
        if (index is null || index == _selectedParcelIndex) return;
        _selectedParcelIndex = index.Value;
        _parcelLabel.Text = options[index.Value];
        RenderIrrigationOptions(resetDefault: true);
    }

    private async Task SelectDiseaseAsync()
    {
        var options = _board.Diseases.Select(disease => disease.AffectsRoot ? $"{disease.Name} · Bệnh ở rễ, củ" : disease.Name).ToList();
        var index = await WorkspaceDialogs.DisplayOptionIndexAsync("Chọn bệnh", options);
        if (index is null || index == _selectedDiseaseIndex) return;
        _selectedDiseaseIndex = index.Value;
        _diseaseLabel.Text = options[index.Value];
        RenderIrrigationOptions(resetDefault: true);
    }

    private async Task SelectSeverityAsync()
    {
        var options = _board.Severities.Select(severity => severity.Name).ToList();
        var index = await WorkspaceDialogs.DisplayOptionIndexAsync("Chọn mức độ", options);
        if (index is null || index == _selectedSeverityIndex) return;
        _selectedSeverityIndex = index.Value;
        _severityLabel.Text = options[index.Value];
    }

    private void RenderIrrigationOptions(bool resetDefault)
    {
        var parcel = SelectedParcel;
        var disease = SelectedDisease;
        _irrigationOptions.Children.Clear();
        if (parcel is null || !parcel.HasActiveAutoIrrigation)
        {
            _irrigationAction = null;
            _irrigationOptions.Children.Add(FarmerUi.Label("Lô hiện chưa có thiết bị nào đang bật tưới tự động.", 12, FarmerUi.Muted));
            return;
        }
        var choices = new List<(string Code, string Label)> { ("disable", "Tắt hẳn tưới tự động") };
        if (string.Equals(parcel.IrrigationMode, "Auto", StringComparison.OrdinalIgnoreCase))
            choices.Add(("diseased_rule", "Chuyển sang quy tắc Lô có bệnh (40%–50%)"));
        choices.Add(("keep", "Giữ nguyên quy tắc hiện tại"));
        if (resetDefault || choices.All(choice => choice.Code != _irrigationAction))
            _irrigationAction = disease?.AffectsRoot == true
                ? string.Equals(parcel.IrrigationMode, "Auto", StringComparison.OrdinalIgnoreCase) ? "diseased_rule" : "disable"
                : "keep";
        foreach (var choice in choices)
        {
            var button = new Button
            {
                Text = $"{(_irrigationAction == choice.Code ? "🔘" : "○")}  {choice.Label}",
                FontSize = 12,
                HorizontalOptions = LayoutOptions.Fill,
                TextColor = _irrigationAction == choice.Code ? FarmerUi.GreenDark : FarmerUi.Text,
                BackgroundColor = _irrigationAction == choice.Code ? FarmerUi.GreenSoft : Colors.White,
                BorderColor = Color.FromArgb("#D7E3D8"),
                BorderWidth = 1,
                CornerRadius = 12,
                Padding = new Thickness(11, 8)
            };
            var selectedCode = choice.Code;
            button.Clicked += (_, _) => { _irrigationAction = selectedCode; RenderIrrigationOptions(resetDefault: false); };
            _irrigationOptions.Children.Add(button);
        }
    }

    private async Task SaveAsync()
    {
        if (_saving) return;
        var parcel = SelectedParcel;
        var disease = SelectedDisease;
        if (parcel is null || disease is null || _selectedSeverityIndex < 0)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Thiếu thông tin", "Chọn lô, bệnh và mức độ.", "Đóng");
            return;
        }
        if (_detectedOn.Date.Year < 2000 || _detectedOn.Date.Date > ParseToday(_board.TodayVietnam).Date)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Ngày phát hiện không hợp lệ", "Ngày phát hiện phải từ năm 2000 đến hôm nay.", "Đóng");
            return;
        }
        int? affected = null;
        if (!string.IsNullOrWhiteSpace(_affectedPlants.Text))
        {
            if (!int.TryParse(_affectedPlants.Text.Trim(), out var count) || count < 0 || count > 1_000_000)
            {
                await WorkspaceDialogs.DisplayAlertAsync("Số cây không hợp lệ", "Nhập số nguyên từ 0 đến 1.000.000.", "Đóng");
                return;
            }
            affected = count;
        }
        var severity = _board.Severities[_selectedSeverityIndex];
        _saving = true;
        try
        {
            var request = new CreateFarmerDiseaseRequest(
                disease.Code,
                DateTime.SpecifyKind(_detectedOn.Date.Date, DateTimeKind.Unspecified),
                affected,
                severity.Code,
                string.IsNullOrWhiteSpace(_measures.Text) ? null : _measures.Text.Trim(),
                parcel.HasActiveAutoIrrigation ? _irrigationAction : null);
            var result = await _service.CreateParcelDiseaseAsync(parcel.Id, request);
            await WorkspaceDialogs.DisplayAlertAsync("Đã ghi nhận", result.Message, "Đóng");
            await Navigation.PopAsync();
            await _onSaved();
        }
        catch (Exception exception) { await WorkspaceDialogs.DisplayAlertAsync("Không thể ghi nhận", exception.Message, "Đóng"); }
        finally { _saving = false; }
    }

    private static DateTime ParseToday(string value) => DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
        ? date.Date
        : DateTime.Today;
}

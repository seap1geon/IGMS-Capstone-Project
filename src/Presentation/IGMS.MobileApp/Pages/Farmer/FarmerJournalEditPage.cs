using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmerJournalEditPage : FarmerSubPage
{
    private readonly FarmerService _farmerService;
    private readonly FarmerJournal? _existing;
    private readonly Func<Task> _onSaved;
    private readonly Entry _activity;
    private readonly DatePicker _date;
    private readonly Editor _notes;
    private readonly Label _feedback;
    private readonly Button _save;
    private readonly OptionSelector _parcelPicker = new() { Title = "Chọn lô", FontSize = 14, BackgroundColor = Colors.White };
    private readonly Border _parcelField;
    private List<FarmerParcelDetail> _parcels = [];
    private bool _isSaving;

    public FarmerJournalEditPage(FarmerService farmerService, FarmerJournal? existing, Func<Task> onSaved)
        : base(existing is null ? "Ghi chép mới" : "Chỉnh sửa nhật ký", existing is null ? "Thêm một hoạt động canh tác" : "Cập nhật nội dung ghi chép", "📝")
    {
        _farmerService = farmerService;
        _existing = existing;
        _onSaved = onSaved;
        _activity = new Entry { Placeholder = "Ví dụ: Bón phân, kiểm tra sâu bệnh", Text = existing?.ActivityType, FontSize = 14, BackgroundColor = Colors.White };
        _date = new DatePicker { Date = existing?.EntryDate ?? DateTime.Today, MaximumDate = DateTime.Today.AddDays(1), FontSize = 14, BackgroundColor = Colors.White };
        _notes = new Editor { Placeholder = "Mô tả công việc hoặc quan sát tại vườn...", Text = existing?.Notes, FontSize = 14, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 110, BackgroundColor = Colors.White };
        _parcelPicker.Borderless = true;
        _feedback = FarmerUi.Label("", 12, Color.FromArgb("#B3261E"));
        _save = new Button
        {
            Text = "Lưu ghi chép",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            BackgroundColor = FarmerUi.Green,
            CornerRadius = 12,
            Padding = new Thickness(14, 12)
        };
        _save.Clicked += OnSaveClicked;

        // Nông hộ được giao nhiều lô phải chọn lô cho ghi chép (API trả 400 nếu thiếu); một lô thì tự chọn và ẩn ô này.
        _parcelField = FormField("LÔ CANH TÁC", _parcelPicker);
        _parcelField.IsVisible = false;
        PageBody.Children.Add(_parcelField);
        PageBody.Children.Add(FormField("HOẠT ĐỘNG", _activity));
        PageBody.Children.Add(FormField("NGÀY THỰC HIỆN", _date));
        PageBody.Children.Add(FormField("GHI CHÚ", _notes));
        if (!string.IsNullOrWhiteSpace(existing?.PhotoUrl))
            PageBody.Children.Add(FarmerUi.Card(FarmerUi.Label("Ảnh đính kèm hiện có sẽ được giữ nguyên.", 12, FarmerUi.Muted), padding: 12));
        PageBody.Children.Add(_feedback);
        PageBody.Children.Add(_save);
        _ = LoadParcelsAsync();
    }

    private async Task LoadParcelsAsync()
    {
        try
        {
            var dashboard = await _farmerService.GetDashboardAsync();
            _parcels = dashboard.Parcels.OrderBy(parcel => parcel.Name).ToList();
            _parcelPicker.ItemsSource = _parcels.Select(parcel => parcel.Name).ToList();
            var current = _parcels.FindIndex(parcel => parcel.Id == _existing?.ParcelId);
            _parcelPicker.SelectedIndex = current >= 0 ? current : _parcels.Count == 1 ? 0 : -1;
            _parcelField.IsVisible = _parcels.Count > 1;
        }
        catch
        {
            // Không tải được danh sách lô: vẫn cho lưu, máy chủ tự chọn khi nông hộ chỉ có một lô.
            _parcelField.IsVisible = false;
        }
    }

    private static Border FormField(string title, View input) => FarmerUi.Card(new VerticalStackLayout
    {
        Spacing = 7,
        Children = { FarmerUi.Label(title, 11, FarmerUi.Muted, FontAttributes.Bold), input }
    }, padding: 14);

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        var activity = _activity.Text?.Trim();
        if (string.IsNullOrWhiteSpace(activity))
        {
            _feedback.Text = "Hãy nhập tên hoạt động.";
            return;
        }
        if (_isSaving) return;

        _isSaving = true;
        _save.IsEnabled = false;
        _feedback.TextColor = FarmerUi.Muted;
        _feedback.Text = "Đang lưu ghi chép...";
        try
        {
            int? parcelId = _parcelPicker.SelectedIndex >= 0 && _parcelPicker.SelectedIndex < _parcels.Count
                ? _parcels[_parcelPicker.SelectedIndex].Id
                : _existing?.ParcelId;
            if (_parcels.Count > 1 && parcelId is null)
            {
                _feedback.TextColor = Color.FromArgb("#B3261E");
                _feedback.Text = "Hãy chọn lô cho ghi chép.";
                return;
            }
            var request = new JournalRequest(_date.Date, activity, _notes.Text?.Trim(), _existing?.PhotoUrl, parcelId);
            await WorkspaceDialogs.RunWithLoadingAsync("Đang lưu ghi chép…", async () =>
            {
                if (_existing is null) await _farmerService.CreateJournalAsync(request);
                else await _farmerService.UpdateJournalAsync(_existing.Id, request);
            });
            await _onSaved();
            await GoBackAsync();
        }
        catch (Exception ex)
        {
            _feedback.TextColor = Color.FromArgb("#B3261E");
            _feedback.Text = $"Không thể lưu: {ex.Message}";
        }
        finally
        {
            _isSaving = false;
            _save.IsEnabled = true;
        }
    }
}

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
    private bool _isSaving;

    public FarmerJournalEditPage(FarmerService farmerService, FarmerJournal? existing, Func<Task> onSaved)
        : base(existing is null ? "Ghi chép mới" : "Chỉnh sửa nhật ký", existing is null ? "Thêm một hoạt động canh tác" : "Cập nhật nội dung ghi chép")
    {
        _farmerService = farmerService;
        _existing = existing;
        _onSaved = onSaved;
        _activity = new Entry { Placeholder = "Ví dụ: Bón phân, kiểm tra sâu bệnh", Text = existing?.ActivityType, FontSize = 14, BackgroundColor = Colors.White };
        _date = new DatePicker { Date = existing?.EntryDate ?? DateTime.Today, MaximumDate = DateTime.Today.AddDays(1), FontSize = 14, BackgroundColor = Colors.White };
        _notes = new Editor { Placeholder = "Mô tả công việc hoặc quan sát tại vườn...", Text = existing?.Notes, FontSize = 14, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 110, BackgroundColor = Colors.White };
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

        PageBody.Children.Add(FormField("HOẠT ĐỘNG", _activity));
        PageBody.Children.Add(FormField("NGÀY THỰC HIỆN", _date));
        PageBody.Children.Add(FormField("GHI CHÚ", _notes));
        if (!string.IsNullOrWhiteSpace(existing?.PhotoUrl))
            PageBody.Children.Add(FarmerUi.Card(FarmerUi.Label("Ảnh đính kèm hiện có sẽ được giữ nguyên.", 12, FarmerUi.Muted), padding: 12));
        PageBody.Children.Add(_feedback);
        PageBody.Children.Add(_save);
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
            var request = new JournalRequest(_date.Date ?? DateTime.Today, activity, _notes.Text?.Trim(), _existing?.PhotoUrl);
            if (_existing is null) await _farmerService.CreateJournalAsync(request);
            else await _farmerService.UpdateJournalAsync(_existing.Id, request);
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

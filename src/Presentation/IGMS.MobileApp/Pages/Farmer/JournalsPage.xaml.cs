using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class JournalsPage : ContentPage
{
    private readonly FarmerService _farmerService;
    private IReadOnlyList<FarmerJournal> _journals = [];

    public JournalsPage(FarmerService farmerService)
    {
        InitializeComponent();
        _farmerService = farmerService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    public async Task LoadAsync()
    {
        try
        {
            _journals = await _farmerService.GetJournalsAsync();
            JournalsList.ItemsSource = _journals;
            SummaryLabel.Text = _journals.Count == 0 ? "Chưa có ghi chép nào" : $"{_journals.Count} ghi chép gần nhất";
        }
        catch (Exception ex)
        {
            await (Application.Current?.MainPage ?? this).DisplayAlert("Nhật ký", ex.Message, "Đóng");
        }
        finally
        {
            PageRefresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object sender, EventArgs e) => await LoadAsync();
    private async void OnCreateClicked(object sender, EventArgs e) => await EditAsync(null);
    private async void OnEditClicked(object sender, EventArgs e) => await EditAsync(_journals.FirstOrDefault(j => j.Id == Convert.ToInt64(((Button)sender).CommandParameter)));

    private async Task EditAsync(FarmerJournal? existing)
    {
        var mainPage = Application.Current?.MainPage ?? this;
        var activity = await mainPage.DisplayPromptAsync("Nhật ký canh tác", "Hoạt động", initialValue: existing?.ActivityType, accept: "Tiếp tục", cancel: "Hủy", maxLength: 100);
        if (string.IsNullOrWhiteSpace(activity)) return;
        var notes = await mainPage.DisplayPromptAsync("Nhật ký canh tác", "Ghi chú", initialValue: existing?.Notes, accept: "Lưu", cancel: "Hủy");
        try
        {
            var request = new JournalRequest(existing?.EntryDate ?? DateTime.Now, activity.Trim(), notes, existing?.PhotoUrl);
            if (existing is null) await _farmerService.CreateJournalAsync(request); else await _farmerService.UpdateJournalAsync(existing.Id, request);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await (Application.Current?.MainPage ?? this).DisplayAlert("Không thể lưu", ex.Message, "Đóng");
        }
    }

    private async void OnDeleteClicked(object sender, EventArgs e)
    {
        var id = Convert.ToInt64(((Button)sender).CommandParameter);
        if (!await (Application.Current?.MainPage ?? this).DisplayAlert("Xóa ghi chép", "Bạn muốn xóa ghi chép này?", "Xóa", "Hủy")) return;
        try
        {
            await _farmerService.DeleteJournalAsync(id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await (Application.Current?.MainPage ?? this).DisplayAlert("Không thể xóa", ex.Message, "Đóng");
        }
    }
}

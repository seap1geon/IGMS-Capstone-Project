using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class JournalsPage : WorkspaceTabView
{
    private readonly FarmerService _farmerService;
    private IReadOnlyList<FarmerJournal> _journals = [];
    private readonly RefreshView PageRefresh;
    private readonly CollectionView JournalsList;
    private readonly Label SummaryLabel;

    public JournalsPage(FarmerService farmerService)
    {
        _farmerService = farmerService;
        BackgroundColor = FarmerUi.Surface;
        SummaryLabel = FarmerUi.Label("Ghi lại công việc thực địa", 13, FarmerUi.Muted);
        var add = new Button { Text = "+ Thêm", BackgroundColor = FarmerUi.Green, TextColor = Colors.White, CornerRadius = 10 };
        add.Clicked += OnCreateClicked;
        JournalsList = new CollectionView { SelectionMode = SelectionMode.None, Margin = new Thickness(20, 18, 20, 20), ItemTemplate = new DataTemplate(CreateJournalCard) };
        JournalsList.Header = new VerticalStackLayout
        {
            Spacing = 14, Padding = new Thickness(0, 0, 0, 14),
            Children =
            {
                new VerticalStackLayout { Spacing = 3, Children = { new Label { Text = "NHẬT KÝ CANH TÁC", FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = FarmerUi.GreenDark }, SummaryLabel } },
                new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 10,
                    Children = { FarmerUi.Card(FarmerUi.Label("Ghi nhanh hoạt động, quan sát và việc đã thực hiện tại vườn.", 13, Color.FromArgb("#315747")), Color.FromArgb("#B6E2CE"), 13), add } }
            }
        };
        Grid.SetColumn(add, 1);
        JournalsList.EmptyView = new VerticalStackLayout { Padding = 28, Spacing = 8, Children =
        {
            new Label { Text = "✎", FontSize = 36, TextColor = FarmerUi.Green, HorizontalTextAlignment = TextAlignment.Center },
            new Label { Text = "Chưa có ghi chép", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = FarmerUi.GreenDark, HorizontalTextAlignment = TextAlignment.Center },
            new Label { Text = "Thêm nhật ký đầu tiên để lưu lại công việc tại vườn.", TextColor = FarmerUi.Muted, HorizontalTextAlignment = TextAlignment.Center }
        } };
        PageRefresh = FarmerUi.Refresh(JournalsList, OnRefreshing);
        Content = PageRefresh;
    }

    private View CreateJournalCard()
    {
        var activity = FarmerUi.Label("", 18, FarmerUi.GreenDark, FontAttributes.Bold); activity.SetBinding(Label.TextProperty, nameof(FarmerJournal.ActivityType));
        var dateShort = FarmerUi.Label("", 13, FarmerUi.Green, FontAttributes.Bold); dateShort.SetBinding(Label.TextProperty, new Binding(nameof(FarmerJournal.EntryDate), stringFormat: "{0:dd/MM}"));
        var notes = FarmerUi.Label(""); notes.SetBinding(Label.TextProperty, nameof(FarmerJournal.Notes)); notes.LineBreakMode = LineBreakMode.WordWrap;
        var date = FarmerUi.Label("", 12, FarmerUi.Muted); date.SetBinding(Label.TextProperty, new Binding(nameof(FarmerJournal.EntryDate), stringFormat: "Thực hiện lúc {0:dd/MM/yyyy HH:mm}"));
        var edit = new Button { Text = "Chỉnh sửa", BackgroundColor = FarmerUi.GreenSoft, TextColor = FarmerUi.GreenDark, CornerRadius = 10 }; edit.Clicked += OnEditClicked; edit.SetBinding(Button.CommandParameterProperty, nameof(FarmerJournal.Id));
        var delete = new Button { Text = "Xóa", BackgroundColor = Color.FromArgb("#FCE9E7"), TextColor = Color.FromArgb("#B3261E"), CornerRadius = 10 }; delete.Clicked += OnDeleteClicked; delete.SetBinding(Button.CommandParameterProperty, nameof(FarmerJournal.Id));
        var title = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, Children = { activity, dateShort } }; Grid.SetColumn(dateShort, 1);
        var actions = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 10, Children = { edit, delete } }; Grid.SetColumn(delete, 1);
        return FarmerUi.Card(new VerticalStackLayout { Spacing = 7, Children = { title, notes, date, actions } }, padding: 16);
    }
    public override Task OnTabSelectedAsync() => LoadAsync();
    private async Task LoadAsync()
    {
        try
        {
            _journals = await _farmerService.GetJournalsAsync();
            JournalsList.ItemsSource = _journals;
            SummaryLabel.Text = _journals.Count == 0 ? "Chưa có ghi chép nào" : $"{_journals.Count} ghi chép gần nhất";
        }
        catch (Exception ex) { await WorkspaceDialogs.DisplayAlertAsync("Nhật ký", ex.Message, "Đóng"); }
        finally { PageRefresh.IsRefreshing = false; }
    }
    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();
    private async void OnCreateClicked(object? sender, EventArgs e) => await EditAsync(null);
    private async void OnEditClicked(object? sender, EventArgs e) => await EditAsync(_journals.FirstOrDefault(j => j.Id == Convert.ToInt64(((Button)sender!).CommandParameter)));
    private async Task EditAsync(FarmerJournal? existing)
    {
        var activity = await WorkspaceDialogs.DisplayPromptAsync("Nhật ký canh tác", "Hoạt động", initialValue: existing?.ActivityType, accept: "Tiếp tục", cancel: "Hủy", maxLength: 100);
        if (string.IsNullOrWhiteSpace(activity)) return;
        var notes = await WorkspaceDialogs.DisplayPromptAsync("Nhật ký canh tác", "Ghi chú", initialValue: existing?.Notes, accept: "Lưu", cancel: "Hủy");
        try
        {
            var request = new JournalRequest(existing?.EntryDate ?? DateTime.Now, activity.Trim(), notes, existing?.PhotoUrl);
            if (existing is null) await _farmerService.CreateJournalAsync(request); else await _farmerService.UpdateJournalAsync(existing.Id, request);
            await LoadAsync();
        }
        catch (Exception ex) { await WorkspaceDialogs.DisplayAlertAsync("Không thể lưu", ex.Message, "Đóng"); }
    }
    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        var id = Convert.ToInt64(((Button)sender!).CommandParameter);
        if (!await WorkspaceDialogs.DisplayAlertAsync("Xóa ghi chép", "Bạn muốn xóa ghi chép này?", "Xóa", "Hủy")) return;
        try { await _farmerService.DeleteJournalAsync(id); await LoadAsync(); } catch (Exception ex) { await WorkspaceDialogs.DisplayAlertAsync("Không thể xóa", ex.Message, "Đóng"); }
    }
}


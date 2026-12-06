namespace IGMS.MobileApp;

public sealed class FarmerAlertDetailsPage : FarmerSubPage
{
    private readonly Func<Task>? _resolve;
    private readonly Func<Task>? _snooze;
    private readonly Func<Task>? _reopen;

    public FarmerAlertDetailsPage(
        string title,
        string message,
        string severity,
        Color severityColor,
        Color severityBackground,
        string status,
        string device,
        string dateText,
        IReadOnlyList<string> history,
        string recommendation,
        bool isOpen,
        Func<Task>? resolve = null,
        Func<Task>? snooze = null,
        Func<Task>? reopen = null)
        : base("Chi tiết cảnh báo", "Thông tin sự cố và thao tác", "⚠️")
    {
        _resolve = resolve;
        _snooze = snooze;
        _reopen = reopen;

        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 7,
            Children = { FarmerUi.Label($"⚠️ {title}", 17, FarmerUi.Text, FontAttributes.Bold), FarmerUi.Label(message, 13, FarmerUi.Muted) }
        }, padding: 14));

        var statusRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
            Children =
            {
                FarmerUi.Label(severity, 13, severityColor, FontAttributes.Bold),
                FarmerUi.Label(status, 12, isOpen ? Color.FromArgb("#A04B00") : FarmerUi.GreenDark, FontAttributes.Bold)
            }
        };
        statusRow.SetColumn(statusRow.Children[1], 1);
        PageBody.Children.Add(FarmerUi.Card(statusRow, severityBackground, 12));

        var facts = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 9
        };
        facts.Add(Field("📡 THIẾT BỊ", device), 0, 0);
        facts.Add(Field("🧾 SỐ LẦN GHI NHẬN", history.Count.ToString()), 1, 0);
        PageBody.Children.Add(facts);
        PageBody.Children.Add(Field("THỜI GIAN", dateText));

        var historyList = new VerticalStackLayout { Spacing = 5 };
        foreach (var item in history) historyList.Children.Add(FarmerUi.Label(item, 12, FarmerUi.Muted));
        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children = { FarmerUi.Label("🕒 LỊCH SỬ", 11, FarmerUi.Muted, FontAttributes.Bold), historyList }
        }, padding: 12));
        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children = { FarmerUi.Label("🛠️ GỢI Ý KHẮC PHỤC", 11, FarmerUi.GreenDark, FontAttributes.Bold), FarmerUi.Label(recommendation, 13, FarmerUi.Text) }
        }, FarmerUi.GreenSoft, 12));

        var actionGrid = new Grid { ColumnSpacing = 8 };
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        if (isOpen) actionGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        if (isOpen)
        {
            actionGrid.Add(ActionButton("Xác nhận đã xử lý", FarmerUi.Green, Colors.White, _resolve), 0, 0);
            actionGrid.Add(ActionButton("Tạm ẩn 15 phút", FarmerUi.GreenSoft, FarmerUi.GreenDark, _snooze), 1, 0);
        }
        else
        {
            actionGrid.Add(ActionButton("Mở lại cảnh báo", Color.FromArgb("#F2F4F7"), FarmerUi.Text, _reopen), 0, 0);
        }
        PageBody.Children.Add(FarmerUi.Label("THAO TÁC CẢNH BÁO", 11, FarmerUi.Muted, FontAttributes.Bold));
        PageBody.Children.Add(actionGrid);
    }

    private static View Field(string label, string value) => FarmerUi.Card(new VerticalStackLayout
    {
        Spacing = 4,
        Children = { FarmerUi.Label(label, 9, FarmerUi.Muted, FontAttributes.Bold), FarmerUi.Label(value, 12, FarmerUi.Text, FontAttributes.Bold) }
    }, Color.FromArgb("#E7EEE8"), 10);

    private Button ActionButton(string text, Color background, Color foreground, Func<Task>? action)
    {
        var button = new Button
        {
            Text = text,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            TextColor = foreground,
            BackgroundColor = background,
            CornerRadius = 12,
            Padding = new Thickness(7, 12)
        };
        button.Clicked += async (_, _) =>
        {
            if (action is null) return;
            await action();
            await GoBackAsync();
        };
        return button;
    }
}

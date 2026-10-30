namespace IGMS.MobileApp;

public sealed class CollectionPage<T> : ContentPage
{
    private readonly Func<Task<List<T>>> _load;
    private readonly Func<T, (string Title, string Detail)> _display;
    private readonly CollectionView _list = new();
    private readonly Label _message = new() { TextColor = Colors.Gray };

    public CollectionPage(string heading, Func<Task<List<T>>> load, Func<T, (string Title, string Detail)> display)
    {
        _load = load; _display = display;
        var title = new Label { Text = heading, FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32") };
        _list.ItemTemplate = new DataTemplate(() =>
        {
            var itemTitle = new Label { FontSize = 18, FontAttributes = FontAttributes.Bold };
            var detail = new Label { TextColor = Colors.Gray, FontSize = 14 };
            itemTitle.SetBinding(Label.TextProperty, "Title"); detail.SetBinding(Label.TextProperty, "Detail");
            return new Frame { Padding = 14, Margin = new Thickness(0, 4), Content = new VerticalStackLayout { Spacing = 4, Children = { itemTitle, detail } } };
        });
        var refresh = new Button { Text = "Làm mới" }; refresh.Clicked += async (_, _) => await LoadAsync();
        Content = new Grid { Padding = 20, RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, RowSpacing = 10, Children = { title, _message, _list, refresh } };
        Grid.SetRow(_message, 1); Grid.SetRow(_list, 2); Grid.SetRow(refresh, 3);
    }

    protected override async void OnAppearing() { base.OnAppearing(); await LoadAsync(); }
    private async Task LoadAsync()
    {
        try
        {
            _message.Text = "Đang tải…";
            var items = await _load();
            _list.ItemsSource = items.Select(item => new DisplayItem(_display(item).Title, _display(item).Detail)).ToList();
            _message.Text = items.Count == 0 ? "Chưa có dữ liệu." : $"{items.Count} mục";
        }
        catch (Exception ex) { _message.Text = ex.Message; _list.ItemsSource = null; }
    }
    private sealed record DisplayItem(string Title, string Detail);
}

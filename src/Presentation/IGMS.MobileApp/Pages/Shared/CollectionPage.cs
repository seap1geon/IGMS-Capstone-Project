using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class CollectionPage<T> : ContentPage
{
    private readonly Func<Task<List<T>>> _load;
    private readonly Func<T, (string Title, string Detail)> _display;
    private readonly CollectionView _list = new() { SelectionMode = SelectionMode.None };
    private readonly Label _message = new() { TextColor = Color.FromArgb("#66756B"), FontSize = 13 };
    private readonly RefreshView _refresh;

    public CollectionPage(string heading, Func<Task<List<T>>> load, Func<T, (string Title, string Detail)> display)
    {
        _load = load;
        _display = display;
        BackgroundColor = Color.FromArgb("#F6F9F6");

        _list.Header = new VerticalStackLayout
        {
            Spacing = 5,
            Padding = new Thickness(0, 0, 0, 12),
            Children =
            {
                new Label { Text = "IGMS SMART FARM  ·  QUẢN TRỊ", FontSize = 10, FontAttributes = FontAttributes.Bold, CharacterSpacing = .8, TextColor = Color.FromArgb("#2E7D32") },
                new Label { Text = heading, FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                _message
            }
        };
        _list.EmptyView = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = 22,
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    new Label { Text = "Chưa có dữ liệu", FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20"), HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = "Các mục mới sẽ xuất hiện ở đây.", FontSize = 13, TextColor = Color.FromArgb("#66756B"), HorizontalTextAlignment = TextAlignment.Center }
                }
            }
        };
        _list.ItemTemplate = new DataTemplate(() =>
        {
            var itemTitle = new Label { FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") };
            var detail = new Label { TextColor = Color.FromArgb("#66756B"), FontSize = 13 };
            itemTitle.SetBinding(Label.TextProperty, "Title");
            detail.SetBinding(Label.TextProperty, "Detail");
            return new Border
            {
                Stroke = Color.FromArgb("#E0ECE0"),
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                BackgroundColor = Colors.White,
                Padding = 15,
                Margin = new Thickness(0, 0, 0, 10),
                Content = new VerticalStackLayout { Spacing = 5, Children = { itemTitle, detail } }
            };
        });

        _refresh = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = _list
        };
        _refresh.Refreshing += async (_, _) => await LoadAsync();
        _refresh.Margin = new Thickness(20, 18, 20, 20);
        Content = _refresh;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _refresh.IsRefreshing = true;
        _message.Text = "Đang tải…";
        try
        {
            var items = await _load();
            _list.ItemsSource = items.Select(item =>
            {
                var display = _display(item);
                return new DisplayItem(display.Title, display.Detail);
            }).ToList();
            _message.Text = items.Count == 0 ? "Chưa có mục nào." : $"{items.Count} mục · Kéo xuống để cập nhật";
        }
        catch (Exception)
        {
            _list.ItemsSource = null;
            _message.Text = "Không thể tải danh sách. Kéo xuống để thử lại.";
        }
        finally
        {
            _refresh.IsRefreshing = false;
        }
    }

    private sealed record DisplayItem(string Title, string Detail);
}

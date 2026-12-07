using System.Collections;
using System.Collections.ObjectModel;

namespace IGMS.MobileApp;

public abstract class WorkspaceTabView : ContentView
{
    public virtual Task OnTabSelectedAsync() => Task.CompletedTask;
    public virtual void OnTabDeselected() { }
}

/// <summary>Styled replacement for native option pickers, using the shared app action sheet.</summary>
public sealed class OptionSelector : ContentView
{
    private readonly Label _value = new() { FontSize = 14, VerticalTextAlignment = TextAlignment.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
    private readonly Border _border;
    private readonly ObservableCollection<string> _items = [];
    private List<object> _sourceItems = [];
    private IEnumerable? _itemsSource;
    private int _selectedIndex = -1;
    private string _title = "Choose an option";
    private Binding? _itemDisplayBinding;

    public OptionSelector()
    {
        var dark = Services.MobileThemeStyler.IsDarkMode;
        var surface = Color.FromArgb(dark ? "#202920" : "#FFFFFF");
        var text = Color.FromArgb(dark ? "#F1F5F9" : "#172D25");
        var muted = Color.FromArgb(dark ? "#A7B5AA" : "#66756B");
        var line = Color.FromArgb(dark ? "#3A493D" : "#DCE7DC");
        _value.TextColor = text;
        var content = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(32) },
            ColumnSpacing = 4,
            Children =
            {
                _value,
                WorkspaceDialogs.DownChevron(muted)
            }
        };
        content.SetColumn(content.Children[1], 1);
        _border = new Border
        {
            Stroke = line,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            BackgroundColor = surface,
            HeightRequest = 48,
            MinimumHeightRequest = 48,
            Padding = new Thickness(12, 7),
            Content = content
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await OpenOptionsAsync();
        _border.GestureRecognizers.Add(tap);
        Content = _border;
        _items.CollectionChanged += (_, _) =>
        {
            if (_itemsSource is null && _selectedIndex >= _items.Count)
                SelectedIndex = -1;
            else
                RefreshValue();
        };
        RefreshValue();
    }

    public IList<string> Items => _items;
    public string Title { get => _title; set { _title = value; RefreshValue(); } }
    public double FontSize { get => _value.FontSize; set => _value.FontSize = value; }
    public Color TextColor { get => _value.TextColor; set => _value.TextColor = value; }
    public Color TitleColor { get; set; } = Colors.Gray;
    public bool Borderless
    {
        get => _border.StrokeThickness == 0;
        set
        {
            _border.StrokeThickness = value ? 0 : 1;
            _border.BackgroundColor = value ? Colors.Transparent : Color.FromArgb(Services.MobileThemeStyler.IsDarkMode ? "#202920" : "#FFFFFF");
            _border.Padding = value ? new Thickness(0) : new Thickness(12, 7);
        }
    }
    public Binding? ItemDisplayBinding
    {
        get => _itemDisplayBinding;
        set { _itemDisplayBinding = value; RefreshValue(); }
    }
    public IEnumerable? ItemsSource
    {
        get => _itemsSource;
        set
        {
            _itemsSource = value;
            _sourceItems = value?.Cast<object>().ToList() ?? [];
            if (_selectedIndex >= _sourceItems.Count) SelectedIndex = -1;
            else RefreshValue();
        }
    }
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var count = CurrentCount;
            var next = value >= 0 && value < count ? value : -1;
            if (_selectedIndex == next) return;
            _selectedIndex = next;
            RefreshValue();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    public object? SelectedItem
    {
        get => _itemsSource is not null
            ? (_selectedIndex >= 0 && _selectedIndex < _sourceItems.Count ? _sourceItems[_selectedIndex] : null)
            : (_selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null);
        set
        {
            var index = value is null ? -1 : CurrentItems.ToList().FindIndex(item => Equals(item, value));
            SelectedIndex = index;
        }
    }
    public event EventHandler? SelectedIndexChanged;

    private IEnumerable<object> CurrentItems => _itemsSource is not null ? _sourceItems : _items.Cast<object>();
    private int CurrentCount => _itemsSource is not null ? _sourceItems.Count : _items.Count;

    private string DisplayText(object item)
    {
        if (_itemDisplayBinding?.Path is { Length: > 0 } path)
        {
            object? current = item;
            foreach (var segment in path.Split('.'))
            {
                if (current is null) break;
                current = current.GetType().GetProperty(segment)?.GetValue(current);
            }
            if (current is not null) return current.ToString() ?? string.Empty;
        }
        return item.ToString() ?? string.Empty;
    }

    private void RefreshValue()
    {
        var items = CurrentItems.ToList();
        _value.Text = _selectedIndex >= 0 && _selectedIndex < items.Count ? DisplayText(items[_selectedIndex]) : _title;
        _value.TextColor = _selectedIndex >= 0 && _selectedIndex < items.Count
            ? Color.FromArgb(Services.MobileThemeStyler.IsDarkMode ? "#F1F5F9" : "#172D25")
            : TitleColor;
    }

    private async Task OpenOptionsAsync()
    {
        if (!IsEnabled || CurrentCount == 0) return;
        var labels = CurrentItems.Select(DisplayText).ToList();
        var index = await WorkspaceDialogs.DisplayOptionIndexAsync(_title, labels);
        if (index.HasValue) SelectedIndex = index.Value;
    }
}

/// <summary>Rounded, consistently sized search field without platform-specific underlines.</summary>
public sealed class StyledSearchField : ContentView
{
    private readonly Entry _entry;

    public StyledSearchField()
    {
        var dark = Services.MobileThemeStyler.IsDarkMode;
        var surface = Color.FromArgb(dark ? "#202920" : "#FFFFFF");
        var text = Color.FromArgb(dark ? "#F1F5F9" : "#172D25");
        var muted = Color.FromArgb(dark ? "#A7B5AA" : "#66756B");
        var line = Color.FromArgb(dark ? "#3A493D" : "#DCE7DC");
        _entry = new Entry
        {
            FontSize = 14,
            TextColor = text,
            PlaceholderColor = muted,
            BackgroundColor = Colors.Transparent,
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing,
            VerticalTextAlignment = TextAlignment.Center,
            Margin = 0
        };
        _entry.TextChanged += (_, args) => TextChanged?.Invoke(this, args);

        var content = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10,
            Children =
            {
                new Label { Text = "⌕", FontSize = 25, TextColor = muted, VerticalTextAlignment = TextAlignment.Center },
                _entry
            }
        };
        content.SetColumn(_entry, 1);
        Content = new Border
        {
            Stroke = line,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            BackgroundColor = surface,
            HeightRequest = 48,
            MinimumHeightRequest = 48,
            Padding = new Thickness(12, 0),
            Content = content
        };
    }

    public string? Text { get => _entry.Text; set => _entry.Text = value; }
    public string Placeholder { get => _entry.Placeholder; set => _entry.Placeholder = value; }
    public double FontSize { get => _entry.FontSize; set => _entry.FontSize = value; }
    public event EventHandler<TextChangedEventArgs>? TextChanged;
}

public static class WorkspaceDialogs
{
    private sealed class LoadingPromptState(View pageContent, Grid root, Label message)
    {
        public View PageContent { get; } = pageContent;
        public Grid Root { get; } = root;
        public Label Message { get; } = message;
        public int Count { get; set; } = 1;
    }

    private static readonly Dictionary<ContentPage, LoadingPromptState> LoadingPrompts = [];

    private static Page Host => Application.Current?.MainPage is NavigationPage navigation
        ? navigation.CurrentPage
        : Application.Current?.MainPage ?? throw new InvalidOperationException("Không tìm thấy màn hình đang hoạt động.");

    public static Task DisplayAlertAsync(string title, string message, string cancel) => Host.DisplayAlert(title, message, cancel);
    public static Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel) => Host.DisplayAlert(title, message, accept, cancel);

    public static async Task RunWithLoadingAsync(string message, Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var page = await MainThread.InvokeOnMainThreadAsync(() => BeginLoadingPrompt(message));
        try
        {
            await operation();
        }
        finally
        {
            await MainThread.InvokeOnMainThreadAsync(() => EndLoadingPrompt(page));
        }
    }

    public static async Task<T> RunWithLoadingAsync<T>(string message, Func<Task<T>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var page = await MainThread.InvokeOnMainThreadAsync(() => BeginLoadingPrompt(message));
        try
        {
            return await operation();
        }
        finally
        {
            await MainThread.InvokeOnMainThreadAsync(() => EndLoadingPrompt(page));
        }
    }

    private static ContentPage? BeginLoadingPrompt(string message)
    {
        if (Host is not ContentPage page) return null;
        if (LoadingPrompts.TryGetValue(page, out var existing))
        {
            existing.Count++;
            existing.Message.Text = message;
            return page;
        }

        var original = page.Content;
        if (original is null) return null;

        var loadingMessage = new Label
        {
            Text = message,
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = FarmerUi.Text,
            HorizontalTextAlignment = TextAlignment.Center
        };
        var prompt = new Border
        {
            Stroke = Color.FromArgb("#DDE8DE"),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(22, 20),
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            WidthRequest = 220,
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                HorizontalOptions = LayoutOptions.Center,
                Children =
                {
                    new ActivityIndicator
                    {
                        IsRunning = true,
                        IsVisible = true,
                        Color = FarmerUi.Green,
                        WidthRequest = 34,
                        HeightRequest = 34,
                        HorizontalOptions = LayoutOptions.Center
                    },
                    loadingMessage
                }
            }
        };
        var overlay = new Grid
        {
            BackgroundColor = Color.FromArgb("#660E1A10"),
            Padding = new Thickness(24),
            InputTransparent = false,
            Children = { prompt }
        };
        page.Content = null;
        LoadingPromptState? state = null;
        try
        {
            var root = new Grid { Children = { original, overlay } };
            state = new LoadingPromptState(original, root, loadingMessage);
            LoadingPrompts.Add(page, state);
            page.Content = root;
            return page;
        }
        catch
        {
            if (state is not null)
            {
                LoadingPrompts.Remove(page);
                state.Root.Children.Remove(original);
            }
            page.Content = original;
            throw;
        }
    }

    private static void EndLoadingPrompt(ContentPage? page)
    {
        if (page is null || !LoadingPrompts.TryGetValue(page, out var state)) return;
        state.Count--;
        if (state.Count > 0) return;

        state.Root.Children.Remove(state.PageContent);
        if (ReferenceEquals(page.Content, state.Root))
            page.Content = state.PageContent;
        LoadingPrompts.Remove(page);
    }

    public static Grid DownChevron(Color color)
    {
        var chevron = new Grid
        {
            WidthRequest = 32,
            HeightRequest = 32,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };
        chevron.Add(new Microsoft.Maui.Controls.Shapes.Path
        {
            Data = new Microsoft.Maui.Controls.Shapes.PathGeometry
            {
                Figures =
                {
                    new Microsoft.Maui.Controls.Shapes.PathFigure
                    {
                        StartPoint = new Point(1, 2),
                        Segments =
                        {
                            new Microsoft.Maui.Controls.Shapes.LineSegment(new Point(6, 7)),
                            new Microsoft.Maui.Controls.Shapes.LineSegment(new Point(11, 2))
                        }
                    }
                }
            },
            Stroke = color,
            StrokeThickness = 1.7,
            StrokeLineCap = Microsoft.Maui.Controls.Shapes.PenLineCap.Round,
            StrokeLineJoin = Microsoft.Maui.Controls.Shapes.PenLineJoin.Round,
            Aspect = Microsoft.Maui.Controls.Stretch.Uniform,
            WidthRequest = 12,
            HeightRequest = 10,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        });
        return chevron;
    }

    public static Border CreateSelectionField(string label, Label value, Func<Task> onTap)
    {
        var dark = Services.MobileThemeStyler.IsDarkMode;
        var surface = Color.FromArgb(dark ? "#202920" : "#FFFFFF");
        var text = Color.FromArgb(dark ? "#F1F5F9" : "#172D25");
        var muted = Color.FromArgb(dark ? "#A7B5AA" : "#66756B");
        var line = Color.FromArgb(dark ? "#3A493D" : "#DCE7DC");
        value.TextColor = text;

        var content = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(32) },
            ColumnSpacing = 4
        };
        content.Add(new VerticalStackLayout
        {
            Spacing = 5,
            Children =
            {
                new Label { Text = label, FontSize = 12, TextColor = muted },
                value
            }
        }, 0, 0);
        content.Add(DownChevron(muted), 1, 0);

        var field = new Border
        {
            Stroke = line,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            BackgroundColor = surface,
            Padding = new Thickness(14, 11),
            Content = content
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            try { await onTap(); }
            catch (Exception exception) { await DisplayAlertAsync("Không thực hiện được", exception.Message, "Đóng"); }
        };
        field.GestureRecognizers.Add(tap);
        return field;
    }

    public static async Task<string?> ChooseOptionAsync(string title, IReadOnlyList<string> options)
    {
        if (options.Count == 0) return null;
        var choice = await DisplayActionSheetAsync(title, "Hủy", null, options.ToArray());
        return choice == "Hủy" ? null : choice;
    }

    public static async Task<int?> DisplayOptionIndexAsync(string title, IReadOnlyList<string> options)
    {
        if (options.Count == 0) return null;
        var choices = options.Select((label, index) => (label, index.ToString())).ToList();
        var choice = await DisplayChoiceSheetAsync(title, "Hủy", null, choices);
        return int.TryParse(choice, out var index) ? index : null;
    }

    public static Task<string> DisplayActionSheetAsync(string title, string cancel, string? destruction, params string[] buttons) =>
        DisplayChoiceSheetAsync(title, cancel, destruction, buttons.Select(label => (label, label)).ToList());

    private static async Task<string> DisplayChoiceSheetAsync(string title, string cancel, string? destruction, IReadOnlyList<(string Label, string Value)> buttons)
    {
        if (Host is not ContentPage page || page.Content is not { } originalContent)
            throw new InvalidOperationException("The styled option dialog requires an active content page.");

        var dark = Services.MobileThemeStyler.IsDarkMode;
        var surface = Color.FromArgb(dark ? "#202920" : "#FFFFFF");
        var soft = Color.FromArgb(dark ? "#29352B" : "#F6F9F6");
        var text = Color.FromArgb(dark ? "#F1F5F9" : "#172D25");
        var muted = Color.FromArgb(dark ? "#A7B5AA" : "#66756B");
        var line = Color.FromArgb(dark ? "#3A493D" : "#DCE7DC");
        var primary = Color.FromArgb(dark ? "#86D39A" : "#1B5E20");
        var danger = Color.FromArgb(dark ? "#FF9A91" : "#B42318");
        var dangerSoft = Color.FromArgb(dark ? "#432A29" : "#FEF2F2");

        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Close(string choice) => completion.TrySetResult(choice);

        var options = new VerticalStackLayout { Spacing = 0 };
        foreach (var (label, value, index) in buttons.Select((button, index) => (button.Label, button.Value, index)))
        {
            if (index > 0) options.Children.Add(new BoxView { HeightRequest = 1, Color = line, Margin = new Thickness(4, 0) });
            options.Children.Add(CreateActionOption(label, primary, soft, text, () => Close(value)));
        }
        if (!string.IsNullOrWhiteSpace(destruction))
        {
            if (options.Children.Count > 0) options.Children.Add(new BoxView { HeightRequest = 1, Color = line, Margin = new Thickness(4, 0) });
            options.Children.Add(CreateActionOption(destruction, danger, dangerSoft, danger, () => Close(destruction)));
        }

        var content = new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                new Label
                {
                    Text = title,
                    FontSize = 17,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = text,
                    LineBreakMode = LineBreakMode.WordWrap,
                    Margin = new Thickness(4, 2, 4, 2)
                },
                new BoxView { HeightRequest = 1, Color = line },
                new ScrollView { Content = options, MaximumHeightRequest = 420 },
                new BoxView { HeightRequest = 1, Color = line },
                CreateActionOption(cancel, muted, soft, text, () => Close(cancel), outlined: true)
            }
        };
        var sheet = new Border
        {
            Stroke = line,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 },
            BackgroundColor = surface,
            Padding = new Thickness(16),
            Content = content,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.End,
            MaximumWidthRequest = 560
        };
        var backdrop = new Button
        {
            BackgroundColor = Colors.Transparent,
            BorderWidth = 0,
            Text = string.Empty,
            Padding = 0
        };
        backdrop.Clicked += (_, _) => Close(cancel);
        var overlay = new Grid
        {
            BackgroundColor = Color.FromArgb("#800E1A10"),
            Padding = new Thickness(14, 0, 14, 14),
            Children = { backdrop, sheet }
        };
        page.Content = null;
        var root = new Grid { Children = { originalContent, overlay } };
        page.Content = root;
        try
        {
            return await completion.Task;
        }
        finally
        {
            root.Children.Remove(originalContent);
            page.Content = originalContent;
        }
    }

    private static Button CreateActionOption(string label, Color border, Color background, Color foreground, Action select, bool outlined = false)
    {
        var button = new Button
        {
            Text = label,
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = foreground,
            BackgroundColor = outlined ? Colors.Transparent : background,
            BorderColor = border,
            BorderWidth = outlined ? 1 : 0,
            CornerRadius = 12,
            Padding = new Thickness(14, 10),
            MinimumHeightRequest = 48,
            HorizontalOptions = LayoutOptions.Fill,
            LineBreakMode = LineBreakMode.WordWrap
        };
        button.Clicked += (_, _) => select();
        return button;
    }
    public static Task<string?> DisplayPromptAsync(string title, string message, string? initialValue = null, string accept = "Đồng ý", string cancel = "Hủy", int maxLength = -1) =>
        Host.DisplayPromptAsync(title, message, initialValue: initialValue, accept: accept, cancel: cancel, maxLength: maxLength);
    public static Task PushPageAsync(Page page) => Services.MobileThemeStyler.PushAsync(Host.Navigation, page);

    public static async Task<string?> ShowCardAsync(ContentView host, string title, View body, IReadOnlyList<WorkspaceDialogAction> actions, string? actionSectionTitle = null, bool inlineActions = false)
    {
        var originalContent = host.Content;
        host.Content = null;

        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Close(string? result) => completion.TrySetResult(result);

        var heading = new Label
        {
            Text = title,
            FontSize = 19,
            FontAttributes = FontAttributes.Bold,
            TextColor = FarmerUi.GreenDark,
            VerticalTextAlignment = TextAlignment.Center
        };
        var closeButton = new Button
        {
            Text = "×",
            FontSize = 24,
            TextColor = FarmerUi.Muted,
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(8, 0),
            WidthRequest = 42,
            HeightRequest = 42,
            VerticalOptions = LayoutOptions.Center
        };
        closeButton.Clicked += (_, _) => Close(null);

        var header = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { heading, closeButton }
        };
        header.SetColumn(closeButton, 1);

        View actionArea;
        if (inlineActions)
        {
            var actionGrid = new Grid { ColumnSpacing = 8 };
            foreach (var _ in actions) actionGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            for (var index = 0; index < actions.Count; index++)
            {
                var action = actions[index];
                var button = CreateActionButton(action, Close);
                actionGrid.Children.Add(button);
                actionGrid.SetColumn(button, index);
            }
            actionArea = actionGrid;
        }
        else
        {
            var actionStack = new VerticalStackLayout { Spacing = 8 };
            foreach (var action in actions) actionStack.Children.Add(CreateActionButton(action, Close));
            actionArea = actionStack;
        }

        var actionSection = new VerticalStackLayout { Spacing = 8 };
        if (!string.IsNullOrWhiteSpace(actionSectionTitle))
            actionSection.Children.Add(FarmerUi.Label(actionSectionTitle.ToUpperInvariant(), 11, FarmerUi.Muted, FontAttributes.Bold));
        actionSection.Children.Add(actionArea);

        var cardContent = new VerticalStackLayout
        {
            Spacing = 14,
            Children =
            {
                header,
                new BoxView { HeightRequest = 1, BackgroundColor = Color.FromArgb("#E6EEE7") },
                new ScrollView { Content = body, MaximumHeightRequest = 440 },
                actionSection
            }
        };
        var card = new Border
        {
            Stroke = Color.FromArgb("#D9E7DC"),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(18),
            Content = cardContent,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center,
            MaximumWidthRequest = 540
        };
        var overlay = new Grid
        {
            BackgroundColor = Color.FromArgb("#800E1A10"),
            Padding = new Thickness(18),
            Children = { card }
        };
        var root = new Grid();
        if (originalContent is not null) root.Children.Add(originalContent);
        root.Children.Add(overlay);
        host.Content = root;

        try
        {
            return await completion.Task;
        }
        finally
        {
            if (originalContent is not null) root.Children.Remove(originalContent);
            host.Content = originalContent;
        }
    }

    private static Button CreateActionButton(WorkspaceDialogAction action, Action<string?> close)
    {
        var button = new Button
        {
            Text = action.Text,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            TextColor = action.TextColor,
            BackgroundColor = action.BackgroundColor,
            CornerRadius = 12,
            Padding = new Thickness(8, 11),
            HorizontalOptions = LayoutOptions.Fill
        };
        button.Clicked += (_, _) => close(action.Text);
        return button;
    }
}

public sealed record WorkspaceDialogAction(string Text, Color BackgroundColor, Color TextColor);

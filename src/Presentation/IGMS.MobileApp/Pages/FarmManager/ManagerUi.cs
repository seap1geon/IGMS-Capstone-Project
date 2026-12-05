using System.Globalization;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

/// <summary>
/// Thành phần giao diện dùng chung cho các màn hình FarmManager trên điện thoại:
/// card phẳng viền mảnh, chip trạng thái nền nhạt, nút cao 38, cùng bảng màu trạng thái với WebAdmin.
/// </summary>
public static class ManagerUi
{
    public static readonly Color Primary = Color.FromArgb("#1B5E20");
    public static readonly Color PrimaryButton = Color.FromArgb("#2E7D32");
    public static readonly Color PrimarySoft = Color.FromArgb("#E8F5E9");
    public static readonly Color Text = Color.FromArgb("#0F172A");
    public static readonly Color Muted = Color.FromArgb("#64748B");
    public static readonly Color Line = Color.FromArgb("#E2E8F0");
    public static readonly Color PageBackground = Color.FromArgb("#F6F9F6");
    public static readonly Color HeaderRow = Color.FromArgb("#F8FAFC");

    public static readonly Color Ok = Color.FromArgb("#059669");
    public static readonly Color OkSoft = Color.FromArgb("#ECFDF5");
    public static readonly Color Warn = Color.FromArgb("#D97706");
    public static readonly Color WarnSoft = Color.FromArgb("#FFFBEB");
    public static readonly Color Danger = Color.FromArgb("#DC2626");
    public static readonly Color DangerSoft = Color.FromArgb("#FEF2F2");
    public static readonly Color Info = Color.FromArgb("#0284C7");
    public static readonly Color InfoSoft = Color.FromArgb("#F0F9FF");
    public static readonly Color Gray = Color.FromArgb("#64748B");
    public static readonly Color GraySoft = Color.FromArgb("#F1F5F9");

    public static readonly CultureInfo Vi = new("vi-VN");

    public enum Tone { Ok, Warn, Danger, Info, Gray }

    public static (Color Fg, Color Bg) Colors(Tone tone) => tone switch
    {
        Tone.Ok => (Ok, OkSoft),
        Tone.Warn => (Warn, WarnSoft),
        Tone.Danger => (Danger, DangerSoft),
        Tone.Info => (Info, InfoSoft),
        _ => (Gray, GraySoft)
    };

    public static Border Card(View content, double padding = 14) => new()
    {
        Stroke = Line,
        StrokeThickness = 1,
        BackgroundColor = Microsoft.Maui.Graphics.Colors.White,
        StrokeShape = new RoundRectangle { CornerRadius = 12 },
        Padding = new Thickness(padding),
        Content = content
    };

    public static Label Title(string text, double size = 16) => new()
    {
        Text = text,
        FontSize = size,
        FontAttributes = FontAttributes.Bold,
        TextColor = Text,
        LineBreakMode = LineBreakMode.TailTruncation
    };

    public static Label Body(string text, double size = 14) => new()
    {
        Text = text,
        FontSize = size,
        TextColor = Text,
        LineBreakMode = LineBreakMode.WordWrap
    };

    public static Label Caption(string text, double size = 12.5) => new()
    {
        Text = text,
        FontSize = size,
        TextColor = Muted,
        LineBreakMode = LineBreakMode.WordWrap
    };

    public static Border SelectionField(string label, Label value, Func<Task> onTap) =>
        WorkspaceDialogs.CreateSelectionField(label, value, onTap);

    public static Label SectionLabel(string text) => new()
    {
        Text = text.ToUpper(Vi),
        FontSize = 11,
        FontAttributes = FontAttributes.Bold,
        TextColor = Muted,
        CharacterSpacing = 0.6,
        Margin = new Thickness(2, 6, 0, 0)
    };

    public static Border Chip(string text, Tone tone)
    {
        var (fg, bg) = Colors(tone);
        return new Border
        {
            Stroke = Microsoft.Maui.Graphics.Colors.Transparent,
            BackgroundColor = bg,
            StrokeShape = new RoundRectangle { CornerRadius = 999 },
            Padding = new Thickness(9, 3),
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Start,
            Content = new Label
            {
                Text = text,
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                TextColor = fg,
                LineBreakMode = LineBreakMode.TailTruncation
            }
        };
    }

    public static FlexLayout ChipRow(params View[] chips)
    {
        var row = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center };
        foreach (var chip in chips)
        {
            chip.Margin = new Thickness(0, 0, 6, 6);
            row.Children.Add(chip);
        }
        return row;
    }

    public static Button PrimaryBtn(string text, Func<Task> action) => MakeButton(text, action, PrimaryButton, Microsoft.Maui.Graphics.Colors.White, null);
    public static Button SecondaryBtn(string text, Func<Task> action) => MakeButton(text, action, Microsoft.Maui.Graphics.Colors.White, Text, Line);
    public static Button OutlineBtn(string text, Func<Task> action) => MakeButton(text, action, OkSoft, Ok, Color.FromArgb("#A7F3D0"));
    public static Button DangerBtn(string text, Func<Task> action) => MakeButton(text, action, DangerSoft, Danger, Color.FromArgb("#FECACA"));

    private static Button MakeButton(string text, Func<Task> action, Color background, Color foreground, Color? border)
    {
        var button = new Button
        {
            Text = text,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = background,
            TextColor = foreground,
            CornerRadius = 8,
            HeightRequest = 38,
            Padding = new Thickness(12, 0),
            BorderColor = border ?? Microsoft.Maui.Graphics.Colors.Transparent,
            BorderWidth = border == null ? 0 : 1
        };
        button.Clicked += async (_, _) =>
        {
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            try
            {
                await WorkspaceDialogs.RunWithLoadingAsync("Đang xử lý…", action);
            }
            catch (Exception exception)
            {
                await ShowErrorAsync(exception);
            }
            finally
            {
                button.IsEnabled = true;
            }
        };
        return button;
    }

    public static View Empty(string title, string message) => Card(new VerticalStackLayout
    {
        Spacing = 6,
        Padding = new Thickness(0, 10),
        HorizontalOptions = LayoutOptions.Center,
        Children =
        {
            new Border
            {
                WidthRequest = 44,
                HeightRequest = 44,
                Stroke = Microsoft.Maui.Graphics.Colors.Transparent,
                BackgroundColor = GraySoft,
                StrokeShape = new RoundRectangle { CornerRadius = 22 },
                HorizontalOptions = LayoutOptions.Center,
                Content = new Label { Text = "i", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Gray, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }
            },
            new Label { Text = title, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Text, HorizontalTextAlignment = TextAlignment.Center },
            new Label { Text = message, FontSize = 12.5, TextColor = Muted, HorizontalTextAlignment = TextAlignment.Center }
        }
    });

    /// <summary>Thẻ KPI: nhãn in hoa, số lớn kèm đơn vị, một dòng mô tả.</summary>
    public static View Kpi(string label, string value, string unit, string note, Tone tone = Tone.Gray)
    {
        var (fg, _) = Colors(tone);
        return Card(new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new Label { Text = label.ToUpper(Vi), FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Muted, CharacterSpacing = 0.5, LineBreakMode = LineBreakMode.TailTruncation },
                new HorizontalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new Label { Text = value, FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Text },
                        new Label { Text = unit, FontSize = 12, TextColor = Muted, VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 0, 4) }
                    }
                },
                new BoxView { HeightRequest = 3, CornerRadius = 2, Color = fg, WidthRequest = 28, HorizontalOptions = LayoutOptions.Start },
                new Label { Text = note, FontSize = 12, TextColor = Muted, LineBreakMode = LineBreakMode.WordWrap }
            }
        }, 12);
    }

    /// <summary>Lưới 2 cột cho thẻ KPI.</summary>
    public static Grid TwoColumns(IReadOnlyList<View> items)
    {
        var grid = new Grid
        {
            ColumnSpacing = 10,
            RowSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        for (var i = 0; i < items.Count; i++)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Add(items[i], i % 2, i / 2);
        }
        return grid;
    }

    public static View Field(string label, View input, string? hint = null)
    {
        var stack = new VerticalStackLayout
        {
            Spacing = 4,
            Children = { new Label { Text = label, FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = Text } }
        };
        stack.Children.Add(new Border
        {
            Stroke = Line,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            BackgroundColor = Microsoft.Maui.Graphics.Colors.White,
            Padding = new Thickness(10, 0),
            Content = input
        });
        if (!string.IsNullOrWhiteSpace(hint)) stack.Children.Add(Caption(hint, 11.5));
        return stack;
    }

    public static Entry NumberEntry(double value, string format = "0.#") => new()
    {
        Text = value.ToString(format, CultureInfo.InvariantCulture),
        Keyboard = Keyboard.Numeric,
        FontSize = 14,
        TextColor = Text
    };

    public static bool TryReadDouble(Entry entry, out double value) =>
        double.TryParse((entry.Text ?? string.Empty).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    public static bool TryReadInt(Entry entry, out int value) =>
        int.TryParse((entry.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    public static View SwitchRow(string title, string? subtitle, Switch toggle)
    {
        var text = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, Children = { Title(title, 14) } };
        if (!string.IsNullOrWhiteSpace(subtitle)) text.Children.Add(Caption(subtitle, 12));
        toggle.OnColor = Ok;
        toggle.VerticalOptions = LayoutOptions.Center;
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
        grid.Add(text, 0, 0);
        grid.Add(toggle, 1, 0);
        return grid;
    }

    /// <summary>Dòng "nhãn — giá trị" nhỏ trong card.</summary>
    public static View Stat(string label, string value)
    {
        return new VerticalStackLayout
        {
            Spacing = 1,
            Children =
            {
                new Label { Text = label.ToUpper(Vi), FontSize = 10.5, FontAttributes = FontAttributes.Bold, TextColor = Muted, CharacterSpacing = 0.4 },
                new Label { Text = value, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Text }
            }
        };
    }

    public static Grid StatRow(params (string Label, string Value)[] items)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        for (var i = 0; i < items.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            grid.Add(Stat(items[i].Label, items[i].Value), i, 0);
        }
        return grid;
    }

    public static string LocalTime(DateTime value, string format = "HH:mm dd/MM")
    {
        var utc = value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value;
        return utc.ToLocalTime().ToString(format, Vi);
    }

    public static string Number(double? value, string format = "0.#") =>
        value.HasValue ? value.Value.ToString(format, Vi) : "--";

    public static string Duration(int seconds) => seconds >= 60
        ? (seconds % 60 == 0 ? $"{seconds / 60} phút" : $"{seconds / 60} phút {seconds % 60} giây")
        : $"{seconds} giây";

    #region Menu "⋮", nút nổi (FAB)

    /// <summary>Một mục trong menu thao tác của card hoặc trang.</summary>
    public sealed record MenuAction(string Label, Func<Task> Run, bool Destructive = false);

    /// <summary>
    /// Nút "⋮" mở menu thao tác (sửa, xóa...). Thao tác ít dùng được giấu vào menu thay vì bày nút trên mọi card,
    /// giống cách các ứng dụng quản lý phổ biến hiện nay trình bày.
    /// </summary>
    public static Button MoreButton(string title, Func<IReadOnlyList<MenuAction>> actions, bool onDark = false)
    {
        var button = new Button
        {
            Text = "⋮",
            FontSize = 20,
            FontAttributes = FontAttributes.Bold,
            WidthRequest = 40,
            HeightRequest = 36,
            Padding = new Thickness(0),
            CornerRadius = 18,
            BackgroundColor = onDark ? Color.FromArgb("#2E7D32") : Microsoft.Maui.Graphics.Colors.Transparent,
            TextColor = onDark ? Microsoft.Maui.Graphics.Colors.White : Muted,
            BorderWidth = 0,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center
        };
        button.Clicked += async (_, _) =>
        {
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            try
            {
                await ShowMenuAsync(title, actions());
            }
            finally
            {
                button.IsEnabled = true;
            }
        };
        return button;
    }

    /// <summary>Hiện menu thao tác (action sheet) và chạy mục được chọn; mục xóa hiện màu đỏ.</summary>
    public static async Task ShowMenuAsync(string title, IReadOnlyList<MenuAction> actions)
    {
        if (Host is null || actions.Count == 0) return;
        var destructive = actions.FirstOrDefault(action => action.Destructive);
        var normal = actions.Where(action => !action.Destructive).Select(action => action.Label).ToArray();
        var choice = await WorkspaceDialogs.DisplayActionSheetAsync(title, "Hủy", destructive?.Label, normal);
        var picked = actions.FirstOrDefault(action => action.Label == choice);
        if (picked == null) return;
        try
        {
            await picked.Run();
        }
        catch (Exception exception)
        {
            await ShowErrorAsync(exception);
        }
    }

    /// <summary>Nút tròn "+" nổi ở góc dưới phải cho thao tác thêm mới.</summary>
    public static Button Fab(Func<Task> onTap)
    {
        var fab = new Button
        {
            Text = "+",
            FontSize = 28,
            WidthRequest = 56,
            HeightRequest = 56,
            CornerRadius = 28,
            Padding = new Thickness(0, 0, 0, 4),
            BackgroundColor = PrimaryButton,
            TextColor = Microsoft.Maui.Graphics.Colors.White,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.End,
            Margin = new Thickness(0, 0, 18, 18),
            Shadow = new Shadow
            {
                Brush = new SolidColorBrush(Microsoft.Maui.Graphics.Colors.Black),
                Opacity = 0.25f,
                Radius = 10,
                Offset = new Point(0, 4)
            }
        };
        fab.Clicked += async (_, _) =>
        {
            if (!fab.IsEnabled) return;
            fab.IsEnabled = false;
            try
            {
                await onTap();
            }
            catch (Exception exception)
            {
                await ShowErrorAsync(exception);
            }
            finally
            {
                fab.IsEnabled = true;
            }
        };
        return fab;
    }

    /// <summary>Đặt nút nổi đè lên nội dung (nội dung vẫn cuộn bình thường bên dưới).</summary>
    public static Grid Overlay(View content, View floating)
    {
        var grid = new Grid();
        grid.Add(content);
        grid.Add(floating);
        return grid;
    }

    /// <summary>Thêm một nút vào bên phải thanh tiêu đề có sẵn (Border chứa nội dung tiêu đề).</summary>
    public static void AddTrailing(Border bar, View trailing)
    {
        var inner = bar.Content;
        bar.Content = null;
        var grid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        if (inner != null) grid.Add(inner, 0, 0);
        grid.Add(trailing, 1, 0);
        bar.Content = grid;
    }

    /// <summary>Hàng tiêu đề card: nội dung bên trái, nút "⋮" (hoặc phần tử khác) bên phải.</summary>
    public static Grid TitleRow(View left, params View[] right)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.Add(left, 0, 0);
        for (var i = 0; i < right.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            right[i].VerticalOptions = LayoutOptions.Center;
            grid.Add(right[i], i + 1, 0);
        }
        return grid;
    }

    /// <summary>Liên kết chữ nhỏ (thay cho nút) cho thao tác phụ như "Đánh dấu đã đọc".</summary>
    public static Label LinkLabel(string text, Func<Task> onTap)
    {
        var label = new Label
        {
            Text = text,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            TextColor = Ok,
            Padding = new Thickness(4, 6),
            HorizontalOptions = LayoutOptions.End
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            try { await onTap(); }
            catch (Exception exception) { await ShowErrorAsync(exception); }
        };
        label.GestureRecognizers.Add(tap);
        return label;
    }

    /// <summary>Gắn thao tác chạm vào cả card (mở chi tiết, mở menu...).</summary>
    public static T OnTap<T>(T view, Func<Task> onTap) where T : View
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            try { await onTap(); }
            catch (Exception exception) { await ShowErrorAsync(exception); }
        };
        view.GestureRecognizers.Add(tap);
        return view;
    }

    #endregion

    #region Hộp thoại và điều hướng

    private static Page? Host => Application.Current?.MainPage is NavigationPage navigation
        ? navigation.CurrentPage
        : Application.Current?.MainPage;

    public static INavigation? Navigation => Application.Current?.MainPage?.Navigation;

    public static Task PushAsync(Page page) => Navigation is { } navigation
        ? MobileThemeStyler.PushAsync(navigation, page)
        : Task.CompletedTask;

    public static Task AlertAsync(string title, string message) => Host?.DisplayAlert(title, message, "Đóng") ?? Task.CompletedTask;

    public static Task<bool> ConfirmAsync(string title, string message, string accept, string cancel = "Hủy") =>
        Host?.DisplayAlert(title, message, accept, cancel) ?? Task.FromResult(false);

    public static async Task<string?> ChooseAsync(string title, IReadOnlyList<string> options, string? destructive = null)
    {
        if (Host is null) return null;
        var choice = await WorkspaceDialogs.DisplayActionSheetAsync(title, "Hủy", destructive, options.ToArray());
        return choice == "Hủy" ? null : choice;
    }

    public static Task<string?> PromptAsync(string title, string message, string? initial = null, Keyboard? keyboard = null, int maxLength = 200) =>
        Host?.DisplayPromptAsync(title, message, "Lưu", "Hủy", initialValue: initial, maxLength: maxLength, keyboard: keyboard ?? Keyboard.Default)
        ?? Task.FromResult<string?>(null);

    public static Task ShowErrorAsync(Exception exception) => AlertAsync("Không thực hiện được", exception.Message);

    public static Task ShowResultAsync(ApiMessage result, string fallback)
    {
        var message = string.IsNullOrWhiteSpace(result.Message) ? fallback : result.Message!;
        return AlertAsync("Thành công", message);
    }

    #endregion
}

/// <summary>Nút chọn kiểu segmented (một hàng, chọn một).</summary>
public sealed class SegmentedControl : ContentView
{
    private readonly List<Border> _items = [];
    private readonly List<Label> _labels = [];
    public int SelectedIndex { get; private set; }
    public event EventHandler<int>? SelectionChanged;

    public SegmentedControl(IReadOnlyList<string> options, int selectedIndex = 0)
    {
        var grid = new Grid { ColumnSpacing = 4, Padding = new Thickness(3) };
        for (var i = 0; i < options.Count; i++)
        {
            var index = i;
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var label = new Label
            {
                Text = options[i],
                FontSize = 12.5,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            };
            var item = new Border
            {
                Stroke = Colors.Transparent,
                StrokeShape = new RoundRectangle { CornerRadius = 7 },
                Padding = new Thickness(4, 7),
                Content = label
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => Select(index, raise: true);
            item.GestureRecognizers.Add(tap);
            _items.Add(item);
            _labels.Add(label);
            grid.Add(item, i, 0);
        }

        Content = new Border
        {
            Stroke = ManagerUi.Line,
            BackgroundColor = ManagerUi.GraySoft,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Content = grid
        };
        Select(selectedIndex, raise: false);
    }

    public void Select(int index, bool raise)
    {
        if (index < 0 || index >= _items.Count) return;
        SelectedIndex = index;
        for (var i = 0; i < _items.Count; i++)
        {
            var selected = i == index;
            MobileThemeStyler.BindThemeColor(
                _items[i], Border.BackgroundColorProperty,
                selected ? Colors.White : Colors.Transparent,
                selected ? Color.FromArgb("#2B412D") : Colors.Transparent);
            MobileThemeStyler.BindThemeColor(
                _labels[i], Label.TextColorProperty,
                selected ? ManagerUi.Primary : ManagerUi.Muted,
                selected ? Color.FromArgb("#A5D6A7") : Color.FromArgb("#AAB8AB"));
        }
        if (raise) SelectionChanged?.Invoke(this, index);
    }
}

/// <summary>
/// Trang con của FarmManager: thanh tiêu đề có nút quay lại, nội dung cuộn được, kéo xuống để tải lại.
/// </summary>
public abstract class ManagerSubPage : ContentPage
{
    protected readonly VerticalStackLayout Body = new() { Spacing = 12, Padding = new Thickness(16, 14, 16, 24) };
    private readonly RefreshView _refresh;
    private bool _loadedOnce;

    protected ManagerSubPage(string title, string? subtitle = null)
    {
        Title = title;
        BackgroundColor = ManagerUi.PageBackground;
        NavigationPage.SetHasNavigationBar(this, false);

        var back = new Border
        {
            WidthRequest = 36,
            HeightRequest = 36,
            Stroke = Color.FromArgb("#81C784"),
            BackgroundColor = Color.FromArgb("#2E7D32"),
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = "‹", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, -3, 0, 0) }
        };
        var backTap = new TapGestureRecognizer();
        backTap.Tapped += async (_, _) => await Navigation.PopAsync();
        back.GestureRecognizers.Add(backTap);

        var titles = new VerticalStackLayout
        {
            Spacing = 1,
            VerticalOptions = LayoutOptions.Center,
            Children = { new Label { Text = title, FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, LineBreakMode = LineBreakMode.TailTruncation } }
        };
        if (!string.IsNullOrWhiteSpace(subtitle))
            titles.Children.Add(new Label { Text = subtitle, FontSize = 11, TextColor = Color.FromArgb("#C8E6C9"), LineBreakMode = LineBreakMode.TailTruncation });

        _header = new Grid
        {
            BackgroundColor = ManagerUi.Primary,
            Padding = new Thickness(12, 10),
            ColumnSpacing = 12,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        _header.Add(back, 0, 0);
        _header.Add(titles, 1, 0);

        _refresh = new RefreshView
        {
            RefreshColor = ManagerUi.Primary,
            Content = new ScrollView { Content = Body }
        };
        _refresh.Refreshing += async (_, _) =>
        {
            await SafeLoadAsync(showLoadingPrompt: false);
            _refresh.IsRefreshing = false;
        };

        _root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        _root.Add(_header, 0, 0);
        _root.Add(_refresh, 0, 1);
        Content = _root;
    }

    private readonly Grid _header;
    private readonly Grid _root;

    /// <summary>Nút "⋮" ở góc phải thanh tiêu đề (sửa, xóa đối tượng của trang).</summary>
    protected void SetHeaderMenu(string title, Func<IReadOnlyList<ManagerUi.MenuAction>> actions) =>
        _header.Add(ManagerUi.MoreButton(title, actions, onDark: true), 2, 0);

    /// <summary>Nút nổi "+" ở góc dưới phải. Chừa khoảng trống cuối trang để nút không che nội dung.</summary>
    protected Button SetFab(Func<Task> onTap)
    {
        var fab = ManagerUi.Fab(onTap);
        _root.Add(fab, 0, 1);
        Body.Padding = new Thickness(16, 14, 16, 90);
        return fab;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_loadedOnce && !ReloadOnAppearing) return;
        _loadedOnce = true;
        await SafeLoadAsync();
    }

    /// <summary>Tải lại mỗi lần quay về trang (ví dụ sau khi lưu ở trang con).</summary>
    protected virtual bool ReloadOnAppearing => true;

    protected abstract Task LoadAsync();

    protected async Task SafeLoadAsync(bool showLoadingPrompt = true)
    {
        try
        {
            if (showLoadingPrompt)
                await WorkspaceDialogs.RunWithLoadingAsync("Đang tải dữ liệu…", LoadAsync);
            else
                await LoadAsync();
        }
        catch (Exception exception)
        {
            Body.Children.Clear();
            Body.Children.Add(ManagerUi.Empty("Không tải được dữ liệu", exception.Message));
        }
    }
}

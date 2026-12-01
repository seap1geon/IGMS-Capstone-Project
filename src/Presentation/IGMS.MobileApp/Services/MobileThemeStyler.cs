using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp.Services;

public interface IThemeAware
{
    void OnThemeChanged(bool isDarkMode);
}

/// <summary>
/// Adapts the explicit colors used by the hand-built mobile pages when the app theme changes.
/// Colors supplied by AppThemeBinding are left to MAUI.
/// </summary>
public static class MobileThemeStyler
{
    private static readonly ConditionalWeakTable<BindableObject, ColorSnapshot> OriginalColors = new();
    private static readonly ConditionalWeakTable<BindableObject, BoundColorProperties> ThemeBoundColors = new();
    private static readonly ConditionalWeakTable<NavigationPage, object> TrackedNavigations = new();
    private static readonly ConditionalWeakTable<Layout, object> TrackedLayouts = new();
    private static readonly ConditionalWeakTable<VisualElement, object> TrackedContentHosts = new();
    private static readonly ConditionalWeakTable<CollectionView, object> TrackedCollections = new();
    private static readonly List<WeakReference<VisualElement>> AdaptiveTemplateViews = [];

    public static void BindThemeColor(BindableObject target, BindableProperty property, Color light, Color dark)
    {
        target.SetAppThemeColor(property, light, dark);
        ThemeBoundColors.GetValue(target, _ => new BoundColorProperties()).Properties.Add(property);
    }

    public static void ExcludeFromThemeStyling(BindableObject target, BindableProperty property) =>
        ThemeBoundColors.GetValue(target, _ => new BoundColorProperties()).Properties.Add(property);

    public static DataTemplate CreateAdaptiveTemplate(Func<View> createView) => new(() =>
    {
        var view = createView();
        lock (AdaptiveTemplateViews)
        {
            AdaptiveTemplateViews.RemoveAll(reference => !reference.TryGetTarget(out _));
            AdaptiveTemplateViews.Add(new WeakReference<VisualElement>(view));
        }
        Apply(view);
        return view;
    });

    public static bool IsDarkMode
    {
        get
        {
            var application = Application.Current;
            return application is not null &&
                (application.UserAppTheme != AppTheme.Unspecified
                    ? application.UserAppTheme
                    : application.RequestedTheme) == AppTheme.Dark;
        }
    }

    public static void TrackNavigation(NavigationPage navigation)
    {
        if (TrackedNavigations.TryGetValue(navigation, out _)) return;
        TrackedNavigations.Add(navigation, new object());
        BindThemeColor(navigation, VisualElement.BackgroundColorProperty, Color.FromArgb("#F6F9F6"), Color.FromArgb("#121812"));
        navigation.Pushed += (_, args) => Apply(args.Page);
        Apply(navigation);
    }

    public static Task PushAsync(INavigation navigation, Page page)
    {
        Apply(page);
        return navigation.PushAsync(page, animated: false);
    }

    public static void ApplyToApplication(AppTheme? theme = null)
    {
        var application = Application.Current;
        if (application is null) return;

        var requestedTheme = theme ?? (application.UserAppTheme != AppTheme.Unspecified
            ? application.UserAppTheme
            : application.RequestedTheme);
        foreach (var window in application.Windows)
            if (window.Page is not null)
                Apply(window.Page, requestedTheme);

        lock (AdaptiveTemplateViews)
        {
            AdaptiveTemplateViews.RemoveAll(reference => !reference.TryGetTarget(out _));
            foreach (var reference in AdaptiveTemplateViews)
                if (reference.TryGetTarget(out var view))
                    Apply(view, requestedTheme);
        }
    }

    public static void Apply(VisualElement root, AppTheme? theme = null)
    {
        var application = Application.Current;
        var requestedTheme = theme ?? (application?.UserAppTheme is { } userTheme && userTheme != AppTheme.Unspecified
            ? userTheme
            : application?.RequestedTheme ?? AppTheme.Light);
        var dark = requestedTheme == AppTheme.Dark;
        var visited = new HashSet<VisualElement>();
        var refreshedContexts = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<VisualElement>();
        pending.Push(root);

        if (root is NavigationPage navigation)
            foreach (var page in navigation.Navigation.NavigationStack)
                pending.Push(page);

        while (pending.Count > 0)
        {
            var element = pending.Pop();
            if (!visited.Add(element)) continue;
            if (element.BindingContext is IThemeAware themeAware && refreshedContexts.Add(themeAware))
                themeAware.OnThemeChanged(dark);
            ApplyColors(element, dark);
            if (element is ContentPage or ContentView)
                TrackContentHost(element);
            if (element is CollectionView collection)
                TrackCollection(collection);
            if (element is Layout layout && !TrackedLayouts.TryGetValue(layout, out _))
            {
                TrackedLayouts.Add(layout, new object());
                layout.ChildAdded += (_, args) =>
                {
                    if (args.Element is VisualElement child)
                        Apply(child);
                };
            }
            foreach (var child in GetChildren(element)) pending.Push(child);
        }
    }

    private static void TrackContentHost(VisualElement host)
    {
        if (TrackedContentHosts.TryGetValue(host, out _)) return;
        TrackedContentHosts.Add(host, new object());
        host.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != "Content") return;
            var content = host switch
            {
                ContentPage page => page.Content,
                ContentView view => view.Content,
                _ => null
            };
            if (content is VisualElement child)
                Apply(child);
        };
    }

    private static void TrackCollection(CollectionView collection)
    {
        if (TrackedCollections.TryGetValue(collection, out _)) return;
        TrackedCollections.Add(collection, new object());
        collection.PropertyChanged += (_, args) =>
        {
            var view = args.PropertyName switch
            {
                nameof(CollectionView.Header) => collection.Header as VisualElement,
                nameof(CollectionView.Footer) => collection.Footer as VisualElement,
                nameof(CollectionView.EmptyView) => collection.EmptyView as VisualElement,
                _ => null
            };
            if (view is not null)
                Apply(view);
        };
    }

    private static IEnumerable<VisualElement> GetChildren(VisualElement element)
    {
        if (element is IVisualTreeElement visualTree)
            foreach (var child in visualTree.GetVisualChildren())
                if (child is VisualElement visualChild)
                    yield return visualChild;

        if (element is NavigationPage navigation)
        {
            foreach (var page in navigation.Navigation.NavigationStack) yield return page;
        }

        // CollectionView headers, footers and empty states are hosted by the native
        // collection renderer, so they are not always returned by IVisualTreeElement.
        // Theme them explicitly before the collection is first displayed.
        if (element is CollectionView collection)
        {
            if (collection.Header is VisualElement header) yield return header;
            if (collection.Footer is VisualElement footer) yield return footer;
            if (collection.EmptyView is VisualElement emptyView) yield return emptyView;
        }

        if (element is TabbedPage tabs)
            foreach (var page in tabs.Children) yield return page;

        if (element is ContentPage { Content: VisualElement content }) yield return content;
        if (element is ContentView { Content: VisualElement contentView }) yield return contentView;
        if (element is Border { Content: VisualElement borderContent }) yield return borderContent;

        if (element is Layout layout)
            foreach (var child in layout.Children)
                if (child is VisualElement visualChild)
                    yield return visualChild;
    }

    private static void ApplyColors(VisualElement element, bool dark)
    {
        ApplyColor(element, VisualElement.BackgroundColorProperty, dark, ThemeColorRole.Background);

        switch (element)
        {
            case Label label:
                ApplyColor(label, Label.TextColorProperty, dark, ThemeColorRole.Text);
                break;
            case Button button:
                ApplyColor(button, Button.TextColorProperty, dark, ThemeColorRole.Text);
                ApplyColor(button, Button.BorderColorProperty, dark, ThemeColorRole.Border);
                break;
            case ImageButton imageButton:
                ApplyColor(imageButton, ImageButton.BorderColorProperty, dark, ThemeColorRole.Border);
                break;
            case CheckBox checkBox:
                ApplyColor(checkBox, CheckBox.ColorProperty, dark, ThemeColorRole.Accent);
                break;
            case RadioButton radioButton:
                ApplyColor(radioButton, RadioButton.TextColorProperty, dark, ThemeColorRole.Text);
                ApplyColor(radioButton, RadioButton.BorderColorProperty, dark, ThemeColorRole.Border);
                break;
            case Entry entry:
                ApplyColor(entry, Entry.TextColorProperty, dark, ThemeColorRole.Text);
                ApplyColor(entry, Entry.PlaceholderColorProperty, dark, ThemeColorRole.Text);
                break;
            case Editor editor:
                ApplyColor(editor, Editor.TextColorProperty, dark, ThemeColorRole.Text);
                ApplyColor(editor, Editor.PlaceholderColorProperty, dark, ThemeColorRole.Text);
                break;
            case SearchBar searchBar:
                ApplyColor(searchBar, SearchBar.TextColorProperty, dark, ThemeColorRole.Text);
                ApplyColor(searchBar, SearchBar.PlaceholderColorProperty, dark, ThemeColorRole.Text);
                break;
            case Picker picker:
                ApplyColor(picker, Picker.TextColorProperty, dark, ThemeColorRole.Text);
                break;
            case DatePicker datePicker:
                ApplyColor(datePicker, DatePicker.TextColorProperty, dark, ThemeColorRole.Text);
                break;
            case TimePicker timePicker:
                ApplyColor(timePicker, TimePicker.TextColorProperty, dark, ThemeColorRole.Text);
                break;
            case Switch toggle:
                ApplyColor(toggle, Switch.OnColorProperty, dark, ThemeColorRole.Accent);
                ApplyColor(toggle, Switch.ThumbColorProperty, dark, ThemeColorRole.Text);
                break;
            case Slider slider:
                ApplyColor(slider, Slider.MinimumTrackColorProperty, dark, ThemeColorRole.Accent);
                ApplyColor(slider, Slider.MaximumTrackColorProperty, dark, ThemeColorRole.Border);
                ApplyColor(slider, Slider.ThumbColorProperty, dark, ThemeColorRole.Text);
                break;
            case ActivityIndicator activity:
                ApplyColor(activity, ActivityIndicator.ColorProperty, dark, ThemeColorRole.Accent);
                break;
            case ProgressBar progress:
                ApplyColor(progress, ProgressBar.ProgressColorProperty, dark, ThemeColorRole.Accent);
                break;
            case RefreshView refresh:
                ApplyColor(refresh, RefreshView.RefreshColorProperty, dark, ThemeColorRole.Accent);
                break;
            case IndicatorView indicators:
                ApplyColor(indicators, IndicatorView.IndicatorColorProperty, dark, ThemeColorRole.Border);
                ApplyColor(indicators, IndicatorView.SelectedIndicatorColorProperty, dark, ThemeColorRole.Accent);
                break;
            case BoxView box:
                ApplyColor(box, BoxView.ColorProperty, dark, ThemeColorRole.Border);
                break;
        }

        if (element is GraphicsView graphicsView)
            graphicsView.Invalidate();

        if (element is Border border && border.Stroke is SolidColorBrush stroke)
            ApplyBrushColor(border, Border.StrokeProperty, stroke.Color, dark, ThemeColorRole.Border);
    }

    private static void ApplyColor(BindableObject target, BindableProperty property, bool dark, ThemeColorRole role)
    {
        if (!target.IsSet(property) || IsThemeBound(target, property)) return;

        var snapshot = OriginalColors.GetValue(target, _ => new ColorSnapshot());
        if (!snapshot.Colors.TryGetValue(property, out var original))
        {
            if (target.GetValue(property) is not Color color) return;
            original = color;
            snapshot.Colors[property] = original;
        }

        var desired = dark ? ToDarkColor(original, role, target) : original;
        if (target.GetValue(property) is Color current && current != desired)
            target.SetValue(property, desired);
    }

    private static void ApplyBrushColor(BindableObject target, BindableProperty property, Color original, bool dark, ThemeColorRole role)
    {
        if (!target.IsSet(property) || IsThemeBound(target, property)) return;

        var snapshot = OriginalColors.GetValue(target, _ => new ColorSnapshot());
        if (!snapshot.Colors.TryGetValue(property, out var saved))
        {
            saved = original;
            snapshot.Colors[property] = saved;
        }

        var desired = dark ? ToDarkColor(saved, role, target) : saved;
        if (target.GetValue(property) is SolidColorBrush current && current.Color != desired)
            target.SetValue(property, new SolidColorBrush(desired));
    }

    private static bool IsThemeBound(BindableObject target, BindableProperty property) =>
        ThemeBoundColors.TryGetValue(target, out var bound) && bound.Properties.Contains(property);

    private static Color ToDarkColor(Color color, ThemeColorRole role, BindableObject target)
    {
        // Keep transparent backgrounds transparent. MAUI's default Label style sets one,
        // so converting it to an opaque surface creates dark rectangles behind each line.
        if (color.Alpha <= 0.01f) return color;

        if (IsNearWhite(color))
        {
            if (role == ThemeColorRole.Text) return color;
            if (role == ThemeColorRole.Border) return Color.FromArgb("#3A4B3D");
            return DarkSurface(target);
        }

        var luminance = .2126f * color.Red + .7152f * color.Green + .0722f * color.Blue;
        var saturation = Saturation(color);

        if (role == ThemeColorRole.Background)
        {
            if (luminance < .32f && saturation > .22f) return color;
            if (saturation < .18f && luminance < .57f)
                return DarkSurface(target);
            if (luminance > .57f)
            {
                var surface = DarkSurface(target);
                // Keep soft status colors recognizable as tinted surfaces instead of
                // collapsing every white and pastel card into the same gray-green.
                return saturation > .16f
                    ? Blend(color, surface, .86f)
                    : surface;
            }
            return color;
        }

        if (role == ThemeColorRole.Border)
        {
            if (saturation > .35f && luminance < .45f) return color;
            return Color.FromArgb("#3A4B3D");
        }

        if (role == ThemeColorRole.Accent)
        {
            if (luminance < .25f) return Color.FromArgb("#80C784");
            if (luminance > .88f && saturation < .15f) return Color.FromArgb("#AAB8AB");
            return color;
        }

        if (luminance < .48f)
            return Blend(color, Color.FromArgb("#F0F5F0"), .72f);
        if (luminance < .64f && saturation < .22f)
            return Blend(color, Color.FromArgb("#F0F5F0"), .55f);
        return color;
    }

    private static Color DarkSurface(BindableObject target) => target switch
    {
        Page => Color.FromArgb("#111811"),
        Border => Color.FromArgb("#1D281F"),
        Button or Entry or Editor or Picker or SearchBar or DatePicker or TimePicker => Color.FromArgb("#263329"),
        _ => Color.FromArgb("#18221A")
    };

    private static bool IsNearWhite(Color color) => color.Red > .96f && color.Green > .96f && color.Blue > .96f;

    private static float Saturation(Color color)
    {
        var maximum = Math.Max(color.Red, Math.Max(color.Green, color.Blue));
        var minimum = Math.Min(color.Red, Math.Min(color.Green, color.Blue));
        return maximum <= 0 ? 0 : (maximum - minimum) / maximum;
    }

    private static Color Blend(Color source, Color target, float amount) => Color.FromRgba(
        source.Red * (1 - amount) + target.Red * amount,
        source.Green * (1 - amount) + target.Green * amount,
        source.Blue * (1 - amount) + target.Blue * amount,
        source.Alpha);

    private sealed class ColorSnapshot
    {
        public Dictionary<BindableProperty, Color> Colors { get; } = [];
    }

    private sealed class BoundColorProperties
    {
        public HashSet<BindableProperty> Properties { get; } = [];
    }

    private enum ThemeColorRole
    {
        Background,
        Text,
        Border,
        Accent
    }
}

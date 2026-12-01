namespace IGMS.MobileApp;

public abstract class WorkspaceTabView : ContentView
{
    public virtual Task OnTabSelectedAsync() => Task.CompletedTask;
    public virtual void OnTabDeselected() { }
}

public static class WorkspaceDialogs
{
    private static Page Host => Application.Current?.MainPage is NavigationPage navigation
        ? navigation.CurrentPage
        : Application.Current?.MainPage ?? throw new InvalidOperationException("Không tìm thấy màn hình đang hoạt động.");

    public static Task DisplayAlertAsync(string title, string message, string cancel) => Host.DisplayAlert(title, message, cancel);
    public static Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel) => Host.DisplayAlert(title, message, accept, cancel);
    public static Task<string> DisplayActionSheetAsync(string title, string cancel, string? destruction, params string[] buttons) => Host.DisplayActionSheet(title, cancel, destruction, buttons);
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

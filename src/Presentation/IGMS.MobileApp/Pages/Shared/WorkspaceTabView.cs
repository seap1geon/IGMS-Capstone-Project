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
        : Application.Current?.MainPage ?? throw new InvalidOperationException("No active page is available.");

    public static Task DisplayAlertAsync(string title, string message, string cancel) => Host.DisplayAlertAsync(title, message, cancel);
    public static Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel) => Host.DisplayAlertAsync(title, message, accept, cancel);
    public static Task<string?> DisplayPromptAsync(string title, string message, string? initialValue = null, string accept = "OK", string cancel = "Cancel", int maxLength = -1) =>
        Host.DisplayPromptAsync(title, message, initialValue: initialValue, accept: accept, cancel: cancel, maxLength: maxLength);
}

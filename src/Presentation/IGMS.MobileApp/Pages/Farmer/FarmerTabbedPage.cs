using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public class FarmerTabbedPage : RoleWorkspacePage
{
    private readonly AlertsPage _alertsPage;

    public FarmerTabbedPage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub, NotificationHubService notificationHub)
        : this(authService, farmerService, telemetryHub, new AlertsPage(farmerService, notificationHub))
    {
    }

    private FarmerTabbedPage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub, AlertsPage alertsPage)
        : base(authService, farmerService, telemetryHub, "Không gian người trồng", CreateTabs(farmerService, telemetryHub, alertsPage), showNotificationSettings: true, showFarmerAssignmentState: true)
    {
        _alertsPage = alertsPage;
        Services.PushRegistrationService.AlertTapped += OnAlertTapped;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var pendingId = Preferences.Default.Get(Services.PushRegistrationService.PendingAlertIdKey, 0L);
        if (pendingId <= 0) return;
        Preferences.Default.Remove(Services.PushRegistrationService.PendingAlertIdKey);
        await _alertsPage.OpenAlertAsync(pendingId);
    }

    protected override void OnDisappearing()
    {
        Services.PushRegistrationService.AlertTapped -= OnAlertTapped;
        base.OnDisappearing();
    }

    private void OnAlertTapped(long alertId)
        => MainThread.BeginInvokeOnMainThread(async () => await _alertsPage.OpenAlertAsync(alertId));

    private static IReadOnlyList<WorkspaceTab> CreateTabs(FarmerService farmerService, TelemetryHubService telemetryHub, AlertsPage alertsPage) =>
    [
        new WorkspaceTab("📊", "Tổng quan", new DashboardPage(farmerService, telemetryHub)),
        new WorkspaceTab("📡", "Thiết bị", new DevicesPage(farmerService, telemetryHub)),
        new WorkspaceTab("🔔", "Cảnh báo", alertsPage),
        new WorkspaceTab("📈", "Báo cáo", new ReportsPage(farmerService)),
        new WorkspaceTab("📖", "Nhật ký", new JournalsPage(farmerService))
    ];
}

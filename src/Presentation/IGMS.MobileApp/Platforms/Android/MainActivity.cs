using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.App;
using Plugin.Firebase.CloudMessaging;
using Plugin.Firebase.CloudMessaging.Platforms.Android.Extensions;

namespace IGMS.MobileApp;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        FirebaseCloudMessagingImplementation.OnNewIntent(Intent);
        CreateNotificationChannel();
        ConfigureNotificationTapIntent();
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        FirebaseCloudMessagingImplementation.OnNewIntent(intent);
    }

    private void CreateNotificationChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;

        const string channelId = "igms-alerts";
        var manager = GetSystemService(NotificationService) as NotificationManager;
        manager?.CreateNotificationChannel(new NotificationChannel(
            channelId, "IGMS alerts", NotificationImportance.Default));
        FirebaseCloudMessagingImplementation.ChannelId = channelId;
    }

    private void ConfigureNotificationTapIntent()
    {
        const string channelId = "igms-alerts";
        FirebaseCloudMessagingImplementation.ShowLocalNotificationAction = notification =>
        {
            var packageName = PackageName;
            if (string.IsNullOrWhiteSpace(packageName)) return;

            var intent = PackageManager?.GetLaunchIntentForPackage(packageName);
            if (intent is null) return;

            intent.PutExtra(FirebaseCloudMessagingImplementation.IntentKeyFCMNotification, notification.ToBundle());
            intent.SetFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop);

            var alertId = notification.Data is not null && notification.Data.TryGetValue("alertId", out var rawId)
                ? rawId
                : string.Empty;
            var requestCode = int.TryParse(alertId, out var parsedId) ? parsedId : System.Environment.TickCount;
            var pendingIntentFlags = PendingIntentFlags.UpdateCurrent;
            if (OperatingSystem.IsAndroidVersionAtLeast(23))
                pendingIntentFlags |= PendingIntentFlags.Immutable;
            var pendingIntent = PendingIntent.GetActivity(this, requestCode, intent, pendingIntentFlags);

            var builder = new NotificationCompat.Builder(this, channelId)
                .SetSmallIcon(Resource.Mipmap.igms_logo)
                .SetContentTitle(notification.Title)
                .SetContentText(notification.Body)
                .SetAutoCancel(true)
                .SetContentIntent(pendingIntent);

            (GetSystemService(NotificationService) as NotificationManager)?.Notify(requestCode, builder.Build());
        };
    }
}

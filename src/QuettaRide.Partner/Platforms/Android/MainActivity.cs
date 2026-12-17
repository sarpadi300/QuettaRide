using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
namespace QuettaRide.Mobile;
[Activity(Theme="@style/Maui.SplashTheme",MainLauncher=true,Exported=true,LaunchMode=LaunchMode.SingleTop,WindowSoftInputMode=SoftInput.AdjustResize,ConfigurationChanges=ConfigChanges.ScreenSize|ConfigChanges.Orientation|ConfigChanges.UiMode|ConfigChanges.ScreenLayout|ConfigChanges.SmallestScreenSize|ConfigChanges.Density)]
public class MainActivity:MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            var channel = new NotificationChannel("rides", "Ride alerts", NotificationImportance.High)
            {
                Description = "New rides, bids and trip updates",
                LockscreenVisibility = NotificationVisibility.Public
            };
            channel.EnableVibration(true);
            channel.SetShowBadge(true);
            NotificationManager.FromContext(this)?.CreateNotificationChannel(channel);
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(33) && CheckSelfPermission(Android.Manifest.Permission.PostNotifications) != Permission.Granted)
            RequestPermissions([Android.Manifest.Permission.PostNotifications], 4101);
    }
}
[Application]
public class MainApplication(nint handle,Android.Runtime.JniHandleOwnership ownership):MauiApplication(handle,ownership)
{protected override MauiApp CreateMauiApp()=>MobileApp.Build();}

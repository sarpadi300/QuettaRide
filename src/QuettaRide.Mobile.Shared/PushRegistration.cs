namespace QuettaRide.Mobile;

internal static class PushRegistration
{
#if QR_FIREBASE
    private static string? registered;
    public static async Task Sync(string account)
    {
        var deviceToken=Preferences.Get("fcm.device","");
        if(deviceToken.Length==0)return;
        var identity=RideClient.Shared.Address+account+deviceToken;
        if(identity==registered)return;
        if(OperatingSystem.IsAndroidVersionAtLeast(33)&&!Preferences.Get("fcm.permissionAsked",false)){
            Preferences.Set("fcm.permissionAsked",true);
            await Permissions.RequestAsync<Permissions.PostNotifications>();
        }
        await RideClient.Shared.Call("device",new{token=deviceToken});
        registered=identity;
    }
    public static void Clear()=>registered=null;
#else
    public static Task Sync(string account)=>Task.CompletedTask;
    public static void Clear(){}
#endif
}

#if QR_FIREBASE
[Android.App.Service(Exported=false)]
[Android.App.IntentFilter(new[]{"com.google.firebase.MESSAGING_EVENT"})]
public sealed class RideMessagingService:Firebase.Messaging.FirebaseMessagingService
{
    public override void OnNewToken(string token){
        base.OnNewToken(token);
        Preferences.Set("fcm.device",token);
    }
    public override void OnMessageReceived(Firebase.Messaging.RemoteMessage message)
    {
        var title = message.Notification?.Title ?? "";
        var body = message.Notification?.Body ?? "";
        if (message.Data != null)
        {
            if (title.Length == 0 && message.Data.TryGetValue("title", out var pushedTitle)) title = pushedTitle ?? "";
            if (body.Length == 0 && message.Data.TryGetValue("body", out var pushedBody)) body = pushedBody ?? "";
        }
        if (title.Length == 0 && body.Length == 0) return;
        var context = ApplicationContext ?? Android.App.Application.Context;
        if (context == null) return;
        var launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? "") ?? new Android.Content.Intent(context, typeof(MainActivity));
        launch.SetFlags(Android.Content.ActivityFlags.ClearTop | Android.Content.ActivityFlags.SingleTop);
        var pending = Android.App.PendingIntent.GetActivity(context, 70, launch, Android.App.PendingIntentFlags.UpdateCurrent | Android.App.PendingIntentFlags.Immutable);
        int icon = context.ApplicationInfo?.Icon ?? Android.Resource.Drawable.StatNotifyMore;
        var built = new Android.App.Notification.Builder(context, "rides")
            .SetContentTitle(title.Length == 0 ? "Quetta Ride" : title)!
            .SetContentText(body)!
            .SetStyle(new Android.App.Notification.BigTextStyle().BigText(body))!
            .SetSmallIcon(icon)!
            .SetAutoCancel(true)!
            .SetContentIntent(pending)!
            .SetVisibility(Android.App.NotificationVisibility.Public)!
            .SetCategory(Android.App.Notification.CategoryEvent)!
            .SetPriority((int)Android.App.NotificationPriority.Max)!
            .SetDefaults((int)(Android.App.NotificationDefaults.Sound | Android.App.NotificationDefaults.Vibrate))!
            .Build();
        Android.App.NotificationManager.FromContext(context)?.Notify(System.Random.Shared.Next(1000, 900000), built);
    }
}
#endif

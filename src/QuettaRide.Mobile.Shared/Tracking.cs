using Android.App;
using Android.Content;
using Android.OS;
using Microsoft.Maui.Devices.Sensors;
namespace QuettaRide.Mobile;
public static class Tracking
{
    public static async Task Post(Location pos,CancellationToken cancellationToken=default){
        if(pos.Accuracy is not >0 or >100)throw new InvalidOperationException("Waiting for an accurate GPS fix.");
#if PARTNER
        await RoadWarnings.Check(pos);
#endif
        await RideClient.Shared.Call("partner/location",new{lat=pos.Latitude,lng=pos.Longitude,accuracy=pos.Accuracy.Value,observed=pos.Timestamp.UtcDateTime},cancellationToken:cancellationToken);
    }
    public static void Set(bool enabled){
#if PARTNER
        if(!enabled)RoadWarnings.Clear();
        var context=Android.App.Application.Context;var intent=new Intent(context,typeof(RiderGpsService));if(enabled)context.StartForegroundService(intent);else context.StopService(intent);
#endif
    }
}
#if PARTNER
[Service(Exported=false,ForegroundServiceType=Android.Content.PM.ForegroundService.TypeLocation)]
public class RiderGpsService:Service
{
    CancellationTokenSource? stop;
    public override IBinder? OnBind(Intent? intent)=>null;
    public override StartCommandResult OnStartCommand(Intent? intent,StartCommandFlags flags,int startId){
        var manager=(NotificationManager)GetSystemService(NotificationService)!;manager.CreateNotificationChannel(new NotificationChannel("qr-location","Rider location",NotificationImportance.Low));
        var note=new Notification.Builder(this,"qr-location").SetSmallIcon(ApplicationInfo!.Icon).SetContentTitle("City Ride Partner").SetContentText("Sharing rider location while online").SetOngoing(true).Build();
        StartForeground(1842,note);if(stop==null){RoadWarnings.Changed+=UpdateNotification;stop=new();_=Track(stop.Token);}return StartCommandResult.NotSticky;
    }
    void UpdateNotification(){
        var manager=(NotificationManager)GetSystemService(NotificationService)!;
        var warning=RoadWarnings.Message;
        using var note=new Notification.Builder(this,"qr-location").SetSmallIcon(ApplicationInfo!.Icon)
            .SetContentTitle(warning.Length>0?"City Ride · Restricted area":"City Ride Partner")
            .SetContentText(warning.Length>0?warning:"Sharing rider location while online").SetOngoing(true).Build();
        manager.Notify(1842,note);
    }
    async Task Track(CancellationToken ct){
        int failures=0;while(!ct.IsCancellationRequested){
            try{
                if(!RideClient.Shared.LoggedIn){StopSelf();return;}
                var pos=await Geolocation.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.High,TimeSpan.FromSeconds(15)),ct);
                if(pos!=null)await Tracking.Post(pos,ct);
                var me=await RideClient.Shared.Call("me",cancellationToken:ct);if(me["online"]?.GetValue<bool>()!=true&&(await RideClient.Shared.Call("active",cancellationToken:ct))["trip"]==null){StopSelf();return;}
                failures=0;await Task.Delay(TimeSpan.FromSeconds(pos?.Speed>1?6:18),ct);
            }catch(System.OperationCanceledException) when(ct.IsCancellationRequested){return;}catch(PermissionException){StopSelf();return;}catch(Exception){failures++;try{await Task.Delay(TimeSpan.FromSeconds(Math.Min(45,5*Math.Max(1,failures))),ct);}catch(System.OperationCanceledException){return;}}
        }
    }
    public override void OnDestroy(){RoadWarnings.Changed-=UpdateNotification;stop?.Cancel();stop?.Dispose();stop=null;RoadWarnings.Clear();base.OnDestroy();}
}
#endif

namespace QuettaRide.Mobile;
public class MobileApp:Application
{
    public static MauiApp Build()
    {
        RideAudio.Configure();
#if ANDROID
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("GlassEntry", (handler, _) =>
        {
            try
            {
                handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
                handler.PlatformView.Background = null;
            }
            catch (Exception) { }
        });
#endif
        return MauiApp.CreateBuilder().UseMauiApp<MobileApp>().Build();
    }

    protected override Window CreateWindow(IActivationState? state)
    {
        var window = new Window(new Home());
        window.Activated += (_, _) => RideAudio.Activate();
        window.Deactivated += (_, _) => RideAudio.Deactivate();
        window.Stopped += (_, _) => RideAudio.Release();
        window.Destroying += (_, _) => RideAudio.Release();
        return window;
    }
}

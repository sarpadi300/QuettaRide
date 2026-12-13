using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;

namespace QuettaRide.Mobile;

internal static class BookingMap
{
    public static View Create(bool simulation, string address, JsonNode? pickup, JsonNode? destination,
        Action<double,double>? picked = null, JsonArray? zones = null, JsonNode? rider = null, bool fullScreen = false,
        JsonNode? previousRider = null, bool animateEntrance = true, JsonNode? selectedPoint = null,
        TripMapFeed? feed=null, string vehicle="", string roadPath="", JsonNode? devicePoint=null, bool searching=false, string riderLabel="", bool mapChrome=true, bool bend=true, string leg="", bool bare=false)
    {
        bool urdu = Preferences.Get("urdu", false);
        var parts = new List<string> { picked == null ? "select=0" : "select=1", urdu ? "lang=ur" : "lang=en" };
        if (fullScreen) parts.Add("full=1");
        if(feed!=null){parts.Add("track=1");parts.Add("follow=1");}
        vehicle = vehicle switch
        {
            "Bike" or "Cargo" => "Bike",
            "Rickshaw" => "Rickshaw",
            "Car" or "CarEco" or "CarAC" or "CarBusiness" or "Car-Eco" or "Car-AC" => "Car",
            _ when vehicle.StartsWith("Car", StringComparison.OrdinalIgnoreCase) => "Car",
            _ => ""
        };
        if(vehicle is "Car" or "Bike" or "Rickshaw")parts.Add("vehicle="+vehicle);
        if(searching)parts.Add("search=1");
        if(bend)parts.Add("bend=1");
        if(!mapChrome)parts.Add("hud=0");
        if(leg is "pickup" or "drop")parts.Add("leg="+leg);
        parts.Add("roads=1");
        if(riderLabel.Length is >0 and <=80)parts.Add("who="+Uri.EscapeDataString(riderLabel));
        if(roadPath.Length is >0 and <=16000)parts.Add("road="+Uri.EscapeDataString(roadPath));
        Add("device",devicePoint);
        Add("rider",rider);
        Add("prior",previousRider);
        Add("chosen",selectedPoint);
        if (!animateEntrance) parts.Add("intro=0");
        if (!Android.Animation.ValueAnimator.AreAnimatorsEnabled()) parts.Add("motion=0");
        if (rider?["stale"]?.GetValue<bool>()==true) parts.Add("stale=1");
        Add("pick",pickup);
        Add("drop",destination);
        if(zones!=null)foreach(var zone in zones.OfType<JsonNode>().Take(100))
            parts.Add(FormattableString.Invariant($"zone={zone.Num("lat")},{zone.Num("lng")},{zone.Num("count")}"));
        // Fragment coordinates stay on the device when loading the first-party map page.
        if (address.Length == 0) parts.Add("local=1");
        var page = "file:///android_asset/quetta-map.html";
        var url = page + "#" + string.Join("&",parts);
        var web = new WebView { HeightRequest=240, FlowDirection=FlowDirection.LeftToRight, BackgroundColor=Color.FromArgb("#E6E9EE") };
#if ANDROID
        web.HandlerChanged += (_, _) => {
            if (web.Handler?.PlatformView is Android.Webkit.WebView native) {
                native.SetBackgroundColor(Android.Graphics.Color.ParseColor("#E6E9EE"));
                if (!(native.Settings.UserAgentString ?? "").Contains("QuettaRide/"))
                    native.Settings.UserAgentString += " QuettaRide/0.1";
            }
        };
#endif
        web.Navigating += (_, e) =>
        {
            if (e.Url == url || e.Url == page || e.Url == "about:blank") return;
            e.Cancel = true;
            if(simulation && e.Url.StartsWith("quettaride://zones",StringComparison.Ordinal)){
                _=ShowClosures();
                return;
            }
            if (e.Url=="https://www.openstreetmap.org/copyright") { _ = Launcher.Default.OpenAsync(e.Url); return; }
            if (!Uri.TryCreate(e.Url,UriKind.Absolute,out var uri) || uri.Scheme!="quettaride" || uri.Host!="pin") return;
            var values=System.Web.HttpUtility.ParseQueryString(uri.Query);
            if (double.TryParse(values["lat"],CultureInfo.InvariantCulture,out var lat) && double.IsFinite(lat) && Math.Abs(lat)<=90 &&
                double.TryParse(values["lng"],CultureInfo.InvariantCulture,out var lng) && double.IsFinite(lng) && Math.Abs(lng)<=180)
            {
                selectedPoint = new JsonObject { ["lat"] = lat, ["lng"] = lng };
                picked?.Invoke(lat,lng);
            }
        };
        feed?.Attach(web);
        SnapRoad(web, leg, roadPath, pickup, destination, rider, devicePoint);
        web.Source=url;
        web.HeightRequest=-1;
        if (bare)
        {
            web.HeightRequest = 220;
            return web;
        }
        if (fullScreen) {
#if PARTNER
            var expanded=new Grid();
            expanded.Add(web);
            var warning=new Label {BackgroundColor=Color.FromArgb("#A20F24"),TextColor=Colors.White,
                Padding=12,FontSize=18,FontAttributes=FontAttributes.Bold,VerticalOptions=LayoutOptions.Start,InputTransparent=true};
            expanded.Add(warning);
            void UpdateWarning(){warning.Text=RoadWarnings.Message;warning.IsVisible=warning.Text.Length>0;}
            UpdateWarning();
            expanded.Loaded+=(_,_)=>{RoadWarnings.Changed+=UpdateWarning;UpdateWarning();};
            expanded.Unloaded+=(_,_)=>RoadWarnings.Changed-=UpdateWarning;
            return expanded;
#else
            return web;
#endif
        }
        var expand = new Button {
            Text=urdu ? "پورا نقشہ" : "Full map", FontSize=12, Padding=new Thickness(9,0),
            Margin=new Thickness(6), HeightRequest=39, MinimumHeightRequest=39,
            BackgroundColor=Colors.White, TextColor=Color.FromArgb("#172944"),
            HorizontalOptions=LayoutOptions.Start, VerticalOptions=LayoutOptions.Start,
        };
        var container = new Grid { HeightRequest=240, FlowDirection=FlowDirection.LeftToRight };
        container.Add(web);
        container.Add(expand);
        expand.Clicked += async (_, _) =>
        {
            if (!expand.IsEnabled) return;
            expand.IsEnabled=false;
            try {
                var close = new Button { Text=urdu ? "\u0648\u0627\u067e\u0633" : "Back to ride" };
                var full = new Grid { RowDefinitions={new RowDefinition(GridLength.Auto),new RowDefinition(GridLength.Star),new RowDefinition(GridLength.Auto)} };
                full.Add(close);
                var modal = new ContentPage { Content=full };
                async Task Close() {
                    if (modal.Navigation.ModalStack.LastOrDefault()==modal) await modal.Navigation.PopModalAsync();
                }
                close.Clicked += async (_, _) => await Close();
                async void Choose(double lat, double lng) {
                    selectedPoint = new JsonObject { ["lat"] = lat, ["lng"] = lng };
                    picked?.Invoke(lat,lng);
                    await Close();
                    if (web.Handler != null)
                        await web.EvaluateJavaScriptAsync(FormattableString.Invariant(
                            $"window.quettaSetSelected && window.quettaSetSelected({lat:R},{lng:R},true)"));
                }
                full.Add(Create(simulation,address,pickup,destination,picked==null?null:Choose,zones,rider,true,
                    selectedPoint: selectedPoint,feed:feed,vehicle:vehicle,roadPath:roadPath,devicePoint:devicePoint,searching:searching,riderLabel:riderLabel,mapChrome:mapChrome,bend:bend,leg:leg),0,1);
                if(picked==null && pickup!=null && destination!=null)
                    full.Add(RouteSheet(urdu,pickup,destination),0,2);
                if(feed!=null){
                    CancellationTokenSource? watch=null;
                    modal.Appearing+=(_,_)=>{watch?.Cancel();watch=new();_=feed.WatchExpanded(watch.Token);};
                    modal.Disappearing+=(_,_)=>{watch?.Cancel();watch?.Dispose();watch=null;};
                }
                await container.Navigation.PushModalAsync(modal);
            }
            finally { expand.IsEnabled=true; }
        };
        return container;

        async Task ShowClosures(){
            var zones=await RoadWarnings.Load();
            var json=System.Text.Json.JsonSerializer.Serialize(zones,System.Text.Json.JsonSerializerOptions.Web);
            if(web.Handler!=null)try{await web.EvaluateJavaScriptAsync("window.quettaZones?.("+json+")");}catch(InvalidOperationException){}
        }
        void Add(string prefix,JsonNode? point)
        {
            if (point==null) return;
            foreach (var key in new[]{"lat","lng"})
                parts.Add(prefix+(key=="lat"?"Lat":"Lng")+"="+point.Num(key).ToString("R",CultureInfo.InvariantCulture));
        }
    }

    static readonly System.Collections.Generic.Dictionary<string, string> roadCache = new();

    static void SnapRoad(WebView web, string leg, string roadPath, JsonNode? pickup, JsonNode? destination, JsonNode? rider, JsonNode? devicePoint)
    {
        if (roadPath.Length > 0 && leg != "pickup") return;
        JsonNode? start = leg == "pickup" ? rider ?? devicePoint ?? pickup : pickup;
        JsonNode? end = leg == "pickup" ? pickup : destination;
        if (start == null || end == null) return;
        double aLat = start.Num("lat"), aLng = start.Num("lng"), bLat = end.Num("lat"), bLng = end.Num("lng");
        if (!double.IsFinite(aLat) || !double.IsFinite(bLat) || (Math.Abs(aLat - bLat) < 0.00001 && Math.Abs(aLng - bLng) < 0.00001)) return;
        var pending = RoadLine(aLat, aLng, bLat, bLng);
        web.Navigated += async (_, _) =>
        {
            try
            {
                var encoded = await pending;
                if (web.Handler == null) return;
                var script = encoded.Length == 0
                    ? "window.quettaRoadMissed&&window.quettaRoadMissed()"
                    : "window.quettaApplyRoad&&window.quettaApplyRoad(" + System.Text.Json.JsonSerializer.Serialize(encoded) + ")";
                await web.EvaluateJavaScriptAsync(script);
            }
            catch (Exception) { }
        };
    }

    static async Task<string> RoadLine(double aLat, double aLng, double bLat, double bLng)
    {
        string key = FormattableString.Invariant($"{aLat:0.0000},{aLng:0.0000},{bLat:0.0000},{bLng:0.0000}");
        lock (roadCache) if (roadCache.TryGetValue(key, out var cached)) return cached;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("QuettaRide/0.2");
            string geometry = "";
            foreach (var root in new[]
            {
                "https://router.project-osrm.org/route/v1/driving/",
                "https://router.project-osrm.org/route/v1/bike/",
                "https://routing.openstreetmap.de/routed-car/route/v1/driving/"
            })
            {
                geometry = await ReadRoute(http, root, aLat, aLng, bLat, bLng);
                if (geometry.Length > 0) break;
            }
            if (geometry.Length == 0) return "";
            return Remember(key, geometry);
        }
        catch (Exception) { return ""; }
    }

    static async Task<string> ReadRoute(HttpClient http, string root, double aLat, double aLng, double bLat, double bLng)
    {
        var url = FormattableString.Invariant($"{root}{aLng:0.######},{aLat:0.######};{bLng:0.######},{bLat:0.######}?overview=full&geometries=polyline");
        using var response = await http.GetAsync(url);
        if (!response.IsSuccessStatusCode) return "";
        using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (!doc.RootElement.TryGetProperty("routes", out var routes) || routes.GetArrayLength() == 0) return "";
        var geometry = routes[0].TryGetProperty("geometry", out var line) ? line.GetString() ?? "" : "";
        return geometry.Length is < 8 or > 16000 ? "" : geometry;
    }

    static string Remember(string key, string geometry)
    {
        lock (roadCache)
        {
            if (roadCache.Count > 80) roadCache.Clear();
            roadCache[key] = geometry;
        }
        return geometry;
    }

    static View RouteSheet(bool urdu,JsonNode pickup,JsonNode drop)
    {
        var details=new VerticalStackLayout {Spacing=4,IsVisible=false,Padding=new Thickness(16,3,16,13)};
        foreach(var (label,point) in new[]{(urdu?"پک اپ":"Pickup",pickup),(urdu?"منزل":"Destination",drop)})
            details.Add(new Label {Text=label+" · "+point.Str("name"),FontSize=16,TextColor=Color.FromArgb("#17273e")});
        var sheet=new VerticalStackLayout{BackgroundColor=Color.FromArgb("#FFF8EB")};
        var toggle=new Button{Text=urdu?"سفر کی تفصیل":"Show trip stops",MinimumHeightRequest=48,
            BackgroundColor=Colors.Transparent,TextColor=Color.FromArgb("#172c4b"),TextTransform=TextTransform.None};
        bool open=false;
        toggle.Clicked+=(_,_)=>{
            open=!open;
            details.AbortAnimation("TripStops");
            toggle.Text=open?(urdu?"تفصیل بند کریں":"Hide trip stops"):(urdu?"سفر کی تفصیل":"Show trip stops");
            if(!Android.Animation.ValueAnimator.AreAnimatorsEnabled()){details.IsVisible=open;details.TranslationY=0;details.Opacity=1;return;}
            details.IsVisible=true;
            bool target=open;
            new Animation(p=>{details.TranslationY=(1-p)*7;details.Opacity=p;},target?0:1,target?1:0,Easing.CubicOut)
                .Commit(details,"TripStops",length:150,finished:(_,cancelled)=>{if(!cancelled)details.IsVisible=target;});
        };
        sheet.Add(toggle);sheet.Add(details);return sheet;
    }
}

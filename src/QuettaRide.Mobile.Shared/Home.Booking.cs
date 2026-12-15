using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    bool DevelopmentMap => info["development"]?.GetValue<bool>() == true;
    string placeTab = "map";
    readonly System.Collections.Generic.Dictionary<string, JsonNode> classEstimates = new();

    bool quoting;
    bool serviceChosen;
    int quoteSerial;

    void CustomerHome()
    {
        if (!serviceChosen)
        {
            service = "Ride";
            var rides = CustomerVehicleTypes().Where(type => type != "Parcel").ToList();
            if (rides.Count > 0 && !rides.Contains(vehicle)) vehicle = rides[0];
            serviceChosen = true;
            quoteMore = true;
        }
        DrawBooking();
    }

    void DrawBooking()
    {
        if (pickup == null && KnownDevicePoint() is { } here) pickup = here;
        if (destination == null && savedPlaces["recent"] is JsonArray { Count: > 0 } recent && recent[0] is JsonObject last)
        {
            bool same = pickup != null && last.Str("name") == pickup.Str("name")
                && Math.Abs(last.Num("lat") - pickup.Num("lat")) < 0.0002
                && Math.Abs(last.Num("lng") - pickup.Num("lng")) < 0.0002;
            if (!same) destination = last.DeepClone();
        }
        if (QuoteStillFits())
        {
            ShowQuote();
            return;
        }
        if (quoting) return;
        if (pickup != null && destination != null)
        {
            BookingPreview();
            _ = Run(RequestOffer);
            return;
        }
        BookingPreview();
    }

    bool QuoteStillFits()
    {
        if (estimate == null || pickup == null || destination == null) return false;
        string kind = service == "Parcel" ? "Parcel" : "Ride";
        if (!string.Equals(estimate.Str("serviceType"), kind, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(estimate.Str("vehicleType"), vehicle, StringComparison.OrdinalIgnoreCase)) return false;
        return SamePoint(pickup, estimate.Str("pickup"), estimate.Num("pickLat"), estimate.Num("pickLng"))
            && SamePoint(destination, estimate.Str("destination"), estimate.Num("dropLat"), estimate.Num("dropLng"));
    }

    static bool SamePoint(JsonNode point, string name, double lat, double lng) =>
        point.Str("name") == name && Math.Abs(point.Num("lat") - lat) < 0.0002 && Math.Abs(point.Num("lng") - lng) < 0.0002;

    async Task RequestOffer()
    {
        if (pickup == null || destination == null) throw new InvalidOperationException(L("Select a pickup and destination first.", "پہلے پک اپ اور منزل منتخب کریں۔"));
        if (otherPassenger && service == "Ride" && (passengerName.Trim().Length == 0 || passengerPhone.Trim().Length == 0))
            throw new InvalidOperationException(L("Enter the passenger’s name and mobile number.", "مسافر کا نام اور موبائل نمبر درج کریں۔"));
        int serial = ++quoteSerial;
        quoting = true;
        try
        {
            string promo = service == "Ride" && bookingPromo.Trim().Length > 0 ? bookingPromo.Trim() : "";
            async Task<JsonNode> QuoteOne(string type, string kind) =>
                await api.Call("customer/quotes", new { pickup, destination, vehicleType = type, serviceType = kind, promoCode = promo.Length == 0 ? null : promo });
            string selected = service == "Parcel" ? (vehicle is "Bike" or "Rickshaw" ? vehicle : "Bike") : vehicle;
            var next = await QuoteOne(selected, service);
            if (serial != quoteSerial) return;
            estimate = next;
            classEstimates.Clear();
            classEstimates[service == "Parcel" ? "Parcel" : selected] = estimate;
            if (service == "Parcel") classEstimates[selected] = estimate;
            quotedPromo = promo;
            offeredFarePaisa = null;
            billingCompanyId = null;
            if (!FeatureOn("Company")) companies = new JsonArray();
            bookingKey = Guid.NewGuid().ToString();
            ShowQuote();
            var others = service == "Ride"
                ? CustomerVehicleTypes().Where(type => type != "Parcel" && type != selected).ToArray()
                : service == "Parcel" ? new[] { "Bike", "Rickshaw" }.Where(type => type != selected).ToArray() : [];
            var found = new System.Collections.Concurrent.ConcurrentDictionary<string, JsonNode>();
            await Task.WhenAll(others.Select(async type =>
            {
                try { found[type] = await QuoteOne(type, service == "Parcel" ? "Parcel" : "Ride"); }
                catch (HttpRequestException) { }
            }));
            try { await RefreshWallet(); } catch (Exception) { }
            try
            {
                if (FeatureOn("Company")) companies = await api.Call("customer/companies");
            }
            catch (HttpRequestException) { }
            if (serial != quoteSerial || screen != "quote") return;
            foreach (var pair in found) classEstimates[pair.Key] = pair.Value;
            bool typingParcel = service == "Parcel" && (parcelName.Length > 0 || parcelPhone.Length > 0 || parcelDescription.Length > 0);
            if (!typingParcel) ShowQuote();
        }
        finally
        {
            if (serial == quoteSerial) quoting = false;
        }
    }

    async Task RefreshWallet()
    {
        try
        {
            var wallet = await api.Call("wallet");
            walletPaisa = (long)wallet.Num("available");
            long posted = (long)wallet.Num("balance");
            pendingDues = posted < 0 ? -posted : 0;
        }
        catch (Exception) { walletPaisa = 0; pendingDues = 0; }
    }

    Func<JsonNode, Task>? addressPicked;
    string? lastMapTrip;
    JsonNode? lastMapFix;
    TripMapFeed? trackingMap;

    void ShowTripMap(JsonNode quote, JsonNode? rider = null, string? tripId = null,string state="", bool directions = true, string riderLabel = "")
    {
        var from = Point(quote.Str("pickup"), quote.Num("pickLat"), quote.Num("pickLng"));
        var to = Point(quote.Str("destination"), quote.Num("dropLat"), quote.Num("dropLng"));
        JsonNode? previous = null;
        bool sameTrip = tripId != null && tripId == lastMapTrip;
        if (sameTrip && rider != null && lastMapFix != null &&
            lastMapFix["stale"]?.GetValue<bool>() != true && rider["stale"]?.GetValue<bool>() != true &&
            DateTimeOffset.TryParse(lastMapFix.Str("observed"), out var before) &&
            DateTimeOffset.TryParse(rider.Str("observed"), out var now) && (now - before).TotalSeconds is > 0 and <= 45)
            previous = lastMapFix;
        lastMapTrip = tripId;
        lastMapFix = rider;
        if(tripId!=null && trackingMap?.TripId!=tripId)trackingMap=new TripMapFeed(tripId);
        var feed=tripId==null?null:trackingMap;
        feed?.Update(rider);
        string leg = Partner && state is "Assigned" or "Arrived" ? "pickup" : "";
        bool toPickup = leg == "pickup";
        bool bare = Partner && !directions;
        string road = leg == "pickup" ? "" : quote.Str("roadPath");
        var map = BookingMap.Create(DevelopmentMap, api.Address, from, to, rider: rider,
            previousRider: previous, animateEntrance: !sameTrip,feed:feed,vehicle:quote.Str("vehicleType"),roadPath:road,riderLabel:riderLabel,leg:leg,bare:bare,mapChrome:!bare);
        if (bare && map is WebView web)
        {
            var frame = new Grid { HeightRequest = 220 };
            frame.Add(web);
            var tools = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End, Margin = new Thickness(8) };
            tools.Add(MapDot("◎", async () =>
            {
                if (web.Handler != null) await web.EvaluateJavaScriptAsync("document.getElementById('recenter')&&document.getElementById('recenter').click()");
            }));
            if (state != "Arrived")
                tools.Add(MapDot("⛶", () => OpenRoadMap(from, to, rider, quote, leg, riderLabel)));
            frame.Add(tools);
            frame.Add(GoogleMapsButton(rider ?? from, toPickup ? from : to));
            Body.Add(new Border
            {
                Content = frame, Padding = 0, HeightRequest = 220, BackgroundColor = C("#1E293B"), Stroke = C("#1E293B"), StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }
            });
        }
        else Body.Add(Panel(map, 0));
        if (directions || Partner)
        {
            var origin = toPickup ? rider ?? from : from;
            var target = toPickup ? from : to;
            if (!(map is WebView)) Body.Add(GoogleMapsButton(origin, target));
        }
        if (!directions && !Partner) return;
        if (state == "Arrived") return;
        Link(toPickup?L("Navigate to pickup","پک اپ تک راستہ"):L("Open in Google Maps","گوگل میپس میں کھولیں"), L("Turn by turn","موڑ در موڑ"), async () =>
        {
            var mode=quote.Str("vehicleType")=="Bike"?"two-wheeler":"driving";
            var target=toPickup?from:to;
            var here=rider??from;
            var origin=FormattableString.Invariant($"&origin={here.Num("lat"):R},{here.Num("lng"):R}");
            var url=FormattableString.Invariant($"https://www.google.com/maps/dir/?api=1{origin}&destination={target.Num("lat"):R},{target.Num("lng"):R}&travelmode={mode}");
            await Launcher.Default.OpenAsync(url);
        });
    }

    Button GoogleMapsButton(JsonNode origin, JsonNode destination)
    {
        var button = new Button
        {
            Text = L("Google Maps", "گوگل میپس"), FontSize = 11, FontAttributes = FontAttributes.Bold,
            TextColor = C("#1D4ED8"), BackgroundColor = Colors.White, CornerRadius = 14, HeightRequest = 32,
            Padding = new Thickness(10, 0), HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End,
            Margin = new Thickness(10, 0, 0, 10)
        };
        button.Clicked += async (_, _) =>
        {
            var url = FormattableString.Invariant(
                $"https://www.google.com/maps/dir/?api=1&origin={origin.Num("lat"):R},{origin.Num("lng"):R}&destination={destination.Num("lat"):R},{destination.Num("lng"):R}&travelmode=driving");
            if (!await Launcher.Default.TryOpenAsync(url))
                throw new InvalidOperationException(L("Google Maps could not open.", "گوگل میپس نہیں کھل سکا۔"));
        };
        return button;
    }

    Button MapDot(string glyph, Func<Task> act)
    {
        var button = new Button
        {
            Text = glyph, FontSize = 16, TextColor = Colors.White, BackgroundColor = Color.FromRgba(15, 23, 42, 0.92),
            WidthRequest = 36, HeightRequest = 36, CornerRadius = 18, Padding = 0, BorderColor = C("#334155"), BorderWidth = 1
        };
        button.Clicked += (_, _) => _ = Run(act);
        return button;
    }

    async Task OpenRoadMap(JsonNode from, JsonNode to, JsonNode? rider, JsonNode quote, string leg, string riderLabel)
    {
        var close = new Button { Text = L("Back to ride", "سفر پر واپس"), TextColor = Colors.White, BackgroundColor = C("#111827") };
        var full = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }, BackgroundColor = C("#0B1220") };
        full.Add(close);
        full.Add(BookingMap.Create(DevelopmentMap, api.Address, from, to, rider: rider, fullScreen: true, vehicle: quote.Str("vehicleType"),
            roadPath: quote.Str("roadPath"), riderLabel: riderLabel, leg: leg, mapChrome: false), 0, 1);
        var modal = new ContentPage { Content = full };
        close.Clicked += async (_, _) => { if (modal.Navigation.ModalStack.LastOrDefault() == modal) await modal.Navigation.PopModalAsync(); };
        await Navigation.PushModalAsync(modal);
    }

    PlaceSearch? placeSearch;
    Func<Task>? addressBack;
    JsonNode? searchPickup, searchDestination, phonePoint;
    static JsonNode Point(string name, double lat, double lng) =>
        new JsonObject { ["name"] = name, ["lat"] = lat, ["lng"] = lng };

    async Task<Location> Fix()
    {
        if (RideClient.TestingBuild) return new Location(30.1943, 67.0000) { Accuracy = 6, Timestamp = DateTimeOffset.UtcNow };
        if (await Permissions.RequestAsync<Permissions.LocationWhenInUse>() != PermissionStatus.Granted)
            throw new PermissionException(L("Allow location in Android settings to use GPS.", "جی پی ایس کے لیے اینڈرائیڈ کی ترتیبات میں مقام کی اجازت دیں۔"));
        return await Geolocation.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.High, TimeSpan.FromSeconds(18)))
            ?? throw new Exception(L("GPS could not get a location. Try again with a clearer view of the sky.", "جی پی ایس کو مقام نہیں ملا۔ کھلی جگہ پر دوبارہ کوشش کریں۔"));
    }
}

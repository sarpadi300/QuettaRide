using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    bool DevelopmentMap => info["development"]?.GetValue<bool>() == true;
    string placeTab = "map";
    readonly System.Collections.Generic.Dictionary<string, JsonNode> classEstimates = new();

    void CustomerHome()
    {
        FrontBooking();
    }

    async Task RequestOffer()
    {
        if(pickup==null || destination==null)throw new InvalidOperationException(L("Select a pickup and destination first.","پہلے پک اپ اور منزل منتخب کریں۔"));
        if(otherPassenger && service=="Ride" && (passengerName.Trim().Length==0 || passengerPhone.Trim().Length==0))
            throw new InvalidOperationException(L("Enter the passenger’s name and mobile number.","مسافر کا نام اور موبائل نمبر درج کریں۔"));
        string promo = service=="Ride" && bookingPromo.Trim().Length>0 ? bookingPromo.Trim() : "";
        async Task<JsonNode> QuoteOne(string type, string kind)
        {
            return await api.Call("customer/quotes", new { pickup, destination, vehicleType = type, serviceType = kind, promoCode = promo.Length==0 ? null : promo });
        }
        string selected = service=="Parcel" ? "Bike" : vehicle;
        estimate = await QuoteOne(selected, service);
        classEstimates.Clear();
        classEstimates[service=="Parcel" ? "Parcel" : selected] = estimate;
        quotedPromo = promo;
        if (service=="Ride")
        {
            var others = CustomerVehicleTypes().Where(type => type != "Parcel" && type != selected).ToArray();
            var found = new System.Collections.Concurrent.ConcurrentDictionary<string, JsonNode>();
            await Task.WhenAll(others.Select(async type =>
            {
                try { found[type] = await QuoteOne(type, "Ride"); }
                catch (HttpRequestException) { }
            }));
            foreach (var pair in found) classEstimates[pair.Key] = pair.Value;
        }
        offeredFarePaisa=null;
        await RefreshWallet();
        await LoadAvailability();
        companies=FeatureOn("Company")?await api.Call("customer/companies"):new JsonArray();billingCompanyId=null;
        bookingKey=Guid.NewGuid().ToString();
        ShowQuote();
    }

    async Task RefreshWallet()
    {
        try { walletPaisa = (long)(await api.Call("wallet")).Num("available"); }
        catch (Exception) { walletPaisa = 0; }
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
        Body.Add(Panel(BookingMap.Create(DevelopmentMap, api.Address, from, to, rider: rider,
            previousRider: previous, animateEntrance: !sameTrip,feed:feed,vehicle:quote.Str("vehicleType"),roadPath:quote.Str("roadPath"),riderLabel:riderLabel), 0));
        if (!directions) return;
        bool toPickup=Partner && state is "Assigned" or "Arrived";
        Link(toPickup?L("Navigate to pickup","پک اپ تک راستہ"):L("Road directions","سڑک کا راستہ"), L("Open in Google Maps","گوگل میپس میں کھولیں"), async () =>
        {
            var mode=quote.Str("vehicleType")=="Bike"?"two-wheeler":"driving";
            var target=toPickup?from:to;
            var origin=tripId!=null && Partner?"":FormattableString.Invariant($"&origin={from.Num("lat"):R},{from.Num("lng"):R}");
            var url=FormattableString.Invariant($"https://www.google.com/maps/dir/?api=1{origin}&destination={target.Num("lat"):R},{target.Num("lng"):R}&travelmode={mode}");
            await Launcher.Default.OpenAsync(url);
        });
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

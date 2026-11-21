using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    bool DevelopmentMap => info["development"]?.GetValue<bool>() == true;

    void CustomerHome()
    {
        FrontBooking();
    }

    async Task RequestOffer()
    {
        if(pickup==null || destination==null)throw new InvalidOperationException(L("Select a pickup and destination first.","پہلے پک اپ اور منزل منتخب کریں۔"));
        if(service=="Parcel")_ = ParcelBooking();
        if(otherPassenger && service=="Ride" && (passengerName.Trim().Length==0 || passengerPhone.Trim().Length==0))
            throw new InvalidOperationException(L("Enter the passenger’s name and mobile number.","مسافر کا نام اور موبائل نمبر درج کریں۔"));
        estimate=await api.Call("customer/quotes",new{pickup,destination,vehicleType=vehicle,serviceType=service});
        offeredFarePaisa=null;
        await LoadAvailability();
        companies=FeatureOn("Company")?await api.Call("customer/companies"):new JsonArray();billingCompanyId=null;
        bookingKey=Guid.NewGuid().ToString();
        ShowQuote();
    }

    void ShowQuote()
    {
        if (estimate is null)
            throw new InvalidOperationException(L("Get a fare estimate first.", "پہلے کرایہ معلوم کریں۔"));
        bool chooseRider = estimate.Str("serviceType") == "Ride" && FeatureOn("RiderChoice");
        Start("quote", chooseRider ? L("Review your fare", "اپنا کرایہ دیکھیں") : L("Confirm booking", "بکنگ کی تصدیق"));
        bool adjustable = estimate.Num("offerStepPaisa") > 0 && estimate["fareDetails"] != null;
        Route(estimate, adjustable);
        ShowTripMap(estimate);
        FareDetails(estimate, reviewingOffer: adjustable);
        var pickupNote=Field(L("Pickup note (optional)","پک اپ کی ہدایت (اختیاری)"),note);
        pickupNote.Placeholder=L("e.g. Meet me at the main gate","مثلاً مرکزی دروازے پر ملیں");
        pickupNote.MaxLength=200;pickupNote.TextChanged+=(_,e)=>note=e.NewTextValue??"";
        ShowAvailability();
        Notice(adjustable
            ? L("You can change your offer while searching. The fare is fixed when a rider is assigned.", "رائیڈر مقرر ہونے تک آپ اپنی پیشکش بدل سکتے ہیں۔")
            : L("Fixed fare. Free cancellation before the trip starts.", "کرایہ مقرر ہے۔ سفر شروع ہونے سے پہلے منسوخی مفت ہے۔"));
        if(chosenPayment=="Cash")BillingChoice(estimate);
        else Card(Stat(L("Payment","ادائیگی"),PaymentLabel(chosenPayment)));
        if(otherPassenger && service=="Ride")Card(Stat(L("Passenger","مسافر"), passengerName));
        if (estimate.Str("provider").Length > 0) Text(estimate.Str("provider"), 13);
        if (chooseRider) Text(L("Find riders at this fare, then choose the profile you want to book.",
            "اس کرائے پر دستیاب رائیڈرز تلاش کریں، پھر اپنی پسند کا رائیڈر منتخب کریں۔"), 15);
        Button(chooseRider ? L("Find riders", "رائیڈرز تلاش کریں") : L("Confirm booking", "بکنگ کی تصدیق کریں"), async () =>
        {
            await api.Call(chooseRider ? "customer/ride-searches" : "customer/book", new { quoteId = estimate.Str("id"), operation = bookingKey, note, offeredFarePaisa, passenger=otherPassenger && service=="Ride"?new{name=passengerName.Trim(),phone=passengerPhone.Trim()}:null,paymentChoice=billingCompanyId==null?chosenPayment:"Cash", parcel=service=="Parcel"?ParcelBooking():null, companyId=billingCompanyId });
            RideAudio.Play(RideCue.Confirm);
            ClearPassenger();
            note="";
            ClearParcel();
            await Dashboard();
        });
        Back();
    }

    Func<JsonNode, Task>? addressPicked;
    string? lastMapTrip;
    JsonNode? lastMapFix;
    TripMapFeed? trackingMap;

    void ShowTripMap(JsonNode quote, JsonNode? rider = null, string? tripId = null,string state="")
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
            previousRider: previous, animateEntrance: !sameTrip,feed:feed,vehicle:quote.Str("vehicleType"),roadPath:quote.Str("roadPath")), 0));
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
    Task Choose(bool origin, bool redraw = false, Func<JsonNode, Task>? onPick = null, Func<Task>? onBack = null,
        string prefill = "", JsonNode? mapPickup = null, JsonNode? mapDestination = null, JsonNode? initialPin = null)
    {
        if (!redraw) {
            searchTerm = prefill;
            chosenPin = initialPin?.DeepClone();
            phonePoint = KnownDevicePoint();
            addressPicked = onPick;
            addressBack = onBack;
            searchPickup = mapPickup ?? pickup;
            searchDestination = mapDestination ?? destination;
        }
        choosingOrigin = origin;
        Start("search", origin ? L("Meet me here", "ملاقات کی جگہ") : L("Choose destination", "منزل منتخب کریں"));
        async Task Pick(JsonNode value)
        {
            if (addressPicked != null) { await addressPicked(value); return; }
            if (origin) {pickup = value;fromDraft="";} else {destination = value;toDraft="";await RememberDestination(value);}
            await Dashboard();
        }
        var field = Field(L("Search place or landmark", "جگہ یا نشانی تلاش کریں"), searchTerm);
        field.Placeholder = L("Place name", "جگہ کا نام");
        field.ReturnType = ReturnType.Search;
        field.MaxLength = 100;
        field.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
        var results = new VerticalStackLayout { Spacing = 5 };
        var status = Caption("");
        status.IsVisible = false;
        void Status(string message)
        {
            status.Text = message;
            status.IsVisible = message.Length > 0;
        }
        Func<JsonNode,Task> selectResult=Pick;
        var search = new PlaceSearch(
            (query, token) => api.Call("places?q=" + Uri.EscapeDataString(query), cancellationToken: token),
            () =>
            {
                results.Clear();
                Status(L("Searching places…", "جگہیں تلاش ہو رہی ہیں…"));
            },
            items =>
            {
                results.Clear();
                Status(items.Count == 0 && searchTerm.Trim().Length > 0
                    ? L("No places found. Try another name or choose on the map.", "کوئی جگہ نہیں ملی۔ دوسرا نام لکھیں یا نقشے پر جگہ چنیں۔") : "");
                foreach (var item in items.OfType<JsonNode>())
                {
                    var detail=item.Str("area");
                    if(phonePoint!=null && !RideClient.TestingBuild){
                        var km=Location.CalculateDistance(phonePoint.Num("lat"),phonePoint.Num("lng"),item.Num("lat"),item.Num("lng"),DistanceUnits.Kilometers);
                        detail=string.Join(" · ",new[]{detail,$"{km:0.0} "+L("km from your phone","کلومیٹر فون سے")}.Where(t=>t.Length>0));
                    }
                    var row = LinkRow(item.Str("name"), detail, () => selectResult(item), "service_location");
                    AnimateSearchRow(row, results.Children.Count);
                    results.Add(row);
                }
            },
            () => Status(L("Places could not load. Tap Search to retry or choose on the map.",
                "جگہیں لوڈ نہیں ہو سکیں۔ دوبارہ تلاش کریں یا نقشے پر جگہ چنیں۔")));
        placeSearch = search;
        field.TextChanged += (_, e) =>
        {
            if (placeSearch != search) return;
            searchTerm = e.NewTextValue ?? "";
            _ = search.Update(searchTerm, false, DevelopmentMap);
        };
        Task Submit() => search.Update(searchTerm, true, DevelopmentMap);
        field.Completed += (_, _) => _ = Submit();
        Button(L("Search", "تلاش کریں"), () => { _ = Submit(); return Task.CompletedTask; });
        Body.Add(status);
        Body.Add(results);
        var mapHost=new Grid();
        var address=Copy("",16,true);
        var coordinates=Caption("");
        var card=new VerticalStackLayout {Spacing=3};card.Add(address);card.Add(coordinates);
        var confirmation=Panel(card,12);
        var pin=ActionButton(origin?L("Confirm pickup","پک اپ کی تصدیق"):L("Confirm destination","منزل کی تصدیق"),async ()=>{
            if(chosenPin!=null)await Pick(chosenPin);
        });
        void RenderChoice(){
            confirmation.IsVisible=pin.IsEnabled=chosenPin!=null;
            pin.Opacity=pin.IsEnabled?1:.55;
            if(chosenPin==null)return;
            address.Text=chosenPin.Str("name");
            coordinates.Text=FormattableString.Invariant($"{chosenPin.Num("lat"):F5}, {chosenPin.Num("lng"):F5}");
            if(chosenPin["accuracy"]!=null)coordinates.Text+="  ± "+chosenPin.Num("accuracy").ToString("0")+" m";
        }
        async Task ResolvePin(JsonNode point){
            // Coalesce taps and ignore a response after a different pin or screen is selected.
            await Task.Delay(350);
            if(placeSearch!=search || chosenPin!=point)return;
            var name=await NearbyAddress(point.Num("lat"),point.Num("lng"));
            if(placeSearch==search && chosenPin==point && name!=null){point["name"]=name;RenderChoice();}
        }
        void ShowMap(){
            mapHost.Clear();
            var map=BookingMap.Create(DevelopmentMap,api.Address,searchPickup,searchDestination,(lat,lng)=>{
                chosenPin=Point(L("Map pin","نقشے کا مقام"),lat,lng);
                RenderChoice();_=ResolvePin(chosenPin);
            },selectedPoint:chosenPin,devicePoint:phonePoint);
            SemanticProperties.SetDescription(map,L("Choose a point on the map","نقشے پر مقام چنیں"));
            mapHost.Add(map);
        }
        var settings=ActionButton(L("Open Android settings","اینڈرائیڈ سیٹنگز کھولیں"),()=>{AppInfo.ShowSettingsUI();return Task.CompletedTask;},true);
        settings.IsVisible=false;
        Button(RideClient.TestingBuild?L("Use test location in Quetta","کوئٹہ کا ٹیسٹ مقام استعمال کریں"):L("Use current GPS location","فون کا موجودہ مقام استعمال کریں"),async ()=>{
            Location pos;
            try{pos=await Fix();}
            catch(FeatureNotEnabledException){Feedback(L("Turn on Android Location, then retry or select a map pin.","فون کا مقام آن کریں یا نقشے سے مقام چنیں۔"),true);return;}
            catch(PermissionException){Feedback(L("Allow location in Android settings or select a map pin.","سیٹنگز میں اجازت دیں یا نقشے سے مقام چنیں۔"),true);settings.IsVisible=true;return;}
            if(placeSearch!=search)return;
            settings.IsVisible=false;
            chosenPin=Point(RideClient.TestingBuild?L("Quetta test location","کوئٹہ کا ٹیسٹ مقام"):L("Current GPS location","فون کا موجودہ مقام"),pos.Latitude,pos.Longitude);
            if(!RideClient.TestingBuild && pos.Accuracy is >0)chosenPin["accuracy"]=pos.Accuracy.Value;
            phonePoint=RideClient.TestingBuild?null:chosenPin.DeepClone();
            RenderChoice();ShowMap();
            if(!RideClient.TestingBuild)_=ResolvePin(chosenPin);
            await PageScroll.ScrollToAsync(mapHost,ScrollToPosition.Start,false);
        },true);
        Body.Add(settings);
        Section(L("Choose on the map","نقشے سے مقام چنیں"));
        if(origin && addressPicked==null)
        {
            Text(L("Move the pin to the gate or roadside spot where your rider should meet you.",
                   "پن اس دروازے یا سڑک کنارے جگہ پر رکھیں جہاں رائیڈر آپ سے ملے گا۔"),14);
            selectResult=async item=>{
                chosenPin=item.DeepClone();
                ShowMap();RenderChoice();
                await PageScroll.ScrollToAsync(mapHost,ScrollToPosition.Start,false);
            };
        }
        ShowMap();RenderChoice();
        Body.Add(Panel(mapHost,0));Body.Add(confirmation);Body.Add(pin);
        Back(addressBack);
        if(!string.IsNullOrWhiteSpace(searchTerm))_ = Submit();
        return Task.CompletedTask;
    }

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

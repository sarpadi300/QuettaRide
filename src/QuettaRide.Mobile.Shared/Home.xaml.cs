using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home : ContentPage
{
    readonly RideClient api = RideClient.Shared;
    readonly LiveUpdates live;
    readonly SemaphoreSlim updates = new(1, 1);
    bool ur = Preferences.Get("urdu", false), busy, started, visible;
    string screen = "loading", fingerprint = "", phone = "", challenge = "", bookingKey = "", note = "";
    string detailId = "", developmentCode = "", verificationCode = "", serverDraft = "", searchTerm = "";
    string displayedTripId = "", displayedTripState = "";
    bool detailFromHistory, choosingOrigin, showConnection, gpsNeeded, autoAccept = true, seenStopHint, feedbackOpen;
    readonly List<JsonNode> rideStops = new();
    JsonNode? pickup, destination, estimate, trip, profile, chosenPin;
    JsonNode offers = new JsonArray(), info = new JsonObject();
    string? photoKey, enteredPin, pinTrip;
    byte[]? portrait;
    DateTime lastDemoFix = DateTime.MinValue;

    bool Partner => RideClient.Partner;
    bool DemoGps => Partner && info["development"]?.GetValue<bool>() == true && (RideClient.TestingBuild || Preferences.Get("simulate.gps", false));
    string L(string english, string urdu) => ur ? urdu : english;

    public Home()
    {
        InitializeComponent();
        live = new LiveUpdates((id,kind,ride) => _ = OnLiveNotice(id,kind,ride));
        SetLanguage();
        Start("loading", L("Opening Quetta Ride", "کوئٹہ رائیڈ کھل رہی ہے"));
        Loading();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        visible = true;
#if PARTNER
        RoadWarnings.Changed-=ShowRoadWarning;
        RoadWarnings.Changed+=ShowRoadWarning;
        ShowRoadWarning();
#endif
        if (started)
        {
            if (api.LoggedIn) { live.Start(); await Poll(); }
            return;
        }
        started = true;
        await Run(async () =>
        {
            await api.Init();
            if (!api.LoggedIn) { Login(); return; }
            await Dashboard();
            if (Partner && !DemoGps && (trip != null || profile?["online"]?.GetValue<bool>() == true) &&
                await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>() == PermissionStatus.Granted)
                Tracking.Set(true);
        });
        Dispatcher.StartTimer(TimeSpan.FromSeconds(4), () => { _ = Poll(); return Handler != null; });
    }

    protected override void OnDisappearing()
    {
        visible = false;
#if PARTNER
        RoadWarnings.Changed-=ShowRoadWarning;
#endif
        Body.AbortAnimation(PageEntrance);
        SetPageMotion(1);
        live.Stop();
        base.OnDisappearing();
    }

#if PARTNER
    int warningRevision;
    async void ShowRoadWarning(){
        int revision=++warningRevision;
        RestrictionText.Text=RoadWarnings.Message;
        RestrictionBanner.IsVisible=RestrictionTint.IsVisible=RoadWarnings.Message.Length>0;
        if(RestrictionTint.IsVisible){
            await Task.Delay(2400);
            if(revision==warningRevision)RestrictionTint.IsVisible=false;
        }
    }
#endif
    protected override bool OnBackButtonPressed()
    {
        if(Drawer.IsVisible){Drawer.IsVisible=false;return true;}
        if (busy) return true;
        if (screen is "signup" or "recovery" or "reset" or "smslogin" or "code") { Login(); return true; }
        if (screen == "accountdetails") return base.OnBackButtonPressed();
        if (api.LoggedIn && screen is not ("home" or "loading"))
        {
            _ = Run(backTarget ?? (() => Dashboard()));
            return true;
        }
        return base.OnBackButtonPressed();
    }

    async Task Poll()
    {
        var receipt = screen == "detail" ? pendingReceiptId : null;
        if (!visible || busy || (screen != "home" && screen!="chat" && receipt == null) || !updates.Wait(0)) return;
        try
        {
            if(screen=="chat")await RefreshChat();
            else if (receipt != null) await RefreshPendingReceipt(receipt);
            else await Dashboard(false);
        }
        catch (Exception ex)
        {
            if (!busy && visible)
            {
                if (!api.LoggedIn) Login();
                refreshError = true;
                string detail = ex.Message;
                if (detail.Contains("Timeout", StringComparison.OrdinalIgnoreCase) || detail.Contains("cancel", StringComparison.OrdinalIgnoreCase))
                    detail = L("The connection was slow. This trip is still open.", "کنکشن سست تھا۔ یہ سفر ابھی کھلا ہے۔");
                Feedback(L("Could not refresh. ", "تازہ معلومات حاصل نہیں ہوئیں۔ ") + detail, true);
            }
        }
        finally { updates.Release(); }
    }

    async Task Run(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        await Task.Yield();
        Loading();
        await updates.WaitAsync();
        try { await action(); }
        catch (Exception ex)
        {
            if (!api.LoggedIn && screen is not ("login" or "signup" or "recovery" or "reset" or "smslogin" or "code")) Login();
            else if (screen == "loading")
            {
                Start("loading", L("Quetta Ride", "کوئٹہ رائیڈ"));
                bool closedTest = ex is HttpRequestException http && http.StatusCode == System.Net.HttpStatusCode.NotFound
                    && (RideClient.TestingBuild || api.Address.Contains("/testing", StringComparison.OrdinalIgnoreCase));
                Button(L("Try again", "دوبارہ کوشش کریں"), () => Dashboard());
                if (closedTest)
                {
                    Feedback(L("This test app is calling a closed test server. Delete it, install the live app ride.sarpadi.com/downloads/QuettaRide-Customer.apk and sign in with your mobile number.",
                        "یہ ٹیسٹ ایپ بند ٹیسٹ سرور کو کال کر رہی ہے۔ اسے ہٹا کر لائیو ایپ انسٹال کریں: ride.sarpadi.com/downloads/QuettaRide-Customer.apk اور اپنے موبائل نمبر سے سائن ان کریں۔"), true);
                    return;
                }
            }
            Feedback(ex.Message, true);
        }
        finally
        {
            Spinner.IsRunning = Spinner.IsVisible = false;
            if (Status.Text == L("Loading…", "لوڈ ہو رہا ہے…"))
            {
                Status.Text = "";
                MessageBar.IsVisible = false;
            }
            busy = false;
            updates.Release();
        }
    }

    void SetLanguage()
    {
        FlowDirection = ur ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        SemanticProperties.SetDescription(MenuButton,L("Open menu","مینو کھولیں"));
        Brand.Text = L("Quetta Ride", "کوئٹہ رائیڈ");
        BrandRole.Text = Partner ? L("Rider partner", "رائیڈر پارٹنر") : L("Rides & deliveries", "سواریاں اور ترسیل");
        Language.Text = ur ? "English" : "اردو";
        SemanticProperties.SetDescription(Language, ur ? "Switch to English" : "اردو منتخب کریں");
        RideTab.Text = Partner ? L("Dashboard", "ڈیش بورڈ") : L("Ride", "سواری");
        HistoryTab.Text = L("History", "سفر");
        AccountTab.Text = L("Account", "اکاؤنٹ");
    }

    async void SwitchLanguage(object? sender, EventArgs e) => await Run(ApplyLanguage);

    async Task ApplyLanguage()
    {
        var drafts = fields.Select(entry => entry.Text).ToArray();
        string prior = screen;
        ur = !ur;
        Preferences.Set("urdu", ur);
        SetLanguage();
        switch (screen)
        {
            case "code": VerifyNumber(); break;
            case "smslogin": PhoneLogin(); break;
            case "signup": CustomerLogin(true); break;
            case "accountdetails": CustomerAccountDetails(); break;
            case "recovery": CustomerRecovery(false); break;
            case "reset": CustomerRecovery(true); break;
            case var view when view.StartsWith("batch", StringComparison.Ordinal) && batchRedraw != null:
                await batchRedraw(); break;
            case "search": await Choose(choosingOrigin, true); break;
            case "quote": ShowQuote(); break;
            case "shops": await ShopHome(); break;
            case "commutes": await CommuteHome(commutePage); break;
            case "commutemanifest" when manifestDeparture!=null: await CommuteManifest(manifestDeparture); break;
            case "wallet": await WalletHome(); break;
            case "bookings": await BookingsHome(); break;
            case "stops": EditStops(); break;
            case "saved": await SavedPlaces(); break;
            case "contact": await ContactUs(); break;
            case "payment-choice": await PaymentOptions(); break;
            case "shopcart": await ShopCart(); break;
            case "shopreview": ShopReview(); break;
            case "instalmentconsent": InstalmentConsent(); break;
            case "instalments": await InstalmentHistory(); break;
            case "instalmentdetail": await InstalmentDetails(instalmentId); break;
            case "ordercontents": await OrderContents(basketTripId); break;
            case "history": await History(); break;
            case "menu": await CustomerProfile(); break;
            case "profile": await Account(); break;
            case "partnerfile": await PartnerFile(); break;
            case "bidding": await BiddingSettings(); break;
            case "about": await PartnerAbout(); break;
            case "earnings": await Earnings(); break;
            case "training": await Training(true); break;
            case "detail": await Details(detailId); break;
            case "chat": await OpenChat(chatId); break;
            case "loading": OpeningRide(currentTitle); break;
            default: if (api.LoggedIn) await Dashboard(); else Login(); break;
        }
        if (screen == prior && fields.Count == drafts.Length)
            for (int i = 0; i < drafts.Length; i++) fields[i].Text = drafts[i];
    }

    async void OpenRide(object? sender, EventArgs e) => await Run(() => Dashboard());
    async void OpenHistory(object? sender, EventArgs e) => await Run(History);
    async void OpenAccount(object? sender, EventArgs e) => await Run(() => Partner ? Account() : CustomerProfile());

    void Login()
    {
        ClearPassenger();pickup=destination=null;rideStops.Clear();note=chatId=chatOperation=chatPendingText="";
        seenNotices.Clear();++alertGeneration;RideAlert.IsVisible=Drawer.IsVisible=false;
        ResetBatchDraft();
        live.Stop();
        if (RideClient.TestingBuild) { TestLogin(); return; }
        CustomerLogin(false);
    }

    void PhoneLogin()
    {
        Start(Partner ? "login" : "smslogin", L("Sign in by phone", "فون سے سائن ان کریں"));
        WelcomeScene();
        Text(L("Enter your mobile number to receive a six-digit code.", "چھ ہندسوں کا کوڈ حاصل کرنے کے لیے اپنا موبائل نمبر درج کریں۔"));
        var number = MobileNumberField();
        if (serverDraft.Length == 0) serverDraft = api.Address;
        Entry? host = null;
        async Task SendCode()
        {
            phone = ReadMobileNumber(number);
            api.SetAddress(host?.Text ?? serverDraft);
            info = await api.Call("info");
            var response = await api.Call("auth/request", new { phone, role = Partner ? "Partner" : "Customer" });
            challenge = response.Str("challenge");
            developmentCode = response.Str("developmentCode");
            verificationCode = "";
            VerifyNumber();
        }
        number.Completed += (_, _) => { if (PakistanReady(number.Text)) _ = Run(SendCode); };
        var send = Button(L("Send code", "کوڈ بھیجیں"), SendCode);
        HoldUntilPakistanNumber(number, send);
        if (showConnection || string.IsNullOrWhiteSpace(serverDraft))
        {
            host = Field(L("API server", "سرور کا پتہ"), serverDraft, Keyboard.Url);
            host.Placeholder = "https://";
            host.TextChanged += (_, e) => serverDraft = e.NewTextValue ?? "";
        }
        else Link(L("Connection settings", "کنکشن کی ترتیبات"), "", () => { showConnection = true; PhoneLogin(); return Task.CompletedTask; });
#if DEBUG
        Text(L("Development account", "آزمائشی اکاؤنٹ") + " · " + (Partner ? "3000000002" : "3000000001"), 13);
#endif
    }

    void VerifyNumber()
    {
        Start("code", L("Verify your number", "اپنے نمبر کی تصدیق کریں"));
        Card(Stat(L("Mobile number", "موبائل نمبر"), phone));
        if (developmentCode.Length > 0) Notice(L("Development OTP", "آزمائشی کوڈ") + " · " + developmentCode);
        var code = Field(L("Six-digit code", "چھ ہندسوں کا کوڈ"), verificationCode, Keyboard.Numeric);
        code.MaxLength = 6;
        code.Placeholder = "000000";
        code.TextChanged += (_, e) => verificationCode = e.NewTextValue ?? "";
        async Task Verify()
        {
            if (verificationCode.Length != 6) { code.Focus(); throw new Exception(L("Enter all six digits.", "تمام چھ ہندسے درج کریں۔")); }
            await api.Save(await api.Call("auth/verify", new { challenge, code = verificationCode }));
            verificationCode = developmentCode = challenge = "";
            Start("loading", L("Loading your ride", "آپ کی رائیڈ لوڈ ہو رہی ہے"));
            await Dashboard();
        }
        code.Completed += (_, _) => _ = Run(Verify);
        Button(L("Verify", "تصدیق کریں"), Verify);
        Button(L("Change number / resend", "نمبر تبدیل کریں یا دوبارہ بھیجیں"), () => { PhoneLogin(); return Task.CompletedTask; }, true);
    }

    DateTimeOffset infoChecked;
    async Task Dashboard(bool force = true)
    {
        var refreshInfo=force || DateTimeOffset.UtcNow-infoChecked>TimeSpan.FromSeconds(30);
        var currentInfo = refreshInfo ? await api.Call("info") : info;
        if(refreshInfo)infoChecked=DateTimeOffset.UtcNow;
        var currentProfile = await api.Call("me");
        if (!Partner && currentProfile["needsCustomerDetails"]?.GetValue<bool>() == true)
        {
            CustomerAccountDetails();
            return;
        }
        var currentTrip = (await api.Call("active"))["trip"];
        var currentOffers = Partner && currentTrip==null ? await api.Call("partner/offers") : new JsonArray();
        var currentResponses = await RiderResponses(currentTrip);
        if (currentResponses != null && currentResponses.Str("state") != currentTrip.Str("state"))
        {
            currentTrip = (await api.Call("active"))["trip"];
            currentResponses = await RiderResponses(currentTrip);
        }
        if (!force && (busy || !visible)) return;
        info = currentInfo;
        profile = currentProfile;
        if(!Partner){await LoadSavedPlaces();if(currentTrip==null)await RefreshKnownDevice();}
        trip = currentTrip;
        offers = currentOffers;
        SetRiderResponses(currentResponses);
        if (DemoGps && profile["online"]?.GetValue<bool>() == true && DateTime.UtcNow - lastDemoFix > TimeSpan.FromSeconds(20)) await DemoFix();
        var nextPhoto = Partner ? null : trip?.Str("photo");
        if (nextPhoto != photoKey)
        {
            portrait = null;
            if (!string.IsNullOrEmpty(nextPhoto))
            {
                var data = await api.Call("customer/trips/" + trip.Str("id") + "/photo/" + nextPhoto);
                portrait = Convert.FromBase64String(data.Str("image"));
            }
            photoKey = nextPhoto;
        }
        if (visible) live.Start();
        if (info["development"]?.GetValue<bool>() != true)
            try { await PushRegistration.Sync(profile.Str("phone")); } catch (HttpRequestException) { /* Next poll retries. */ }
        if (!force && (busy || !visible)) return;
        var resumeKey = "ride." + profile.Str("phone");
        if (trip != null) Preferences.Set(resumeKey, trip.Str("id"));
        else if (Preferences.Get(resumeKey, "") is { Length: > 0 } last)
        {
            try { detailFromHistory = false; await Details(last); Preferences.Remove(resumeKey); return; }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { Preferences.Remove(resumeKey); }
        }
        if (feedbackOpen && !Partner)
        {
            if (trip != null && trip.Str("state") != "Completed") feedbackOpen = false;
            else return;
        }
        // The server clock changes on every response. Trip controls only need redrawing when data changes.
        trip?.AsObject().Remove("serverTime");
        var tripLayout=trip?.DeepClone();
        tripLayout?.AsObject().Remove("position");
        if(trackingMap?.TripId==trip.Str("id"))trackingMap?.Update(trip?["position"]);
        string offerKey = OfferSignature(offers);
        string noteKey = OfficeNoteKey();
        string next = string.Join("|", tripLayout?.ToJsonString(), profile.ToJsonString(), offerKey, riderResponses?.ToJsonString(), noteKey);
        if (refreshError) { Feedback(""); refreshError = false; }
        if (!force && next == fingerprint)
        {
            ShowOfficeNote();
            return;
        }
        if (!force && Partner && trip == null && DateTime.UtcNow < counterHoldUntil && offerKey == counterHoldKey)
            return;
        if (!force && fields.Any(f => f.IsFocused) && displayedTripId == trip.Str("id") && displayedTripState == trip.Str("state")) return;
        fingerprint = next;
        displayedTripId = trip.Str("id");
        displayedTripState = trip.Str("state");
        detailFromHistory = false;
        Start("home", trip == null ? (Partner ? L("Rider dashboard", "رائیڈر ڈیش بورڈ") : L("Where to?", "کہاں جانا ہے؟")) :
            ChoosingRider(trip) ? L("Choose your rider", "اپنا رائیڈر منتخب کریں") : State(trip.Str("state")));
        if (trip != null) TripCard(trip); else if (Partner) await RiderHome(); else CustomerHome();
        ShowOfficeNote();
    }

    string OfficeNoteKey()
    {
        if (info?["notices"] is not JsonArray notes) return "";
        return string.Join(";", notes.Select(note => note.Str("id") + note.Str("text")));
    }

    void ShowOfficeNote()
    {
        if (!api.LoggedIn) return;
        if (info?["notices"] is not JsonArray notes) return;
        if (RideAlert.IsVisible && alertKind != "office") return;
        foreach (var note in notes)
        {
            var text = note.Str("text");
            var id = note.Str("id");
            if (text.Length == 0 || id.Length == 0) continue;
            var stamp = id + ":" + text;
            if (Preferences.Get("office.note." + stamp, false)) continue;
            alertKind = "office";
            alertTrip = stamp;
            RideAlert.Text = text;
            RideAlert.BackgroundColor = C("#7C2D12");
            RideAlert.IsVisible = true;
            return;
        }
        if (alertKind == "office") RideAlert.IsVisible = false;
    }

    // Live GPS and the server clock change on every poll. Rebuilding the request cards
    // for those fields pulls the Accept button out from under the rider's finger.
    static string OfferSignature(JsonNode node)
    {
        if (node is not JsonArray list) return "";
        var parts = new System.Text.StringBuilder();
        foreach (var item in list)
        {
            if (item == null) continue;
            parts.Append(item.Str("id")).Append('|')
                .Append(item.Str("state")).Append('|')
                .Append(item.Str("expires")).Append('|')
                .Append(item.Num("fare").ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('|')
                .Append(item.Num("counterFare").ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('|')
                .Append(item.Str("customerName")).Append(';');
        }
        return parts.ToString();
    }
    bool refreshError;

    string State(string state) => state switch
    {
        "Searching" => L("Finding your rider", "رائیڈر تلاش ہو رہا ہے"),
        "Assigned" => L("Rider on the way", "رائیڈر راستے میں ہے"),
        "Arrived" => L("Rider at pickup", "رائیڈر پہنچ گیا"),
        "InProgress" => L("Trip in progress", "سفر جاری ہے"),
        "Completed" => L("Trip receipt", "سفر کی رسید"),
        "Cancelled" => L("Cancelled", "منسوخ"),
        "NoRiderFound" => L("No rider found", "رائیڈر دستیاب نہیں"),
        _ => state
    };
}

using System.Text.Json.Nodes;
namespace QuettaRide.Mobile;
public partial class Home
{
    void OpenMenu(object? sender, EventArgs e)
    {
        if (!Partner) { _ = Run(CustomerProfile); return; }
        MenuItems.Clear();
        if (MenuItems.Parent is ScrollView sheet)
            sheet.BackgroundColor = Color.FromArgb(Partner ? "#12233D" : "#128A3E");
        var name = Copy(profile?.Str("name") is { Length: > 0 } person ? person : L("Profile", "پروفائل"), 22, true);
        name.TextColor = Colors.White;
        MenuItems.Add(name);
        var mobile = Copy(profile?.Str("phone") ?? "", 14);
        mobile.TextColor = Color.FromArgb("#D1FAE5");
        if (mobile.Text.Length > 0) MenuItems.Add(mobile);
        void Row(string title, Func<Task> act)
        {
            var label = new Label
            {
                Text = title, TextColor = Colors.White, FontSize = 18, FontAttributes = FontAttributes.Bold,
                Padding = new Thickness(2, 14)
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => { Drawer.IsVisible = false; await Run(act); };
            label.GestureRecognizers.Add(tap);
            SemanticProperties.SetDescription(label, title);
            MenuItems.Add(label);
            MenuItems.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#34D399") });
        }
        Row(L("Home", "گھر"), () => Dashboard());
        Row(L("Bookings", "بکنگ"), BookingsHome);
        Row(L("Wallet", "والیٹ"), WalletHome);
        if (!Partner) Row(L("Saved places", "محفوظ مقامات"), SavedPlaces);
        Row(L("Call us", "کال کریں"), CallSupport);
        Row(L("Contact us", "ہم سے رابطہ کریں"), ContactUs);
        Row(L("Account", "اکاؤنٹ"), Account);
        var language = new Label
        {
            Text = ur ? "English" : "اردو", TextColor = Colors.White, FontSize = 18, FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(2, 14)
        };
        var languageTap = new TapGestureRecognizer();
        languageTap.Tapped += (_, _) => { Drawer.IsVisible = false; SwitchLanguage(null, EventArgs.Empty); };
        language.GestureRecognizers.Add(languageTap);
        MenuItems.Add(language);
        MenuItems.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#34D399") });
        Row(L("Notifications", "اطلاعات"), () =>
        {
            var intent = new Android.Content.Intent(Android.Provider.Settings.ActionAppNotificationSettings);
            intent.PutExtra(Android.Provider.Settings.ExtraAppPackage, Android.App.Application.Context.PackageName);
            Platform.CurrentActivity?.StartActivity(intent);
            return Task.CompletedTask;
        });
        if (!Partner) Row(L("Become a rider", "رائیڈر بنیں"), () =>
        {
            Start("partner-note", L("Become a rider", "رائیڈر بنیں"));
            Notice(L("Riders use the separate City Ride Rider app. Ask the office for the rider download.",
                "رائیڈرز الگ سٹی رائیڈ رائیڈر ایپ استعمال کرتے ہیں۔ دفتر سے رائیڈر ایپ حاصل کریں۔"));
            Button(L("Contact the office", "دفتر سے رابطہ کریں"), ContactUs);
            Back();
            return Task.CompletedTask;
        });
        Row(L("Close menu", "مینو بند کریں"), () => Task.CompletedTask);
        Drawer.IsVisible=true;
    }
    void CloseMenu(object? sender,TappedEventArgs _)=>Drawer.IsVisible=false;

    string bookingsTab = "progress";

    Task CallSupport()
    {
        var phone = info.Str("supportPhone");
        if (phone.Length == 0) return ContactUs();
        try { if (PhoneDialer.Default.IsSupported) PhoneDialer.Default.Open(phone); }
        catch (Exception) { return ContactUs(); }
        return Task.CompletedTask;
    }
    readonly Queue<string> seenNotices=[];
    string alertTrip="",alertKind="";
    int alertGeneration;
    async Task OnLiveNotice(string id,string kind,string tripId)
    {
        if(!visible || !api.LoggedIn)return;
        if (!Partner && tripId.Length > 0 && kind is "Completed" or "CashRecorded" or "WalletPayment" or "DirectPaymentRecorded")
        {
            if (id.Length > 0)
            {
                if (seenNotices.Contains(id)) return;
                seenNotices.Enqueue(id);
                if (seenNotices.Count > 180) seenNotices.Dequeue();
            }
            try
            {
                var ended = await api.Call("trips/" + tripId);
                if (!visible || !api.LoggedIn) return;
                if (ended.Str("state") == "Completed")
                {
                    detailFromHistory = false;
                    ShowDetails(tripId, ended);
                }
            }
            catch (Exception) { }
            return;
        }
        if(id.Length>0){
            if(seenNotices.Contains(id))return;
            seenNotices.Enqueue(id);if(seenNotices.Count>180)seenNotices.Dequeue();
        }
        bool parcelStep = trip != null && trip.Str("id") == tripId && trip["quote"].Str("serviceType") is "Parcel" or "Shop";
        string message=kind switch{
            "Offer"=>parcelStep?L("New parcel request","پارسل کی نئی درخواست"):L("New ride request","سواری کی نئی درخواست"),
            "FareChanged"=>parcelStep?L("Parcel fare updated","پارسل کا کرایہ بدل گیا"):L("Fare offer updated","کرایے کی پیشکش تبدیل ہوگئی"),
            "Searching"=>Partner?"":parcelStep?L("Parcel booked. Finding a rider.","پارسل بک ہو گیا۔ رائیڈر تلاش ہو رہا ہے۔"):L("Ride booked. Finding a rider.","سواری بک ہو گئی۔ رائیڈر تلاش ہو رہا ہے۔"),
            "Assigned"=>Partner?(parcelStep?L("Parcel confirmed. Head to the pickup.","پارسل کنفرم۔ پک اپ کی طرف جائیں۔"):L("Ride confirmed. Head to the pickup.","سواری کنفرم۔ پک اپ کی طرف جائیں۔")):(parcelStep?L("Rider is coming for the parcel","رائیڈر پارسل لینے آ رہا ہے"):L("Rider is coming","رائیڈر آ رہا ہے")),
            "Arrived"=>Partner?L("You are at the pickup","آپ پک اپ پر پہنچ گئے"):(parcelStep?L("Rider has arrived for the parcel","رائیڈر پارسل کے لیے پہنچ گیا"):L("Rider has arrived","رائیڈر پہنچ گیا")),
            "InProgress"=>parcelStep?L("Parcel picked up","پارسل اٹھ گیا"):L("Ride started","سفر شروع ہو گیا"),
            "Completed" or "CashRecorded" or "WalletPayment" or "DirectPaymentRecorded"=>parcelStep?L("Parcel delivered","پارسل پہنچ گیا"):L("Ride ended","سفر ختم ہو گیا"),
            "DeliveryCodeReset"=>L("A new delivery code is ready","نیا ڈیلیوری کوڈ تیار ہے"),
            "CounterReceived"=>Partner?L("Counter offer sent. Waiting for the customer.","کاؤنٹر آفر بھیج دی گئی۔ صارف کا انتظار ہے۔"):(parcelStep?L("Parcel fare offer received","پارسل کی کرایہ آفر آ گئی"):L("Rider counter-offer received","رائیڈر کی کاؤنٹر آفر آ گئی")),
            "CounterDeclined"=>L("Counter offer declined","کاؤنٹر آفر مسترد ہو گئی"),
            "ProposalReceived" or "ResponseAccepted"=>L("Rider accepted the offer","رائیڈر نے پیشکش قبول کر لی"),
            "OfferDeclined" or "ResponseDeclined" or "ProposalWithdrawn" or "OfferClosed"=>L("Rider declined or the offer closed","رائیڈر نے پیشکش بند کر دی"),
            "RideMessage"=>L("New ride message","سفر کا نیا پیغام"),
            "DeceptionWarning"=>L("City Ride warning: do not take the ride offline.","سٹی رائیڈ کی تنبیہ: سواری ایپ سے باہر نہ کریں۔"),
            "Cancelled"=>parcelStep?L("Parcel cancelled","پارسل منسوخ ہو گیا"):L("Ride cancelled","سواری منسوخ ہوگئی"),
            "NoRiderFound"=>L("No rider found","کوئی رائیڈر نہیں ملا"),
            "PickupReminder"=>L("Pickup time is running out","پک اپ کا وقت ختم ہو رہا ہے"),
            _=>""};
        int revision=message.Length==0?alertGeneration:++alertGeneration;
        await Poll();
        if(message.Length==0 || revision!=alertGeneration || !visible || !api.LoggedIn || kind=="RideMessage" && screen=="chat" && chatId==tripId)return;
        if(Partner && (kind is "Offer" or "FareChanged")){
            try{
                if (screen != "home" || busy) offers = await api.Call("partner/offers");
                PaintOfferDeck();
            }catch(HttpRequestException){}
            if (kind == "Offer") return;
        }
        if(revision!=alertGeneration || !visible || !api.LoggedIn)return;
        alertKind=kind;alertTrip=tripId;RideAlert.Text=message;RideAlert.IsVisible=true;
        await Task.Delay(7000);if(revision==alertGeneration)RideAlert.IsVisible=false;
    }
    void Flash(string message)
    {
        if (message.Length==0) return;
        int revision=++alertGeneration;
        alertKind="step";alertTrip="";
        RideAlert.Text=message;RideAlert.IsVisible=true;
        _=HideFlash(revision);
    }
    async Task HideFlash(int revision)
    {
        await Task.Delay(7000);
        if (revision==alertGeneration) RideAlert.IsVisible=false;
    }
    async void OpenAlert(object? sender,EventArgs e)
    {
        if (alertKind == "office")
        {
            if (alertTrip.Length > 0) Preferences.Set("office.note." + alertTrip, true);
            RideAlert.IsVisible = false;
            alertKind = "";
            return;
        }
        RideAlert.IsVisible=false;
        if(alertKind=="RideMessage" && alertTrip.Length>0)await Run(()=>OpenChat(alertTrip));
        else await Run(()=>Dashboard());
    }

    readonly HashSet<string> quietOffers = new();

    void PaintOfferDeck()
    {
        OfferDeck.Children.Clear();
        if (!Partner || !api.LoggedIn || trip != null || offers is not JsonArray list)
        {
            OfferDeck.IsVisible = false;
            return;
        }
        var pending = list.Where(item => item != null && item.Str("state") == "Pending" && !quietOffers.Contains(item.Str("id"))).ToList();
        if (pending.Count == 0)
        {
            OfferDeck.IsVisible = false;
            return;
        }
        var host = new Grid { InputTransparent = true };
        for (int i = Math.Min(2, pending.Count - 1); i >= 1; i--)
        {
            var back = OfferToast(pending[i], pending.Count, peek: true);
            back.Margin = new Thickness(10 * i, 14 * i, 10 * i, 0);
            back.Opacity = i == 1 ? 0.72 : 0.4;
            back.InputTransparent = true;
            host.Add(back);
        }
        host.Add(OfferToast(pending[0], pending.Count, peek: false));
        OfferDeck.Add(host);
        OfferDeck.IsVisible = true;
    }

    View OfferToast(JsonNode offer, int total, bool peek)
    {
        bool parcel = offer.Str("serviceType") == "Parcel";
        string away = offer["approach"] is JsonNode approach && approach.Num("metres") > 0
            ? (approach.Num("metres") / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + L(" km away", " کلومیٹر دور")
            : offer.Num("pickupKm") > 0
                ? offer.Num("pickupKm").ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + L(" km away", " کلومیٹر دور")
                : L("nearby", "قریب");
        string stars = offer.Num("customerStars") > 0
            ? offer.Num("customerStars").ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ★" : "";
        long fare = (long)offer.Num("fare");
        string money = "PKR " + (fare / 100m).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        string who = offer.Str("customerName");
        if (who.Length == 0) who = L("Customer", "صارف");
        var card = new VerticalStackLayout { Spacing = 4, Padding = new Thickness(11, 14, 11, 10) };
        var timer = new BoxView { Color = C("#22C55E"), HeightRequest = 3, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Start, InputTransparent = true };
        var head = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        head.Add(new Label
        {
            Text = (parcel ? "📦  " : "🏍️  ") + (parcel ? L("Parcel", "پارسل") : L("New Ride", "نئی سواری")) + " · " + away,
            TextColor = C("#4ADE80"), FontSize = 11, FontAttributes = FontAttributes.Bold
        });
        head.Add(new Label { Text = money, TextColor = C("#FBBF24"), FontSize = 16, FontAttributes = FontAttributes.Bold, HorizontalOptions = LayoutOptions.End }, 1, 0);
        card.Add(head);
        card.Add(new Label { Text = who + (stars.Length > 0 ? "   " + stars : ""), TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 15 });
        if (parcel && (offer.Str("parcelItem").Length > 0 || offer.Num("parcelValuePaisa") > 0))
        {
            string worth = offer.Num("parcelValuePaisa") > 0
                ? " · " + L("Est. value PKR ", "تخمینی قیمت PKR ") + Rupees((long)offer.Num("parcelValuePaisa"))
                : "";
            card.Add(new Label { Text = "📄  " + offer.Str("parcelItem") + worth, TextColor = C("#FDE68A"), FontSize = 12 });
        }
        card.Add(new Label
        {
            Text = "● " + offer.Str("pickup"),
            TextColor = C("#E2E8F0"), FontSize = 12, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation
        });
        card.Add(new Label
        {
            Text = "● " + offer.Str("destination"),
            TextColor = C("#FDE68A"), FontSize = 12, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation
        });
        if (!peek)
        {
            var actions = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(new GridLength(2, GridUnitType.Star)), new ColumnDefinition(new GridLength(1.1, GridUnitType.Star)), new ColumnDefinition(44) },
                ColumnSpacing = 6
            };
            string id = offer.Str("id");
            var accept = new Button
            {
                Text = L("Accept ", "قبول ") + money, BackgroundColor = C("#16A34A"), TextColor = Colors.White,
                FontAttributes = FontAttributes.Bold, CornerRadius = 8, HeightRequest = 36, FontSize = 12, TextTransform = TextTransform.None, Padding = new Thickness(6, 0)
            };
            var all = new Button
            {
                Text = total > 1 ? L("All (", "سب (") + total + ")" : L("Bid / View", "بولی"),
                BackgroundColor = C("#1E293B"), TextColor = Colors.White, BorderColor = C("#334155"), BorderWidth = 1,
                CornerRadius = 8, HeightRequest = 36, FontSize = 12, TextTransform = TextTransform.None
            };
            var close = new Button
            {
                Text = "✕", TextColor = C("#FCA5A5"), BackgroundColor = C("#3F1D1D"),
                BorderColor = C("#B91C1C"), BorderWidth = 1, CornerRadius = 8, HeightRequest = 36, FontSize = 16
            };
            accept.Clicked += (_, _) => _ = Run(async () =>
            {
                await api.Call("partner/offers/" + id, new { accept = true });
                RideAudio.Play(RideCue.Confirm);
                await Dashboard();
            });
            all.Clicked += (_, _) => _ = Run(() => Dashboard());
            close.Clicked += (_, _) => { quietOffers.Add(id); PaintOfferDeck(); };
            actions.Add(accept);
            actions.Add(all, 1, 0);
            actions.Add(close, 2, 0);
            card.Add(actions);
        }
        var frame = new Grid();
        frame.Add(new Border
        {
            Content = card, BackgroundColor = C("#132238"), Stroke = peek ? C("#334155") : C("#22C55E"), StrokeThickness = 1.5,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }, Padding = 0
        });
        if (!peek) frame.Add(timer);
        frame.InputTransparent = peek;
        return frame;
    }
}

using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls.Shapes;

namespace QuettaRide.Mobile;

public partial class Home
{
    readonly Dictionary<string, long> counterPick = new();
    DateTime counterHoldUntil;
    string counterHoldKey = "";
    int historyPage;
    string historyFilter = "all";
    string partnerVehicleDraft = "";
    string partnerPhoneUse = "";
    bool detailFromBookings;
    string? pendingReceiptId;

    bool PaymentPending(JsonNode ride) => !Partner && ride.Str("state") == "Completed" && ride["cash"] == null &&
        ride["walletPaid"]?.GetValue<bool>() != true && ride["payment"].Str("method") != "Company";

    async Task RefreshPendingReceipt(string id)
    {
        var ride = await api.Call("trips/" + id);
        if (busy || !visible || screen != "detail" || detailId != id) return;
        if (refreshError) { Feedback(""); refreshError = false; }
        if (!PaymentPending(ride)) ShowDetails(id, ride);
    }

    void ShowOffer(JsonNode offer)
    {
        var remaining = DateTimeOffset.Parse(offer.Str("expires")) - DateTimeOffset.Parse(offer.Str("serverTime"));
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        int opened = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
        int SecondsLeft() => Math.Max(0, (int)Math.Ceiling((remaining - elapsed.Elapsed).TotalSeconds));
        var countdown = new Label { FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = C("#FDE68A") };
        var fill = new BoxView { Color = C("#F5B942"), HeightRequest = 6, HorizontalOptions = LayoutOptions.Start, CornerRadius = 3 };
        var track = new Grid { HeightRequest = 6, BackgroundColor = C("#334155") };
        track.Add(fill);
        var actions = new List<Button>();
        void UpdateCountdown()
        {
            var seconds = SecondsLeft();
            countdown.Text = seconds > 0
                ? seconds + L("s remaining", " سیکنڈ")
                : L("Offer expired", "پیشکش کی مدت ختم ہو گئی");
            fill.WidthRequest = Math.Max(8, 280d * seconds / opened);
            if (seconds == 0)
                foreach (var action in actions) action.IsEnabled = false;
        }
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += (_, _) => { UpdateCountdown(); if (SecondsLeft() == 0) timer.Stop(); };
        countdown.Loaded += (_, _) => { UpdateCountdown(); if (SecondsLeft() > 0) timer.Start(); };
        countdown.Unloaded += (_, _) => timer.Stop();
        async Task Respond(bool accept, long? counter = null)
        {
            await api.Call("partner/offers/" + offer.Str("id"), new { accept, counterFare = counter });
            RideAudio.Play(accept ? RideCue.Confirm : RideCue.Cancel);
            if (counter != null) Flash(L("Counter offer sent. Waiting for the customer.", "کاؤنٹر آفر بھیج دی گئی۔ صارف کا انتظار ہے۔"));
            await Dashboard();
        }
        string who = offer.Str("customerName");
        if (who.Length == 0) who = L("Customer", "صارف");
        string stars = offer.Num("customerStars") > 0 ? " · " + offer.Num("customerStars").ToString("0.0", CultureInfo.InvariantCulture) + " ★" : "";
        int tripMins = Math.Max(1, (int)Math.Ceiling(offer.Num("seconds") / 60.0));
        string tripKm = (offer.Num("metres") / 1000).ToString("0.0", CultureInfo.InvariantCulture);
        var card = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12, 12) };
        var head = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        head.Add(new Label { Text = who + stars, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 16, VerticalOptions = LayoutOptions.Center });
        head.Add(new Border
        {
            Content = countdown, BackgroundColor = C("#3F2A12"), StrokeThickness = 0, Padding = new Thickness(8, 3),
            VerticalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 12 }
        }, 1, 0);
        card.Add(head);
        card.Add(track);
        var chips = new HorizontalStackLayout { Spacing = 6 };
        void Chip(string text, string ink, string fill)
        {
            chips.Add(new Border
            {
                Content = new Label { Text = text, FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = C(ink) },
                BackgroundColor = C(fill), StrokeThickness = 0, Padding = new Thickness(8, 3),
                StrokeShape = new RoundRectangle { CornerRadius = 10 }
            });
        }
        Chip(VehicleName(offer.Str("vehicleType")) + " · " + (offer.Str("serviceType") == "Parcel" ? L("Parcel", "پارسل") : L("Ride", "سواری")), "#E2E8F0", "#1E293B");
        if (offer["approach"] is JsonNode approach)
        {
            int near = Math.Max(1, (int)Math.Ceiling(approach.Num("seconds") / 60.0));
            Chip((approach.Num("metres") / 1000).ToString("0.0", CultureInfo.InvariantCulture) + L(" km away · ", " کلومیٹر · ") + near + L(" min to pickup", " منٹ پک اپ"), "#86EFAC", "#14532D");
        }
        Chip(tripKm + " km · " + tripMins + L(" min trip", " منٹ سفر"), "#CBD5E1", "#1E293B");
        card.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = chips });
        Grid Stop(string place, string color)
        {
            var line = new Grid { ColumnDefinitions = { new ColumnDefinition(16), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 6 };
            line.Add(new Ellipse { WidthRequest = 8, HeightRequest = 8, Fill = new SolidColorBrush(C(color)), HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center });
            line.Add(new Label { Text = place, TextColor = C("#E2E8F0"), FontSize = 13 }, 1, 0);
            return line;
        }
        card.Add(Stop(offer.Str("pickup"), "#22C55E"));
        card.Add(Stop(offer.Str("destination"), "#EF4444"));
        if (offer.Str("parcelItem").Length > 0 || offer.Num("parcelValuePaisa") > 0)
        {
            string worth = offer.Num("parcelValuePaisa") > 0
                ? " · " + L("Est. value PKR ", "تخمینی قیمت PKR ") + Rupees((long)offer.Num("parcelValuePaisa"))
                : "";
            card.Add(new Label { Text = "📦  " + offer.Str("parcelItem") + worth, TextColor = C("#FDE68A"), FontSize = 13, FontAttributes = FontAttributes.Bold });
        }
        long fare = (long)offer.Num("fare");
        if (offer.Str("state") == "Countered")
        {
            card.Add(new Label
            {
                Text = L("Offer sent. Waiting for the customer.", "آفر بھیج دی گئی۔ صارف کا انتظار ہے۔") + " · " + offer.Money("counterFare"),
                TextColor = C("#FDE68A")
            });
            var withdraw = new Button { Text = L("Withdraw my counter", "کاؤنٹر واپس لیں"), BackgroundColor = Colors.Transparent, TextColor = C("#FCA5A5"), BorderColor = C("#B91C1C"), BorderWidth = 1, CornerRadius = 12, TextTransform = TextTransform.None };
            withdraw.Clicked += (_, _) => _ = Run(() => Respond(false));
            actions.Add(withdraw);
            card.Add(withdraw);
        }
        else if (offer.Str("state") == "Proposed" && CustomerSelects(offer))
        {
            card.Add(new Label { Text = L("Waiting for the customer to choose a rider.", "مسافر کے رائیڈر منتخب کرنے کا انتظار ہے۔"), TextColor = C("#FDE68A") });
            var withdraw = new Button { Text = L("Withdraw my response", "اپنا جواب واپس لیں"), BackgroundColor = Colors.Transparent, TextColor = C("#FCA5A5"), BorderColor = C("#B91C1C"), BorderWidth = 1, CornerRadius = 12, TextTransform = TextTransform.None };
            withdraw.Clicked += (_, _) => _ = Run(() => Respond(false));
            actions.Add(withdraw);
            card.Add(withdraw);
        }
        else
        {
            var fareLine = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 6 };
            var fareWords = new VerticalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center };
            fareWords.Add(new Label { Text = L("Customer Offer", "صارف کی آفر"), TextColor = C("#94A3B8"), FontSize = 11 });
            fareWords.Add(new Label { Text = "PKR " + (fare / 100m).ToString("0.##", CultureInfo.InvariantCulture), TextColor = C("#FBBF24"), FontSize = 18, FontAttributes = FontAttributes.Bold });
            fareLine.Add(fareWords);
            var steps = ReadSteps(offer["counterSteps"] ?? info["counterSteps"]);
            long picked = counterPick.TryGetValue(offer.Str("id"), out var kept) ? kept : 0;
            var send = new Button
            {
                Text = picked > fare ? L("Offer ", "آفر ") + (picked / 100m).ToString("0.##", CultureInfo.InvariantCulture) : L("Offer", "آفر"),
                IsEnabled = picked > fare, BackgroundColor = picked > fare ? C("#F59E0B") : C("#1E293B"),
                TextColor = picked > fare ? C("#111827") : C("#94A3B8"),
                BorderColor = C("#334155"), BorderWidth = 1, FontAttributes = FontAttributes.Bold, CornerRadius = 8,
                HeightRequest = 28, Padding = new Thickness(8, 0), TextTransform = TextTransform.None, FontSize = 11
            };
            HorizontalStackLayout? row = null;
            if (steps.Length > 0 && offer.Str("serviceType") is not ("Rental" or "Shop"))
            {
                row = new HorizontalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.Start };
                foreach (var step in steps)
                {
                    int increase = step;
                    long chipFare = fare + increase * 100L;
                    bool on = picked == chipFare;
                    var chip = new Button
                    {
                        Text = "+" + increase, FontSize = 11, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None,
                        BackgroundColor = on ? C("#FBBF24") : C("#0F172A"), TextColor = on ? C("#111827") : C("#FBBF24"),
                        BorderColor = C("#334155"), BorderWidth = 1,
                        CornerRadius = 8, HeightRequest = 28, WidthRequest = 52, Padding = 0
                    };
                    chip.Clicked += (_, _) =>
                    {
                        picked = chipFare;
                        counterPick[offer.Str("id")] = picked;
                        counterHoldUntil = DateTime.UtcNow.AddSeconds(8);
                        counterHoldKey = OfferSignature(offers);
                        foreach (var child in row.Children.OfType<Button>())
                        {
                            if (child == send) continue;
                            child.BackgroundColor = C("#0F172A");
                            child.TextColor = C("#FBBF24");
                        }
                        chip.BackgroundColor = C("#FBBF24");
                        chip.TextColor = C("#111827");
                        send.IsEnabled = true;
                        send.BackgroundColor = C("#F59E0B");
                        send.TextColor = C("#111827");
                        send.Text = L("Offer ", "آفر ") + (picked / 100m).ToString("0.##", CultureInfo.InvariantCulture);
                    };
                    row.Add(chip);
                }
                row.Add(send);
                send.Clicked += (_, _) => { if (picked > fare) { counterHoldUntil = DateTime.UtcNow; _ = Run(() => Respond(true, picked)); } };
                actions.Add(send);
            }
            card.Add(fareLine);
            if (row != null) card.Add(row);
            var accept = new Button
            {
                Text = "✓  " + L("Accept PKR ", "قبول PKR ") + (fare / 100m).ToString("0.##", CultureInfo.InvariantCulture),
                BackgroundColor = C("#16A34A"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold,
                CornerRadius = 12, HeightRequest = 48, TextTransform = TextTransform.None
            };
            accept.Clicked += (_, _) => _ = Run(() => Respond(true));
            actions.Add(accept);
            card.Add(accept);
            var decline = new Button
            {
                Text = L("Decline Request", "درخواست مسترد کریں"), BackgroundColor = Colors.Transparent, TextColor = C("#FCA5A5"),
                BorderColor = C("#7F1D1D"), BorderWidth = 1, CornerRadius = 12, HeightRequest = 40, TextTransform = TextTransform.None
            };
            decline.Clicked += (_, _) => _ = Run(() => Respond(false));
            actions.Add(decline);
            card.Add(decline);
        }
        UpdateCountdown();
        Body.Add(new Border
        {
            Content = card, BackgroundColor = C("#0F172A"), Stroke = C("#334155"), StrokeThickness = 1, Margin = new Thickness(0, 8, 0, 8),
            StrokeShape = new RoundRectangle { CornerRadius = 16 }
        });
    }

    async Task Earnings()
    {
        var figures = await api.Call("partner/earnings");
        JsonNode? commission = null;
        try { commission = await api.Call("partner/commission"); } catch (Exception) { }
        Start("earnings", L("Earnings", "آمدنی"));
        PartnerSurface();
        long due = (long)figures.Num("due");
        long credit = commission == null ? 0 : (long)commission.Num("credit");
        var net = new VerticalStackLayout { Spacing = 8 };
        net.Add(Ink(L("EARNINGS", "آمدنی"), 10, "#64748B", true));
        var netRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
        netRow.Add(EarnBox(L("Today's net", "آج کی خالص"), "PKR " + Rupees((long)figures.Num("todayNet")), "#4ADE80"));
        netRow.Add(EarnBox(L("Total net", "کل خالص"), "PKR " + Rupees((long)figures.Num("net")), "#FBBF24"), 1, 0);
        net.Add(netRow);
        var slab = new Button
        {
            Text = L("Rider commission & slab details  ›", "کمیشن اور سلیب  ›"),
            BackgroundColor = Colors.Transparent, TextColor = C("#CBD5E1"), HorizontalOptions = LayoutOptions.Fill,
            FontSize = 12, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None, Padding = new Thickness(0, 4)
        };
        slab.Clicked += (_, _) => _ = Run(CommissionAccount);
        net.Add(slab);
        DeskCard(net, 10);
        var cash = new VerticalStackLayout { Spacing = 8 };
        cash.Add(Ink(L("CASH & COMMISSION", "نقد اور کمیشن"), 10, "#64748B", true));
        var cashRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8, RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) }, RowSpacing = 8 };
        cashRow.Add(EarnBox(L("Cash collected", "وصول شدہ نقد"), "PKR " + Rupees((long)figures.Num("held")), "#F8FAFC"));
        cashRow.Add(EarnBox(L("Commission charged", "کل کمیشن"), "PKR " + Rupees((long)figures.Num("commission")), "#F8FAFC"), 1, 0);
        cashRow.Add(EarnBox(L("Commission settled", "ادا شدہ"), "PKR " + Rupees((long)figures.Num("settled")), "#4ADE80"), 0, 1);
        cashRow.Add(EarnBox(L("Commission due", "واجب"), "PKR " + Rupees(due), due > 0 ? "#FCA5A5" : "#4ADE80"), 1, 1);
        cash.Add(cashRow);
        if (due > 0)
        {
            var settle = new Button
            {
                Text = L("Settle Now (PKR ", "اب ادا کریں (PKR ") + Rupees(due) + ")",
                BackgroundColor = C("#EAB308"), TextColor = C("#080E1A"), FontAttributes = FontAttributes.Bold,
                CornerRadius = 10, HeightRequest = 42, TextTransform = TextTransform.None
            };
            settle.Clicked += (_, _) => SettleSheet(due, credit, commission);
            cash.Add(settle);
        }
        DeskCard(cash, 10);
        var extra = new VerticalStackLayout { Spacing = 6 };
        extra.Add(Ink(L("SETTLEMENTS & BONUSES", "ادائیگی اور بونس"), 10, "#64748B", true));
        var bonus = new Button
        {
            Text = L("Weekly ride bonus  ›", "ہفتہ وار بونس  ›"),
            BackgroundColor = Colors.Transparent, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Start,
            FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None, Padding = 0
        };
        bonus.Clicked += (_, _) => _ = Run(BonusProgress);
        extra.Add(bonus);
        extra.Add(MoneyLine(L("Wallet credit balance", "والیٹ کریڈٹ"), "PKR " + Rupees(credit), "#4ADE80"));
        var settlements = figures["settlements"]!.AsArray();
        if (settlements.Count == 0) extra.Add(Ink(L("No payout yet", "ابھی کوئی ادائیگی نہیں"), 12, "#94A3B8"));
        foreach (var row in settlements.Take(3))
            extra.Add(MoneyLine(TripDate(row.Str("created")), row.Money("amount"), "#FBBF24"));
        DeskCard(extra, 10);
        Body.Add(GreenButton(L("Back to ride", "سواری پر واپس"), () => Dashboard()));
    }

    View EarnBox(string label, string amount, string ink)
    {
        var box = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(8, 7) };
        box.Add(Ink(label, 10, "#94A3B8"));
        box.Add(Ink(amount, 15, ink, true));
        return new Border
        {
            Content = box, BackgroundColor = C("#080E1A"), Stroke = C("#1E293B"), StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 }
        };
    }

    void SettleSheet(long due, long credit, JsonNode? commission)
    {
        var dim = new Grid { BackgroundColor = Color.FromRgba(2, 6, 23, 0.75) };
        void Close() { if (Content is Grid page && page.Children.Contains(dim)) page.Remove(dim); }
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => Close();
        dim.GestureRecognizers.Add(tap);
        var stack = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(14, 14, 14, 22) };
        var head = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        head.Add(new Label { Text = L("Settle PKR ", "ادا کریں PKR ") + Rupees(due), TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 16 });
        var x = new Button { Text = "✕", TextColor = C("#FCA5A5"), BackgroundColor = Colors.Transparent, WidthRequest = 36, FontSize = 18 };
        x.Clicked += (_, _) => Close();
        head.Add(x, 1, 0);
        stack.Add(head);
        void Option(string title, string hint, Func<Task> act)
        {
            var row = new Grid { Padding = new Thickness(12, 12), ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            row.Add(new Label { Text = title, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center });
            row.Add(new Label { Text = hint, TextColor = C("#FBBF24"), FontSize = 12, VerticalOptions = LayoutOptions.Center }, 1, 0);
            var box = new Border { Content = row, BackgroundColor = C("#080E1A"), Stroke = C("#334155"), StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 10 } };
            Tap(box, async () => { Close(); await act(); });
            stack.Add(box);
        }
        if (credit > 0)
            Option(L("Wallet credit PKR ", "والیٹ کریڈٹ PKR ") + Rupees(credit), L("Shown on the slip", "رسید پر"), () => CommissionAccount());
        foreach (var method in new[] { "Easypaisa", "JazzCash" })
        {
            string number = commission?.Str(method == "JazzCash" ? "jazzCash" : "easypaisa") ?? "";
            string pay = method;
            if (number.Length == 0)
                Option(L("Pay via ", "ادائیگی ") + pay, L("Open account", "اکاؤنٹ"), () => CommissionAccount());
            else
                Option(L("Pay via ", "ادائیگی ") + pay, "PKR " + Rupees(due), () => CommissionSlip(pay, number, "After", due));
        }
        var sheet = new Border
        {
            Content = stack, BackgroundColor = C("#111D32"), StrokeThickness = 0, VerticalOptions = LayoutOptions.End,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(18, 18, 0, 0) }
        };
        var keep = new TapGestureRecognizer();
        keep.Tapped += (_, _) => { };
        sheet.GestureRecognizers.Add(keep);
        dim.Add(sheet);
        if (Content is Grid root) root.Add(dim);
    }

    async Task DemoFix()
    {
#if PARTNER
        await Tracking.Post(new Location(30.1943,67.0000){Accuracy=6,Timestamp=DateTimeOffset.UtcNow});
#else
        await api.Call("partner/location", new { lat = 30.1943, lng = 67.0000, accuracy = 6, observed = DateTime.UtcNow });
#endif
        lastDemoFix = DateTime.UtcNow;
    }

    void Approach(JsonNode item)
    {
        var route = item["approach"];
        var estimateText = route == null ? L("ETA unavailable", "وقت دستیاب نہیں") :
            Math.Max(1, Math.Ceiling(route.Num("seconds") / 60)) + L(" min", " منٹ") + " · " +
            $"{route.Num("metres") / 1000:0.0}" + L(" km", " کلومیٹر");
        Card(Stat(L("To pickup", "روانگی تک"), estimateText));
    }

    void TripCard(JsonNode ride)
    {
        var quote = ride["quote"]!;
        var id = ride.Str("id");
        var state = ride.Str("state");
        if (Partner && state is "Assigned" or "Arrived" or "InProgress")
        {
            PartnerRide(ride);
            return;
        }
        if (Partner && state == "Completed")
        {
            PartnerReceipt(ride);
            return;
        }
        if (!Partner && state == "Searching" && !ChoosingRider(ride))
        {
            GlassSearch(ride);
            return;
        }
        if (!Partner && state is "Assigned" or "Arrived" or "InProgress")
        {
            GlassLive(ride);
            return;
        }
        if (state is "InProgress" or "Completed" && ride["quote"] is JsonNode fareQuote && fareQuote.Str("serviceType") == "Ride")
            TripPaymentSummary(ride, fareQuote);
        if(state is "Cancelled" or "NoRiderFound"){
            Card(Stat(L("Trip amount due","سفر کی واجب الادا رقم"),"PKR 0"),Caption(quote.Str("pickup")+" → "+quote.Str("destination")));
            if(!Partner && CustomerSelects(ride) && state=="NoRiderFound")SearchEnded(ride);
            return;
        }
        TripProgress(id, state);
        if (ChoosingRider(ride) && screen == "home" && riderResponses != null)
            ShowRiderResponses(ride, riderResponses);
        if (!Partner && state == "Searching" && quote.Num("offerStepPaisa") > 0 && quote["fareDetails"] != null)
            PendingFare(ride);
        if(ride.Str("passengerName").Length>0)Card(Stat(L("Passenger","مسافر"),ride.Str("passengerName")));
        if (!(ChoosingRider(ride) && screen == "home" && riderResponses != null))
        {
            if (ChoosingRider(ride)) Link(L("View rider responses", "رائیڈرز کے جواب دیکھیں"), "", () => Dashboard());
            if (!Partner && CustomerSelects(ride) && state == "NoRiderFound") SearchEnded(ride);
            Route(quote);
        }
        if (state is "Assigned" or "Arrived" or "InProgress")
        {
            ShowTripMap(quote, ride["position"], id,state);
            Link(L("Ride chat","سفر کی چیٹ"),L("Message the booker or rider","بک کرنے والے یا رائیڈر کو پیغام دیں"),()=>OpenChat(id));
            if(Partner && ride.Str("passengerPhone").Length>0)
                Link(L("Call passenger","مسافر کو کال کریں"),ride.Str("passengerName"),()=>Dial(ride.Str("passengerPhone")));
        }
        if (state != "Completed" && ride["payment"].Str("method") == "Company")
            Card(Stat(L("Fare billed to", "کرایہ ادا کرے گا"), ride["payment"].Str("companyName")));
        if (ride["parcel"] is JsonNode parcel) ParcelDetails(ride, parcel);
        if (quote.Str("serviceType") == "Shop")
            Link(L("Order items", "آرڈر کی اشیاء"), quote.Str("pickup"), () => OrderContents(id));
        if (ride["sharingAvailable"]?.GetValue<bool>()==true)
        {
            Link(L("Share trip", "سفر شیئر کریں"),
                L("Share the trip status and approximate rider location for up to two hours.", "دو گھنٹے تک سفر کی حالت اور رائیڈر کا تخمینی مقام شیئر کریں۔"), async () =>
                {
                    var link=await api.Call("customer/trips/"+id+"/sharing",new {});
                    await Share.Default.RequestAsync(new ShareTextRequest { Title=L("Quetta Ride trip", "کوئٹہ رائیڈ کا سفر"), Uri=link.Str("url") });
                });
            Button(L("Stop trip sharing", "سفر شیئر کرنا بند کریں"), async () =>
            {
                await api.Call("customer/trips/"+id+"/sharing/stop",new {});
                Feedback(L("Trip sharing stopped.", "سفر شیئر کرنا بند کر دیا گیا۔"));
            },secondary:true);
        }
        if (state == "Assigned") Approach(ride);
        if (ride.Str("note").Length > 0)
            Card(Stat(L("Pickup note", "روانگی کی ہدایت"), ride.Str("note")));

        if (!Partner && state is "Assigned" or "Arrived" && quote.Str("serviceType") is not ("Parcel" or "Shop"))
        {
            if (ride.Str("pin").Length > 0)
                Card(Stat(L("Trip start PIN", "سفر کا پن"), ride.Str("pin")),
                     Caption(L("Give this PIN to your rider at pickup.", "روانگی کے مقام پر یہ پن اپنے رائیڈر کو دیں۔")));
            Button(L("Reset PIN", "نیا پن"), () => UpdateTrip(id, "reset-pin"), secondary: true);
        }

        if (Partner && state is "Assigned" or "Arrived" or "InProgress")
        {
            Section(L("Trip controls", "سفر کے اقدامات"));
            if (state == "Assigned")
                Button(L("I have arrived", "میں پہنچ گیا"), () => UpdateTrip(id, "arrive"));
            if (state == "Arrived")
            {
                if (pinTrip != id) { pinTrip = id; enteredPin = ""; }
                var pin = Field(L("Customer PIN", "مسافر کا پن"), enteredPin ?? "", Keyboard.Numeric);
                pin.FlowDirection = FlowDirection.LeftToRight;
                pin.MaxLength = 4;
                pin.TextChanged += (_, e) => enteredPin = e.NewTextValue;
                Button(L("Start trip", "سفر شروع کریں"), async () =>
                {
                    if (pin.Text is not { Length: 4 })
                    {
                        Feedback(L("Enter the four-digit PIN from your customer.", "مسافر کا چار ہندسوں والا پن درج کریں۔"), true);
                        pin.Focus();
                        return;
                    }
                    await UpdateTrip(id, "start", pin: pin.Text);
                });
            }
            if (state == "InProgress" && ride["parcel"] is JsonNode delivery)
                DeliveryControls(id, delivery);
            else if (state == "InProgress" && ride["manualPayment"] == null)
                Button(L("Complete ride · cash received", "سفر مکمل · نقد وصول"), () => FinishRide(id, ride));
            bool drop = state == "InProgress";
            Link(L("Open navigation", "راستہ دیکھیں"), drop ? quote.Str("destination") : quote.Str("pickup"),
                 () => Microsoft.Maui.ApplicationModel.Map.OpenAsync(quote.Num(drop ? "dropLat" : "pickLat"),
                     quote.Num(drop ? "dropLng" : "pickLng"), new MapLaunchOptions { NavigationMode = NavigationMode.Driving }));
        }

        if (state=="InProgress" && ride["manualPayment"] is JsonNode manualPayment)
            DirectRidePayment(ride,manualPayment);

        if (ride.Str("partner").Length > 0 && !Partner)
        {
            Section(L("Your rider", "آپ کا رائیڈر"));
            var identity = Stat(ride.Str("partner"), ride.Str("plate"));
            if (photoKey == ride.Str("photo") && portrait is { Length: > 0 } bytes)
            {
                var photo = new Image { Source = ImageSource.FromStream(() => new MemoryStream(bytes)),
                    Aspect = Aspect.AspectFill, HeightRequest = 68, WidthRequest = 68, HorizontalOptions = LayoutOptions.Start };
                SemanticProperties.SetDescription(photo, L("Assigned rider photo", "رائیڈر کی تصویر"));
                Card(photo, identity);
            }
            else Card(identity);
        }
        if (ride["position"] is JsonNode position)
        {
            var freshness = position["stale"]?.GetValue<bool>() == true ? L("Last known location", "آخری معلوم مقام") : L("Rider location", "رائیڈر کا مقام");
            Link(L("View rider on map", "نقشے پر رائیڈر دیکھیں"), freshness + $" · {position.Num("lat"):F5}, {position.Num("lng"):F5}",
                 () => Microsoft.Maui.ApplicationModel.Map.OpenAsync(position.Num("lat"), position.Num("lng"), new MapLaunchOptions { Name = ride.Str("partner") }));
        }
        if (ride.Str("contact").Length > 0)
            Link(Partner ? L("Call customer", "مسافر کو کال کریں") : L("Call rider", "رائیڈر کو کال کریں"),
                L("Calling shares your phone number", "کال کرنے سے آپ کا نمبر ظاہر ہوگا"), () => Dial(ride.Str("contact")));

        if (state == "Completed") Receipt(ride);
        Button(L("Report a safety incident","حفاظتی واقعہ رپورٹ کریں"), () => TripIncidents(id), secondary: true);
        Section(L("Trip help", "سفر میں مدد"));
        Button(L("Report a trip issue", "سفر کا مسئلہ رپورٹ کریں"), async () =>
        {
            var message = await DisplayPromptAsync(L("Report a trip issue", "سفر کا مسئلہ رپورٹ کریں"),
                L("Describe the issue", "مسئلہ بیان کریں"), L("Send", "بھیجیں"), L("Back", "واپس"), maxLength: 1200);
            if (string.IsNullOrWhiteSpace(message)) return;
            await api.Call("trips/" + id + "/support", new { message });
            Feedback(L("Support case opened", "درخواست درج ہوگئی"));
        }, secondary: true);
        if (state is "Searching" or "Assigned" or "Arrived")
            Danger(L("Cancel ride", "سواری منسوخ کریں"), async () =>
            {
                var reason = await DisplayPromptAsync(L("Cancel ride", "سواری منسوخ کریں"), L("Reason", "وجہ"),
                    L("Cancel ride", "سواری منسوخ کریں"), L("Keep ride", "سفر جاری رکھیں"), maxLength: 200);
                if (!string.IsNullOrWhiteSpace(reason)) await UpdateTrip(id, "cancel", reason: reason);
            });
    }

    async Task UpdateTrip(string id, string action, string? pin = null, long? amount = null, string? reason = null)
    {
        await api.Call("trips/" + id, new { action, pin, amount, reason, operation = id + "-cash" });
        RideAudio.Play(action == "cancel" ? RideCue.Cancel : RideCue.Confirm);
        if (action == "arrive") Flash(L("Marked arrived at pickup", "پک اپ پر پہنچنے کی تصدیق ہو گئی"));
        else if (action == "start") Flash(L("Ride started", "سفر شروع ہو گیا"));
        else if (action is "complete" or "cash" or "confirm-payment") Flash(L("Ride ended", "سفر ختم ہو گیا"));
        if (action is "complete" or "cash" or "confirm-payment") await Details(id);
        else await Dashboard();
    }

    static int[] ReadSteps(JsonNode? node)
    {
        if (node is not JsonArray list || list.Count == 0) return [10, 20];
        var steps = new List<int>();
        foreach (var item in list)
            if (item != null && int.TryParse(item.ToString(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) && n is >= 5 and <= 500)
                steps.Add(n);
        return steps.Count == 0 ? [10, 20] : steps.ToArray();
    }

    void PartnerRide(JsonNode ride)
    {
        if (Body.Children.Count > 0 && Body.Children[0] is Label) Body.RemoveAt(0);
        UsePartnerDesk(true);
        var quote = ride["quote"]!;
        string id = ride.Str("id");
        string state = ride.Str("state");
        long fare = (long)quote.Num("fare");
        long earn = Math.Max(0, fare - (long)quote.Num("commission"));
        string earnText = L("You earn PKR ", "آپ کی آمدنی PKR ") + (earn / 100m).ToString("0.##", CultureInfo.InvariantCulture);
        bool toPickup = state is "Assigned" or "Arrived";
        int approachMins = 0;
        string approachKm = "";
        if (ride["approach"] is JsonNode approach)
        {
            approachMins = Math.Max(1, (int)Math.Ceiling(approach.Num("seconds") / 60.0));
            approachKm = (approach.Num("metres") / 1000).ToString("0.0", CultureInfo.InvariantCulture);
        }
        int tripMins = Math.Max(1, (int)Math.Ceiling(quote.Num("seconds") / 60.0));
        string tripKm = (quote.Num("metres") / 1000).ToString("0.0", CultureInfo.InvariantCulture);
        var card = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12, 11) };
        if (state != "Arrived")
        {
        if (toPickup)
        {
            var top = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            string head = approachMins > 0
                ? L("To Pickup · ", "پک اپ تک · ") + approachMins + L(" min", " منٹ") + (approachKm.Length > 0 ? " (" + approachKm + " km)" : "")
                : state == "Arrived" ? L("Waiting at pickup", "پک اپ پر انتظار") : L("To Pickup", "پک اپ");
            top.Add(new Label { Text = head, TextColor = C("#4ADE80"), FontAttributes = FontAttributes.Bold, FontSize = 13, VerticalOptions = LayoutOptions.Center });
            top.Add(new Border
            {
                Content = new Label { Text = VehicleName(quote.Str("vehicleType")) + " · " + (quote.Str("serviceType") == "Parcel" ? L("Parcel", "پارسل") : L("Ride", "سواری")), TextColor = C("#E2E8F0"), FontSize = 11, FontAttributes = FontAttributes.Bold },
                BackgroundColor = C("#1E293B"), Stroke = C("#334155"), StrokeThickness = 1, Padding = new Thickness(8, 4),
                VerticalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 12 }
            }, 1, 0);
            card.Add(top);
        }
        else
        {
            var dest = new Grid { ColumnDefinitions = { new ColumnDefinition(18), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
            dest.Add(new Ellipse { WidthRequest = 10, HeightRequest = 10, Fill = new SolidColorBrush(C("#EF4444")), HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center });
            dest.Add(new Label { Text = quote.Str("destination"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 15 }, 1, 0);
            card.Add(dest);
        }
        var fareRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var fareCol = new VerticalStackLayout { Spacing = 0 };
        fareCol.Add(new Label { Text = L("Fare", "کرایہ"), TextColor = C("#94A3B8"), FontSize = 11 });
        fareCol.Add(new Label { Text = "PKR " + (fare / 100m).ToString("0.##", CultureInfo.InvariantCulture), TextColor = C("#FBBF24"), FontSize = 26, FontAttributes = FontAttributes.Bold });
        fareCol.Add(new Label { Text = earnText, TextColor = C("#4ADE80"), FontSize = 12, FontAttributes = FontAttributes.Bold });
        fareRow.Add(fareCol);
        string badge = state switch
        {
            "Arrived" => L("Waiting at pickup", "پک اپ پر انتظار"),
            "InProgress" => tripKm + " km · " + tripMins + L(" min", " منٹ"),
            _ => L("Heading to Pickup", "پک اپ کی طرف")
        };
        fareRow.Add(new Border
        {
            Content = new Label { Text = badge, TextColor = C("#86EFAC"), FontSize = 11, FontAttributes = FontAttributes.Bold },
            BackgroundColor = C("#14532D"), StrokeThickness = 0, Padding = new Thickness(8, 4), VerticalOptions = LayoutOptions.Center,
            StrokeShape = new RoundRectangle { CornerRadius = 12 }
        }, 1, 0);
        card.Add(fareRow);
        if (ride["payment"].Str("method") == "Company")
            card.Add(new Label { Text = L("Company pays ", "کمپنی ادا کرے گی ") + ride["payment"].Str("companyName"), TextColor = C("#86EFAC"), FontSize = 12 });
        string phone = ride.Str("contact");
        var actions = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
        Button Act(string text, string color, Func<Task> act)
        {
            var button = new Button { Text = text, BackgroundColor = C(color), TextColor = Colors.White, CornerRadius = 10, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None, FontSize = 13, HeightRequest = 40 };
            if (color == "#1E293B") { button.BorderColor = C("#334155"); button.BorderWidth = 1; }
            button.Clicked += (_, _) => _ = Run(act);
            return button;
        }
        actions.Add(Act("☎  " + L("Call", "کال"), "#15803D", () => phone.Length == 0 ? Task.CompletedTask : Dial(phone)));
        actions.Add(Act("W  " + L("WhatsApp", "واٹس ایپ"), "#16A34A", () => OpenWhatsApp(phone)), 1, 0);
        actions.Add(Act("💬  " + L("Chat", "چیٹ"), "#1E293B", () => OpenChat(id)), 2, 0);
        card.Add(actions);
        Body.Add(new Border
        {
            Content = card, BackgroundColor = C("#111D32"), Stroke = C("#1E293B"), StrokeThickness = 1, Padding = 0, Margin = new Thickness(0, 0, 0, 8),
            StrokeShape = new RoundRectangle { CornerRadius = 14 }
        });
        }
        ShowTripMap(quote, ride["position"], id, state, directions: false, riderLabel: L("You", "آپ"));
        if (ride.Str("note").Length > 0)
            Body.Add(new Label { Text = ride.Str("note"), TextColor = C("#CBD5E1") });
        if (ride["parcel"] is JsonNode parcel) ParcelDetails(ride, parcel);
        if (state == "Assigned")
            Body.Add(RideTap("✓  " + L("Arrived at Pickup", "پک اپ پر پہنچ گئے"), "#16A34A", "#FFFFFF", () => UpdateTrip(id, "arrive")));
        if (state == "Arrived" && quote.Str("serviceType") is "Parcel" or "Shop")
            Body.Add(RideTap("✓  " + L("Parcel picked up", "پارسل اٹھا لیا"), "#16A34A", "#FFFFFF", () => UpdateTrip(id, "start")));
        else if (state == "Arrived")
            PinStart(id);
        if (state == "InProgress" && ride["parcel"] is JsonNode delivery)
            DeliveryControls(id, delivery);
        else if (state == "InProgress" && ride["manualPayment"] == null)
            ConfirmComplete(id, ride);
        if (state == "InProgress" && ride["manualPayment"] is JsonNode manualPayment)
            DirectRidePayment(ride, manualPayment);
        if (state is "Assigned" or "Arrived")
        {
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8, Margin = new Thickness(0, 8, 0, 0) };
            row.Add(RideTap("✕  " + L("Cancel ride", "سواری منسوخ"), "#3F1D1D", "#FCA5A5", async () =>
            {
                var reason = await DisplayPromptAsync(L("Cancel ride", "سواری منسوخ کریں"), L("Reason", "وجہ"),
                    L("Cancel ride", "سواری منسوخ کریں"), L("Keep ride", "سفر جاری رکھیں"), maxLength: 200);
                if (!string.IsNullOrWhiteSpace(reason)) await UpdateTrip(id, "cancel", reason: reason);
            }));
            row.Add(RideTap(L("Report safety", "حفاظتی واقعہ"), "#111D32", "#CBD5E1", () => TripIncidents(id)), 1, 0);
            Body.Add(row);
        }
        else if (state == "InProgress")
            Body.Add(RideTap("⚠  " + L("Report a safety incident", "حفاظتی واقعہ رپورٹ کریں"), "#111D32", "#CBD5E1", () => TripIncidents(id)));
    }

    Button RideTap(string text, string background, string ink, Func<Task> act)
    {
        var button = new Button
        {
            Text = text, BackgroundColor = C(background), TextColor = C(ink), FontAttributes = FontAttributes.Bold,
            CornerRadius = 12, HeightRequest = 48, TextTransform = TextTransform.None, FontSize = 14
        };
        button.Clicked += (_, _) => _ = Run(act);
        return button;
    }

    void PinStart(string id)
    {
        if (pinTrip != id) { pinTrip = id; enteredPin = ""; }
        var boxes = new Entry[4];
        var row = new HorizontalStackLayout { Spacing = 10, HorizontalOptions = LayoutOptions.Center };
        var start = RideTap("✓  " + L("Verify PIN & Start Ride", "پن دیکھیں اور سفر شروع کریں"), "#16A34A", "#FFFFFF", async () =>
        {
            var pin = string.Concat(boxes.Select(box => box.Text));
            if (pin.Length != 4)
            {
                Feedback(L("Enter the four-digit PIN from your customer.", "مسافر کا چار ہندسوں والا پن درج کریں۔"), true);
                boxes[0].Focus();
                return;
            }
            await UpdateTrip(id, "start", pin: pin);
        });
        start.IsEnabled = false;
        start.Opacity = 0.45;
        var frames = new Border[4];
        void Paint()
        {
            enteredPin = string.Concat(boxes.Select(box => box.Text));
            bool ready = enteredPin.Length == 4;
            start.IsEnabled = ready;
            start.Opacity = ready ? 1 : 0.45;
            for (int n = 0; n < 4; n++)
                if (frames[n] != null)
                    frames[n].Stroke = C((boxes[n].Text ?? "").Length == 1 ? "#22C55E" : "#334155");
        }
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            var box = new Entry
            {
                Keyboard = Keyboard.Numeric, MaxLength = 1, FontSize = 22, FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center, TextColor = Colors.White, BackgroundColor = C("#080E1A"),
                WidthRequest = 46, HeightRequest = 48, FlowDirection = FlowDirection.LeftToRight
            };
            boxes[i] = box;
            int revision = 0;
            box.TextChanged += (_, _) =>
            {
                var digit = new string((box.Text ?? "").Where(char.IsDigit).Take(1).ToArray());
                if ((box.Text ?? "") != digit)
                {
                    int mine = ++revision;
                    box.Dispatcher.Dispatch(() =>
                    {
                        if (mine != revision) return;
                        try { box.Text = digit; box.CursorPosition = digit.Length; } catch (Exception) { }
                    });
                    return;
                }
                Paint();
                if (digit.Length == 1 && index < 3) boxes[index + 1].Focus();
            };
            row.Add(frames[i] = new Border
            {
                Content = box, BackgroundColor = C("#080E1A"), Stroke = C("#334155"), StrokeThickness = 1.5,
                WidthRequest = 46, HeightRequest = 48, Padding = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }
            });
        }
        var card = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(12, 14) };
        card.Add(new Label { Text = L("CUSTOMER VERIFICATION PIN", "مسافر کا تصدیقی پن"), FontSize = 11, TextColor = C("#94A3B8"), HorizontalTextAlignment = TextAlignment.Center });
        card.Add(row);
        card.Add(start);
        Body.Add(new Border
        {
            Content = card, BackgroundColor = C("#111D32"), Stroke = C("#1E293B"), StrokeThickness = 1, Margin = new Thickness(0, 8, 0, 0),
            StrokeShape = new RoundRectangle { CornerRadius = 14 }
        });
    }

    void ConfirmComplete(string id, JsonNode ride)
    {
        string money = ride["quote"].Money("fare");
        var button = new Button
        {
            Text = "✓  " + L("Complete ride · cash received ", "سفر مکمل · نقد وصول ") + money,
            BackgroundColor = C("#16A34A"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold,
            CornerRadius = 12, HeightRequest = 54, TextTransform = TextTransform.None, FontSize = 16, Margin = new Thickness(0, 8, 0, 0)
        };
        button.Clicked += (_, _) => _ = Run(() => FinishRide(id, ride));
        Body.Add(button);
    }

    static bool CashCollectable(JsonNode ride)
    {
        if (ride.Str("state") != "Completed" || ride["cash"] != null) return false;
        if (ride["walletPaid"]?.GetValue<bool>() == true) return false;
        if (ride["payment"].Str("method") is "Company" or "Wallet") return false;
        if (ride["manualPayment"] != null) return false;
        var choice = ride.Str("paymentChoice");
        return choice.Length == 0 || choice == "Cash";
    }

    async Task FinishRide(string id, JsonNode ride)
    {
        await api.Call("trips/" + id, new { action = "complete", operation = id + "-done" });
        JsonNode updated;
        try { updated = await api.Call("trips/" + id); }
        catch (Exception)
        {
            Flash(L("Ride ended", "سفر ختم ہو گیا"));
            await Dashboard();
            return;
        }
        if (CashCollectable(updated))
        {
            long due = updated["cashDue"] == null ? (long)updated["quote"].Num("fare") : (long)updated.Num("cashDue");
            if (due < 0) due = 0;
            try
            {
                await api.Call("trips/" + id, new { action = "cash", amount = due, operation = id + "-cash" });
                updated = await api.Call("trips/" + id);
            }
            catch (Exception ex) { Flash(ex.Message); }
        }
        RideAudio.Play(RideCue.Confirm);
        bool recorded = updated["cash"] != null || updated["walletPaid"]?.GetValue<bool>() == true;
        Flash(recorded
            ? L("Ride ended. Cash recorded.", "سفر ختم۔ نقد درج ہو گئی۔")
            : L("Ride ended", "سفر ختم ہو گیا"));
        ShowDetails(id, updated);
    }

    void SlideBar(string label, Func<Task> act)
    {
        var bar = new Button
        {
            Text = ">>>  " + label, FontAttributes = FontAttributes.Bold, FontSize = 16,
            TextColor = C("#052E16"), BackgroundColor = C("#22C55E"), CornerRadius = 12,
            HeightRequest = 56, Margin = new Thickness(0, 8, 0, 0), TextTransform = TextTransform.None
        };
        var pan = new PanGestureRecognizer();
        double dragged = 0;
        bool fired = false;
        pan.PanUpdated += (_, e) =>
        {
            if (e.StatusType == GestureStatus.Running)
            {
                dragged = Math.Max(0, e.TotalX);
                bar.TranslationX = Math.Min(dragged * 0.15, 24);
            }
            else if (e.StatusType is GestureStatus.Completed or GestureStatus.Canceled)
            {
                bool go = dragged > 100 && !fired;
                dragged = 0;
                bar.TranslationX = 0;
                if (go) { fired = true; _ = Run(act); }
            }
        };
        bar.GestureRecognizers.Add(pan);
        bar.Clicked += (_, _) => { if (!fired) { fired = true; _ = Run(act); } };
        Body.Add(bar);
    }

    void TripPaymentSummary(JsonNode ride, JsonNode quote)
    {
        var rows = new List<View> { Stat(L("Customer pays", "مسافر کا کرایہ"), quote.Money("fare")) };
        string method = ride["manualPayment"].Str("method");
        if (method.Length == 0) method = ride["payment"].Str("method");
        if (method.Length == 0) method = ride.Str("paymentChoice");
        if (method.Length > 0) rows.Add(Stat(L("Payment method", "ادائیگی کا طریقہ"), PaymentLabel(method)));
        if (Partner)
        {
            long net = (long)quote.Num("fare") - (long)quote.Num("commission");
            rows.Add(Stat(L("Platform commission", "پلیٹ فارم کمیشن"), quote.Money("commission")));
            rows.Add(Stat(L("Rider earns", "رائیڈر کی آمدنی"), $"PKR {net / 100m:0.##}"));
        }
        Card(rows.ToArray());
    }

    void Receipt(JsonNode ride)
    {
        var id = ride.Str("id");
        bool agreedCustomerFare = CustomerSelects(ride) || (ride["quote"]?["fareDetails"]).Num("customerAdjustmentPaisa") != 0;
        if (agreedCustomerFare) FareDetails(ride["quote"]);
        if (ride["parcel"] != null)
            Notice(L("Record only the delivery fare below. Goods cash is recorded at handover.",
                "یہاں صرف ڈیلیوری کا کرایہ درج کریں۔ سامان کی رقم حوالگی پر درج ہوتی ہے۔"));
        Section(L("Payment", "ادائیگی"));
        if (ride["payment"].Str("method") == "Company")
            CompanyReceipt(ride["payment"]);
        else if (ride["walletPaid"]?.GetValue<bool>() == true)
            Card(Stat(L("Paid by wallet", "والیٹ سے ادا شدہ"),ride["quote"].Money("fare")));
        else if (ride["manualPayment"] is JsonNode manual && ride["cash"] is JsonNode direct)
            Card(Stat(L("Payment confirmed","ادائیگی کی تصدیق ہو گئی"),direct.Money("collected")),
                Caption(PaymentLabel(manual.Str("method"))+" · "+TripDate(direct.Str("created"))));
        else if (ride["cash"] is JsonNode cash)
        {
            long collected = (long)cash.Num("collected");
            long fare = (long)ride["quote"].Num("fare");
            string extra = collected < fare ? L("Credits used Rs. ", "کریڈٹ Rs. ") + ((fare - collected) / 100m).ToString("0.##") : TripDate(cash.Str("created"));
            Card(Stat(L("Cash collected", "وصول شدہ نقدی"), "Rs. " + (collected / 100m).ToString("0.##")), Caption(extra));
        }
        else if (Partner && ride.Str("paymentChoice") is {Length:>0} online && online!="Cash")
            Card(Stat(L("Online payment pending","آن لائن ادائیگی باقی ہے"),PaymentLabel(online)),Caption(L("No cash to collect.","نقد رقم وصول نہ کریں۔")));
        else if (Partner && agreedCustomerFare)
        {
            long due = ride["cashDue"] == null ? (long)ride["quote"].Num("fare") : (long)ride.Num("cashDue");
            long credit = (long)ride.Num("walletCredit");
            if (credit > 0 && due <= 0)
                Notice(L("Wallet credit covers this fare. No cash to collect.", "والیٹ کریڈٹ پورا کرایہ ادا کرتا ہے۔ نقد نہ لیں۔"));
            else
            {
                if (credit > 0)
                    Notice(L("Credits cover Rs. ", "کریڈٹ Rs. ") + (credit / 100m).ToString("0.##") + L(". Collect cash Rs. ", "۔ نقد وصول کریں Rs. ") + (due / 100m).ToString("0.##") + ".");
                Button(L("Confirm cash received", "نقد وصولی کی تصدیق کریں") + " · " + "Rs. " + (due / 100m).ToString("0.##"),
                    () => UpdateTrip(id, "cash", amount: due));
            }
        }
        else if (Partner)
        {
            long due = ride["cashDue"] == null ? (long)ride["quote"].Num("fare") : (long)ride.Num("cashDue");
            var amount = Field(L("Cash received (PKR)", "وصول شدہ رقم (روپے)"),
                (due / 100m).ToString("0.##"), Keyboard.Numeric);
            Button(L("Record cash", "نقدی درج کریں"), async () =>
            {
                if (!decimal.TryParse(amount.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out decimal rupees)
                    || rupees < 0 || rupees > 100_000 || decimal.Round(rupees, 2) != rupees)
                {
                    Feedback(L("Enter a cash amount from PKR 0 to 100,000, with up to two decimal places.",
                        "صفر سے ایک لاکھ روپے تک رقم درج کریں۔ اعشاریہ کے بعد دو ہندسے درج کیے جا سکتے ہیں۔"), true);
                    amount.Focus();
                    return;
                }
                await UpdateTrip(id, "cash", amount: (long)(rupees * 100));
            });
        }
        else
        {
            long due = ride["cashDue"] == null ? (long)ride["quote"].Num("fare") : (long)ride.Num("cashDue");
            long credit = (long)ride.Num("walletCredit");
            string source=ride.Str("paymentChoice");
            if(source is "JazzCash" or "Easypaisa" or "Bank")
                Link(L("Fund wallet","والیٹ میں رقم جمع کریں"),PaymentLabel(source),()=>Funding(source,id));
            if (credit > 0 && due > 0)
                Notice(L("Rs. ", "Rs. ") + (credit / 100m).ToString("0.##") + L(" comes off your credits. Pay the rider Rs. ", " کریڈٹ سے کٹے گا۔ رائیڈر کو نقد دیں Rs. ") + (due / 100m).ToString("0.##") + ".");
            else if (credit > 0 && due <= 0)
                Button(L("Use my credits", "میرے کریڈٹ استعمال کریں"), async () =>
                {
                    if (!await DisplayAlertAsync(L("Pay fare", "کرایہ ادا کریں"), ride["quote"].Money("fare"),
                        L("Pay", "ادا کریں"), L("Back", "واپس"))) return;
                    await api.Call("wallet/trips/" + id + "/pay", new { });
                    await Details(id);
                }, secondary: true);
            else
                Button(L("Use my credits", "میرے کریڈٹ استعمال کریں"), async () =>
                {
                    if (!await DisplayAlertAsync(L("Pay fare", "کرایہ ادا کریں"),ride["quote"].Money("fare"),
                        L("Pay", "ادا کریں"), L("Back", "واپس"))) return;
                    await api.Call("wallet/trips/" + id + "/pay", new { });
                    await Details(id);
                },secondary:true);
            if (credit <= 0 || due > 0)
              Notice(L("Awaiting payment confirmation", "ادائیگی کی تصدیق باقی ہے"));
        }

        if (ride["rated"]?.GetValue<bool>() != true)
            FeedbackPopup(ride);
    }

    string TripDate(string raw)
    {
        if (!DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value)) return raw;
        return value.ToLocalTime().ToString("d MMM yyyy · HH:mm", ur ? CultureInfo.GetCultureInfo("ur-PK") : CultureInfo.GetCultureInfo("en-PK"));
    }

    Task History() => HistoryPage(screen == "detail" && detailFromHistory ? historyPage : 0);

    async Task HistoryPage(int page)
    {
        string query = "history?page=" + page;
        if (historyFilter == "cancelled") query += "&state=cancelled";
        else if (historyFilter == "all") query += "&state=all";
        var rows = (await api.Call(query)).AsArray();
        if (page > 0 && rows.Count == 0)
        {
            Feedback(L("You’ve reached the earliest trip.", "آپ سب سے پرانے سفر تک پہنچ گئے ہیں۔"));
            return;
        }
        int total = -1;
        try { total = (int)(await api.Call("history-count?state=" + historyFilter)).Num("total"); }
        catch (Exception) { }
        historyPage = page;
        Start("history", L("Trip history", "سفر کی تفصیل"));
        PaintHistory(rows, page, total);
    }

    async Task Details(string id)
    {
        var ride = await api.Call("trips/" + id);
        bool fromBookings = screen == "bookings";
        ShowDetails(id, ride, fromBookings);
    }

    void ShowDetails(string id, JsonNode ride, bool fromBookings = false)
    {
        detailFromBookings = fromBookings;
        detailFromHistory = screen == "history" || (screen == "detail" && detailFromHistory && detailId == id);
        detailId = id;
        pendingReceiptId = PaymentPending(ride) ? id : null;
        Start("detail", State(ride.Str("state")));
        TripCard(ride);
        if (Partner && ride.Str("state") == "Completed") return;
        if (fromBookings) Back(BookingsHome);
        else if (detailFromHistory) Back(History);
        else Back();
    }

    string ReviewLabel(string status) => status switch
    {
        "Approved" => L("Approved", "منظور شدہ"),
        "Pending" => L("Pending review", "زیرِ جائزہ"),
        "Rejected" => L("Rejected", "مسترد"),
        "Suspended" => L("Suspended", "معطل"),
        _ => status
    };

    async Task Account()
    {
        if (Partner) { await PartnerHub(); return; }
        profile = await api.Call("me");
        bool officeLocked = Partner && (profile["approved"]?.GetValue<bool>() == true || profile.Str("review") is "Approved" or "Suspended" or "Blocked" or "Closed");
        var cases = (await api.Call("support")).AsArray();
        Start("profile", L("Account & help", "اکاؤنٹ اور مدد"));
        Card(Stat(L("Verified mobile number", "تصدیق شدہ موبائل نمبر"), profile.Str("phone")));
        SoundPreference();
        Link(L("Wallet", "والیٹ"), L("Balance, transfers and payouts", "رقم، منتقلی اور ادائیگیاں"), WalletHome);
        Section(L("Profile", "پروفائل"));
        if (officeLocked)
            Body.Add(Caption(L("This account is approved. Only the office can change it.", "یہ اکاؤنٹ منظور ہے۔ صرف دفتر اسے بدل سکتا ہے۔")));
        var name = officeLocked ? null : Field(L("Name", "نام"), profile.Str("name"));
        if (name != null) name.MaxLength = 80;
        var profileVehicle = profile.Str("vehicleType");
        if(string.IsNullOrEmpty(profileVehicle))profileVehicle="Bike";
        if(Partner && !officeLocked)
        {
            Button? vehicleChoice=null;
            vehicleChoice=ActionButton(VehicleName(profileVehicle),async ()=>
            {
                var selected=await SelectOption(L("Choose your vehicle","اپنی گاڑی منتخب کریں"),["Bike","Rickshaw","Car","CarBusiness","Cargo"],VehicleName);
                if(selected!=null){profileVehicle=selected;vehicleChoice!.Text=VehicleName(selected);}
            },true);
            Section(L("Registered vehicle","رجسٹرڈ گاڑی"));
            Body.Add(vehicleChoice);
        }
        var plate = Partner && !officeLocked ? Field(L("Vehicle registration", "گاڑی کا رجسٹریشن نمبر"), profile.Str("plate")) : null;
        if (plate != null) plate.MaxLength = 24;
        Entry? father = null, address = null, phone2 = null, cnic = null, licence = null, licenceFrom = null, licenceTo = null, licenceBy = null, home = null, signed = null;
        Switch? alsoDelivery = null, agreed = null;
        var phoneUse = "Same";
        if (Partner)
        {
            JsonNode dossier = new JsonObject();
            try { dossier = await api.Call("partner/dossier"); } catch (Exception) { }
            Section(L("Rider file", "رائیڈر فائل"));
            Body.Add(Caption(L("Optional for now. Fill what you have. You can add the rest later.", "ابھی ضروری نہیں۔ جو معلومات ہوں درج کریں، باقی بعد میں۔")));
            father = Field(L("Father name", "والد کا نام"), dossier.Str("fatherName"));
            cnic = Field(L("CNIC", "شناختی کارڈ"), dossier.Str("cnic"));
            if (cnic != null) cnic.MaxLength = 15;
            address = Field(L("Address", "پتہ"), dossier.Str("address"));
            phone2 = Field(L("Second phone", "دوسرا نمبر"), dossier.Str("phone2"), Keyboard.Telephone);
            var kind = dossier.Str("phone2Kind");
            if (kind.Length > 0) phoneUse = kind;
            Button? phoneUseButton = null;
            phoneUseButton = ActionButton(L("Second number: ", "دوسرا نمبر: ") + phoneUse, async () =>
            {
                var selected = await SelectOption(L("How should we use the second number?", "دوسرا نمبر کس کام کا ہے؟"), ["Same", "Call", "WhatsApp"], x => x switch
                {
                    "Call" => L("Call", "کال"),
                    "WhatsApp" => "WhatsApp",
                    _ => L("Same as the first", "پہلے نمبر جیسا")
                });
                if (selected != null) { phoneUse = selected; phoneUseButton!.Text = L("Second number: ", "دوسرا نمبر: ") + selected; }
            }, true);
            Body.Add(phoneUseButton);
            licence = Field(L("Licence number", "لائسنس نمبر"), dossier.Str("licence"));
            licenceFrom = Field(L("Licence start", "لائسنس کی شروعات"), dossier.Str("licenceFrom"));
            licenceTo = Field(L("Licence expiry", "لائسنس کی میعاد"), dossier.Str("licenceTo"));
            licenceBy = Field(L("Licence issued by", "لائسنس جاری کرنے والا"), dossier.Str("licenceBy"));
            home = Field(L("Home address", "گھر کا پتہ"), dossier.Str("home"));
            signed = Field(L("Type your name to sign", "دستخط کے لیے اپنا نام لکھیں"), dossier.Str("signedName"));
            alsoDelivery = new Switch { IsToggled = dossier["alsoDelivery"]?.GetValue<bool>() == true };
            agreed = new Switch { IsToggled = dossier["agreed"]?.GetValue<bool>() == true };
            Body.Add(Caption(L("Also do delivery (bike or rickshaw)", "ڈیلیوری بھی کروں گا (بائیک یا رکشہ)")));
            Body.Add(alsoDelivery);
            Body.Add(Caption(L("I agree to the terms", "میں شرائط مانتا ہوں")));
            Body.Add(agreed);
        }
        Button(L("Save profile", "پروفائل محفوظ کریں"), async () =>
        {
            await api.Call("me", new { name = name.Text, plate = plate?.Text, vehicleType=Partner?profileVehicle:null });
            if (Partner)
                await api.Call("partner/dossier", new
                {
                    fatherName = father?.Text ?? "", cnic = cnic?.Text ?? "", address = address?.Text ?? "", phone2 = phone2?.Text ?? "", phone2Kind = phoneUse,
                    licence = licence?.Text ?? "", licenceFrom = licenceFrom?.Text ?? "", licenceTo = licenceTo?.Text ?? "",
                    licenceBy = licenceBy?.Text ?? "", home = home?.Text ?? "", signedName = signed?.Text ?? "",
                    alsoDelivery = alsoDelivery?.IsToggled == true, agreed = agreed?.IsToggled == true
                });
            await Account();
            Feedback(L("Profile saved", "پروفائل محفوظ ہوگئی"));
        });

        if (Partner)
        {
            Section(L("Rider documents", "رائیڈر کی دستاویزات"));
            var review = Stat(L("Review status", "تصدیق کی کیفیت"), ReviewLabel(profile.Str("review")));
            if (profile.Str("reason").Length > 0) Card(review, Caption(profile.Str("reason")));
            else Card(review);
            Body.Add(Caption(L("Approval requires a vehicle registration number, identity document, driving licence and vehicle document.", "منظوری کے لیے گاڑی کا رجسٹریشن نمبر، شناختی دستاویز، ڈرائیونگ لائسنس اور گاڑی کی دستاویز درکار ہیں۔")));
            Body.Add(Caption(L("Upload a JPEG or PNG up to 5 MB per file.", "ہر فائل ۵ ایم بی تک، جے پیگ یا پی این جی میں جمع کریں۔")));
            foreach (var (kind, title) in new[] { ("identity", L("Identity document", "شناختی دستاویز")),
                ("licence", L("Driving licence", "ڈرائیونگ لائسنس")), ("bike", L("Vehicle registration document", "گاڑی کی رجسٹریشن کی دستاویز")),
                ("photo", L("Rider photo", "رائیڈر کی تصویر")) })
                Button(L("Upload ", "جمع کریں · ") + title, () => SubmitDocument(kind), secondary: true);
        }
        Link(L("Contact us","ہم سے رابطہ کریں"),L("Call or WhatsApp support","کال یا واٹس ایپ سپورٹ"),ContactUs);
        Section(L("Support", "مدد"));
        if (info.Str("supportPhone").Length > 0)
            Link(L("Call support", "مدد کے لیے کال کریں"), info.Str("supportHours"), () => Dial(info.Str("supportPhone")));
        else
            Body.Add(Caption(L("For help with a ride, open it in Trip history and report an issue. In-app reports are not an emergency service.",
                "سفر کے متعلق مدد کے لیے سفر کی تفصیل کھول کر مسئلہ رپورٹ کریں۔ ایپ کی رپورٹ ہنگامی سروس نہیں ہے۔")));
        foreach (var ticket in cases.OfType<JsonNode>())
        {
            var status = ticket.Str("status") == "Resolved" ? L("Resolved", "حل شدہ") : L("Open", "کھلی درخواست");
            var messages = new List<View> { Stat(status, ticket.Str("message")) };
            foreach (var reply in ticket["notes"]!.AsArray())
                messages.Add(Caption(L("Support reply · ", "جواب · ") + reply?.ToString()));
            Card(messages.ToArray());
        }
        Section(L("Account access", "اکاؤنٹ تک رسائی"));
        Button(L("Sign out", "سائن آؤٹ"), async () =>
        {
            await api.Call("auth/logout", new { });
            EndSession();
        }, secondary: true);
        Danger(L("Close account", "اکاؤنٹ بند کریں"), CloseAccount);
    }

    async Task SubmitDocument(string kind)
    {
        if (profile["approved"]?.GetValue<bool>() == true || profile.Str("review") is "Approved" or "Suspended" or "Blocked" or "Closed")
            throw new Exception(L("This account is approved. Only the office can change documents.", "یہ اکاؤنٹ منظور ہے۔ دستاویز صرف دفتر بدل سکتا ہے۔"));
        try
        {
            var rules = (await api.Call("partner/document-rules")).AsArray();
            var rule = rules.OfType<JsonNode>().FirstOrDefault(item => item.Str("kind") == kind);
            if (rule != null && rule["appUpload"]?.GetValue<bool>() == false)
                throw new Exception(L("Bring the original to the Quetta Ride office.", "اصل دستاویز کوئٹہ رائیڈ دفتر میں لائیں۔"));
        }
        catch (Exception ex) when (ex is not HttpRequestException) { throw; }
        var file = await FilePicker.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Images });
        if (file == null) return;
        await using var stream = await file.OpenReadAsync();
        using var image = new MemoryStream();
        var buffer = new byte[32768];
        int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            if (image.Length + read > 5_000_000)
                throw new Exception(L("Choose a JPEG or PNG up to 5 MB.", "۵ ایم بی تک کی جے پیگ یا پی این جی فائل منتخب کریں۔"));
            image.Write(buffer, 0, read);
        }
        await api.Call("partner/documents/" + kind, file: image.ToArray());
        await PartnerFile();
        Feedback(L("Document submitted for review", "دستاویز جائزے کے لیے جمع ہوگئی"));
    }

    static async Task Dial(string number)
    {
        try { PhoneDialer.Open(number); return; }
        catch (Exception) { }
        var digits = new string(number.Where(c => char.IsDigit(c) || c == '+').ToArray());
        if (!await Launcher.Default.TryOpenAsync(new Uri("tel:" + digits)))
            throw new InvalidOperationException("Calling is not available on this phone.");
    }

    async Task CloseAccount()
    {
        bool confirm = await DisplayAlertAsync(L("Close this account?", "یہ اکاؤنٹ بند کریں؟"),
            L("Your profile and access will be removed. Trip, support and financial records are retained. Verify your phone to continue.",
              "آپ کی پروفائل اور رسائی ختم ہو جائے گی۔ سفر، شکایت اور مالی ریکارڈ محفوظ رہیں گے۔ جاری رکھنے کے لیے فون کی تصدیق کریں۔"),
            L("Send verification code", "تصدیقی کوڈ بھیجیں"), L("Keep account", "اکاؤنٹ برقرار رکھیں"));
        if (!confirm) return;
        var challenge = await api.Call("auth/request", new { phone = profile.Str("phone"), role = Partner ? "Partner" : "Customer" });
        var message = L("Enter the code sent to your number.", "اپنے نمبر پر بھیجا گیا کوڈ درج کریں۔");
        if (challenge["developmentCode"] != null)
            message += L(" Development code · ", " آزمائشی کوڈ · ") + challenge.Str("developmentCode");
        var code = await DisplayPromptAsync(L("Verify closure", "بندش کی تصدیق"), message, L("Close account", "اکاؤنٹ بند کریں"),
            L("Keep account", "اکاؤنٹ برقرار رکھیں"), keyboard: Keyboard.Numeric, maxLength: 6);
        if (string.IsNullOrWhiteSpace(code)) return;
        await api.Call("account/close", new { challenge = challenge.Str("challenge"), code });
        Preferences.Remove("ride." + profile.Str("phone"));
        EndSession();
    }

    void EndSession()
    {
        Tracking.Set(false);
        api.Clear();
        ClearParcel();
        phone = note = fingerprint = bookingPromo = "";
        vehicle="Bike";service="Ride";serviceChosen=false;nearby=null;ClearParcel();
        profile = trip = pickup = destination = estimate = null;
        enteredPin = pinTrip = photoKey = null;
        portrait = null;
        offers = new JsonArray();
        detailFromHistory = false;
        Login();
    }
}

using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls.Shapes;

namespace QuettaRide.Mobile;

public partial class Home
{
    void DropHeading()
    {
        if (Body.Children.Count > 0 && Body.Children[0] is Label) Body.RemoveAt(0);
    }

    void PartnerSurface()
    {
        DropHeading();
        UsePartnerDesk(true);
        Body.Spacing = 8;
    }

    static Label Ink(string text, int size, string color, bool bold = false) => new()
    {
        Text = text, FontSize = size, TextColor = C(color),
        FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
        LineBreakMode = LineBreakMode.TailTruncation
    };

    Border DeskCard(View content, int pad = 12)
    {
        var card = new Border
        {
            Content = content, Padding = pad, BackgroundColor = C("#132238"), Stroke = C("#1E293B"),
            StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 14 }
        };
        Body.Add(card);
        return card;
    }

    Button GreenButton(string text, Func<Task> act)
    {
        var button = new Button
        {
            Text = text, BackgroundColor = C("#16A34A"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold,
            CornerRadius = 12, HeightRequest = 46, TextTransform = TextTransform.None
        };
        button.Clicked += (_, _) => _ = Run(act);
        return button;
    }

    async Task<(long Today, int TodayRides, int Total, long Wallet, double Stars, int Reviews, long Earned, long Credit, bool Trial)> PartnerFigures()
    {
        long today = 0, wallet = 0, earned = 0, credit = 0;
        int todayRides = 0, total = 0, reviews = 0;
        double stars = 0;
        bool trial = false;
        try
        {
            var earn = await api.Call("partner/earnings");
            today = (long)earn.Num("todayCollected");
            todayRides = (int)earn.Num("todayRides");
            total = (int)earn.Num("totalRides");
            stars = earn.Num("stars");
            reviews = (int)earn.Num("reviews");
            earned = (long)earn.Num("net");
        }
        catch (Exception) { }
        try { wallet = (long)(await api.Call("wallet")).Num("available"); }
        catch (Exception) { }
        try
        {
            var row = await api.Call("partner/credit");
            credit = (long)row.Num("balance");
            trial = row["trial"]?.GetValue<bool>() == true;
        }
        catch (Exception) { }
        return (today, todayRides, total, wallet, stars, reviews, earned, credit, trial);
    }

    async Task SetPartnerOnline(bool online)
    {
        if (online)
        {
            if (DemoGps) await DemoFix();
            else await Tracking.Post(await Fix());
        }
        await api.Call("partner/online", new { online });
        Tracking.Set(online && !DemoGps);
        await Dashboard();
    }

    View StatStrip(params (string Value, string Label, bool Gold)[] cells)
    {
        var grid = new Grid { Padding = new Thickness(4, 8) };
        for (int i = 0; i < cells.Length; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (int i = 0; i < cells.Length; i++)
        {
            var cell = new VerticalStackLayout { Spacing = 1, Padding = new Thickness(4, 0) };
            cell.Add(new Label
            {
                Text = cells[i].Value, FontSize = 13, FontAttributes = FontAttributes.Bold,
                TextColor = C(cells[i].Gold ? "#FBBF24" : "#F8FAFC"), HorizontalTextAlignment = TextAlignment.Center
            });
            cell.Add(new Label { Text = cells[i].Label, FontSize = 10, TextColor = C("#94A3B8"), HorizontalTextAlignment = TextAlignment.Center });
            if (i > 0) cell.Padding = new Thickness(6, 0, 4, 0);
            grid.Add(cell, i, 0);
        }
        return grid;
    }

    void DeskLine(VerticalStackLayout host, string title, string detail, Func<Task> act, bool last = false)
    {
        var grid = new Grid
        {
            Padding = new Thickness(12, 10),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        var words = new VerticalStackLayout { Spacing = 1 };
        words.Add(Ink(title, 13, "#F8FAFC", true));
        if (detail.Length > 0) words.Add(Ink(detail, 11, "#94A3B8"));
        grid.Add(words);
        grid.Add(Ink("›", 18, "#64748B"), 1, 0);
        var hit = HitButton(act);
        Grid.SetColumnSpan(hit, 2);
        grid.Add(hit);
        host.Add(grid);
        if (!last) host.Add(new BoxView { HeightRequest = 1, Color = C("#1E293B"), Margin = new Thickness(12, 0) });
    }

    async Task RiderHome()
    {
        PartnerSurface();
        Body.Add(Ink(L("Rider Dashboard", "رائیڈر ڈیش بورڈ"), 18, "#F8FAFC", true));
        bool online = profile?["online"]?.GetValue<bool>() == true;
        bool blocked = profile?["commissionBlocked"]?.GetValue<bool>() == true;
        bool creditBlocked = profile?["creditBlocked"]?.GetValue<bool>() == true;
        bool approved = profile?["approved"]?.GetValue<bool>() == true
            || profile.Str("review").StartsWith("Approved", StringComparison.OrdinalIgnoreCase);
        var stats = await PartnerFigures();
        string meta = string.Join(" · ", new[] { ReviewLabel(profile.Str("review")), profile.Str("plate"), VehicleName(profile.Str("vehicleType")) }.Where(part => part.Length > 0));
        var avail = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10
        };
        if (VehicleArt(profile.Str("vehicleType")).Length > 0)
            avail.Add(new Border
            {
                Content = new Image { Source = VehicleArt(profile.Str("vehicleType")), HeightRequest = 26, Aspect = Aspect.AspectFit },
                BackgroundColor = C("#14532D"), StrokeThickness = 0, WidthRequest = 44, HeightRequest = 44,
                StrokeShape = new RoundRectangle { CornerRadius = 22 }, VerticalOptions = LayoutOptions.Center, Padding = 8
            });
        var left = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
        left.Add(Ink(L("Availability", "دستیابی"), 11, "#94A3B8"));
        left.Add(Ink((online ? "● " : "○ ") + (online ? L("Online", "آن لائن") : L("Offline", "آف لائن")), 14, online ? "#4ADE80" : "#94A3B8", true));
        left.Add(Ink(meta, 11, "#94A3B8"));
        avail.Add(left, 1, 0);
        Button side;
        if (creditBlocked)
            side = PillButton(L("Add credit", "کریڈٹ"), "#3F1D1D", "#FCA5A5", CreditWallet);
        else if (blocked)
            side = PillButton(L("Clear dues", "واجبات"), "#3F1D1D", "#FCA5A5", CommissionAccount);
        else if (!approved)
            side = PillButton(L("Verification", "تصدیق"), "#1E293B", "#F8FAFC", OpenPartnerFile);
        else if (online)
            side = PillButton(L("Go Offline", "آف لائن"), "#3F1D1D", "#FCA5A5", () => SetPartnerOnline(false));
        else
            side = PillButton(L("Go Online", "آن لائن"), "#14532D", "#4ADE80", () => SetPartnerOnline(true));
        avail.Add(side, 2, 0);
        DeskCard(avail);
        DeskCard(StatStrip(
            ("PKR " + Rupees(stats.Today), L("Today's cash", "آج کی نقدی"), false),
            (stats.TodayRides.ToString(CultureInfo.InvariantCulture), L("Rides done", "مکمل سواریاں"), false),
            ("PKR " + Rupees(stats.Credit), L("Credit left", "باقی کریڈٹ"), true)));
        if (stats.Credit < 0)
            Body.Add(Ink(L("Credit is low. Send money to the company.", "کریڈٹ کم ہے۔ کمپنی کو رقم بھیجیں۔"), 12, "#FCA5A5"));
        if (DemoGps)
            Body.Add(Ink(L("Using the test location at Quetta Station.", "کوئٹہ اسٹیشن کا آزمائشی مقام استعمال ہو رہا ہے۔"), 11, "#94A3B8"));
        if (!RideClient.TestingBuild && !online && info["development"]?.GetValue<bool>() == true)
            Body.Add(PillButton(DemoGps ? L("Use device GPS", "فون کا مقام") : L("Simulate Quetta GPS", "آزمائشی مقام"), "#1E293B", "#E2E8F0", async () =>
            {
                Preferences.Set("simulate.gps", !DemoGps);
                await Dashboard();
            }));
        Body.Add(Ink(L("RIDE REQUESTS", "سواری کی درخواستیں"), 10, "#64748B", true));
        int offerCount = offers.AsArray().Count;
        if (offerCount == 0)
        {
            var scan = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
            var words = new VerticalStackLayout { Spacing = 2 };
            words.Add(Ink(online ? L("Scanning nearby requests in Quetta...", "کوئٹہ میں قریبی درخواستیں دیکھی جا رہی ہیں...") : L("You are offline", "آپ آف لائن ہیں"), 13, "#F8FAFC", true));
            words.Add(Ink(online ? L("Listening for pickups · Keep GPS active", "پک اپ کا انتظار · جی پی ایس آن رکھیں") : L("Tap Go Online to receive requests", "درخواستوں کے لیے آن لائن جائیں"), 11, "#94A3B8"));
            scan.Add(words);
            if (online)
                scan.Add(new Ellipse { WidthRequest = 10, HeightRequest = 10, Fill = new SolidColorBrush(C("#22C55E")), VerticalOptions = LayoutOptions.Center }, 1, 0);
            var radar = DeskCard(scan);
            radar.Stroke = C(online ? "#166534" : "#1E293B");
        }
        else
            foreach (var offer in offers.AsArray().OfType<JsonNode>())
                ShowOffer(offer);
        if (FeatureOn("Bonus"))
            DeskLine(LooseRow(), L("Targets & bonuses", "اہداف اور بونس"), L("Weekly target and earnings", "ہفتہ وار ہدف اور آمدنی"), BonusProgress, true);
        DeskLine(LooseRow(), L("Scheduled pickups", "مقررہ روانگیاں"), L("Departures and passengers", "روانگیاں اور مسافر"), () => CommuteHome(), true);
        DeskLine(LooseRow(), L("Your earnings", "آپ کی کمائی"), L("Money from rides", "سواری کی رقم"), Earnings, true);
        DeskLine(LooseRow(), L("Credit left", "باقی کریڈٹ"), (stats.Trial ? L("Free trial · ", "مفت مدت · ") : "") + "PKR " + Rupees(stats.Credit), CreditWallet, true);
        if (!blocked && info["manualRidePayments"]?.GetValue<bool>() == true)
            DeskLine(LooseRow(), L("My payment number", "میرا نمبر"), L("Where customers send your fare", "گاہک کرایہ یہاں بھیجیں"), CommissionAccount, true);
        DeskLine(LooseRow(), L("Partner lessons", "پارٹنر کی تربیت"), L("Lessons and knowledge check", "اسباق اور سوالات"), () => Training(), true);
    }

    VerticalStackLayout LooseRow()
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        DeskCard(stack, 0);
        return stack;
    }

    Button PillButton(string text, string background, string textColor, Func<Task> act)
    {
        var button = new Button
        {
            Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None,
            BackgroundColor = C(background), TextColor = C(textColor), CornerRadius = 16,
            Padding = new Thickness(12, 0), HeightRequest = 34, VerticalOptions = LayoutOptions.Center
        };
        button.Clicked += (_, _) => _ = Run(act);
        return button;
    }

    async Task PartnerHub()
    {
        profile = await api.Call("me");
        var stats = await PartnerFigures();
        Start("profile", L("Rider profile", "رائیڈر پروفائل"));
        PartnerSurface();
        bool online = profile?["online"]?.GetValue<bool>() == true;
        bool approved = profile?["approved"]?.GetValue<bool>() == true
            || profile.Str("review").StartsWith("Approved", StringComparison.OrdinalIgnoreCase);
        var top = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var titles = new VerticalStackLayout { Spacing = 0 };
        titles.Add(Ink(L("Rider Profile", "رائیڈر پروفائل"), 16, "#F8FAFC", true));
        titles.Add(Ink(L("Quetta Ride Partner", "کوئٹہ رائیڈ پارٹنر"), 11, "#4ADE80"));
        top.Add(titles);
        var lang = new Button
        {
            Text = ur ? "English" : "اردو", FontSize = 12, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None,
            BackgroundColor = C("#0B1220"), TextColor = C("#F8FAFC"), BorderColor = C("#1E293B"), BorderWidth = 1,
            CornerRadius = 14, HeightRequest = 32, Padding = new Thickness(12, 0)
        };
        lang.Clicked += (_, _) => _ = Run(ApplyLanguage);
        top.Add(lang, 1, 0);
        Body.Add(top);
        string name = profile.Str("name");
        string initial = name.Length == 0 ? "R" : name[..1].ToUpperInvariant();
        var id = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 10 };
        id.Add(new Border
        {
            Content = new Label { Text = initial, TextColor = Colors.White, FontSize = 16, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center },
            BackgroundColor = C("#16A34A"), StrokeThickness = 0, WidthRequest = 44, HeightRequest = 44,
            StrokeShape = new RoundRectangle { CornerRadius = 22 }, VerticalOptions = LayoutOptions.Center
        });
        var who = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
        var nameRow = new HorizontalStackLayout { Spacing = 6 };
        nameRow.Add(Ink(name.Length == 0 ? L("Rider", "رائیڈر") : name, 14, "#F8FAFC", true));
        if (approved)
            nameRow.Add(new Border
            {
                Content = Ink(L("Verified", "تصدیق"), 10, "#4ADE80", true),
                BackgroundColor = Color.FromRgba(34, 197, 94, 0.16), StrokeThickness = 0, Padding = new Thickness(6, 1),
                VerticalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 8 }
            });
        who.Add(nameRow);
        string rideLine = string.Join(" · ", new[] { VehicleName(profile.Str("vehicleType")), profile.Str("plate") }.Where(part => part.Length > 0));
        if (rideLine.Length > 0) who.Add(Ink(rideLine, 11, "#94A3B8"));
        who.Add(Ink(stats.Reviews > 0 ? stats.Stars.ToString("0.0", CultureInfo.InvariantCulture) + " ★ (" + stats.Reviews + " " + L("reviews", "رائے") + ")" : L("No ratings yet", "ابھی کوئی درجہ نہیں"), 11, "#FBBF24"));
        id.Add(who, 1, 0);
        bool blocked = profile?["commissionBlocked"]?.GetValue<bool>() == true;
        bool creditBlocked = profile?["creditBlocked"]?.GetValue<bool>() == true;
        Button presence = !approved
            ? PillButton(ReviewLabel(profile.Str("review")), "#1E293B", "#F8FAFC", OpenPartnerFile)
            : creditBlocked
                ? PillButton(L("Add credit", "کریڈٹ"), "#3F1D1D", "#FCA5A5", CreditWallet)
                : blocked
                ? PillButton(L("Dues", "واجبات"), "#3F1D1D", "#FCA5A5", CommissionAccount)
                : PillButton(online ? "● " + L("Online", "آن لائن") : "○ " + L("Offline", "آف لائن"), online ? "#14532D" : "#1E293B", online ? "#4ADE80" : "#94A3B8", () => SetPartnerOnline(!online));
        id.Add(presence, 2, 0);
        DeskCard(id);
        DeskCard(new VerticalStackLayout
        {
            Spacing = 0,
            Children =
            {
                StatStrip(
                    (stats.Total.ToString(CultureInfo.InvariantCulture), L("Total rides", "کل سواریاں"), false),
                    ("PKR " + Rupees(stats.Today), L("Today's cash", "آج کی نقدی"), false),
                    ("PKR " + Rupees(stats.Credit), L("Credit left", "باقی کریڈٹ"), true)),
                new BoxView { HeightRequest = 1, Color = C("#1E293B"), Margin = new Thickness(8, 2) },
                new Label
                {
                    Text = L("Credit left", "باقی کریڈٹ") + "  ·  PKR " + Rupees(stats.Credit) + (stats.Trial ? L("  ·  Free trial", "  ·  مفت مدت") : ""),
                    FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = C(stats.Credit < 0 ? "#FCA5A5" : "#4ADE80"),
                    HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 2)
                },
                new Label
                {
                    Text = L("Your earnings", "آپ کی کمائی") + "  ·  PKR " + Rupees(stats.Earned),
                    FontSize = 13, TextColor = C("#FBBF24"),
                    HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 6)
                }
            }
        });
        var menu = new VerticalStackLayout { Spacing = 0 };
        string docHint = approved ? L("CNIC and licence on file", "شناختی کارڈ اور لائسنس محفوظ") : ReviewLabel(profile.Str("review"));
        DeskLine(menu, L("Vehicle & documents", "گاڑی اور دستاویزات"), docHint, OpenPartnerFile);
        DeskLine(menu, L("Your earnings", "آپ کی کمائی"), L("Money from rides", "سواری کی رقم"), Earnings);
        DeskLine(menu, L("Credit left", "باقی کریڈٹ"), "PKR " + Rupees(stats.Credit), CreditWallet);
        DeskLine(menu, L("Trip & ride history", "سفر کی تاریخ"), L("Completed and cancelled", "مکمل اور منسوخ"), History);
        string steps = CounterText();
        DeskLine(menu, L("Bidding & offer settings", "بولی اور پیشکش"), L("Admin increments: ", "ایڈمن اضافہ: ") + steps, BiddingSettings);
        DeskLine(menu, L("App language", "ایپ کی زبان"), ur ? "اردو" : "English", ApplyLanguage);
        DeskLine(menu, L("Help & support", "مدد اور سپورٹ"), L("Call or WhatsApp", "کال یا واٹس ایپ"), ContactUs);
        DeskLine(menu, L("About & privacy", "تعارف اور رازداری"), L("How rider records are kept", "رائیڈر کا ریکارڈ کیسے رہتا ہے"), PartnerAbout, true);
        DeskCard(menu, 0);
        var logout = new Button
        {
            Text = L("Logout", "سائن آؤٹ"), BackgroundColor = Color.FromRgba(239, 68, 68, 0.12), TextColor = C("#F87171"),
            BorderColor = Color.FromRgba(239, 68, 68, 0.35), BorderWidth = 1, CornerRadius = 12,
            FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None, HeightRequest = 42
        };
        logout.Clicked += (_, _) => _ = Run(async () => { await api.Call("auth/logout", new { }); EndSession(); });
        Body.Add(logout);
        var close = new Button
        {
            Text = L("Close account", "اکاؤنٹ بند کریں"), BackgroundColor = Colors.Transparent, TextColor = C("#94A3B8"),
            FontSize = 12, TextTransform = TextTransform.None
        };
        close.Clicked += (_, _) => _ = Run(CloseAccount);
        Body.Add(close);
    }

    string CounterText()
    {
        if (info["counterSteps"] is not JsonArray list || list.Count == 0) return "+10, +20";
        return string.Join(", ", list.Select(item => "+" + item));
    }

    async Task OpenPartnerFile()
    {
        partnerVehicleDraft = "";
        partnerPhoneUse = "";
        await PartnerFile();
    }

    async Task BiddingSettings()
    {
        Start("bidding", L("Bidding", "بولی"));
        PartnerSurface();
        Body.Add(Ink(L("Bidding & offer settings", "بولی اور پیشکش"), 16, "#F8FAFC", true));
        Body.Add(Ink(L("Each new request can be accepted once, or countered once by the office steps.", "ہر نئی درخواست ایک بار قبول ہو سکتی ہے، یا دفتر کے مقررہ اضافے سے ایک بار کاؤنٹر۔"), 13, "#CBD5E1"));
        DeskCard(new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                Ink(L("ADMIN INCREMENTS", "ایڈمن اضافہ"), 10, "#94A3B8", true),
                Ink(CounterText(), 18, "#FBBF24", true),
                Ink(L("Riders cannot change these steps. Dispatch sets them for every partner.", "رائیڈر یہ اضافہ نہیں بدل سکتے۔ ڈسپیچ تمام پارٹنرز کے لیے مقرر کرتا ہے۔"), 12, "#94A3B8")
            }
        });
        Body.Add(GreenButton(L("Back to profile", "پروفائل پر واپس"), PartnerHub));
    }

    async Task PartnerAbout()
    {
        Start("about", L("About", "تعارف"));
        PartnerSurface();
        Body.Add(Ink(L("About & privacy", "تعارف اور رازداری"), 16, "#F8FAFC", true));
        Body.Add(Ink(L("Quetta Ride keeps your name, phone, vehicle, documents and trip payments so dispatch can verify the account and settle cash.", "کوئٹہ رائیڈ نام، فون، گاڑی، دستاویزات اور سفر کی ادائیگی اس لیے رکھتا ہے کہ ڈسپیچ اکاؤنٹ کی تصدیق اور نقد تصفیہ کر سکے۔"), 13, "#CBD5E1"));
        Body.Add(Ink(L("Your live location is used only while you are online or on a trip. Support reports are not an emergency service.", "آپ کا براہِ راست مقام صرف آن لائن یا سفر کے دوران استعمال ہوتا ہے۔ سپورٹ رپورٹ ہنگامی سروس نہیں۔"), 13, "#CBD5E1"));
        var menu = new VerticalStackLayout();
        DeskLine(menu, L("Contact support", "سپورٹ سے رابطہ"), info.Str("supportPhone"), ContactUs, true);
        DeskCard(menu, 0);
        Body.Add(GreenButton(L("Back to profile", "پروفائل پر واپس"), PartnerHub));
    }

    Entry DeskField(Layout host, string label, string value, Keyboard? keyboard = null, int max = 80)
    {
        var entry = new Entry
        {
            Text = value, FontSize = 13, TextColor = C("#F8FAFC"), Placeholder = label, PlaceholderColor = C("#64748B"),
            BackgroundColor = C("#0B1220"), Keyboard = keyboard ?? Keyboard.Default, MaxLength = max, HeightRequest = 40
        };
        if (keyboard == Keyboard.Telephone || keyboard == Keyboard.Numeric) entry.FlowDirection = FlowDirection.LeftToRight;
        fields.Add(entry);
        var box = new VerticalStackLayout { Spacing = 2 };
        box.Add(Ink(label, 11, "#94A3B8"));
        box.Add(new Border
        {
            Content = entry, BackgroundColor = C("#0B1220"), Stroke = C("#1E293B"), StrokeThickness = 1,
            Padding = new Thickness(8, 0), StrokeShape = new RoundRectangle { CornerRadius = 8 }
        });
        host.Add(box);
        return entry;
    }

    void Pair(Layout host, Action<VerticalStackLayout> left, Action<VerticalStackLayout> right)
    {
        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8
        };
        var a = new VerticalStackLayout { Spacing = 6 };
        var b = new VerticalStackLayout { Spacing = 6 };
        left(a);
        right(b);
        grid.Add(a);
        grid.Add(b, 1, 0);
        host.Add(grid);
    }

    async Task PartnerFile()
    {
        profile = await api.Call("me");
        bool locked = profile["approved"]?.GetValue<bool>() == true || profile.Str("review") is "Approved" or "Suspended" or "Blocked" or "Closed";
        JsonNode dossier = new JsonObject();
        try { dossier = await api.Call("partner/dossier"); } catch (Exception) { }
        JsonArray docs = new();
        try { docs = (await api.Call("partner/documents")).AsArray(); } catch (Exception) { }
        JsonArray rules = new();
        try { rules = (await api.Call("partner/document-rules")).AsArray(); } catch (Exception) { }
        var cases = (await api.Call("support")).AsArray();
        if (partnerVehicleDraft.Length == 0)
            partnerVehicleDraft = profile.Str("vehicleType") is { Length: > 0 } kind ? kind : "Bike";
        if (partnerPhoneUse.Length == 0)
            partnerPhoneUse = dossier.Str("phone2Kind") is { Length: > 0 } use ? use : "Same";
        Start("partnerfile", L("Account", "اکاؤنٹ"));
        PartnerSurface();
        var back = new Button
        {
            Text = "‹  " + L("Profile", "پروفائل"), BackgroundColor = Colors.Transparent, TextColor = C("#94A3B8"),
            HorizontalOptions = LayoutOptions.Start, FontSize = 13, Padding = 0, TextTransform = TextTransform.None
        };
        back.Clicked += (_, _) => _ = Run(PartnerHub);
        Body.Add(back);
        Body.Add(Ink(L("Account", "اکاؤنٹ"), 17, "#F8FAFC", true));
        var walletCard = new VerticalStackLayout { Spacing = 8 };
        walletCard.Add(Ink(L("ACCOUNT & WALLET", "اکاؤنٹ اور والیٹ"), 10, "#94A3B8", true));
        var phoneRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var phoneCol = new VerticalStackLayout { Spacing = 0 };
        phoneCol.Add(Ink(L("Verified mobile number", "تصدیق شدہ موبائل"), 11, "#94A3B8"));
        phoneCol.Add(Ink(profile.Str("phone"), 13, "#F8FAFC", true));
        phoneRow.Add(phoneCol);
        phoneRow.Add(new Border
        {
            Content = Ink("✓ " + L("Verified", "تصدیق"), 11, "#4ADE80", true),
            BackgroundColor = C("#14532D"), StrokeThickness = 0, Padding = new Thickness(8, 3),
            VerticalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 10 }
        }, 1, 0);
        walletCard.Add(phoneRow);
        var sounds = new Switch { IsToggled = RideAudio.Enabled, OnColor = C("#22C55E"), HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center };
        sounds.Toggled += (_, e) => { RideAudio.Enabled = e.Value; if (e.Value) RideAudio.Play(RideCue.Confirm); };
        var soundRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        soundRow.Add(Ink(L("App sounds", "ایپ کی آوازیں"), 13, "#F8FAFC"));
        soundRow.Add(sounds, 1, 0);
        walletCard.Add(soundRow);
        var walletHit = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var walletWords = new VerticalStackLayout { Spacing = 0 };
        walletWords.Add(Ink(L("Wallet", "والیٹ"), 13, "#F8FAFC", true));
        walletWords.Add(Ink(L("Balance, transfers and payouts", "بیلنس، منتقلی اور ادائیگی"), 11, "#94A3B8"));
        walletHit.Add(walletWords);
        walletHit.Add(Ink("›", 18, "#94A3B8"), 1, 0);
        var openWallet = HitButton(WalletHome);
        Grid.SetColumnSpan(openWallet, 2);
        walletHit.Add(openWallet);
        walletCard.Add(walletHit);
        DeskCard(walletCard);

        var vehicleCard = new VerticalStackLayout { Spacing = 8 };
        vehicleCard.Add(Ink(L("PROFILE & VEHICLE", "پروفائل اور گاڑی"), 10, "#94A3B8", true));
        Entry name = null!;
        var vehicleButton = new Button
        {
            Text = VehicleName(partnerVehicleDraft), FontSize = 13, TextColor = C("#F8FAFC"), BackgroundColor = C("#0B1220"),
            BorderColor = C("#1E293B"), BorderWidth = 1, CornerRadius = 8, HeightRequest = 40, TextTransform = TextTransform.None
        };
        vehicleButton.Clicked += (_, _) => _ = Run(async () =>
        {
            var selected = await SelectOption(L("Choose your vehicle", "اپنی گاڑی منتخب کریں"), ["Bike", "Rickshaw", "Car", "CarBusiness", "Cargo"], VehicleName);
            if (selected == null) return;
            partnerVehicleDraft = selected;
            vehicleButton.Text = VehicleName(selected);
        });
        var vehicleBox = new VerticalStackLayout { Spacing = 2 };
        vehicleBox.Add(Ink(L("Registered vehicle", "رجسٹرڈ گاڑی"), 11, "#94A3B8"));
        vehicleBox.Add(vehicleButton);
        Pair(vehicleCard,
            left => name = DeskField(left, L("Name", "نام"), profile.Str("name"), max: 80),
            right => right.Add(vehicleBox));
        var plate = DeskField(vehicleCard, L("Vehicle registration", "گاڑی کا رجسٹریشن"), profile.Str("plate"), max: 24);
        DeskCard(vehicleCard);

        var file = new VerticalStackLayout { Spacing = 8 };
        file.Add(Ink(L("RIDER FILE (OPTIONAL)", "رائیڈر فائل (ضروری نہیں)"), 10, "#94A3B8", true));
        Entry father = null!, phone2 = null!, cnic = null!, address = null!, licence = null!, licenceBy = null!, licenceFrom = null!, licenceTo = null!, home = null!, signed = null!;
        Pair(file,
            left => father = DeskField(left, L("Father name", "والد کا نام"), dossier.Str("fatherName")),
            right => phone2 = DeskField(right, L("Second phone", "دوسرا نمبر"), dossier.Str("phone2"), Keyboard.Telephone, 20));
        var phoneKind = new Button
        {
            Text = L("Second number: ", "دوسرا نمبر: ") + partnerPhoneUse, FontSize = 12, TextColor = C("#E2E8F0"),
            BackgroundColor = C("#0B1220"), BorderColor = C("#1E293B"), BorderWidth = 1, CornerRadius = 8, TextTransform = TextTransform.None
        };
        phoneKind.Clicked += (_, _) => _ = Run(async () =>
        {
            var selected = await SelectOption(L("How should we use the second number?", "دوسرا نمبر کس کام کا ہے؟"), ["Same", "Call", "WhatsApp"], x => x switch
            {
                "Call" => L("Call", "کال"),
                "WhatsApp" => "WhatsApp",
                _ => L("Same as mailing", "پہلے نمبر جیسا")
            });
            if (selected == null) return;
            partnerPhoneUse = selected;
            phoneKind.Text = L("Second number: ", "دوسرا نمبر: ") + selected;
        });
        file.Add(phoneKind);
        cnic = DeskField(file, L("CNIC", "شناختی کارڈ"), "", Keyboard.Telephone, 15);
        MaskCnic(cnic);
        cnic.Text = dossier.Str("cnic");
        address = DeskField(file, L("Address", "پتہ"), dossier.Str("address"), max: 160);
        Pair(file,
            left => licence = DeskField(left, L("Licence number", "لائسنس نمبر"), dossier.Str("licence"), max: 40),
            right => licenceBy = DeskField(right, L("Licence issued by", "لائسنس جاری کرنے والا"), dossier.Str("licenceBy"), max: 40));
        Pair(file,
            left => licenceFrom = DeskField(left, L("Licence start", "لائسنس کی شروعات"), dossier.Str("licenceFrom"), max: 20),
            right => licenceTo = DeskField(right, L("Licence expiry", "لائسنس کی میعاد"), dossier.Str("licenceTo"), max: 20));
        home = DeskField(file, L("Home address", "گھر کا پتہ"), dossier.Str("home"), max: 160);
        signed = DeskField(file, L("Type your name to sign", "دستخط کے لیے نام"), dossier.Str("signedName"));
        var also = new Switch { IsToggled = dossier["alsoDelivery"]?.GetValue<bool>() == true, OnColor = C("#22C55E") };
        var agree = new Switch { IsToggled = dossier["agreed"]?.GetValue<bool>() == true, OnColor = C("#22C55E") };
        file.Add(SwitchRow(L("Also do delivery (bike or rickshaw)", "ڈیلیوری بھی کروں گا (بائیک یا رکشہ)"), also));
        file.Add(SwitchRow(L("I agree to the terms", "میں شرائط مانتا ہوں"), agree));
        if (locked)
        {
            foreach (var entry in new[] { name, plate, father, phone2, cnic, address, licence, licenceBy, licenceFrom, licenceTo, home, signed })
                entry.IsEnabled = false;
            vehicleButton.IsEnabled = phoneKind.IsEnabled = also.IsEnabled = agree.IsEnabled = false;
            file.Add(Ink(L("This account is approved. Only the office can change it.", "یہ اکاؤنٹ منظور ہے۔ صرف دفتر اسے بدل سکتا ہے۔"), 13, "#FDE68A"));
        }
        else
        file.Add(GreenButton(L("Save Profile", "پروفائل محفوظ کریں"), async () =>
        {
            await api.Call("me", new { name = name.Text ?? "", plate = plate.Text ?? "", vehicleType = partnerVehicleDraft });
            await api.Call("partner/dossier", new
            {
                fatherName = father.Text ?? "", cnic = cnic.Text ?? "", address = address.Text ?? "", phone2 = phone2.Text ?? "", phone2Kind = partnerPhoneUse,
                licence = licence.Text ?? "", licenceFrom = licenceFrom.Text ?? "", licenceTo = licenceTo.Text ?? "",
                licenceBy = licenceBy.Text ?? "", home = home.Text ?? "", signedName = signed.Text ?? "",
                alsoDelivery = also.IsToggled, agreed = agree.IsToggled
            });
            await PartnerFile();
            Feedback(L("Profile saved", "پروفائل محفوظ ہوگئی"));
        }));
        DeskCard(file);

        var papers = new VerticalStackLayout { Spacing = 6 };
        var reviewRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var reviewCol = new VerticalStackLayout { Spacing = 0 };
        reviewCol.Add(Ink(L("RIDER DOCUMENTS", "رائیڈر کی دستاویزات"), 10, "#94A3B8", true));
        reviewCol.Add(Ink(L("Review status", "تصدیق کی کیفیت"), 12, "#CBD5E1"));
        if (profile.Str("reason").Length > 0) reviewCol.Add(Ink(profile.Str("reason"), 11, "#FCA5A5"));
        reviewRow.Add(reviewCol);
        reviewRow.Add(new Border
        {
            Content = Ink(ReviewLabel(profile.Str("review")), 11, "#4ADE80", true),
            BackgroundColor = C("#14532D"), StrokeThickness = 0, Padding = new Thickness(8, 3),
            VerticalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 10 }
        }, 1, 0);
        papers.Add(reviewRow);
        if (locked)
            papers.Add(Ink(L("Documents are locked after approval. Bring any new paper to the office.", "منظوری کے بعد دستاویز نہیں بدلتی۔ نئی دستاویز دفتر لائیں۔"), 12, "#FDE68A"));
        papers.Add(Ink(L("JPEG or PNG, up to 5 MB. Approval needs a plate, identity, licence and vehicle document.", "جے پیگ یا پی این جی، ۵ ایم بی تک۔ منظوری کے لیے نمبر، شناخت، لائسنس اور گاڑی کی دستاویز درکار ہے۔"), 11, "#64748B"));
        bool AllowUpload(string kind)
        {
            if (locked) return false;
            var rule = rules.OfType<JsonNode>().FirstOrDefault(item => item.Str("kind") == kind);
            return rule == null || rule["appUpload"]?.GetValue<bool>() != false;
        }
        foreach (var (kind, title) in new[]
        {
            ("identity", L("Identity document (CNIC)", "شناختی دستاویز")),
            ("licence", L("Driving licence", "ڈرائیونگ لائسنس")),
            ("bike", L("Vehicle registration document", "گاڑی کی رجسٹریشن")),
            ("photo", L("Rider photo", "رائیڈر کی تصویر"))
        })
            papers.Add(DocRow(kind, title, docs, AllowUpload(kind)));
        foreach (var rule in rules.OfType<JsonNode>().Where(item => item["custom"]?.GetValue<bool>() == true))
            papers.Add(Ink(rule.Str("title") + " — " + L("Bring the original to the office.", "اصل دفتر لائیں۔"), 12, "#FDE68A"));
        DeskCard(papers);

        var support = new VerticalStackLayout { Spacing = 0 };
        support.Add(new Label { Text = L("SUPPORT", "مدد"), FontSize = 10, TextColor = C("#94A3B8"), FontAttributes = FontAttributes.Bold, Margin = new Thickness(12, 8, 12, 0) });
        DeskLine(support, L("Contact us", "ہم سے رابطہ"), L("Call or WhatsApp support", "کال یا واٹس ایپ سپورٹ"), ContactUs, cases.Count == 0);
        foreach (var ticket in cases.OfType<JsonNode>())
        {
            string status = ticket.Str("status") == "Resolved" ? L("Resolved", "حل شدہ") : L("Open", "کھلی");
            support.Add(new Label
            {
                Text = status + " · " + ticket.Str("message"), TextColor = C("#CBD5E1"), FontSize = 12,
                Margin = new Thickness(12, 4, 12, 8)
            });
        }
        DeskCard(support, 0);
    }

    Grid SwitchRow(string label, Switch toggle)
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        row.Add(Ink(label, 13, "#F8FAFC"));
        toggle.HorizontalOptions = LayoutOptions.End;
        row.Add(toggle, 1, 0);
        return row;
    }

    Grid DocRow(string kind, string title, JsonArray docs, bool allowUpload = true)
    {
        var row = docs.OfType<JsonNode>().FirstOrDefault(item => item.Str("kind") == kind);
        string status = !allowUpload && row == null
            ? L("Bring to the office", "دفتر لائیں")
            : row == null ? L("Add", "جمع کریں") : row.Str("status") switch
        {
            "Approved" => L("Approved", "منظور"),
            "Rejected" => L("Rejected", "مسترد"),
            _ => L("Uploaded", "جمع ہو گیا")
        };
        string color = row == null ? "#94A3B8" : row.Str("status") == "Rejected" ? "#FCA5A5" : "#4ADE80";
        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            Padding = new Thickness(0, 4)
        };
        grid.Add(Ink(title, 13, "#F8FAFC"));
        grid.Add(Ink((row == null ? "" : "✓ ") + status, 12, color, true), 1, 0);
        if (allowUpload)
        {
            var hit = HitButton(() => SubmitDocument(kind));
            Grid.SetColumnSpan(hit, 2);
            grid.Add(hit);
        }
        return grid;
    }

    void PaintHistory(JsonArray rows, int page, int total)
    {
        bool dark = Partner;
        if (dark) PartnerSurface();
        else DropHeading();
        string ink = dark ? "#F8FAFC" : "#111827";
        string muted = dark ? "#94A3B8" : "#6B7280";
        string card = dark ? "#132238" : "#FFFFFF";
        string line = dark ? "#1E293B" : "#E5E7EB";
        string fareColor = dark ? "#FBBF24" : "#B45309";
        var head = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        head.Add(new Label { Text = L("Trip history", "سفر کی تاریخ"), FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = C(ink) });
        if (total >= 0)
            head.Add(new Label { Text = L("Total: ", "کل: ") + total, FontSize = 12, TextColor = C(muted), VerticalOptions = LayoutOptions.Center }, 1, 0);
        Body.Add(head);
        var filters = new HorizontalStackLayout { Spacing = 6 };
        filters.Add(HistoryFilter("all", L("All", "سب"), dark));
        filters.Add(HistoryFilter("completed", L("Completed", "مکمل"), dark));
        filters.Add(HistoryFilter("cancelled", L("Cancelled", "منسوخ"), dark));
        Body.Add(filters);
        if (rows.Count == 0)
        {
            Body.Add(new Label
            {
                Text = L("No trips in this list yet.", "اس فہرست میں ابھی کوئی سفر نہیں۔"),
                TextColor = C(muted), FontSize = 13
            });
            Body.Add(GreenButton(Partner ? L("Open rider dashboard", "رائیڈر ڈیش بورڈ") : L("Go", "چلیں"), () => Dashboard()));
        }
        foreach (var ride in rows.OfType<JsonNode>())
        {
            string state = ride.Str("state");
            var stack = new VerticalStackLayout { Spacing = 6, Padding = new Thickness(12, 10) };
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            string meta = VehicleName(ride.Str("vehicleType"));
            if (ride.Str("serviceType") == "Rental") meta += " · " + ride.Num("rentalHours").ToString("0.#", CultureInfo.InvariantCulture) + L(" h", " گھنٹے");
            meta += " · " + TripDate(ride.Str("created"));
            row.Add(new Label { Text = meta, FontSize = 11, TextColor = C(muted), VerticalOptions = LayoutOptions.Center });
            row.Add(new Label { Text = ride.Money("fare"), FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = C(fareColor) }, 1, 0);
            stack.Add(row);
            stack.Add(new BoxView { HeightRequest = 1, Color = C(line) });
            stack.Add(StopLine(ride.Str("pickup"), "#22C55E", ink));
            stack.Add(StopLine(ride.Str("destination"), "#EF4444", ink));
            var foot = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            var (label, fg, bg) = HistoryBadge(state, dark);
            foot.Add(new Border
            {
                Content = new Label { Text = label, FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = C(fg) },
                BackgroundColor = C(bg), StrokeThickness = 0, Padding = new Thickness(8, 2),
                HorizontalOptions = LayoutOptions.Start, StrokeShape = new RoundRectangle { CornerRadius = 10 }
            });
            foot.Add(new Label { Text = L("Trip receipt ›", "رسید ›"), FontSize = 11, TextColor = C(muted), VerticalOptions = LayoutOptions.Center }, 1, 0);
            stack.Add(foot);
            var cover = new Grid();
            cover.Add(stack);
            cover.Add(HitButton(() => Details(ride.Str("id"))));
            Body.Add(new Border
            {
                Content = cover, Padding = 0, BackgroundColor = C(card), Stroke = C(line), StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 12 }
            });
        }
        if (page > 0) Body.Add(GreenButton(L("Newer trips", "نئے سفر"), () => HistoryPage(page - 1)));
        if (rows.Count == 30) Body.Add(GreenButton(L("Older trips", "پرانے سفر"), () => HistoryPage(page + 1)));
    }

    Button HistoryFilter(string key, string label, bool dark)
    {
        bool on = historyFilter == key;
        var button = new Button
        {
            Text = label, FontSize = 12, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None,
            CornerRadius = 16, HeightRequest = 32, Padding = new Thickness(14, 0), BorderWidth = 1,
            BackgroundColor = on ? C(dark ? "#14532D" : "#DCFCE7") : C(dark ? "#132238" : "#F3F4F6"),
            TextColor = on ? C(dark ? "#4ADE80" : "#166534") : C(dark ? "#94A3B8" : "#6B7280"),
            BorderColor = on ? C("#22C55E") : C(dark ? "#1E293B" : "#E5E7EB")
        };
        button.Clicked += (_, _) =>
        {
            historyFilter = key;
            _ = Run(() => HistoryPage(0));
        };
        return button;
    }

    (string Label, string Fg, string Bg) HistoryBadge(string state, bool dark) => state switch
    {
        "Completed" => dark
            ? (L("Completed", "مکمل"), "#4ADE80", "#14532D")
            : (L("Completed", "مکمل"), "#166534", "#DCFCE7"),
        "Cancelled" => dark
            ? (L("Cancelled", "منسوخ"), "#FCA5A5", "#3F1D1D")
            : (L("Cancelled", "منسوخ"), "#991B1B", "#FEE2E2"),
        "NoRiderFound" => dark
            ? (L("No rider", "رائیڈر نہیں"), "#FDE68A", "#3F2A12")
            : (L("No rider", "رائیڈر نہیں"), "#92400E", "#FEF3C7"),
        _ => (State(state), dark ? "#E2E8F0" : "#334155", dark ? "#1E293B" : "#E2E8F0")
    };

    static Grid StopLine(string place, string dot, string ink)
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(16), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 6 };
        row.Add(new Ellipse { WidthRequest = 8, HeightRequest = 8, Fill = new SolidColorBrush(C(dot)), VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center });
        row.Add(new Label { Text = place, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = C(ink), MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation }, 1, 0);
        return row;
    }

    void PartnerReceipt(JsonNode ride)
    {
        PartnerSurface();
        var quote = ride["quote"]!;
        string id = ride.Str("id");
        long fare = (long)quote.Num("fare");
        long commission = (long)quote.Num("commission");
        long earns = Math.Max(0, fare - commission);
        bool walletPaid = ride["walletPaid"]?.GetValue<bool>() == true;
        bool company = ride["payment"].Str("method") == "Company";
        JsonNode? cash = ride["cash"];
        JsonNode? manual = ride["manualPayment"];
        long credit = (long)ride.Num("walletCredit");
        long due = ride["cashDue"] == null ? fare : (long)ride.Num("cashDue");
        bool recorded = cash != null;
        long collected = recorded ? (long)cash!.Num("collected") : due;
        long creditsShown = recorded ? Math.Max(0, fare - (long)cash!.Num("collected")) : credit;
        if (walletPaid) { collected = 0; creditsShown = fare; }
        if (company) { collected = 0; creditsShown = 0; }
        var head = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        head.Add(Ink(L("Trip receipt", "سفر کی رسید"), 18, "#F8FAFC", true));
        head.Add(new Border
        {
            Content = Ink("● " + L("Trip finished", "سفر مکمل"), 11, "#4ADE80", true),
            BackgroundColor = Color.FromRgba(34, 197, 94, 0.14), Stroke = C("#166534"), StrokeThickness = 1,
            Padding = new Thickness(8, 3), VerticalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 12 }
        }, 1, 0);
        Body.Add(head);
        var pay = new VerticalStackLayout { Spacing = 8 };
        pay.Add(Ink(L("EARNINGS & PAYMENT", "آمدنی اور ادائیگی"), 10, "#64748B", true));
        var earn = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        var riderCol = new VerticalStackLayout { Spacing = 1 };
        riderCol.Add(Ink(L("Rider earns", "رائیڈر کی آمدنی"), 10, "#94A3B8"));
        riderCol.Add(Ink("PKR " + Rupees(earns), 18, "#4ADE80", true));
        var payCol = new VerticalStackLayout { Spacing = 1 };
        payCol.Add(new Label { Text = L("Customer pays", "صارف ادا کرے"), FontSize = 10, TextColor = C("#94A3B8"), HorizontalTextAlignment = TextAlignment.End });
        payCol.Add(new Label { Text = "PKR " + Rupees(fare), FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = C("#F8FAFC"), HorizontalTextAlignment = TextAlignment.End });
        earn.Add(riderCol);
        earn.Add(payCol, 1, 0);
        pay.Add(earn);
        string percent = fare > 0 ? " (" + (commission * 100m / fare).ToString("0.#", CultureInfo.InvariantCulture) + "%)" : "";
        pay.Add(MoneyLine(L("Platform commission", "پلیٹ فارم کمیشن") + percent, "-" + "PKR " + Rupees(commission), "#F87171"));
        string method = manual.Str("method");
        if (method.Length == 0) method = ride["payment"].Str("method");
        if (method.Length == 0) method = ride.Str("paymentChoice");
        if (method.Length == 0) method = "Cash";
        pay.Add(MoneyLine(L("Payment method", "ادائیگی کا طریقہ"), PaymentLabel(method), "#F8FAFC"));
        var boxes = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
        boxes.Add(MiniBox(recorded || walletPaid || company ? L("Cash collected", "وصول شدہ نقد") : L("Cash to collect", "وصول کریں"), "Rs. " + Rupees(collected)));
        boxes.Add(MiniBox(L("Credits used", "استعمال شدہ کریڈٹ"), "Rs. " + Rupees(creditsShown), "#4ADE80"), 1, 0);
        pay.Add(boxes);
        DeskCard(pay);
        if (ride["parcel"] != null)
            Body.Add(Ink(L("Record only the delivery fare. Goods cash is recorded at handover.", "یہاں صرف ڈیلیوری کا کرایہ۔ سامان کی رقم حوالگی پر درج ہوتی ہے۔"), 12, "#FDE68A"));
        var route = new VerticalStackLayout { Spacing = 6 };
        route.Add(Ink(L("ROUTE & FARE", "راستہ اور کرایہ"), 10, "#64748B", true));
        string km = (quote.Num("metres") / 1000).ToString("0.##", CultureInfo.InvariantCulture);
        route.Add(new Border
        {
            Content = Ink(VehicleName(quote.Str("vehicleType")) + " · " + km + " km · " + L("Completed", "مکمل"), 11, "#4ADE80", true),
            BackgroundColor = Color.FromRgba(34, 197, 94, 0.14), StrokeThickness = 0, Padding = new Thickness(8, 3),
            HorizontalOptions = LayoutOptions.Start, StrokeShape = new RoundRectangle { CornerRadius = 10 }
        });
        route.Add(StopLine(L("Pickup", "پک اپ") + "  " + quote.Str("pickup"), "#22C55E", "#F8FAFC"));
        route.Add(StopLine(L("Destination", "منزل") + "  " + quote.Str("destination"), "#EF4444", "#F8FAFC"));
        if (quote["fareDetails"] is JsonNode basis)
        {
            route.Add(new BoxView { HeightRequest = 1, Color = C("#1E293B") });
            route.Add(Ink(L("Base", "بنیادی") + " " + basis.Money("basePaisa") + " · " + km + " km × " + basis.Money("perKmPaisa"), 11, "#94A3B8"));
            if (basis.Num("perMinutePaisa") > 0)
                route.Add(Ink((quote.Num("seconds") / 60).ToString("0.#", CultureInfo.InvariantCulture) + " min × " + basis.Money("perMinutePaisa"), 11, "#94A3B8"));
            route.Add(Ink(L("Minimum", "کم از کم") + " " + basis.Money("minimumPaisa") + " · " + L("Round", "راؤنڈ") + " " + basis.Money("roundingPaisa"), 11, "#94A3B8"));
            if (basis.Num("customerAdjustmentPaisa") != 0)
                route.Add(Ink(L("Customer adjustment", "صارف کی تبدیلی") + " PKR " + (basis.Num("customerAdjustmentPaisa") / 100).ToString("+0.##;-0.##", CultureInfo.InvariantCulture), 11, "#E2E8F0"));
        }
        DeskCard(route);
        var help = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
        var issue = ActionButton(L("Report trip issue", "سفر کا مسئلہ"), async () =>
        {
            var message = await DisplayPromptAsync(L("Report a trip issue", "سفر کا مسئلہ"), L("Describe the issue", "مسئلہ بیان کریں"), L("Send", "بھیجیں"), L("Back", "واپس"), maxLength: 1200);
            if (string.IsNullOrWhiteSpace(message)) return;
            await api.Call("trips/" + id + "/support", new { message });
            Feedback(L("Support case opened", "درخواست درج ہوگئی"));
        }, true);
        var safety = ActionButton(L("Safety incident", "حفاظتی واقعہ"), () => TripIncidents(id), true);
        foreach (var button in new[] { issue, safety })
        {
            button.BackgroundColor = C("#132238");
            button.TextColor = button == safety ? C("#FCA5A5") : C("#CBD5E1");
            button.BorderColor = C("#1E293B");
            button.BorderWidth = 1;
            button.FontSize = 12;
            button.HeightRequest = 40;
            button.MinimumHeightRequest = 40;
        }
        help.Add(issue);
        help.Add(safety, 1, 0);
        Body.Add(help);
        AddCashAction();
        Func<Task> leave = detailFromBookings ? () => BookingsHome() : detailFromHistory ? () => History() : () => Dashboard();
        Body.Add(GreenButton(detailFromHistory ? L("Done · Back to history", "ہو گیا · تاریخ پر واپس") : L("Done · Back to dashboard", "ہو گیا · ڈیش بورڈ"), leave));
        if (ride["rated"]?.GetValue<bool>() != true)
            FeedbackPopup(ride);

        void AddCashAction()
        {
            if (company)
            {
                CompanyReceipt(ride["payment"]);
                return;
            }
            if (walletPaid || recorded && manual != null)
            {
                if (manual != null && cash != null)
                    Body.Add(Ink(PaymentLabel(manual.Str("method")) + " · " + TripDate(cash.Str("created")), 12, "#94A3B8"));
                return;
            }
            if (recorded) return;
            string online = ride.Str("paymentChoice");
            if (online is "JazzCash" or "Easypaisa" or "Bank")
            {
                Body.Add(Ink(L("Online payment pending. No cash to collect.", "آن لائن ادائیگی باقی ہے۔ نقد نہ لیں۔"), 12, "#FDE68A"));
                return;
            }
            if (credit > 0 && due <= 0)
            {
                Body.Add(Ink(L("Wallet credit covers this fare. No cash to collect.", "والیٹ کریڈٹ پورا کرایہ ادا کرتا ہے۔ نقد نہ لیں۔"), 12, "#86EFAC"));
                return;
            }
            bool agreed = CustomerSelects(ride) || quote["fareDetails"].Num("customerAdjustmentPaisa") != 0;
            if (agreed || credit > 0)
            {
                Body.Add(GreenButton(L("Confirm cash received", "نقد وصولی کی تصدیق") + " PKR " + Rupees(due), () => UpdateTrip(id, "cash", amount: due)));
                return;
            }
            var amount = Field(L("Cash received (PKR)", "وصول شدہ رقم (روپے)"), (due / 100m).ToString("0.##", CultureInfo.InvariantCulture), Keyboard.Numeric);
            Button(L("Record cash", "نقدی درج کریں"), async () =>
            {
                bool parsed = decimal.TryParse(amount.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out decimal rupees)
                    || decimal.TryParse(amount.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out rupees);
                if (!parsed || rupees < 0 || rupees > 100_000 || decimal.Round(rupees, 2) != rupees)
                {
                    Feedback(L("Enter a cash amount from PKR 0 to 100,000, with up to two decimal places.", "صفر سے ایک لاکھ روپے تک رقم درج کریں۔"), true);
                    amount.Focus();
                    return;
                }
                await UpdateTrip(id, "cash", amount: (long)(rupees * 100));
            });
        }
    }

    static Grid MoneyLine(string label, string value, string color)
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        row.Add(Ink(label, 12, "#CBD5E1"));
        row.Add(Ink(value, 12, color, true), 1, 0);
        return row;
    }

    static Border MiniBox(string label, string value, string color = "#FBBF24")
    {
        var stack = new VerticalStackLayout { Spacing = 1 };
        stack.Add(Ink(label, 10, "#94A3B8"));
        stack.Add(Ink(value, 14, color, true));
        return new Border
        {
            Content = stack, BackgroundColor = C("#0B1220"), Stroke = C("#1E293B"), StrokeThickness = 1,
            Padding = new Thickness(8, 6), StrokeShape = new RoundRectangle { CornerRadius = 8 }
        };
    }
}

using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls.Shapes;

namespace QuettaRide.Mobile;

public partial class Home
{
    bool quoteMore;
    long walletPaisa, pendingDues;
    bool spendCredits = true;
    WebView? activeMap;

    void Glass(bool on)
    {
        TopBar.IsVisible = !on;
        PageScroll.IsVisible = !on;
        Stage.IsVisible = on;
        Stage.Clear();
        Tabs.IsVisible = !on && MenuButton.IsVisible && screen is not ("login" or "code");
        if (on) BackgroundColor = C("#F3F4F6");
        else ClearValue(BackgroundColorProperty);
        TintBar(on ? "#0E2A22" : "#0F6B50");
    }

    void TintBar(string hex)
    {
#if ANDROID
        try
        {
            var window = Platform.CurrentActivity?.Window;
            if (window == null || OperatingSystem.IsAndroidVersionAtLeast(35)) return;
#pragma warning disable CA1422
            window.SetStatusBarColor(Android.Graphics.Color.ParseColor(hex));
#pragma warning restore CA1422
        }
        catch (Exception) { }
#endif
    }

    static string Rupees(long paisa)
    {
        var rupees = paisa / 100m;
        return rupees == decimal.Truncate(rupees)
            ? rupees.ToString("#,0", CultureInfo.InvariantCulture)
            : rupees.ToString("#,0.##", CultureInfo.InvariantCulture);
    }

    static string Short(string value, int max = 28) =>
        string.IsNullOrWhiteSpace(value) ? "" : value.Length <= max ? value : value[..(max - 1)] + "…";

    static Shadow SoftShadow() => new() { Brush = Brush.Black, Offset = new Point(0, 4), Radius = 14, Opacity = 0.1f };

    Button Circle(string glyph, Action tap, string bg = "#FFFFFF", string fg = "#1F2937", double size = 46)
    {
        var button = new Button
        {
            Text = glyph, FontSize = 22, WidthRequest = size, HeightRequest = size, CornerRadius = (int)(size / 2),
            Padding = 0, BackgroundColor = C(bg), TextColor = C(fg)
        };
        button.Shadow = SoftShadow();
        button.Clicked += (_, _) => tap();
        return button;
    }

    Button MintCheck(Action tap, double size = 92)
    {
        var button = new Button
        {
            Text = "✓", FontSize = 34, TextColor = Colors.White, BackgroundColor = C("#3DDC97"),
            CornerRadius = 24, Padding = 0, VerticalOptions = LayoutOptions.Center
        };
        if (size > 0)
        {
            button.WidthRequest = size;
            button.HeightRequest = size;
        }
        SemanticProperties.SetDescription(button, L("Confirm", "تصدیق"));
        button.Clicked += (_, _) => tap();
        return button;
    }

    Button BookAction(string price)
    {
        var label = service == "Parcel" ? L("Book parcel", "پارسل بک کریں") : "Go · Rs. " + price;
        var button = new Button
        {
            Text = label, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None,
            TextColor = Colors.White, BackgroundColor = C("#007A4D"), CornerRadius = 25,
            HeightRequest = 50, MinimumHeightRequest = 50, MaximumHeightRequest = 50,
            Padding = new Thickness(18, 0), HorizontalOptions = LayoutOptions.Fill, FontSize = 16
        };
        button.Clicked += (_, _) => ConfirmGo();
        return button;
    }

    View SlideTrack(string label, Func<Task> act)
    {
        var caption = new Label
        {
            Text = label, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = C("#111827"),
            HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center, Margin = new Thickness(64, 0, 12, 0)
        };
        var handle = new Border
        {
            Content = new Label { Text = ">>>", TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 16, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center },
            BackgroundColor = C("#16A34A"), WidthRequest = 52, HeightRequest = 40, StrokeThickness = 0,
            HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(6, 0, 0, 0),
            StrokeShape = new RoundRectangle { CornerRadius = 12 }
        };
        var box = new Grid { HeightRequest = 52 };
        box.Add(new Border { BackgroundColor = C("#F3F4F6"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 14 }, Content = caption });
        box.Add(handle);
        var pan = new PanGestureRecognizer();
        double dragged = 0;
        bool fired = false;
        pan.PanUpdated += (_, e) =>
        {
            if (e.StatusType == GestureStatus.Running)
            {
                dragged = Math.Max(0, e.TotalX);
                handle.TranslationX = Math.Min(dragged, 220);
            }
            else if (e.StatusType is GestureStatus.Completed or GestureStatus.Canceled)
            {
                bool go = dragged > 120 && !fired;
                dragged = 0;
                handle.TranslationX = 0;
                if (go) { fired = true; _ = Run(act); }
            }
        };
        box.GestureRecognizers.Add(pan);
        return box;
    }

    void ConfirmGo()
    {
        if (service == "Parcel")
        {
            try { ParcelBooking(); }
            catch (Exception ex)
            {
                Choice(ex.Message, L("OK", "ٹھیک ہے"), L("Close", "بند"), () => { });
                return;
            }
        }
        var word = service == "Parcel" ? L("Book this parcel?", "یہ پارسل بک کریں؟") : L("Go for this ride?", "یہ سواری شروع کریں؟");
        Choice(word, L("YES", "ہاں"), L("NO, TAKE ME BACK", "نہیں، واپس"), () => _ = Run(ConfirmBooking));
    }

    void Choice(string title, string yesText, string noText, Action yes)
    {
        var dim = new Grid { BackgroundColor = Color.FromRgba(12, 24, 48, 0.55) };
        var no = new Button
        {
            Text = noText, BackgroundColor = Colors.White, TextColor = C("#16A34A"), BorderColor = C("#86EFAC"), BorderWidth = 1.6,
            CornerRadius = 24, HeightRequest = 48, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None
        };
        var ok = new Button
        {
            Text = yesText, BackgroundColor = C("#3DDC97"), TextColor = Colors.White, CornerRadius = 24, HeightRequest = 52,
            FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None
        };
        ok.Clicked += (_, _) => { Stage.Remove(dim); yes(); };
        no.Clicked += (_, _) => Stage.Remove(dim);
        var card = new Border
        {
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    new BoxView { HeightRequest = 4, WidthRequest = 42, CornerRadius = 2, Color = C("#E5E7EB"), HorizontalOptions = LayoutOptions.Center },
                    new Label { Text = title, FontSize = 20, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, TextColor = C("#111827") },
                    no, ok
                }
            },
            BackgroundColor = Colors.White, StrokeThickness = 0, Padding = new Thickness(18, 16), Margin = new Thickness(22, 0),
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End, WidthRequest = 340,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22, 22, 0, 0) }
        };
        dim.Add(card);
        Stage.Add(dim);
    }

    Task SwitchService(string kind)
    {
        bool parcel = kind == "Parcel";
        if (parcel == (service == "Parcel")) return Task.CompletedTask;
        var types = CustomerVehicleTypes();
        if (!parcel && !types.Any(type => type != "Parcel"))
        {
            Choice(L("Ride is not open yet.", "سواری ابھی نہیں کھلی۔"), L("OK", "ٹھیک ہے"), L("Close", "بند"), () => { });
            return Task.CompletedTask;
        }
        if (parcel && !types.Contains("Parcel"))
        {
            Choice(L("Parcel is not open yet.", "پارسل ابھی نہیں کھلا۔"), L("OK", "ٹھیک ہے"), L("Close", "بند"), () => { });
            return Task.CompletedTask;
        }
        string title = parcel
            ? L("Are you sure you want to switch to Parcel?", "کیا آپ پارسل پر جانا چاہتے ہیں؟")
            : L("Are you sure you want to switch to Ride?", "کیا آپ سواری پر جانا چاہتے ہیں؟");
        string yes = parcel ? L("YES, TAKE ME TO PARCEL", "ہاں، پارسل کھولیں") : L("YES, TAKE ME TO RIDE", "ہاں، سواری کھولیں");
        Choice(title, yes, L("NO, TAKE ME BACK", "نہیں، واپس"), () =>
        {
            string previousService = service;
            string previousVehicle = vehicle;
            service = parcel ? "Parcel" : "Ride";
            if (parcel && vehicle is not ("Bike" or "Rickshaw")) vehicle = "Bike";
            if (!parcel && !types.Contains(vehicle)) vehicle = types.FirstOrDefault(type => type != "Parcel") ?? "Bike";
            offeredFarePaisa = null;
            if (screen == "quote" && pickup != null && destination != null)
                _ = Run(async () =>
                {
                    try { await RequestOffer(); }
                    catch { service = previousService; vehicle = previousVehicle; throw; }
                });
            else DrawBooking();
        });
        return Task.CompletedTask;
    }

    void ParcelCapBanner(Grid root)
    {
        int cap = (int)info.Num("parcelCapRupees");
        if (cap <= 0) cap = 10000;
        string text = L("Declared parcel value cannot be more than PKR " + cap + ". The office sets this limit.",
            "پارسل کی قیمت " + cap + " روپے سے زیادہ نہیں ہو سکتی۔ یہ حد دفتر مقرر کرتا ہے۔");
        if (pickup != null && destination != null)
        {
            double km = HaversineKm(pickup.Num("lat"), pickup.Num("lng"), destination.Num("lat"), destination.Num("lng"));
            if (km < 0.3)
                text = L("Your drop-off is very close to your pickup. Please check it. Parcel value cannot be more than PKR " + cap + ".",
                    "ڈراپ آف پک اپ کے بہت قریب ہے۔ چیک کریں۔ پارسل کی حد " + cap + " روپے ہے۔");
        }
        root.Add(new Border
        {
            Content = new Label { Text = text, TextColor = Colors.White, FontSize = 13, FontAttributes = FontAttributes.Bold },
            BackgroundColor = Color.FromRgba(185, 28, 28, 0.92), Padding = new Thickness(12, 8),
            Margin = new Thickness(12, 72, 12, 0), HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Start,
            StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 14 }
        });
    }

    static double HaversineKm(double lat1, double lng1, double lat2, double lng2)
    {
        const double radius = 6371;
        double dLat = (lat2 - lat1) * Math.PI / 180, dLng = (lng2 - lng1) * Math.PI / 180;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return radius * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    View MapFill(JsonNode? from, JsonNode? to, Action<double, double>? picked = null, JsonNode? selected = null,
        string road = "", JsonNode? rider = null, string vehicle = "", bool searching = false, TripMapFeed? feed = null, string riderLabel = "", bool mapChrome = true, bool bend = true, bool riderToDrop = false)
    {
        var host = new Grid();
        var map = BookingMap.Create(DevelopmentMap, api.Address, from, to, picked, rider: rider, fullScreen: true,
            selectedPoint: selected, vehicle: vehicle, roadPath: road, devicePoint: KnownDevicePoint(), searching: searching, feed: feed, riderLabel: riderLabel, mapChrome: mapChrome, bend: bend);
        activeMap = map as WebView;
        host.Add(map);
        JsonNode? start = rider ?? from;
        JsonNode? end = rider == null ? to : riderToDrop ? to : from;
        if (start != null && end != null) host.Add(GoogleMapsButton(start, end));
        host.SizeChanged += (_, _) => { if (host.Height > 80) map.HeightRequest = host.Height; };
        return host;
    }

    string BookingNote()
    {
        var parts = new List<string>();
        if (rideStops.Count > 0)
            parts.Add("Stops: " + string.Join(" | ", rideStops.Select(stop => stop.Str("name"))));
        if (note.Trim().Length > 0) parts.Add(note.Trim());
        var text = string.Join("\n", parts);
        return text.Length <= 200 ? text : text[..200];
    }

    void FrontBooking() => DrawBooking();

    void BookingPreview()
    {
        Glass(true);
        if (pickup == null && KnownDevicePoint() is { } here) pickup = here;
        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        root.Add(MapFill(pickup, destination));
        var top = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            Margin = new Thickness(12, 10, 12, 0), ColumnSpacing = 8, VerticalOptions = LayoutOptions.Start
        };
        top.Add(Circle("☰", () => OpenMenu(null, EventArgs.Empty), size: 44));
        top.Add(RouteCapsule(
            pickup?.Str("name") is { Length: > 0 } fromName ? fromName : L("Set pickup", "پک اپ"),
            destination?.Str("name") is { Length: > 0 } toName ? toName : L("Enter Dropoff", "ڈراپ آف"),
            () => EditStops()), 1, 0);
        top.Add(Circle("+", () => EditStops(), size: 44), 2, 0);
        root.Add(top);
        if (service == "Parcel") ParcelCapBanner(root);
        var sheet = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(14, 10, 14, 16), BackgroundColor = Colors.White };
        sheet.Add(ModeRow());
        var classes = service == "Parcel"
            ? new List<string> { "Bike", "Rickshaw" }
            : VehicleChoices().Where(type => type != "Parcel").ToList();
        sheet.Add(VehicleRow(classes, new Dictionary<string, Label>()));
        if (service == "Parcel") ParcelFields(sheet);
        var go = new Button
        {
            Text = destination == null
                ? L("Choose drop-off", "ڈراپ آف منتخب کریں")
                : service == "Parcel" ? L("See parcel fare", "پارسل کا کرایہ") : L("See fare", "کرایہ دیکھیں"),
            BackgroundColor = C("#15803D"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold,
            CornerRadius = 24, HeightRequest = 50, TextTransform = TextTransform.None, FontSize = 16
        };
        go.Clicked += (_, _) => _ = Run(async () =>
        {
            if (pickup == null) { await Choose(true); return; }
            if (destination == null) { await Choose(false); return; }
            await RememberPickup(pickup);
            await RequestOffer();
        });
        sheet.Add(go);
        root.Add(new ScrollView { MaximumHeightRequest = 420, Content = sheet }, 0, 1);
        if (gpsNeeded && !RideClient.TestingBuild)
        {
            var dialog = GpsDialog();
            root.Add(dialog, 0, 0);
            Grid.SetRowSpan(dialog, 2);
        }
        Stage.Add(root);
    }

    View HomeMode()
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
        View Chip(string kind, string label, string icon)
        {
            bool on = kind == "Parcel" ? service == "Parcel" : service != "Parcel";
            var inner = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.Center, Padding = new Thickness(6, 0) };
            inner.Add(new Image { Source = icon, HeightRequest = 28, WidthRequest = 36, VerticalOptions = LayoutOptions.Center });
            inner.Add(new Label { Text = label, FontAttributes = FontAttributes.Bold, FontSize = 17, TextColor = on ? Colors.White : C("#166534"), VerticalOptions = LayoutOptions.Center });
            var pill = new Border
            {
                Content = inner, HeightRequest = 50, BackgroundColor = on ? C("#22C55E") : Colors.White,
                Stroke = on ? Colors.Transparent : C("#86EFAC"), StrokeThickness = on ? 0 : 1.6,
                StrokeShape = new RoundRectangle { CornerRadius = 25 }
            };
            Tap(pill, () => SwitchService(kind));
            return pill;
        }
        row.Add(Chip("Ride", L("Ride", "سواری"), "vehicle_bike"));
        row.Add(Chip("Parcel", L("Parcel", "پارسل"), "service_parcel"));
        return row;
    }

    View RouteCard()
    {
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 10, RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) } };
        grid.Add(new Ellipse { WidthRequest = 12, HeightRequest = 12, Fill = new SolidColorBrush(C("#22C55E")), VerticalOptions = LayoutOptions.Center });
        grid.Add(new Ellipse { WidthRequest = 12, HeightRequest = 12, Stroke = C("#7C3AED"), StrokeThickness = 2, Fill = Colors.Transparent, VerticalOptions = LayoutOptions.Center }, 0, 1);
        var from = new Label { Text = pickup?.Str("name") is { Length: > 0 } name ? name : L("Set pickup", "پک اپ مقرر کریں"), FontSize = 15, TextColor = C("#111827"), MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation, InputTransparent = true, VerticalOptions = LayoutOptions.Center };
        var to = new Label { Text = destination?.Str("name") is { Length: > 0 } drop ? drop : L("Enter Dropoff", "ڈراپ آف درج کریں"), FontSize = 15, TextColor = destination == null ? C("#9CA3AF") : C("#111827"), MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation, Margin = new Thickness(0, 8, 0, 0), InputTransparent = true, VerticalOptions = LayoutOptions.Center };
        grid.Add(from, 1, 0);
        grid.Add(to, 1, 1);
        grid.Add(HitButton(() => Choose(true)), 1, 0);
        grid.Add(HitButton(() => Choose(false)), 1, 1);
        var swap = new Button { Text = "↕", FontSize = 18, BackgroundColor = Colors.Transparent, TextColor = C("#16A34A"), WidthRequest = 40, HeightRequest = 40, Padding = 0, VerticalOptions = LayoutOptions.Center };
        SemanticProperties.SetDescription(swap, L("Swap pickup and dropoff", "پک اپ اور ڈراپ آف تبدیل کریں"));
        swap.Clicked += (_, _) => _ = Run(async () =>
        {
            if (pickup == null || destination == null) { await Choose(pickup == null); return; }
            (pickup, destination) = (destination, pickup);
            FrontBooking();
        });
        grid.Add(swap, 2, 0);
        Grid.SetRowSpan(swap, 2);
        var card = new Border
        {
            Content = grid, BackgroundColor = Color.FromRgba(255, 255, 255, 0.92), Stroke = C("#86EFAC"), StrokeThickness = 1.5,
            Padding = new Thickness(12, 12), StrokeShape = new RoundRectangle { CornerRadius = 22 }
        };
        card.Shadow = SoftShadow();
        return card;
    }

    Button HitButton(Func<Task> act)
    {
        var hit = new Button
        {
            Text = "", BackgroundColor = Colors.Transparent, BorderWidth = 0, CornerRadius = 0, Padding = 0,
            HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill, MinimumHeightRequest = 44
        };
        hit.Clicked += (_, _) => _ = Run(act);
#if ANDROID
        hit.HandlerChanged += (_, _) =>
        {
            if (hit.Handler?.PlatformView is Android.Widget.Button native)
            {
                native.Background = null;
                native.SetBackgroundColor(Android.Graphics.Color.Transparent);
                native.SetMinHeight(0);
                native.SetMinimumHeight(0);
            }
        };
#endif
        return hit;
    }

    void Tap(View view, Func<Task> act)
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => _ = Run(act);
        view.GestureRecognizers.Add(tap);
    }

    View PlaceChips()
    {
        var row = new HorizontalStackLayout { Spacing = 10 };
        void Chip(string title, JsonNode place)
        {
            var words = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(12, 10), WidthRequest = 150 };
            words.Add(new Label { Text = title, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = C("#16A34A") });
            words.Add(new Label { Text = place.Str("name"), FontSize = 13, TextColor = C("#374151"), MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation });
            var chip = new Grid { MinimumHeightRequest = 52 };
            chip.Add(words);
            chip.Add(new BoxView { Color = C("#22C55E"), WidthRequest = 8, HeightRequest = 14, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 0, 12, 0), InputTransparent = true });
            chip.Add(HitButton(async () => { destination = place.DeepClone(); await RememberDestination(place); FrontBooking(); }));
            var frame = new Border { Content = chip, BackgroundColor = Color.FromRgba(255, 255, 255, 0.94), Stroke = C("#E5E7EB"), StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 16 } };
            frame.Shadow = SoftShadow();
            row.Add(frame);
        }
        if (savedPlaces["home"] is JsonObject home) Chip(L("HOME", "گھر"), home);
        if (savedPlaces["work"] is JsonObject work) Chip(L("WORK", "دفتر"), work);
        if (savedPlaces["recent"] is JsonArray recent)
            foreach (var place in recent.OfType<JsonObject>().Take(4)) Chip(L("RECENT", "حالیہ"), place);
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row };
    }

    View RideButton(bool open)
    {
        var art = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Center };
        art.Add(new Image { Source = service == "Parcel" ? "service_parcel" : "vehicle_bike", HeightRequest = 36, WidthRequest = 42 });
        if (service != "Parcel") art.Add(new Image { Source = "vehicle_rickshaw", HeightRequest = 36, WidthRequest = 42 });
        if (service != "Parcel") art.Add(new Image { Source = "vehicle_car", HeightRequest = 36, WidthRequest = 42 });
        var word = new Label { Text = service == "Parcel" ? L("Book parcel", "پارسل بک") : L("Go", "چلیں"), FontAttributes = FontAttributes.Bold, FontSize = 16, TextColor = C("#16A34A"), HorizontalTextAlignment = TextAlignment.Center };
        var stack = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(8, 8), Children = { art, word } };
        var ride = new Border
        {
            Content = stack, BackgroundColor = open ? C("#D8F8E6") : C("#E5E7EB"), StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 22 }, HorizontalOptions = LayoutOptions.Start, WidthRequest = 196, Margin = new Thickness(2, 0, 0, 4)
        };
        SemanticProperties.SetDescription(ride, word.Text);
        Tap(ride, async () =>
        {
            if (!open) throw new InvalidOperationException(L("Booking is currently unavailable.", "فی الحال بکنگ دستیاب نہیں۔"));
            if (pickup == null) { await Choose(true); return; }
            if (destination == null) { await Choose(false); return; }
            await RememberPickup(pickup);
            await RequestOffer();
        });
        return ride;
    }

    View GpsDialog()
    {
        var dim = new Grid { BackgroundColor = Color.FromRgba(15, 23, 42, 0.28) };
        var copy = new Label { Text = L("Please turn on\nyour GPS", "براہ کرم جی پی ایس آن کریں"), FontSize = 26, TextColor = C("#4B5563"), HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(12, 26, 12, 22) };
        var ok = new Button { Text = "✓", TextColor = Colors.White, BackgroundColor = C("#22C55E"), FontSize = 30, HeightRequest = 64, CornerRadius = 0 };
        SemanticProperties.SetDescription(ok, L("Turn on GPS", "جی پی ایس آن کریں"));
        ok.Clicked += (_, _) => _ = Run(async () =>
        {
            try
            {
                var pos = await Fix();
                gpsNeeded = false;
                pickup = Point(L("Current GPS location", "فون کا موجودہ مقام"), pos.Latitude, pos.Longitude);
                await RememberPickup(pickup);
                FrontBooking();
            }
            catch (PermissionException)
            {
                checkedDeviceFix = DateTimeOffset.MinValue;
                AppInfo.ShowSettingsUI();
            }
            catch (FeatureNotEnabledException)
            {
                checkedDeviceFix = DateTimeOffset.MinValue;
#if ANDROID
                Platform.CurrentActivity?.StartActivity(new Android.Content.Intent(Android.Provider.Settings.ActionLocationSourceSettings));
#else
                AppInfo.ShowSettingsUI();
#endif
            }
        });
        var box = new Border
        {
            Content = new VerticalStackLayout { Spacing = 0, Children = { copy, ok } },
            BackgroundColor = Colors.White, StrokeThickness = 0, Padding = 0, WidthRequest = 320,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
            StrokeShape = new RoundRectangle { CornerRadius = 6 }
        };
        dim.Add(box);
        return dim;
    }

    void AskSave(JsonNode place)
    {
        var dim = new Grid { BackgroundColor = Color.FromRgba(15, 23, 42, 0.35) };
        var sheet = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(18, 16, 18, 24), BackgroundColor = Colors.White };
        sheet.Add(new Label { Text = L("Save this place", "یہ مقام محفوظ کریں"), FontSize = 18, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center });
        sheet.Add(new Label { Text = place.Str("name"), FontSize = 14, TextColor = C("#6B7280"), HorizontalTextAlignment = TextAlignment.Center });
        void Save(string key, string label)
        {
            var button = new Button { Text = label, BackgroundColor = C("#E8FBF1"), TextColor = C("#166534"), CornerRadius = 14, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None };
            button.Clicked += (_, _) => _ = Run(async () =>
            {
                if (placesKey.Length == 0) throw new InvalidOperationException(L("Sign in again to save places.", "مقام محفوظ کرنے کے لیے دوبارہ سائن ان کریں۔"));
                var data = (JsonObject)savedPlaces.DeepClone();
                data[key] = place.DeepClone();
                await SecureStorage.SetAsync(placesKey, data.ToJsonString());
                savedPlaces = data;
                FrontBooking();
            });
            sheet.Add(button);
        }
        Save("home", L("Save as Home", "گھر محفوظ کریں"));
        Save("work", L("Save as Work", "دفتر محفوظ کریں"));
        var close = new Button { Text = L("Not now", "ابھی نہیں"), BackgroundColor = Colors.Transparent, TextColor = C("#6B7280") };
        close.Clicked += (_, _) => Stage.Remove(dim);
        sheet.Add(close);
        var frame = new Border { Content = sheet, BackgroundColor = Colors.White, StrokeThickness = 0, VerticalOptions = LayoutOptions.End, StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22, 22, 0, 0) } };
        dim.Add(frame);
        Stage.Add(dim);
    }

    void OpeningRide(string caption)
    {
        Glass(true);
        TintBar("#0F172A");
        var root = new Grid();
        root.Add(new Image { Source = "city_day.jpg", Aspect = Aspect.AspectFill });
        var card = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(16, 14) };
        var header = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8
        };
        header.Add(CityGlyph());
        var words = new VerticalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center };
        words.Add(new Label { Text = "City Ride (C-Ride)", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = C("#1E293B") });
        words.Add(new Label { Text = L("Rides & deliveries", "سواریاں اور ترسیل"), FontSize = 11, TextColor = C("#64748B") });
        header.Add(words, 1, 0);
        var lang = new Button
        {
            Text = ur ? "EN" : "اردو", TextColor = Colors.White, BackgroundColor = C("#D98218"),
            FontAttributes = FontAttributes.Bold, FontSize = 13, CornerRadius = 16, HeightRequest = 32,
            Padding = new Thickness(14, 0), VerticalOptions = LayoutOptions.Center
        };
        lang.Clicked += (_, _) => SwitchLanguage(null, EventArgs.Empty);
        header.Add(lang, 2, 0);
        card.Add(header);
        card.Add(CityMark());
        card.Add(new Label { Text = "City Ride (C-Ride)", FontSize = 26, FontAttributes = FontAttributes.Bold, TextColor = C("#1E293B"), HorizontalTextAlignment = TextAlignment.Center });
        card.Add(new Label { Text = L("Connecting Your City", "آپ کے شہر کو جوڑ رہے ہیں"), FontSize = 14, TextColor = C("#64748B"), HorizontalTextAlignment = TextAlignment.Center });
        var spin = new GraphicsView
        {
            Drawable = new GreenRing(), WidthRequest = 44, HeightRequest = 44,
            HorizontalOptions = LayoutOptions.Center, InputTransparent = true, Margin = new Thickness(0, 6, 0, 0)
        };
        card.Add(spin);
        card.Add(new Label { Text = caption.Length > 0 ? caption : L("Opening City Ride...", "سٹی رائیڈ کھل رہا ہے..."), FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = C("#334155"), HorizontalTextAlignment = TextAlignment.Center });
        var track = new Grid { HeightRequest = 6, WidthRequest = 240, HorizontalOptions = LayoutOptions.Center };
        track.Add(new BoxView { Color = C("#D1FAE5"), CornerRadius = 3 });
        var fill = new BoxView { Color = C("#0F6B50"), WidthRequest = 86, HorizontalOptions = LayoutOptions.Start, CornerRadius = 3 };
        track.Add(fill);
        card.Add(track);
        var status = new Label { Text = L("Connecting to server...", "سرور سے رابطہ ہو رہا ہے..."), FontSize = 12, TextColor = C("#64748B"), HorizontalTextAlignment = TextAlignment.Center };
        card.Add(status);
        var vehicles = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, Margin = new Thickness(0, 8, 0, 0) };
        void Icon(string source, string name, int column)
        {
            var item = new VerticalStackLayout { Spacing = 2, HorizontalOptions = LayoutOptions.Center };
            item.Add(new Image { Source = source, HeightRequest = 34, Aspect = Aspect.AspectFit, Opacity = 0.7 });
            item.Add(new Label { Text = name, FontSize = 12, TextColor = C("#64748B"), HorizontalTextAlignment = TextAlignment.Center });
            vehicles.Add(item, column, 0);
        }
        Icon("vehicle_bike", "Bike", 0);
        Icon("vehicle_rickshaw", "Rickshaw", 1);
        Icon("vehicle_car", "Car", 2);
        card.Add(vehicles);
        card.Add(new BoxView { HeightRequest = 1, Color = C("#E2E8F0"), Margin = new Thickness(0, 6, 0, 0) });
        card.Add(new Label { Text = "Version 1.2.0  ·  Powered by Sarpadi", FontSize = 11, TextColor = C("#64748B"), HorizontalTextAlignment = TextAlignment.Center });
        var wait = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Center };
        var dot = new Ellipse { WidthRequest = 8, HeightRequest = 8, Fill = new SolidColorBrush(C("#0F6B50")), VerticalOptions = LayoutOptions.Center };
        wait.Add(dot);
        wait.Add(new Label { Text = L("Loading... please wait", "لوڈ ہو رہا ہے... انتظار کریں"), FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = C("#475569"), VerticalOptions = LayoutOptions.Center });
        card.Add(wait);
        var sheet = new Border
        {
            Content = card, BackgroundColor = Color.FromRgba(255, 255, 255, 0.96), Stroke = C("#E2E8F0"), StrokeThickness = 1,
            Padding = 4, Margin = new Thickness(16, 18, 16, 22), VerticalOptions = LayoutOptions.Fill,
            StrokeShape = new RoundRectangle { CornerRadius = 28 }
        };
        root.Add(sheet);
        Stage.Add(root);
        string[] steps = ur
            ? ["سرور سے رابطہ ہو رہا ہے...", "قریبی رائیڈر دیکھے جا رہے ہیں...", "شہر کا نقشہ لوڈ ہو رہا ہے..."]
            : ["Connecting to server...", "Finding nearest riders...", "Loading city map..."];
        status.Loaded += async (_, _) =>
        {
            var step = 0;
            while (status.Window != null)
            {
                await Task.Delay(900);
                if (status.Window == null) break;
                step = (step + 1) % steps.Length;
                status.Text = steps[step];
                fill.WidthRequest = 70 + step * 55;
            }
        };
        fill.Loaded += (_, _) => new Animation(p => fill.TranslationX = 90 * p).Commit(fill, "LoadBar", length: 1100, easing: Easing.SinInOut, repeat: () => fill.Window != null);
        fill.Unloaded += (_, _) => fill.AbortAnimation("LoadBar");
        spin.Loaded += (_, _) => new Animation(p => spin.Rotation = 360 * p).Commit(spin, "Spin", length: 1100, easing: Easing.Linear, repeat: () => spin.Window != null);
        spin.Unloaded += (_, _) => spin.AbortAnimation("Spin");
        dot.Loaded += (_, _) => new Animation(p => dot.Opacity = 0.35 + 0.65 * Math.Abs(Math.Sin(p * Math.PI))).Commit(dot, "Pulse", length: 1200, easing: Easing.Linear, repeat: () => dot.Window != null);
        dot.Unloaded += (_, _) => dot.AbortAnimation("Pulse");
    }

    static View CityGlyph()
    {
        var art = new AbsoluteLayout { WidthRequest = 36, HeightRequest = 36 };
        void Tower(double x, double y, double w, double h)
        {
            var box = new Border { Stroke = C("#C5A059"), StrokeThickness = 1.6, BackgroundColor = Colors.Transparent };
            AbsoluteLayout.SetLayoutBounds(box, new Rect(x, y, w, h));
            art.Add(box);
        }
        Tower(4, 14, 7, 16);
        Tower(13, 6, 9, 24);
        Tower(24, 12, 7, 18);
        var road = new Microsoft.Maui.Controls.Shapes.Path
        {
            Data = Road(2, 32, 18, 28, 34, 33),
            Stroke = C("#0F6B50"), StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round, Aspect = Stretch.Fill
        };
        AbsoluteLayout.SetLayoutBounds(road, new Rect(0, 0, 36, 36));
        art.Add(road);
        return art;
    }

    static View CityMark()
    {
        var canvas = new Grid { WidthRequest = 156, HeightRequest = 156, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 8, 0, 0) };
        canvas.Add(new Ellipse { WidthRequest = 156, HeightRequest = 156, Stroke = C("#C5A059"), StrokeThickness = 2.2, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center });
        canvas.Add(new Ellipse { WidthRequest = 140, HeightRequest = 140, Stroke = C("#0F6B50"), StrokeThickness = 2.2, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center });
        var art = new AbsoluteLayout { WidthRequest = 112, HeightRequest = 96, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        void Tower(double x, double y, double w, double h)
        {
            var box = new Border { Stroke = C("#C5A059"), StrokeThickness = 1.8, BackgroundColor = Colors.Transparent };
            AbsoluteLayout.SetLayoutBounds(box, new Rect(x, y, w, h));
            art.Add(box);
        }
        Tower(10, 28, 16, 40);
        Tower(30, 8, 22, 60);
        Tower(56, 22, 16, 46);
        var road = new Microsoft.Maui.Controls.Shapes.Path
        {
            Data = Road(6, 78, 48, 86, 104, 58),
            Stroke = C("#0F6B50"), StrokeThickness = 2.2, StrokeLineCap = PenLineCap.Round, Aspect = Stretch.Fill
        };
        AbsoluteLayout.SetLayoutBounds(road, new Rect(0, 0, 112, 96));
        art.Add(road);
        var pin = new Ellipse { WidthRequest = 8, HeightRequest = 8, Fill = new SolidColorBrush(C("#C5A059")) };
        AbsoluteLayout.SetLayoutBounds(pin, new Rect(96, 48, 8, 8));
        art.Add(pin);
        var bike = new Image { Source = "vehicle_bike", Aspect = Aspect.AspectFit };
        AbsoluteLayout.SetLayoutBounds(bike, new Rect(28, 58, 42, 26));
        art.Add(bike);
        canvas.Add(art);
        return canvas;
    }

    static Geometry Road(double x1, double y1, double cx, double cy, double x2, double y2)
    {
        var fig = new PathFigure { StartPoint = new Point(x1, y1) };
        fig.Segments.Add(new QuadraticBezierSegment { Point1 = new Point(cx, cy), Point2 = new Point(x2, y2) });
        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        return geo;
    }

    Grid ScenicRoot()
    {
        Glass(true);
        TintBar("#16A34A");
        var root = new Grid { BackgroundColor = C("#F3FBF6") };
        root.Add(new BoxView { Color = C("#E8F8EF"), InputTransparent = true });
        return root;
    }

    View ScenicBrand()
    {
        var mark = CityGlyph();
        var name = new FormattedString();
        name.Spans.Add(new Span { Text = "City Ride ", TextColor = C("#C5A059"), FontAttributes = FontAttributes.Bold, FontSize = 20 });
        name.Spans.Add(new Span { Text = "(C-Ride)", TextColor = C("#1E293B"), FontAttributes = FontAttributes.Bold, FontSize = 20 });
        var words = new VerticalStackLayout { Spacing = 0 };
        words.Add(new Label { FormattedText = name });
        words.Add(new Label { Text = L("Rides & deliveries", "سواریاں اور ترسیل"), FontSize = 12, TextColor = C("#64748B") });
        var brand = new HorizontalStackLayout { Spacing = 0 };
        brand.Add(mark);
        brand.Add(words);
        return brand;
    }

    Button ScenicLanguageChip()
    {
        var lang = new Button
        {
            Text = ur ? "EN" : "اردو", TextColor = Colors.White, BackgroundColor = C("#D98218"),
            FontAttributes = FontAttributes.Bold, CornerRadius = 22, WidthRequest = 76, HeightRequest = 44, Padding = 0
        };
        lang.Clicked += (_, _) => SwitchLanguage(null, EventArgs.Empty);
        return lang;
    }

    View ScenicVehicles()
    {
        var art = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            HeightRequest = 58, Margin = new Thickness(12, 0, 12, 10), InputTransparent = true
        };
        art.Add(new Image { Source = "vehicle_rickshaw", HeightRequest = 48, Aspect = Aspect.AspectFit, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End });
        art.Add(new Image { Source = "vehicle_bike", HeightRequest = 42, Aspect = Aspect.AspectFit, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End }, 1, 0);
        art.Add(new Image { Source = "vehicle_car", HeightRequest = 40, Aspect = Aspect.AspectFit, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End }, 2, 0);
        return art;
    }

    void ScenicSheet(out VerticalStackLayout sheet, bool fit = false)
    {
        Glass(false);
        if (Partner)
        {
            BackgroundColor = C("#080E1A");
            PageScroll.BackgroundColor = C("#080E1A");
            TopBar.Background = new SolidColorBrush(C("#080E1A"));
        }
        sheet = new VerticalStackLayout { Spacing = fit ? 6 : 10, Padding = new Thickness(2, 4, 2, 16) };
        if (!Partner)
        {
            Body.Add(sheet);
            return;
        }
        var card = new Border
        {
            Content = sheet, BackgroundColor = C("#111D32"), Stroke = C("#1E293B"), StrokeThickness = 1,
            Padding = new Thickness(14, 16), StrokeShape = new RoundRectangle { CornerRadius = 16 }
        };
        Body.Add(card);
    }

    Label ScenicTitle(string text)
    {
        var label = new Label { Text = text, FontSize = Partner ? 22 : 28, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Start };
        if (Partner) label.TextColor = Colors.White;
        else label.SetAppThemeColor(Label.TextColorProperty, C("#1F2937"), C("#F8FAFC"));
        return label;
    }

    Label ScenicNote(string text)
    {
        var label = new Label { Text = text, FontSize = 13, HorizontalTextAlignment = TextAlignment.Start, Margin = new Thickness(0, -2, 0, 4) };
        if (Partner) label.TextColor = C("#94A3B8");
        else label.SetAppThemeColor(Label.TextColorProperty, C("#4B5563"), C("#CBD5E1"));
        return label;
    }

    Label ScenicCaption(string text)
    {
        var label = new Label { Text = text, FontSize = 13, Margin = new Thickness(2, 4, 0, 0) };
        if (Partner) label.TextColor = C("#CBD5E1");
        else label.SetAppThemeColor(Label.TextColorProperty, C("#374151"), C("#E2E8F0"));
        return label;
    }

    Entry ScenicInput(string placeholder, string value, Keyboard? keyboard, bool password, out View box)
    {
        var entry = ScenicEntry(placeholder, value, keyboard, password);
        box = ScenicFrame(entry);
        return entry;
    }

    Entry ScenicEntry(string placeholder, string value, Keyboard? keyboard, bool password)
    {
        var entry = new Entry
        {
            Text = value, Placeholder = placeholder, IsPassword = password, FontSize = 16, HeightRequest = Partner ? 40 : 48,
            BackgroundColor = Partner ? C("#080E1A") : Colors.White,
            TextColor = Partner ? Colors.White : C("#111827"),
            PlaceholderColor = Partner ? C("#64748B") : C("#9CA3AF"),
            Keyboard = keyboard ?? Keyboard.Default
        };
        if (!Partner)
        {
            entry.SetAppThemeColor(Entry.TextColorProperty, C("#111827"), Colors.White);
            entry.SetAppThemeColor(Entry.PlaceholderColorProperty, C("#9CA3AF"), C("#94A3B8"));
            entry.SetAppThemeColor(Entry.BackgroundColorProperty, Colors.White, C("#0F172A"));
        }
        if (keyboard == Keyboard.Telephone || keyboard == Keyboard.Numeric) entry.FlowDirection = FlowDirection.LeftToRight;
        fields.Add(entry);
        return entry;
    }

    Grid ScenicFrame(View content)
    {
        var frame = new Grid
        {
            BackgroundColor = Partner ? C("#080E1A") : Colors.White,
            Padding = new Thickness(12, 0),
            HeightRequest = Partner ? 42 : 48
        };
        if (!Partner) frame.SetAppThemeColor(Grid.BackgroundColorProperty, Colors.White, C("#0F172A"));
        frame.Add(content);
        frame.Add(new BoxView { HeightRequest = 1, Color = Partner ? C("#334155") : C("#E5E7EB"), VerticalOptions = LayoutOptions.End });
        return frame;
    }

    Entry ScenicSecret(string placeholder, out View box)
    {
        var entry = ScenicEntry(placeholder, "", Keyboard.Default, true);
        var eye = new Button
        {
            Text = L("Show", "دکھائیں"), TextColor = C("#C4922E"), BackgroundColor = Colors.Transparent,
            FontSize = 13, Padding = new Thickness(4, 0), FontAttributes = FontAttributes.Bold
        };
        eye.Clicked += (_, _) =>
        {
            entry.IsPassword = !entry.IsPassword;
            eye.Text = entry.IsPassword ? L("Show", "دکھائیں") : L("Hide", "چھپائیں");
        };
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        row.Add(entry);
        row.Add(eye, 1, 0);
        box = ScenicFrame(row);
        return entry;
    }

    Button ScenicGold(string text, Func<Task> act)
    {
        var button = new Button
        {
            Text = text, TextColor = C("#2A2416"), BackgroundColor = C("#E0B15A"), FontAttributes = FontAttributes.Bold,
            CornerRadius = 26, HeightRequest = 52, TextTransform = TextTransform.None, Margin = new Thickness(0, 6, 0, 0)
        };
        button.Clicked += (_, _) => _ = Run(act);
        return button;
    }

    Button ScenicDark(string text, Func<Task> act)
    {
        var button = new Button
        {
            Text = text, TextColor = Colors.White, BackgroundColor = C("#1F2937"), FontAttributes = FontAttributes.Bold,
            CornerRadius = 26, HeightRequest = 52, TextTransform = TextTransform.None, Margin = new Thickness(0, 6, 0, 0)
        };
        button.Clicked += (_, _) => _ = Run(act);
        return button;
    }

    Button ScenicLine(string text, Func<Task> act)
    {
        var button = new Button
        {
            Text = text, TextColor = Partner ? C("#FBBF24") : C("#1F2937"),
            BackgroundColor = Partner ? Colors.Transparent : Color.FromRgba(255, 255, 255, 0.28),
            BorderColor = Partner ? Colors.Transparent : C("#E0B15A"), BorderWidth = Partner ? 0 : 1.4, FontAttributes = FontAttributes.Bold,
            CornerRadius = 26, HeightRequest = Partner ? 36 : 50, TextTransform = TextTransform.None
        };
        if (!Partner) button.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty, C("#1F2937"), C("#F8FAFC"));
        button.Clicked += (_, _) => _ = Run(act);
        return button;
    }

    View ScenicSwap(string plain, string gold, Func<Task> act)
    {
        var row = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };
        var plainLabel = new Label { Text = plain, FontSize = 14, VerticalOptions = LayoutOptions.Center };
        if (Partner) plainLabel.TextColor = C("#94A3B8");
        else plainLabel.SetAppThemeColor(Label.TextColorProperty, C("#4B5563"), C("#CBD5E1"));
        row.Add(plainLabel);
        var link = new Button
        {
            Text = gold, TextColor = C("#C4922E"), BackgroundColor = Colors.Transparent, FontAttributes = FontAttributes.Bold,
            FontSize = 14, Padding = new Thickness(2, 0), TextTransform = TextTransform.None
        };
        link.Clicked += (_, _) => _ = Run(act);
        row.Add(link);
        return row;
    }

    async Task CustomerProfile()
    {
        screen = "menu";
        byte[]? photo = null;
        try
        {
            var raw = (await api.Call("customer/portrait")).Str("image");
            if (raw.Length > 0) photo = Convert.FromBase64String(raw);
        }
        catch (Exception) { }
        var root = ScenicRoot();
        Tabs.IsVisible = api.LoggedIn;
        var top = new Grid
        {
            Padding = new Thickness(18, 14, 18, 0),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        top.Add(ScenicBrand());
        top.Add(ScenicLanguageChip(), 1, 0);
        var stack = new VerticalStackLayout { Padding = new Thickness(16, 8, 16, 12), Spacing = 10 };
        var face = new Image
        {
            Source = photo == null ? "tab_account" : ImageSource.FromStream(() => new MemoryStream(photo)),
            Aspect = Aspect.AspectFill, WidthRequest = 84, HeightRequest = 84
        };
        var ring = new Border
        {
            Content = face, WidthRequest = 96, HeightRequest = 96, Padding = 3, BackgroundColor = Color.FromRgba(255, 255, 255, 0.85),
            Stroke = C("#E0B15A"), StrokeThickness = 3, StrokeShape = new RoundRectangle { CornerRadius = 48 },
            HorizontalOptions = LayoutOptions.Center
        };
        Tap(ring, async () =>
        {
            var file = await FilePicker.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Images });
            if (file == null) return;
            await using var stream = await file.OpenReadAsync();
            using var image = new MemoryStream();
            await stream.CopyToAsync(image);
            if (image.Length is < 12 or > 5_000_000) throw new Exception(L("Choose a photo up to 5 MB.", "5 ایم بی تک کی تصویر منتخب کریں۔"));
            await api.Call("customer/portrait", file: image.ToArray());
            await CustomerProfile();
        });
        var displayName = profile?.Str("name") is { Length: > 0 } person ? person : L("Your profile", "آپ کا پروفائل");
        long rideCredit = 0;
        try { rideCredit = (long)(await api.Call("wallet")).Num("available"); } catch (Exception) { }
        var heroBody = new VerticalStackLayout { Padding = new Thickness(12, 18, 12, 16), Spacing = 6 };
        heroBody.Add(ring);
        heroBody.Add(new Label
        {
            Text = displayName, FontSize = 18, FontAttributes = FontAttributes.Bold,
            TextColor = C("#1F2937"), HorizontalTextAlignment = TextAlignment.Center
        });
        heroBody.Add(new Label { Text = L("Tap the photo to change it", "تصویر بدلنے کے لیے ٹیپ کریں"), FontSize = 12, TextColor = C("#6B7280"), HorizontalTextAlignment = TextAlignment.Center });
        heroBody.Add(new Label
        {
            Text = L("Credit left", "باقی کریڈٹ") + "   Rs. " + Rupees(rideCredit),
            FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = C("#15803D"),
            HorizontalTextAlignment = TextAlignment.Center
        });
        heroBody.Add(new Label { Text = L("For your rides", "سواری کے لیے"), FontSize = 12, TextColor = C("#6B7280"), HorizontalTextAlignment = TextAlignment.Center });
        var hero = new Border
        {
            Content = heroBody,
            BackgroundColor = Colors.White,
            Stroke = Color.FromRgba(255, 255, 255, 0.9),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 28 }
        };
        stack.Add(hero);
        void Row(string icon, string english, string urduText, Func<Task> act)
        {
            var grid = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 12, Padding = new Thickness(12, 10)
            };
            grid.Add(new Image { Source = icon, HeightRequest = 26, WidthRequest = 26, VerticalOptions = LayoutOptions.Center });
            grid.Add(new Label { Text = english, FontSize = 16, TextColor = C("#1F2937"), VerticalOptions = LayoutOptions.Center }, 1, 0);
            grid.Add(new Label { Text = urduText, FontSize = 15, TextColor = C("#6B7280"), VerticalOptions = LayoutOptions.Center }, 2, 0);
            var card = new Border
            {
                Content = grid, BackgroundColor = Colors.White,
                Stroke = Color.FromRgba(255, 255, 255, 0.92), StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 20 }
            };
            Tap(card, act);
            stack.Add(card);
        }
        Row("menu_home", L("Home", "ہوم"), "ہوم", () => Dashboard());
        Row("menu_bell", L("Missed Call", "کال"), "مسڈ کال", CallSupport);
        Row("menu_calendar", L("Bookings", "بکنگ"), "تفصیلات", BookingsHome);
        Row("menu_wallet", L("Credit left", "باقی کریڈٹ"), "Rs. " + Rupees(rideCredit), WalletHome);
        Row("menu_headset", L("Contact Us", "رابطہ"), "رابطہ", ContactUs);
        var lang = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10, Padding = new Thickness(16, 12)
        };
        lang.Add(new Label { Text = L("Language", "زبان"), FontSize = 16, TextColor = C("#1F2937"), VerticalOptions = LayoutOptions.Center });
        var knob = new Border
        {
            WidthRequest = 24, HeightRequest = 24, BackgroundColor = Colors.White, StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            HorizontalOptions = ur ? LayoutOptions.End : LayoutOptions.Start
        };
        var track = new Border
        {
            Content = knob, WidthRequest = 52, HeightRequest = 30, Padding = 3,
            BackgroundColor = ur ? C("#22C55E") : C("#D1D5DB"), StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 15 }, VerticalOptions = LayoutOptions.Center
        };
        var languageTap = new TapGestureRecognizer();
        languageTap.Tapped += (_, _) => SwitchLanguage(null, EventArgs.Empty);
        track.GestureRecognizers.Add(languageTap);
        lang.Add(track, 1, 0);
        lang.Add(new Label { Text = ur ? "اردو" : "English", FontSize = 15, TextColor = C("#1F2937"), VerticalOptions = LayoutOptions.Center }, 2, 0);
        stack.Add(new Border
        {
            Content = lang, BackgroundColor = Colors.White,
            Stroke = Color.FromRgba(255, 255, 255, 0.92), StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 20 }
        });
        var partnerWords = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8, Padding = new Thickness(16, 0)
        };
        partnerWords.Add(new Image { Source = "vehicle_car", HeightRequest = 28, WidthRequest = 52, VerticalOptions = LayoutOptions.Center });
        partnerWords.Add(new Label
        {
            Text = L("Become a partner", "پارٹنر بنیں"), TextColor = C("#E0B15A"), FontAttributes = FontAttributes.Bold,
            FontSize = 16, HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center
        }, 1, 0);
        var partner = new Border
        {
            Content = partnerWords, HeightRequest = 54, BackgroundColor = C("#1A2332"), Stroke = C("#E0B15A"), StrokeThickness = 1.4,
            StrokeShape = new RoundRectangle { CornerRadius = 27 }
        };
        Tap(partner, () =>
        {
            Glass(false);
            Start("partner-note", L("Become a rider", "رائیڈر بنیں"));
            Notice(L("Riders use the separate City Ride Rider app.", "رائیڈرز الگ سٹی رائیڈ رائیڈر ایپ استعمال کرتے ہیں۔"));
            Button(L("Download the rider app", "رائیڈر ایپ ڈاؤن لوڈ کریں"), async () =>
            {
                await Launcher.Default.OpenAsync("https://ride.sarpadi.com/downloads/QuettaRide-Rider.apk");
            });
            Button(L("Contact the office", "دفتر سے رابطہ کریں"), ContactUs);
            return Task.CompletedTask;
        });
        stack.Add(partner);
        stack.Add(ScenicSwap(L("Signed in on this phone.", "اس فون پر سائن ان ہے۔"), L("Sign out", "سائن آؤٹ"), async () =>
        {
            await api.Call("auth/logout", new { });
            EndSession();
        }));
        var page = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
        };
        page.Add(top);
        page.Add(new ScrollView { Content = stack }, 0, 1);
        page.Add(ScenicVehicles(), 0, 2);
        root.Add(page);
        Stage.Add(root);
    }

    void CustomerDrawer()
    {
        MenuItems.Clear();
        MenuItems.Spacing = 0;
        MenuItems.Padding = new Thickness(0, 28, 0, 0);
        if (MenuItems.Parent is ScrollView sheet)
        {
            double width = 320;
            try
            {
                var info = DeviceDisplay.MainDisplayInfo;
                width = Math.Clamp(info.Width / Math.Max(1, info.Density) * 0.8, 280, 440);
            }
            catch (Exception) { }
            sheet.WidthRequest = width;
            sheet.BackgroundColor = C("#22C55E");
        }
        var who = new VerticalStackLayout { Spacing = 0, HorizontalOptions = LayoutOptions.Center };
        who.Add(new Label { Text = "Profile", FontSize = 16, TextColor = C("#15803D"), HorizontalTextAlignment = TextAlignment.Center });
        who.Add(new Label { Text = "پروفائل", FontSize = 16, TextColor = C("#15803D"), HorizontalTextAlignment = TextAlignment.Center });
        var avatar = new Border
        {
            Content = who, BackgroundColor = Colors.White, StrokeThickness = 0, WidthRequest = 112, HeightRequest = 112,
            HorizontalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 56 }, Padding = 8
        };
        Tap(avatar, () => { Drawer.IsVisible = false; return Account(); });
        MenuItems.Add(avatar);
        MenuItems.Add(new Label { Text = profile?.Str("name") is { Length: > 0 } person ? person : L("Guest", "مہمان"), TextColor = Colors.White, FontSize = 20, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 10, 0, 16) });
        void Line(string english, string urduText, Func<Task> act, string? band = null)
        {
            var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, Padding = new Thickness(18, 16) };
            if (band != null) grid.BackgroundColor = C(band);
            grid.Add(new Label { Text = english, TextColor = Colors.White, FontSize = 18, VerticalOptions = LayoutOptions.Center });
            grid.Add(new Label { Text = urduText, TextColor = Colors.White, FontSize = 18, HorizontalTextAlignment = TextAlignment.End, VerticalOptions = LayoutOptions.Center }, 1, 0);
            Tap(grid, () => { Drawer.IsVisible = false; return act(); });
            MenuItems.Add(grid);
            MenuItems.Add(new BoxView { HeightRequest = 1, Color = Color.FromRgba(255, 255, 255, 0.25), Margin = new Thickness(12, 0) });
        }
        Line(L("Enable Notifications", "اطلاعات"), "نوٹیفکیشنز", OpenNotificationSettings, "#159A45");
        Line("Home", "ہوم", () => Dashboard());
        Line(L("Missed Call", "کال"), "مسڈ کال", CallSupport);
        Line("Bookings", "تفصیلات", BookingsHome);
        Line("Wallet", "بٹوا", WalletHome);
        Line(L("Contact Us", "رابطہ"), "رابطہ", ContactUs);
        var lang = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, Padding = new Thickness(18, 22) };
        lang.Add(new Label { Text = "English", TextColor = Colors.White, FontSize = 16, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center });
        var knob = new Border
        {
            WidthRequest = 28, HeightRequest = 28, BackgroundColor = C("#22C55E"), StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 14 }, HorizontalOptions = ur ? LayoutOptions.End : LayoutOptions.Start
        };
        var track = new Border
        {
            Content = knob, WidthRequest = 64, HeightRequest = 34, BackgroundColor = Colors.White, StrokeThickness = 0, Padding = 3,
            StrokeShape = new RoundRectangle { CornerRadius = 17 }, HorizontalOptions = LayoutOptions.Center
        };
        var languageTap = new TapGestureRecognizer();
        languageTap.Tapped += (_, _) => { Drawer.IsVisible = false; SwitchLanguage(null, EventArgs.Empty); };
        track.GestureRecognizers.Add(languageTap);
        lang.Add(track, 1, 0);
        lang.Add(new Label { Text = "اردو", TextColor = Colors.White, FontSize = 16, VerticalOptions = LayoutOptions.Center }, 2, 0);
        MenuItems.Add(lang);
        var partner = new Grid { BackgroundColor = Colors.White, Padding = new Thickness(18, 16) };
        partner.Add(new Label { Text = L("Become a partner", "پارٹنر بنیں"), TextColor = C("#6B7280"), FontSize = 16 });
        Tap(partner, () =>
        {
            Drawer.IsVisible = false;
            Start("partner-note", L("Become a rider", "رائیڈر بنیں"));
            Notice(L("Riders use the separate City Ride Rider app. Ask the office for the rider download.", "رائیڈرز الگ سٹی رائیڈ رائیڈر ایپ استعمال کرتے ہیں۔ دفتر سے رائیڈر ایپ حاصل کریں۔"));
            Button(L("Contact the office", "دفتر سے رابطہ کریں"), ContactUs);
            Back();
            return Task.CompletedTask;
        });
        MenuItems.Add(partner);
        Drawer.IsVisible = true;
    }

    Task OpenNotificationSettings()
    {
#if ANDROID
        var intent = new Android.Content.Intent(Android.Provider.Settings.ActionAppNotificationSettings);
        intent.PutExtra(Android.Provider.Settings.ExtraAppPackage, Android.App.Application.Context.PackageName);
        Platform.CurrentActivity?.StartActivity(intent);
#endif
        return Task.CompletedTask;
    }

    async Task BookingsHome()
    {
        if (Partner) { await History(); return; }
        Start("bookings", L("Bookings", "بکنگ"));
        Glass(true);
        Stage.BackgroundColor = Colors.White;
        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        var head = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, Padding = new Thickness(8, 6) };
        var back = new Button { Text = "←", TextColor = C("#22C55E"), BackgroundColor = Colors.Transparent, FontSize = 26, WidthRequest = 48 };
        back.Clicked += (_, _) => _ = Run(() => Dashboard());
        head.Add(back);
        head.Add(new Label { Text = L("Bookings", "بکنگ"), FontSize = 18, HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center, TextColor = C("#374151") }, 1, 0);
        root.Add(head);
        var tabs = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, HeightRequest = 48 };
        void Tab(string id, string label, int column)
        {
            bool on = bookingsTab == id;
            var button = new Button
            {
                Text = label, FontSize = 15, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None, CornerRadius = 0,
                BackgroundColor = on ? C("#22C55E") : C("#E5E7EB"), TextColor = on ? Colors.White : C("#6B7280")
            };
            button.Clicked += (_, _) => { bookingsTab = id; _ = Run(BookingsHome); };
            tabs.Add(button, column, 0);
        }
        Tab("scheduled", L("Scheduled", "شیڈول"), 0);
        Tab("progress", L("In progress", "جاری"), 1);
        Tab("done", L("Completed", "مکمل"), 2);
        root.Add(tabs, 0, 1);
        var list = new VerticalStackLayout { Spacing = 0, Padding = new Thickness(0, 8, 0, 24) };
        if (bookingsTab == "scheduled")
            list.Add(new Label { Text = L("No scheduled rides.", "کوئی شیڈول سواری نہیں۔"), TextColor = C("#9CA3AF"), Margin = new Thickness(18, 24, 18, 0) });
        else
        {
            var rows = (await api.Call("customer/bookings?tab=" + bookingsTab + "&page=0")).AsArray();
            var share = new Grid { Padding = new Thickness(18, 8), ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            share.Add(new Label { Text = L("Request for statement", "بیان کی درخواست"), TextColor = C("#9CA3AF"), VerticalOptions = LayoutOptions.Center });
            var icon = new Button { Text = "↗", TextColor = C("#22C55E"), BackgroundColor = Colors.Transparent, FontSize = 20 };
            icon.Clicked += async (_, _) =>
            {
                var text = string.Join("\n", rows.OfType<JsonNode>().Select(ride => TripWhen(ride.Str("created")) + "  " + ride.Str("state") + "  Rs. " + Rupees((long)ride.Num("fare")) + "  " + ride.Str("pickup") + " → " + ride.Str("destination")));
                if (text.Length == 0) text = L("No bookings in this list.", "اس فہرست میں کوئی بکنگ نہیں۔");
                await Share.Default.RequestAsync(new ShareTextRequest { Title = L("City Ride statement", "سٹی رائیڈ کا بیان"), Text = text });
            };
            share.Add(icon, 1, 0);
            list.Add(share);
            if (rows.Count == 0)
                list.Add(new Label { Text = bookingsTab == "done" ? L("No completed rides yet.", "ابھی کوئی مکمل سواری نہیں۔") : L("No ride in progress.", "کوئی جاری سواری نہیں۔"), TextColor = C("#9CA3AF"), Margin = new Thickness(18, 18, 18, 0) });
            foreach (var ride in rows.OfType<JsonNode>())
            {
                var code = ride.Str("id").Replace("-", "").ToUpperInvariant();
                if (code.Length > 18) code = code[..18];
                bool bad = ride.Str("state") is "Cancelled" or "NoRiderFound";
                var row = new Grid { Padding = new Thickness(18, 14), ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
                var left = new VerticalStackLayout { Spacing = 2 };
                left.Add(new Label { Text = TripWhen(ride.Str("created")), FontSize = 13, TextColor = C("#6B7280") });
                left.Add(new Label { Text = code, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = C("#16A34A") });
                var right = new VerticalStackLayout { Spacing = 2, HorizontalOptions = LayoutOptions.End };
                right.Add(new Label { Text = "Rs. " + Rupees((long)ride.Num("fare")), FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = C("#374151"), HorizontalTextAlignment = TextAlignment.End });
                right.Add(new Label { Text = BookingState(ride.Str("state")), FontSize = 14, TextColor = bad ? C("#EF4444") : C("#6B7280"), HorizontalTextAlignment = TextAlignment.End });
                row.Add(left);
                row.Add(right, 1, 0);
                row.Add(new Label { Text = "›", FontSize = 22, TextColor = C("#D1D5DB"), VerticalOptions = LayoutOptions.Center }, 2, 0);
                string id = ride.Str("id");
                Tap(row, () => Details(id));
                list.Add(row);
                list.Add(new BoxView { HeightRequest = 1, Color = C("#F3F4F6"), Margin = new Thickness(18, 0) });
            }
        }
        root.Add(new ScrollView { Content = list }, 0, 2);
        Stage.Add(root);
    }

    static string TripWhen(string raw)
    {
        if (!DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value)) return raw;
        return value.ToLocalTime().ToString("MMM dd, hh:mm tt", CultureInfo.InvariantCulture);
    }

    string BookingState(string state) => state switch
    {
        "Cancelled" => L("Cancelled", "منسوخ"),
        "NoRiderFound" => L("No partner", "پارٹنر نہیں"),
        "Completed" => L("Completed", "مکمل"),
        "Searching" => L("Finding partner", "تلاش جاری"),
        "Assigned" or "Arrived" => L("Partner on the way", "پارٹنر راستے میں"),
        "InProgress" => L("In progress", "جاری"),
        _ => state
    };

    void ShowQuote()
    {
        if (estimate is null) throw new InvalidOperationException(L("Get a fare estimate first.", "پہلے کرایہ معلوم کریں۔"));
        Start("quote", L("Your fare", "آپ کا کرایہ"));
        Glass(true);
        var from = Point(estimate.Str("pickup"), estimate.Num("pickLat"), estimate.Num("pickLng"));
        var to = Point(estimate.Str("destination"), estimate.Num("dropLat"), estimate.Num("dropLng"));
        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        root.Add(MapFill(from, to, road: estimate.Str("roadPath"), vehicle: estimate.Str("vehicleType"), mapChrome: false, bend: false));
        if (estimate.Num("seconds") > 0)
        {
            int mins = Math.Max(1, (int)Math.Ceiling(estimate.Num("seconds") / 60.0));
            var eta = new Border
            {
                Content = new Label { Text = mins + L(" min", " منٹ"), FontAttributes = FontAttributes.Bold, TextColor = C("#16A34A"), FontSize = 13 },
                BackgroundColor = Colors.White, Stroke = C("#86EFAC"), StrokeThickness = 1.2, Padding = new Thickness(10, 4),
                HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 16 }
            };
            root.Add(eta);
        }
        var top = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, Margin = new Thickness(12, 10, 12, 0), ColumnSpacing = 8, VerticalOptions = LayoutOptions.Start };
        top.Add(Circle("☰", () => OpenMenu(null, EventArgs.Empty), size: 44));
        top.Add(RouteCapsule(estimate.Str("pickup"), estimate.Str("destination"), () => EditStops()), 1, 0);
        top.Add(Circle("+", () => EditStops(), size: 44), 2, 0);
        root.Add(top);
        if (service == "Parcel") ParcelCapBanner(root);
        if (!seenStopHint)
        {
            seenStopHint = true;
            var hint = new Border
            {
                Content = new Label { Text = L("You can add more stops here", "یہاں مزید اسٹاپ شامل کر سکتے ہیں"), TextColor = C("#5B21B6"), FontSize = 13 },
                BackgroundColor = C("#DDD6FE"), Padding = new Thickness(10, 6), HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start,
                Margin = new Thickness(0, 64, 64, 0), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }
            };
            root.Add(hint);
        }
        var sheet = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(14, 10, 14, 16), BackgroundColor = Colors.White };
        sheet.Add(ModeRow());
        var classes = service == "Parcel"
            ? new List<string> { "Bike", "Rickshaw" }
            : VehicleChoices().Where(type => type != "Parcel").ToList();
        var prices = new Dictionary<string, Label>();
        sheet.Add(VehicleRow(classes, prices));
        if (service == "Parcel") ParcelFields(sheet);
        var auto = new Label { FontSize = 14, TextColor = C("#374151"), VerticalOptions = LayoutOptions.Center };
        var split = new Label { FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = C("#166534"), HorizontalTextAlignment = TextAlignment.Center };
        Label deducted = null!, remain = null!;
        var creditSwitch = new Switch { IsToggled = spendCredits, OnColor = C("#16A34A"), HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center };
        Button go = null!;
        void PaintFare(long fare)
        {
            auto.Text = L("Auto accept offers at Rs. ", "اس کرایے پر خود قبول کریں Rs. ") + Rupees(fare);
            if (prices.TryGetValue(vehicle, out var price)) price.Text = Rupees(fare);
            bool cash = chosenPayment == "Cash" && billingCompanyId == null;
            bool canCredit = cash && walletPaisa > 0;
            long credit = canCredit && spendCredits ? Math.Min(walletPaisa, fare) : 0;
            long due = fare - credit;
            if (go != null)
                go.Text = service == "Parcel"
                    ? L("Book parcel", "پارسل بک کریں") + " · Rs. " + Rupees(fare)
                    : "Go · Rs. " + Rupees(fare);
            string payWord = cash ? L("cash", "نقد") : L("online", "آن لائن");
            split.Text = !canCredit || !spendCredits
                ? L("Pay ", "ادا کریں ") + payWord + " Rs. " + Rupees(fare)
                : due <= 0
                    ? L("Credits cover this fare. Payable Rs. 0.", "کریڈٹ پورا کرایہ ہے۔ واجب Rs. 0۔")
                    : L("Credits Rs. ", "کریڈٹ Rs. ") + Rupees(credit) + " · " + (cash ? L("Pay cash Rs. ", "نقد Rs. ") : L("Pay online Rs. ", "آن لائن Rs. ")) + Rupees(due);
            if (deducted != null) deducted.Text = "-Rs. " + Rupees(credit);
            if (remain != null) remain.Text = "Rs. " + Rupees(canCredit && spendCredits ? due : fare);
        }
        creditSwitch.Toggled += (_, _) =>
        {
            spendCredits = creditSwitch.IsToggled;
            PaintFare(offeredFarePaisa ?? (long)estimate.Num("fare"));
        };
        go = BookAction(Rupees(offeredFarePaisa ?? (long)estimate.Num("fare")));
        sheet.Add(FareBand(estimate, PaintFare, go: go));
        sheet.Add(split);
        var accept = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        accept.Add(auto);
        accept.Add(AcceptToggle(), 1, 0);
        sheet.Add(accept);
        var creditCard = new VerticalStackLayout { Spacing = 6 };
        var creditHead = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        creditHead.Add(new Label { Text = L("Use Credit / Bonus", "کریڈٹ / بونس استعمال کریں"), FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = C("#14532D"), VerticalOptions = LayoutOptions.Center });
        creditHead.Add(creditSwitch, 1, 0);
        creditCard.Add(creditHead);
        var creditBody = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var creditFacts = new VerticalStackLayout { Spacing = 4 };
        var deductedRow = new HorizontalStackLayout { Spacing = 4 };
        deductedRow.Add(new Label { Text = L("Available: Rs. ", "دستیاب: Rs. ") + Rupees(walletPaisa) + " · " + L("Deducted: ", "کٹوتی: "), FontSize = 12, TextColor = C("#166534"), VerticalOptions = LayoutOptions.Center });
        deducted = new Label { Text = "-Rs. 0", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = C("#166534"), VerticalOptions = LayoutOptions.Center };
        deductedRow.Add(deducted);
        creditFacts.Add(deductedRow);
        var duePill = new Border
        {
            Content = new Label { Text = L("Pending debit / dues: +Rs. ", "واجب باقی: +Rs. ") + Rupees(pendingDues), FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = C(pendingDues > 0 ? "#B91C1C" : "#B45309") },
            BackgroundColor = C(pendingDues > 0 ? "#FEE2E2" : "#FEF3C7"), StrokeThickness = 0, Padding = new Thickness(8, 3),
            HorizontalOptions = LayoutOptions.Start, StrokeShape = new RoundRectangle { CornerRadius = 6 }
        };
        creditFacts.Add(duePill);
        var remainCol = new VerticalStackLayout { Spacing = 0 };
        remainCol.Add(new Label { Text = L("Remaining to Pay", "باقی ادائیگی"), FontSize = 10, TextColor = C("#64748B"), HorizontalTextAlignment = TextAlignment.End });
        remain = new Label { Text = "Rs. 0", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = C("#0F172A"), HorizontalTextAlignment = TextAlignment.End };
        remainCol.Add(remain);
        creditBody.Add(creditFacts);
        creditBody.Add(remainCol, 1, 0);
        creditCard.Add(creditBody);
        var creditHost = new Border
        {
            Content = creditCard, BackgroundColor = C("#F0FDF4"), Stroke = C("#BBF7D0"), StrokeThickness = 1, Padding = new Thickness(12, 10),
            IsVisible = chosenPayment == "Cash" && billingCompanyId == null,
            StrokeShape = new RoundRectangle { CornerRadius = 12 }
        };
        PaintFare(offeredFarePaisa ?? (long)estimate.Num("fare"));
        var more = new Button
        {
            Text = (quoteMore ? "▴  " : "⚙  ") + (quoteMore ? L("Hide options", "اختیارات چھپائیں") : L("More options", "مزید اختیارات")),
            BackgroundColor = C("#EEF2FF"), TextColor = C("#1E3A8A"), BorderColor = C("#A5B4FC"), BorderWidth = 1.6,
            CornerRadius = 23, HeightRequest = 46, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None, FontSize = 15
        };
        more.Clicked += (_, _) => { quoteMore = !quoteMore; ShowQuote(); };
        sheet.Add(more);
        if (quoteMore)
        {
            sheet.Add(PayPills());
            sheet.Add(creditHost);
            ExtraQuoteOptions(sheet);
        }
        root.Add(new ScrollView { MaximumHeightRequest = 460, Content = sheet }, 0, 1);
        Stage.Add(root);
    }

    View PayPills()
    {
        var wrap = new VerticalStackLayout { Spacing = 6 };
        wrap.Add(new Label { Text = L("Payment Method", "ادائیگی کا طریقہ"), FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = C("#475569") });
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(1.3, GridUnitType.Star)) }, ColumnSpacing = 8 };
        bool cash = chosenPayment == "Cash";
        row.Add(PayPill(L("Cash", "نقد"), cash, () => ChoosePay("Cash")));
        row.Add(PayPill(L("Online / Mobile Wallet", "آن لائن / موبائل والیٹ"), !cash, () => ChoosePay(OnlinePay())), 1, 0);
        wrap.Add(row);
        return wrap;
    }

    Button PayPill(string text, bool on, Action pick)
    {
        var button = new Button
        {
            Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None,
            CornerRadius = 10, HeightRequest = 40, BackgroundColor = on ? C("#16A34A") : C("#F8FAFC"),
            TextColor = on ? Colors.White : C("#334155"), BorderColor = on ? C("#16A34A") : C("#CBD5E1"), BorderWidth = 1
        };
        button.Clicked += (_, _) => pick();
        return button;
    }

    void ChoosePay(string method) => _ = Run(async () =>
    {
        if (chosenPayment == method) return;
        chosenPayment = method;
        if (method == "Cash") await RefreshWallet();
        ShowQuote();
    });

    string OnlinePay()
    {
        var listed = ManualRideMethods()?.FirstOrDefault(method => method != "Cash");
        if (!string.IsNullOrEmpty(listed)) return listed;
        foreach (var method in new[] { "JazzCash", "Easypaisa", "Bank" })
            if (PaymentInstructions(method).Length > 0) return method;
        return "Wallet";
    }

    View RouteCapsule(string from, string to, Action edit)
    {
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
        var dots = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
        dots.Add(new Ellipse { WidthRequest = 8, HeightRequest = 8, Fill = new SolidColorBrush(C("#22C55E")), HorizontalOptions = LayoutOptions.Center });
        dots.Add(new BoxView { WidthRequest = 2, HeightRequest = 8, Color = C("#D1D5DB"), HorizontalOptions = LayoutOptions.Center });
        dots.Add(new Ellipse { WidthRequest = 8, HeightRequest = 8, Stroke = C("#7C3AED"), StrokeThickness = 2, Fill = Colors.Transparent, HorizontalOptions = LayoutOptions.Center });
        var words = new VerticalStackLayout { Spacing = 1 };
        words.Add(new Label { Text = Short(from), FontSize = 13, TextColor = C("#111827"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });
        words.Add(new Label { Text = Short(to), FontSize = 13, TextColor = C("#6B7280"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });
        var pencil = new Button { Text = "✎", BackgroundColor = Colors.Transparent, TextColor = C("#6B7280"), WidthRequest = 36, HeightRequest = 36, Padding = 0, FontSize = 16 };
        pencil.Clicked += (_, _) => edit();
        grid.Add(dots);
        grid.Add(words, 1, 0);
        grid.Add(pencil, 2, 0);
        return new Border
        {
            Content = grid, BackgroundColor = Colors.White, Stroke = C("#86EFAC"), StrokeThickness = 1.4,
            Padding = new Thickness(10, 6), HorizontalOptions = LayoutOptions.Fill,
            StrokeShape = new RoundRectangle { CornerRadius = 24 }
        };
    }

    View ModeRow()
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        View Mode(string kind, string label, string icon)
        {
            bool on = service == kind;
            var inner = new HorizontalStackLayout { Spacing = 6, Padding = new Thickness(8, 0), HorizontalOptions = LayoutOptions.Center };
            inner.Add(new Image { Source = icon, HeightRequest = 22, WidthRequest = 28, VerticalOptions = LayoutOptions.Center });
            inner.Add(new Label { Text = label, FontAttributes = FontAttributes.Bold, FontSize = 15, TextColor = on ? C("#16A34A") : C("#6B7280"), VerticalOptions = LayoutOptions.Center });
            var stack = new VerticalStackLayout { Spacing = 1, Padding = new Thickness(4, 4, 4, 0) };
            stack.Add(inner);
            stack.Add(new BoxView { HeightRequest = 3, WidthRequest = 42, CornerRadius = 2, Color = on ? C("#22C55E") : Colors.Transparent, HorizontalOptions = LayoutOptions.Center });
            Tap(stack, () => SwitchService(kind));
            return stack;
        }
        row.Add(Mode("Ride", L("Ride", "سواری"), "vehicle_bike"));
        row.Add(Mode("Parcel", L("Parcel", "پارسل"), "service_parcel"), 1, 0);
        var pay = new Button
        {
            Text = "💵  " + PaymentLabel(chosenPayment) + "  ▾", TextTransform = TextTransform.None, CornerRadius = 18, HeightRequest = 40,
            BackgroundColor = C("#ECFDF5"), TextColor = C("#15803D"), BorderColor = C("#86EFAC"), BorderWidth = 1.6,
            Padding = new Thickness(12, 0), FontAttributes = FontAttributes.Bold
        };
        pay.Clicked += (_, _) => PaySheet();
        row.Add(pay, 3, 0);
        return row;
    }

    View VehicleRow(List<string> classes, Dictionary<string, Label> prices)
    {
        var row = new HorizontalStackLayout { Spacing = 8 };
        foreach (var type in classes)
        {
            bool selected = type == vehicle;
            long fare = classEstimates.TryGetValue(type, out var priced) ? (long)priced.Num("fare") : -1;
            if (selected && offeredFarePaisa is long custom) fare = custom;
            var stack = new VerticalStackLayout { Spacing = 4, Padding = new Thickness(4, 8), WidthRequest = 86 };
            stack.Add(new Image { Source = type == "Parcel" ? "service_parcel" : VehicleArt(type), HeightRequest = 36, Aspect = Aspect.AspectFit });
            stack.Add(new Label
            {
                Text = service == "Parcel" && type == "Bike" ? L("Small", "چھوٹا") : service == "Parcel" && type == "Rickshaw" ? L("Large", "بڑا") : VehicleName(type),
                FontSize = 12, TextColor = C("#374151"), HorizontalTextAlignment = TextAlignment.Center
            });
            var price = new Label { Text = fare < 0 ? "—" : "Rs. " + Rupees(fare), FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = selected ? C("#15803D") : C("#64748B"), HorizontalTextAlignment = TextAlignment.Center };
            prices[type] = price;
            stack.Add(price);
            stack.Add(new BoxView { HeightRequest = 3, WidthRequest = 28, CornerRadius = 2, Color = selected ? C("#22C55E") : Colors.Transparent, HorizontalOptions = LayoutOptions.Center });
            var tile = new Border
            {
                Content = stack, BackgroundColor = selected ? C("#E8FBF1") : Colors.White, StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 16 }
            };
            string picked = type;
            Tap(tile, async () =>
            {
                if (selected) return;
                string previousService = service, previousVehicle = vehicle;
                if (service == "Parcel") vehicle = picked is "Bike" or "Rickshaw" ? picked : "Bike";
                else
                {
                    service = picked == "Parcel" ? "Parcel" : "Ride";
                    vehicle = picked == "Parcel" ? "Bike" : picked;
                }
                if (pickup == null || destination == null)
                {
                    BookingPreview();
                    return;
                }
                if (classEstimates.TryGetValue(picked, out var cached))
                {
                    estimate = cached;
                    offeredFarePaisa = null;
                    ShowQuote();
                    return;
                }
                if (picked != "Parcel" && !CustomerVehicleTypes().Contains(picked))
                {
                    service = previousService;
                    vehicle = previousVehicle;
                    throw new InvalidOperationException(L(VehicleName(picked) + " fare is not published yet. Ask the office to set this vehicle rate.", VehicleName(picked) + " کا کرایہ ابھی شائع نہیں ہوا۔"));
                }
                await RequestOffer();
            });
            row.Add(tile);
        }
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row };
    }

    View FareBand(JsonNode quote, Action<long> paint, bool searching = false, Button? go = null)
    {
        long original = (long)quote.Num("fare");
        bool adjustable = quote.Num("offerStepPaisa") > 0 && quote["fareDetails"] != null;
        long step = adjustable ? (long)quote.Num("offerStepPaisa") : 500;
        long minimum = adjustable ? Math.Max(1, (long)quote["fareDetails"].Num("minimumOfferPaisa")) : original;
        long maximum = adjustable ? (long)quote.Num("maximumOfferPaisa") : original;
        if (adjustable) minimum = Math.Max(minimum, Math.Min(original, 50 * 100));
        long Current() => offeredFarePaisa ?? original;
        int rupees = Math.Max(1, (int)Math.Round(step / 100.0));
        var amount = new Label
        {
            FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Colors.White,
            HorizontalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.NoWrap
        };
        var word = new Label
        {
            Text = L("Your Offered Fare", "آپ کا پیش کردہ کرایہ"), FontSize = 11, TextColor = C("#E0F7EC"),
            HorizontalTextAlignment = TextAlignment.Center
        };
        var center = new VerticalStackLayout { Spacing = 1, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        center.Add(amount);
        center.Add(word);
        var higher = StepButton("+" + rupees);
        var lower = StepButton("−" + rupees);
        var inner = new Grid
        {
            HeightRequest = 72, MinimumHeightRequest = 72,
            ColumnDefinitions = { new ColumnDefinition(64), new ColumnDefinition(GridLength.Star), new ColumnDefinition(64) },
            Padding = new Thickness(8, 0)
        };
        inner.Add(lower);
        inner.Add(center, 1, 0);
        inner.Add(higher, 2, 0);
        var pill = new Grid { HeightRequest = 72, MinimumHeightRequest = 72 };
        pill.Add(new BoxView { Color = C("#00A86B"), CornerRadius = 32, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill });
        pill.Add(inner);
        var hint = new Label
        {
            FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = C("#006644"),
            HorizontalTextAlignment = TextAlignment.Center, HorizontalOptions = LayoutOptions.Center,
            Text = searching
                ? L("Tap +5 for faster pickup or -5 to lower offer", "+5 جلدی پک اپ، −5 کم پیشکش")
                : L("+5 faster pickup  •  -5 longer wait", "+5 جلدی پک اپ  •  −5 زیادہ انتظار")
        };
        var rows = new VerticalStackLayout { Spacing = 8, Padding = go == null ? new Thickness(14) : new Thickness(2, 0) };
        rows.Add(pill);
        rows.Add(hint);
        if (go != null)
        {
            go.Margin = 0;
            go.HorizontalOptions = LayoutOptions.Fill;
            go.HeightRequest = 50;
            go.MinimumHeightRequest = 50;
            go.MaximumHeightRequest = 50;
            rows.Add(go);
        }
        var host = new Grid();
        host.Add(new BoxView { Color = go == null ? C("#E8F8F0") : Colors.Transparent, CornerRadius = 20, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill });
        host.Add(rows);
        higher.Clicked += (_, _) => Change(step);
        lower.Clicked += (_, _) => Change(-step);
        var typeFare = new TapGestureRecognizer();
        typeFare.Tapped += (_, _) => TypeFare();
        center.GestureRecognizers.Add(typeFare);
        Refresh();
        return host;

        Button StepButton(string glyph) => new()
        {
            Text = glyph, TextColor = Colors.White, BackgroundColor = C("#007A4D"), FontSize = 16, FontAttributes = FontAttributes.Bold,
            WidthRequest = 56, HeightRequest = 56, MinimumWidthRequest = 56, MinimumHeightRequest = 56,
            MaximumWidthRequest = 56, MaximumHeightRequest = 56, CornerRadius = 28, Padding = 0,
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center
        };
        bool Allowed(long fare) => adjustable && step > 0 && fare >= minimum && fare <= maximum && (fare - original) % step == 0;
        void Apply(long next)
        {
            if (!Allowed(next)) return;
            offeredFarePaisa = next == original ? null : next;
            Refresh();
            paint(next);
        }
        void Change(long delta) => Apply(Current() + delta);
        void TypeFare()
        {
            if (!adjustable)
            {
                Choice(L("Use + or - to change this fare.", "+ یا - سے یہ کرایہ بدلیں۔"), L("OK", "ٹھیک ہے"), L("Close", "بند"), () => { });
                return;
            }
            var dim = new Grid { BackgroundColor = Color.FromRgba(12, 24, 48, 0.55) };
            var entry = new Entry
            {
                Text = (Current() / 100m).ToString("0.##", CultureInfo.InvariantCulture), Keyboard = Keyboard.Numeric,
                TextColor = C("#0F172A"), FontSize = 22, HorizontalTextAlignment = TextAlignment.Center, BackgroundColor = C("#F8FAFC")
            };
            var no = new Button
            {
                Text = L("NO, TAKE ME BACK", "نہیں، واپس"), BackgroundColor = Colors.White, TextColor = C("#16A34A"),
                BorderColor = C("#86EFAC"), BorderWidth = 1.6, CornerRadius = 24, HeightRequest = 48,
                FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None
            };
            var ok = new Button
            {
                Text = L("YES, SET THIS FARE", "ہاں، یہ کرایہ رکھیں"), BackgroundColor = C("#3DDC97"), TextColor = Colors.White,
                CornerRadius = 24, HeightRequest = 52, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None
            };
            no.Clicked += (_, _) => Stage.Remove(dim);
            ok.Clicked += (_, _) =>
            {
                string typed = entry.Text ?? "";
                Stage.Remove(dim);
                if (string.IsNullOrWhiteSpace(typed)) return;
                if (!decimal.TryParse(typed.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var rupees) &&
                    !decimal.TryParse(typed.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out rupees))
                {
                    Choice(L("Type the fare in rupees.", "کرایہ روپوں میں لکھیں۔"), L("OK", "ٹھیک ہے"), L("Close", "بند"), () => { });
                    return;
                }
                long paisa = (long)Math.Round(rupees * 100m, MidpointRounding.AwayFromZero);
                if (step > 0)
                {
                    long units = (long)Math.Round((paisa - original) / (decimal)step, MidpointRounding.AwayFromZero);
                    paisa = original + units * step;
                }
                if (paisa < minimum) paisa = minimum;
                if (paisa > maximum) paisa = maximum;
                Apply(paisa);
            };
            var card = new Border
            {
                Content = new VerticalStackLayout
                {
                    Spacing = 12,
                    Children =
                    {
                        new Label { Text = L("Your offered fare", "آپ کا کرایہ"), FontSize = 18, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, TextColor = C("#111827") },
                        new Label { Text = L("Lowest is Rs. ", "کم سے کم Rs. ") + Rupees(minimum), FontSize = 13, TextColor = C("#64748B"), HorizontalTextAlignment = TextAlignment.Center },
                        entry, no, ok
                    }
                },
                BackgroundColor = Colors.White, StrokeThickness = 0, Padding = new Thickness(18), Margin = new Thickness(22, 0),
                HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, WidthRequest = 320,
                StrokeShape = new RoundRectangle { CornerRadius = 22 }
            };
            dim.Add(card);
            Stage.Add(dim);
        }
        void Refresh()
        {
            long fare = Current();
            amount.Text = (searching ? "PKR " : "Rs. ") + Rupees(fare);
            bool up = Allowed(fare + step), down = Allowed(fare - step);
            string mark = step > 0 ? StepRupees(step) : "5";
            higher.Text = "+" + mark;
            lower.Text = "-" + mark;
            higher.IsEnabled = up;
            lower.IsEnabled = down;
            higher.Opacity = up ? 1 : .45;
            lower.Opacity = down ? 1 : .45;
        }
        static string StepRupees(long paisa)
        {
            var rupees = Math.Abs(paisa) / 100m;
            return rupees == decimal.Truncate(rupees) ? rupees.ToString("0", CultureInfo.InvariantCulture) : rupees.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }

    View AcceptToggle()
    {
        var knob = new Border
        {
            WidthRequest = 34, HeightRequest = 26, BackgroundColor = C(autoAccept ? "#00A86B" : "#D1D5DB"), StrokeThickness = 0, Padding = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 13 }, HorizontalOptions = autoAccept ? LayoutOptions.End : LayoutOptions.Start,
            Content = new Label { Text = autoAccept ? "ON" : "OFF", FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }
        };
        var track = new Border
        {
            Content = knob, WidthRequest = 62, HeightRequest = 32, BackgroundColor = Colors.White, Padding = 3,
            Stroke = C(autoAccept ? "#00A86B" : "#D1D5DB"), StrokeThickness = 1.4, StrokeShape = new RoundRectangle { CornerRadius = 16 }
        };
        Tap(track, () =>
        {
            if (autoAccept && !FeatureOn("RiderChoice"))
            {
                Feedback(L("Rider choice is not open yet. The first partner at this fare is accepted.", "رائیڈر کا انتخاب ابھی نہیں کھلا۔ پہلا پارٹنر اسی کرایے پر قبول ہوگا۔"), true);
                return Task.CompletedTask;
            }
            autoAccept = !autoAccept;
            ShowQuote();
            return Task.CompletedTask;
        });
        return track;
    }

    void ExtraQuoteOptions(VerticalStackLayout sheet)
    {
        var promo = QuoteInput(L("Promo code (optional)", "پرومو کوڈ"), bookingPromo, sheet);
        promo.MaxLength = 32;
        promo.TextChanged += (_, e) => bookingPromo = e.NewTextValue ?? "";
        promo.Unfocused += (_, _) => { if (bookingPromo.Trim() != quotedPromo) _ = Run(RequestOffer); };
        var pickupNote = QuoteInput(L("Pickup note (optional) e.g. Wait at main gate", "پک اپ نوٹ، مثلاً گیٹ پر انتظار"), note, sheet);
        pickupNote.MaxLength = 120;
        pickupNote.TextChanged += (_, e) => note = e.NewTextValue ?? "";
        var who = new Button
        {
            Text = otherPassenger ? L("Book for myself", "اپنے لیے بک کریں") : L("Book for someone else", "کسی اور کے لیے"),
            BackgroundColor = C("#F1F5F9"), TextColor = C("#0F172A"), BorderColor = C("#CBD5E1"), BorderWidth = 1,
            CornerRadius = 10, HeightRequest = 44, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None
        };
        who.Clicked += (_, _) => { otherPassenger = !otherPassenger; ShowQuote(); };
        sheet.Add(who);
        if (otherPassenger)
        {
            var name = QuoteInput(L("Passenger name", "مسافر کا نام"), passengerName, sheet);
            name.MaxLength = 80;
            name.TextChanged += (_, e) => passengerName = e.NewTextValue ?? "";
            var phone = QuoteInput(L("Passenger mobile number", "مسافر کا موبائل"), passengerPhone, sheet);
            phone.Keyboard = Keyboard.Telephone;
            phone.MaxLength = 20;
            phone.TextChanged += (_, e) => passengerPhone = e.NewTextValue ?? "";
        }
        if (companies is JsonArray options && options.Count > 0 && chosenPayment == "Cash")
        {
            var items = options.OfType<JsonNode>().ToList();
            var picker = new Picker { Title = L("Who pays the fare?", "کرایہ کون دے گا؟") };
            picker.Items.Add(L("Personal payment", "ذاتی ادائیگی"));
            foreach (var item in items) picker.Items.Add(item.Str("name"));
            picker.SelectedIndex = items.FindIndex(item => item.Str("id") == billingCompanyId) + 1;
            picker.SelectedIndexChanged += (_, _) =>
            {
                int index = picker.SelectedIndex - 1;
                billingCompanyId = index >= 0 && index < items.Count ? items[index].Str("id") : null;
            };
            sheet.Add(picker);
        }
    }

    Entry QuoteInput(string placeholder, string value, Layout host)
    {
        var entry = new Entry
        {
            Text = value, Placeholder = placeholder, FontSize = 14, TextColor = C("#0F172A"), PlaceholderColor = C("#64748B"),
            BackgroundColor = C("#F8FAFC"), HeightRequest = 44
        };
        fields.Add(entry);
        host.Add(new Border
        {
            Content = entry, BackgroundColor = C("#F8FAFC"), Stroke = C("#CBD5E1"), StrokeThickness = 1.5,
            Padding = new Thickness(10, 0), StrokeShape = new RoundRectangle { CornerRadius = 10 }
        });
        return entry;
    }

    async Task ConfirmBooking()
    {
        bool chooseRider = service == "Ride" && !autoAccept && FeatureOn("RiderChoice");
        await api.Call(chooseRider ? "customer/ride-searches" : "customer/book", new
        {
            quoteId = estimate.Str("id"),
            operation = bookingKey,
            note = BookingNote(),
            offeredFarePaisa,
            passenger = otherPassenger && service == "Ride" ? new { name = passengerName.Trim(), phone = passengerPhone.Trim() } : null,
            paymentChoice = billingCompanyId == null ? chosenPayment : "Cash",
            parcel = service == "Parcel" ? ParcelBooking() : null,
            companyId = billingCompanyId,
            useCredits = chosenPayment == "Cash" && billingCompanyId == null ? spendCredits : (bool?)null
        });
        RideAudio.Play(RideCue.Confirm);
        ClearPassenger();
        ClearParcel();
        rideStops.Clear();
        note = "";
        Flash(service == "Parcel"
            ? L("Parcel booked. Finding a rider.", "پارسل بک ہو گیا۔ رائیڈر تلاش ہو رہا ہے۔")
            : L("Ride booked. Finding a rider.", "سواری بک ہو گئی۔ رائیڈر تلاش ہو رہا ہے۔"));
        await Dashboard();
    }

    void PaySheet()
    {
        var dim = new Grid { BackgroundColor = Color.FromRgba(15, 23, 42, 0.4) };
        var close = new TapGestureRecognizer();
        close.Tapped += (_, _) => Stage.Remove(dim);
        dim.GestureRecognizers.Add(close);
        var stack = new VerticalStackLayout { Spacing = 0, Padding = new Thickness(8, 8, 8, 18) };
        stack.Add(new BoxView { HeightRequest = 4, WidthRequest = 42, CornerRadius = 2, Color = C("#E5E7EB"), HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 6, 0, 12) });
        stack.Add(new Label { Text = L("Select payment method", "ادائیگی کا طریقہ"), FontSize = 16, TextColor = C("#6B7280"), HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 12) });
        void Row(string method)
        {
            bool on = chosenPayment == method;
            var grid = new Grid { Padding = new Thickness(12, 16), ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            grid.Add(new Label { Text = PaymentLabel(method), FontSize = 16, TextColor = C("#111827"), VerticalOptions = LayoutOptions.Center });
            grid.Add(new Ellipse { WidthRequest = 14, HeightRequest = 14, Fill = new SolidColorBrush(on ? C("#22C55E") : C("#E5E7EB")), VerticalOptions = LayoutOptions.Center }, 1, 0);
            Tap(grid, async () =>
            {
                chosenPayment = method;
                if (method == "Cash") await RefreshWallet();
                ShowQuote();
            });
            stack.Add(grid);
            stack.Add(new BoxView { HeightRequest = 1, Color = C("#F3F4F6"), Margin = new Thickness(12, 0) });
        }
        var methods = ManualRideMethods()?.ToList() ?? new List<string> { "Cash", "Wallet" };
        if (ManualRideMethods() == null)
            foreach (var method in new[] { "JazzCash", "Easypaisa", "Bank" })
                if (PaymentInstructions(method).Length > 0) methods.Add(method);
        foreach (var method in methods) Row(method);
        if (methods.All(method => method is "Cash" or "Wallet"))
        {
            stack.Add(new Label { Text = L("JazzCash / Easypaisa / Bank transfer is not set up yet.", "جاز کیش، ایزی پیسہ یا بینک ابھی سیٹ نہیں۔"), TextColor = C("#9CA3AF"), Margin = new Thickness(12, 12, 12, 0) });
        }
        var frame = new Border { Content = stack, BackgroundColor = Colors.White, StrokeThickness = 0, VerticalOptions = LayoutOptions.End, StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22, 22, 0, 0) } };
        var keep = new TapGestureRecognizer();
        keep.Tapped += (_, _) => { };
        frame.GestureRecognizers.Add(keep);
        dim.Add(frame);
        Stage.Add(dim);
    }

    void EditStops()
    {
        Start("stops", L("Your trip", "آپ کا سفر"));
        Glass(true);
        Stage.BackgroundColor = Colors.White;
        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }, Padding = new Thickness(16, 8, 16, 12) };
        var head = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var back = new Button { Text = "‹", TextColor = C("#374151"), BackgroundColor = Colors.Transparent, FontSize = 28, WidthRequest = 42 };
        back.Clicked += (_, _) => _ = Run(estimate == null ? () => Dashboard() : () => { ShowQuote(); return Task.CompletedTask; });
        head.Add(back);
        head.Add(new Label { Text = L("Your trip", "آپ کا سفر"), FontSize = 18, HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center });
        head.Add(new Label { Text = estimate == null ? "" : "Rs. " + Rupees(offeredFarePaisa ?? (long)estimate.Num("fare")), TextColor = C("#22C55E"), FontSize = 16, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }, 2, 0);
        root.Add(head);
        var list = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(0, 16, 0, 0) };
        void Stop(string name, string color, Func<Task> change, Action? remove = null)
        {
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
            row.Add(new Ellipse { WidthRequest = 12, HeightRequest = 12, Stroke = C(color), StrokeThickness = 3, Fill = Colors.Transparent, VerticalOptions = LayoutOptions.Center });
            row.Add(new Label { Text = Short(name, 42), FontSize = 15, TextColor = C("#374151"), VerticalOptions = LayoutOptions.Center }, 1, 0);
            if (remove != null)
            {
                var x = new Button { Text = "✕", BackgroundColor = Colors.Transparent, TextColor = C("#9CA3AF"), WidthRequest = 36 };
                x.Clicked += (_, _) => remove();
                row.Add(x, 2, 0);
            }
            else row.Add(new Label { Text = "≡", TextColor = C("#9CA3AF"), FontSize = 18, VerticalOptions = LayoutOptions.Center }, 2, 0);
            var box = new Border { Content = row, Stroke = C("#E5E7EB"), StrokeThickness = 1, BackgroundColor = Colors.White, Padding = new Thickness(10, 8), HeightRequest = 52, StrokeShape = new RoundRectangle { CornerRadius = 12 } };
            Tap(box, change);
            list.Add(box);
        }
        Stop(pickup?.Str("name") ?? L("Set pickup", "پک اپ"), "#22C55E", () => Choose(true, onPick: async place => { pickup = place; await RememberPickup(place); EditStops(); }, onBack: () => { EditStops(); return Task.CompletedTask; }));
        for (int i = 0; i < rideStops.Count; i++)
        {
            int index = i;
            Stop(rideStops[i].Str("name"), "#7C3AED", () => Choose(false, onPick: async place => { rideStops[index] = place.DeepClone(); EditStops(); }, onBack: () => { EditStops(); return Task.CompletedTask; }), () => { rideStops.RemoveAt(index); EditStops(); });
        }
        Stop(destination?.Str("name") ?? L("Enter Dropoff", "ڈراپ آف"), "#7C3AED", () => Choose(false, onPick: async place => { destination = place; await RememberDestination(place); EditStops(); }, onBack: () => { EditStops(); return Task.CompletedTask; }));
        var add = new Button { Text = L("+  Add Stop", "+  اسٹاپ شامل کریں"), TextColor = C("#111827"), BackgroundColor = Colors.White, BorderColor = C("#E5E7EB"), BorderWidth = 1, CornerRadius = 12, HeightRequest = 52, FontAttributes = FontAttributes.Bold };
        add.Clicked += (_, _) => _ = Run(() => Choose(false, onPick: async place => { rideStops.Add(place.DeepClone()); await RememberDestination(place); EditStops(); }, onBack: () => { EditStops(); return Task.CompletedTask; }));
        list.Add(add);
        root.Add(new ScrollView { Content = list }, 0, 1);
        var ok = new Button { Text = "✓", TextColor = Colors.White, BackgroundColor = C("#3DDC97"), FontSize = 30, HeightRequest = 58, CornerRadius = 28, Margin = new Thickness(8, 8, 8, 8) };
        SemanticProperties.SetDescription(ok, L("Confirm stops", "اسٹاپ کی تصدیق"));
        ok.Clicked += (_, _) => _ = Run(async () =>
        {
            if (pickup == null) { await Choose(true); return; }
            if (destination == null) { await Choose(false); return; }
            await RequestOffer();
        });
        root.Add(ok, 0, 2);
        Stage.Add(root);
    }

    Task Choose(bool origin, bool redraw = false, Func<JsonNode, Task>? onPick = null, Func<Task>? onBack = null,
        string prefill = "", JsonNode? mapPickup = null, JsonNode? mapDestination = null)
    {
        if (!redraw)
        {
            searchTerm = prefill;
            phonePoint = KnownDevicePoint();
            addressPicked = onPick;
            addressBack = onBack;
            searchPickup = mapPickup ?? pickup;
            searchDestination = mapDestination ?? destination;
            chosenPin = (origin ? searchPickup : searchDestination)?.DeepClone();
            bool hasSaved = savedPlaces["home"] != null || savedPlaces["work"] != null
                || savedPlaces["recent"] is JsonArray { Count: > 0 }
                || savedPlaces["pickups"] is JsonArray { Count: > 0 }
                || savedPlaces["pins"] is JsonArray { Count: > 0 };
            placeTab = searchTerm.Trim().Length > 0 ? "area" : hasSaved ? "recent" : "map";
        }
        if (placeTab == "search") placeTab = "area";
        choosingOrigin = origin;
        Start("search", origin ? L("Choose pickup", "روانگی منتخب کریں") : L("Choose destination", "منزل منتخب کریں"));
        Glass(true);
        Stage.BackgroundColor = Colors.White;
        async Task Pick(JsonNode value)
        {
            if (addressPicked != null) { await addressPicked(value); return; }
            if (origin) { pickup = value; await RememberPickup(value); }
            else { destination = value; await RememberDestination(value); }
            FrontBooking();
        }
        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        var bar = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, Padding = new Thickness(8, 8, 12, 4), ColumnSpacing = 8 };
        var back = new Button { Text = "‹", FontSize = 28, TextColor = C("#374151"), BackgroundColor = Colors.Transparent, WidthRequest = 44, Padding = 0 };
        back.Clicked += (_, _) => _ = Run(addressBack ?? (() => Dashboard()));
        var entry = new Entry
        {
            Text = searchTerm, Placeholder = origin ? L("Pickup", "پک اپ") : L("Drop off", "ڈراپ آف"), FontSize = 16,
            BackgroundColor = Colors.Transparent, ClearButtonVisibility = ClearButtonVisibility.Never, ReturnType = ReturnType.Search,
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Fill
        };
        entry.SetAppThemeColor(Entry.TextColorProperty, C("#111827"), C("#111827"));
        entry.SetAppThemeColor(Entry.PlaceholderColorProperty, C("#9CA3AF"), C("#9CA3AF"));
        var clear = new Button
        {
            Text = "✕", FontSize = 16, TextColor = C("#6B7280"), BackgroundColor = Colors.Transparent,
            WidthRequest = 40, HeightRequest = 40, Padding = 0, IsVisible = searchTerm.Length > 0
        };
        clear.Clicked += (_, _) => entry.Text = "";
        var pill = new Border
        {
            Content = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                Padding = new Thickness(14, 0, 4, 0),
                Children = { entry, clear }
            },
            Stroke = C("#86EFAC"), StrokeThickness = 1.4, BackgroundColor = Colors.White, Padding = 0, HeightRequest = 48,
            StrokeShape = new RoundRectangle { CornerRadius = 24 }
        };
        Grid.SetColumn(clear, 1);
        bar.Add(back);
        bar.Add(pill, 1, 0);
        root.Add(bar);
        var tabs = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, Padding = 4 };
        void Tab(string id, string label, int column)
        {
            bool on = placeTab == id && searchTerm.Trim().Length == 0;
            var button = new Button
            {
                Text = label, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None, CornerRadius = 18,
                BackgroundColor = on ? C("#3DDC97") : Colors.Transparent, TextColor = on ? Colors.White : C("#6B7280")
            };
            button.Clicked += (_, _) => { if (placeTab == id && searchTerm.Trim().Length == 0) return; searchTerm = ""; placeTab = id; _ = Run(() => Choose(origin, true)); };
            tabs.Add(button, column, 0);
        }
        Tab("recent", L("Recent", "حالیہ"), 0);
        Tab("map", L("Map", "نقشہ"), 1);
        Tab("area", L("Area", "علاقہ"), 2);
        var tabBar = new Border { Content = tabs, BackgroundColor = C("#F3F4F6"), StrokeThickness = 0, Margin = new Thickness(16, 6, 16, 4), StrokeShape = new RoundRectangle { CornerRadius = 22 } };
        root.Add(tabBar, 0, 1);
        var recent = new VerticalStackLayout { Spacing = 0, Padding = new Thickness(8, 6, 8, 20) };
        var results = new VerticalStackLayout { Spacing = 0, Padding = new Thickness(8, 6, 8, 20) };
        var mapHost = new Grid();
        var bubble = new Label { FontSize = 15, TextColor = C("#111827"), HorizontalTextAlignment = TextAlignment.Center };
        var bubbleTitle = new Label { Text = origin ? "PICKUP" : "DROPOFF", FontSize = 12, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, TextColor = C("#374151") };
        var bubbleCard = new Border
        {
            Content = new VerticalStackLayout { Spacing = 2, Children = { bubbleTitle, bubble } },
            BackgroundColor = Colors.White, Stroke = C(origin ? "#86EFAC" : "#C4B5FD"), StrokeThickness = 1.4, Padding = new Thickness(16, 10),
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(24, 0, 24, 40),
            StrokeShape = new RoundRectangle { CornerRadius = 28 }
        };
        var check = MintCheck(() => _ = Run(async () => { if (chosenPin != null) await Pick(chosenPin); }), 0);
        check.HeightRequest = 56;
        check.CornerRadius = 28;
        check.HorizontalOptions = LayoutOptions.Fill;
        check.Margin = new Thickness(16, 0, 16, 12);
        check.VerticalOptions = LayoutOptions.End;
        var locate = Circle("◎", () => _ = Run(UseGps), size: 48);
        locate.HorizontalOptions = LayoutOptions.End;
        locate.VerticalOptions = LayoutOptions.End;
        locate.Margin = new Thickness(0, 0, 18, 78);
        var mapLayer = new Grid { Margin = new Thickness(12, 8, 12, 8) };
        var mapFrame = new Border { Content = mapLayer, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 24 }, BackgroundColor = C("#F3F4F6") };
        void RenderPin()
        {
            bubbleCard.IsVisible = check.IsEnabled = chosenPin != null;
            check.Opacity = check.IsEnabled ? 1 : .45;
            if (chosenPin != null) bubble.Text = chosenPin.Str("name");
        }
        void ShowMap()
        {
            mapHost.Clear();
            mapHost.Add(BookingMap.Create(DevelopmentMap, api.Address, searchPickup, searchDestination, (lat, lng) =>
            {
                chosenPin = Point(L("Map pin", "نقشے کا مقام"), lat, lng);
                RenderPin();
                _ = Resolve(chosenPin);
            }, selectedPoint: chosenPin, devicePoint: phonePoint, fullScreen: true));
        }
        async Task Resolve(JsonNode point)
        {
            await Task.Delay(350);
            if (placeSearch == null || chosenPin != point) return;
            var name = await NearbyAddress(point.Num("lat"), point.Num("lng"));
            if (chosenPin == point && name != null) { point["name"] = name; RenderPin(); }
        }
        async Task UseGps()
        {
            try
            {
                var pos = await Fix();
                chosenPin = Point(RideClient.TestingBuild ? L("Quetta test location", "کوئٹہ کا ٹیسٹ مقام") : L("Current GPS location", "فون کا موجودہ مقام"), pos.Latitude, pos.Longitude);
                if (!RideClient.TestingBuild && pos.Accuracy is > 0) chosenPin["accuracy"] = pos.Accuracy.Value;
                phonePoint = RideClient.TestingBuild ? null : chosenPin.DeepClone();
                gpsNeeded = false;
                RenderPin();
                ShowMap();
                if (!RideClient.TestingBuild) _ = Resolve(chosenPin);
            }
            catch (PermissionException) { checkedDeviceFix = DateTimeOffset.MinValue; AppInfo.ShowSettingsUI(); }
            catch (FeatureNotEnabledException)
            {
                checkedDeviceFix = DateTimeOffset.MinValue;
#if ANDROID
                Platform.CurrentActivity?.StartActivity(new Android.Content.Intent(Android.Provider.Settings.ActionLocationSourceSettings));
#endif
            }
        }
        void Offer(string title, JsonNode? place, string mark)
        {
            if (place == null) return;
            recent.Add(PlaceLine(title.Length > 0 ? title + "\n" + place.Str("name") : place.Str("name"), "", () => Pick(place), mark));
        }
        recent.Add(new Label { Text = "", HeightRequest = 4 });
        if (savedPlaces[origin ? "pickups" : "recent"] is JsonArray history)
            foreach (var place in history.OfType<JsonObject>())
                recent.Add(PlaceLine(place.Str("name"), "", () => Pick(place), "☆", () => RememberPlace("pins", place, 8)));
        recent.Add(new Label { Text = L("Saved Locations", "محفوظ مقامات"), TextColor = C("#34D399"), FontAttributes = FontAttributes.Bold, Margin = new Thickness(12, 16, 12, 6) });
        Offer(L("Home", "گھر"), savedPlaces["home"] as JsonObject, "⌂");
        Offer(L("Work", "دفتر"), savedPlaces["work"] as JsonObject, "⌂");
        if (savedPlaces["pins"] is JsonArray pins)
            foreach (var place in pins.OfType<JsonObject>()) Offer(L("Other", "دیگر"), place, "⌖");
        if (recent.Children.Count < 3)
            recent.Insert(0, new Label { Text = L("No recent places yet.", "ابھی کوئی حالیہ مقام نہیں۔"), TextColor = C("#9CA3AF"), Margin = new Thickness(12, 12) });
        var status = new Label { TextColor = C("#9CA3AF"), Margin = new Thickness(12, 8), IsVisible = false };
        void ShowRows(IEnumerable<JsonNode> items, string empty)
        {
            results.Clear();
            var list = items.ToList();
            if (list.Count == 0)
            {
                status.IsVisible = true;
                status.Text = empty;
                results.Add(status);
                return;
            }
            foreach (var item in list)
                results.Add(PlaceLine(item.Str("name"), item.Str("area"), () => Pick(item), ""));
        }
        var search = new PlaceSearch(
            (query, token) => api.Call("places?q=" + Uri.EscapeDataString(query), cancellationToken: token),
            () =>
            {
                var local = QuettaPlaces.Match(searchTerm);
                if (local.Count > 0) ShowRows(local.OfType<JsonNode>(), "");
                else ShowRows([], L("Searching…", "تلاش ہو رہی ہے…"));
            },
            items => ShowRows(items.OfType<JsonNode>(), searchTerm.Trim().Length > 0
                ? L("No places found. Try the map.", "کوئی جگہ نہیں ملی۔ نقشہ استعمال کریں۔")
                : L("No areas yet. Try the map.", "ابھی کوئی علاقہ نہیں۔ نقشہ استعمال کریں۔")),
            () => ShowRows(QuettaPlaces.Match(searchTerm).OfType<JsonNode>(), L("Places could not load. Try again.", "جگہیں لوڈ نہیں ہو سکیں۔")));
        placeSearch = search;
        var recentScroll = new ScrollView { Content = recent };
        var resultsScroll = new ScrollView { Content = results };
        var body = new Grid();
        void Sync()
        {
            bool typing = searchTerm.Trim().Length > 0;
            tabBar.IsVisible = !typing;
            bool showRecent = !typing && placeTab == "recent";
            bool showMap = !typing && placeTab == "map";
            body.Clear();
            if (showRecent) body.Add(recentScroll);
            else if (showMap) body.Add(mapFrame);
            else body.Add(resultsScroll);
        }
        entry.TextChanged += (_, e) =>
        {
            if (placeSearch != search) return;
            searchTerm = e.NewTextValue ?? "";
            clear.IsVisible = searchTerm.Length > 0;
            Sync();
            if (searchTerm.Trim().Length > 0 || placeTab == "area")
                ShowRows(QuettaPlaces.Match(searchTerm).OfType<JsonNode>(), L("No places found. Try the map.", "کوئی جگہ نہیں ملی۔ نقشہ استعمال کریں۔"));
            _ = search.Update(searchTerm, false, true);
        };
        entry.Completed += (_, _) => { placeTab = "area"; Sync(); _ = search.Update(searchTerm, true, true); };
        mapLayer.Add(mapHost);
        mapLayer.Add(bubbleCard);
        mapLayer.Add(check);
        mapLayer.Add(locate);
        root.Add(body, 0, 2);
        ShowMap();
        RenderPin();
        Sync();
        if (searchTerm.Trim().Length > 0 || placeTab == "area")
            ShowRows(QuettaPlaces.Match(searchTerm).OfType<JsonNode>(), searchTerm.Trim().Length == 0
                ? L("No areas yet. Try the map.", "ابھی کوئی علاقہ نہیں۔ نقشہ استعمال کریں۔")
                : L("No places found. Try the map.", "کوئی جگہ نہیں ملی۔ نقشہ استعمال کریں۔"));
        if (searchTerm.Trim().Length > 0 || placeTab == "area") _ = search.Update(searchTerm, true, true);
        Stage.Add(root);
        return Task.CompletedTask;
    }

    View PlaceLine(string title, string detail, Func<Task> act, string mark, Func<Task>? side = null)
    {
        var grid = new Grid
        {
            BackgroundColor = Colors.White,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            Padding = new Thickness(4, 2),
            MinimumHeightRequest = 52
        };
        var words = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(8, 10), InputTransparent = true, VerticalOptions = LayoutOptions.Center };
        foreach (var line in title.Split('\n'))
            words.Add(new Label { Text = line, FontSize = words.Children.Count == 0 && title.Contains('\n') ? 12 : 16, FontAttributes = words.Children.Count == 0 && !title.Contains('\n') ? FontAttributes.Bold : FontAttributes.None, TextColor = words.Children.Count == 0 && title.Contains('\n') ? C("#9CA3AF") : C("#111827"), InputTransparent = true });
        if (detail.Length > 0) words.Add(new Label { Text = detail, FontSize = 13, TextColor = C("#9CA3AF"), InputTransparent = true });
        grid.Add(words);
        grid.Add(HitButton(act));
        if (side != null)
        {
            var pin = new Button { Text = mark, TextColor = C("#D1D5DB"), BackgroundColor = Colors.White, WidthRequest = 48, HeightRequest = 48, FontSize = 18, Padding = 0 };
            pin.Clicked += (_, _) => _ = Run(side);
            grid.Add(pin, 1, 0);
        }
        else if (mark.Length > 0)
            grid.Add(new Label { Text = mark, FontSize = 20, TextColor = C("#34D399"), VerticalOptions = LayoutOptions.Center, InputTransparent = true, Margin = new Thickness(0, 0, 12, 0) }, 1, 0);
        var wrap = new VerticalStackLayout { Spacing = 0 };
        wrap.Add(grid);
        wrap.Add(new BoxView { HeightRequest = 1, Color = C("#F3F4F6"), Margin = new Thickness(12, 0) });
        return wrap;
    }

    static async Task Pulse(VisualElement ring)
    {
        try
        {
            while (ring.Window != null)
            {
                await ring.ScaleToAsync(1.08, 700, Easing.SinInOut);
                await ring.ScaleToAsync(1, 700, Easing.SinInOut);
            }
        }
        catch (Exception) { }
    }

    void GlassLive(JsonNode ride)
    {
        var quote = ride["quote"]!;
        string id = ride.Str("id");
        string state = ride.Str("state");
        Glass(true);
        if (trackingMap?.TripId != id) trackingMap = new TripMapFeed(id);
        trackingMap.Update(ride["position"]);
        var from = Point(quote.Str("pickup"), quote.Num("pickLat"), quote.Num("pickLng"));
        var to = Point(quote.Str("destination"), quote.Num("dropLat"), quote.Num("dropLng"));
        var approach = ride["approach"];
        int mins = approach == null ? 0 : Math.Max(1, (int)Math.Ceiling(approach.Num("seconds") / 60));
        string km = approach == null ? "" : (approach.Num("metres") / 1000).ToString("0.0", CultureInfo.InvariantCulture);
        string who = ride.Str("partner");
        string kind = quote.Str("vehicleType");
        string label = who.Length == 0 ? "" : who + (kind.Length > 0 ? " (" + kind + ")" : "") + (mins > 0 ? " · " + mins + " min" : "");
        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        root.Add(MapFill(from, to, road: quote.Str("roadPath"), rider: ride["position"], vehicle: kind, feed: trackingMap, riderLabel: label, riderToDrop: state == "InProgress"));
        string eta = state switch
        {
            "Arrived" => L("Rider has arrived", "رائیڈر پہنچ گیا"),
            "InProgress" => L("Heading to drop-off", "منزل کی طرف"),
            _ when mins > 0 => L("Arriving in ", "پہنچیں گے ") + mins + L(" min", " منٹ") + (km.Length > 0 ? " · " + km + L(" km away", " کلومیٹر") : ""),
            _ => L("Rider is on the way", "رائیڈر راستے میں ہے")
        };
        var top = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            Margin = new Thickness(12, 12, 12, 0), ColumnSpacing = 8, VerticalOptions = LayoutOptions.Start
        };
        top.Add(Circle("‹", () => OpenMenu(null, EventArgs.Empty)));
        var etaPill = new Border
        {
            Content = new Label { Text = eta, FontAttributes = FontAttributes.Bold, FontSize = 13, TextColor = C("#111827"), HorizontalTextAlignment = TextAlignment.Center },
            BackgroundColor = Colors.White, StrokeThickness = 0, Padding = new Thickness(12, 10),
            HorizontalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 18 }
        };
        top.Add(etaPill, 1, 0);
        var recenter = new Button
        {
            Text = L("Recenter", "مرکز"), TextColor = C("#16A34A"), BackgroundColor = Colors.White, FontAttributes = FontAttributes.Bold,
            CornerRadius = 18, HeightRequest = 40, Padding = new Thickness(12, 0), FontSize = 13
        };
        recenter.Clicked += (_, _) =>
        {
            if (activeMap?.Handler != null) _ = activeMap.EvaluateJavaScriptAsync("document.getElementById('recenter')&&document.getElementById('recenter').click()");
        };
        top.Add(recenter, 2, 0);
        root.Add(top);
        var sheet = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(16, 14, 16, 18) };
        var person = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 12 };
        View face = photoKey == ride.Str("photo") && portrait is { Length: > 0 } bytes
            ? new Image { Source = ImageSource.FromStream(() => new MemoryStream(bytes)), Aspect = Aspect.AspectFill, WidthRequest = 54, HeightRequest = 54 }
            : new Label { Text = who.Length > 0 ? who[..1].ToUpperInvariant() : "R", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = C("#166534"), HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
        person.Add(new Border
        {
            Content = face, WidthRequest = 54, HeightRequest = 54, StrokeThickness = 0, BackgroundColor = C("#ECFDF5"),
            StrokeShape = new RoundRectangle { CornerRadius = 27 }
        });
        var facts = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
        facts.Add(new Label { Text = who.Length > 0 ? who : L("Your rider", "آپ کا رائیڈر"), FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = C("#111827") });
        string stars = ride.Num("riderStars") > 0 ? ride.Num("riderStars").ToString("0.0", CultureInfo.InvariantCulture) + " ★" : "";
        string plate = ride.Str("plate");
        string meta = string.Join(" · ", new[] { stars, kind, plate }.Where(part => part.Length > 0));
        if (meta.Length > 0) facts.Add(new Label { Text = meta, FontSize = 13, TextColor = C("#4B5563") });
        string way = state == "InProgress" ? L("Trip in progress", "سفر جاری ہے") : state == "Arrived" ? L("Your rider has arrived", "رائیڈر پہنچ گیا") : L("Your Rider is on the way", "آپ کا رائیڈر راستے میں ہے");
        facts.Add(new Border
        {
            Content = new Label { Text = way, FontSize = 12, TextColor = C("#4B5563") },
            BackgroundColor = C("#F3F4F6"), StrokeThickness = 0, Padding = new Thickness(8, 3), HorizontalOptions = LayoutOptions.Start,
            StrokeShape = new RoundRectangle { CornerRadius = 10 }
        });
        person.Add(facts, 1, 0);
        sheet.Add(person);
        if (ride["parcel"] is JsonNode liveParcel && state == "InProgress")
        {
            string code = liveParcel.Str("deliveryCode");
            var codeCard = new VerticalStackLayout { Spacing = 8 };
            codeCard.Add(new Label { Text = L("Delivery code — tell your rider", "ڈیلیوری کوڈ — رائیڈر کو بتائیں"), FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = C("#166534") });
            codeCard.Add(new Label
            {
                Text = code.Length == 6 ? string.Join(" ", code.ToCharArray()) : L("No code yet", "ابھی کوڈ نہیں"),
                FontSize = 32, FontAttributes = FontAttributes.Bold, TextColor = C("#111827"), HorizontalTextAlignment = TextAlignment.Center
            });
            codeCard.Add(new Label
            {
                Text = L("The rider types these 6 digits to finish the parcel. If they cannot, issue a new code.", "رائیڈر یہ 6 ہندسے لکھ کر پارسل ختم کرے گا۔ نہ ہو سکے تو نیا کوڈ جاری کریں۔"),
                FontSize = 12, TextColor = C("#4B5563")
            });
            var renew = new Button
            {
                Text = L("New code", "نیا کوڈ"), BackgroundColor = C("#16A34A"), TextColor = Colors.White,
                CornerRadius = 12, FontAttributes = FontAttributes.Bold, HeightRequest = 46
            };
            renew.Clicked += (_, _) => _ = Run(() => UpdateTrip(id, "reset-delivery-code"));
            codeCard.Add(renew);
            sheet.Add(new Border
            {
                Content = codeCard, BackgroundColor = C("#F0FDF4"), Stroke = C("#16A34A"), StrokeThickness = 1.5,
                Padding = new Thickness(12, 10), StrokeShape = new RoundRectangle { CornerRadius = 14 }
            });
        }
        if (ride.Str("pin").Length > 0)
            sheet.Add(new Label { Text = L("PIN ", "پن ") + ride.Str("pin") + L(" — give this to your rider", " — یہ پن رائیڈر کو دیں"), FontAttributes = FontAttributes.Bold, TextColor = C("#166534") });
        var actions = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 10 };
        string phone = ride.Str("contact");
        actions.Add(Circle("☎", () => _ = Run(() => Reach(phone, false)), "#16A34A", "#FFFFFF", 48));
        actions.Add(Circle("💬", () => _ = Run(() => OpenChat(id)), "#16A34A", "#FFFFFF", 48), 1, 0);
        var sos = Circle("SOS", () => _ = Run(() => TripIncidents(id)), "#EF4444", "#FFFFFF", 48);
        sos.FontSize = 12;
        actions.Add(sos, 3, 0);
        sheet.Add(actions);
        long fare = (long)quote.Num("fare");
        long credit = (long)ride.Num("walletCredit");
        long due = ride["cashDue"] == null ? fare : (long)ride.Num("cashDue");
        string fareLine = credit > 0 && due < fare
            ? L("Fare Rs. ", "کرایہ Rs. ") + Rupees(fare) + L(" · Credits Rs. ", " · کریڈٹ Rs. ") + Rupees(credit) + L(" · Cash Rs. ", " · نقد Rs. ") + Rupees(due)
            : L("Fare: Rs. ", "کرایہ: Rs. ") + Rupees(fare) + " · " + PaymentLabel(ride.Str("paymentChoice").Length > 0 ? ride.Str("paymentChoice") : "Cash");
        var fareRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        fareRow.Add(new Label { Text = fareLine, FontSize = 13, TextColor = C("#374151"), VerticalOptions = LayoutOptions.Center });
        fareRow.Add(new Label { Text = mins > 0 ? eta : "", FontSize = 13, TextColor = C("#6B7280"), VerticalOptions = LayoutOptions.Center }, 1, 0);
        sheet.Add(new Border
        {
            Content = fareRow, BackgroundColor = C("#F9FAFB"), Stroke = C("#E5E7EB"), StrokeThickness = 1, Padding = new Thickness(12, 10),
            StrokeShape = new RoundRectangle { CornerRadius = 12 }
        });
        if (state is "Assigned" or "Arrived")
            sheet.Add(SlideTrack(L("Slide to Cancel Ride (Within 1 min free)", "منسوخ کرنے کے لیے سلائیڈ کریں"), () => { ConfirmCancel(id); return Task.CompletedTask; }));
        root.Add(new Border
        {
            Content = sheet, BackgroundColor = Colors.White, StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22, 22, 0, 0) }
        }, 0, 1);
        Stage.Add(root);
    }

    void GlassSearch(JsonNode ride)
    {
        var quote = ride["quote"]!;
        string id = ride.Str("id");
        long version = (long)ride.Num("fareVersion");
        long current = (long)quote.Num("fare");
        offeredFarePaisa = null;
        Glass(true);
        var from = Point(quote.Str("pickup"), quote.Num("pickLat"), quote.Num("pickLng"));
        var to = Point(quote.Str("destination"), quote.Num("dropLat"), quote.Num("dropLng"));
        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        root.Add(MapFill(from, to, road: quote.Str("roadPath"), rider: ride["position"], vehicle: quote.Str("vehicleType"), searching: true, mapChrome: false, bend: false));
        var top = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, Margin = new Thickness(12, 10, 12, 0), ColumnSpacing = 8, VerticalOptions = LayoutOptions.Start };
        top.Add(RouteCapsule(quote.Str("pickup"), quote.Str("destination"), () => { }));
        top.Add(Circle("✕", () => ConfirmCancel(id), "#FFFFFF", "#EF4444", 44), 1, 0);
        root.Add(top);
        var offers = new VerticalStackLayout { VerticalOptions = LayoutOptions.End, Margin = new Thickness(10, 0, 10, 10) };
        CounterStack(ride, offers);
        if (offers.Children.Count > 0) root.Add(offers);
        var sheet = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(16, 12, 16, 18), BackgroundColor = Colors.White };
        int viewers = Math.Max(0, (int)ride.Num("viewers"));
        sheet.Add(new Label { Text = L("Searching / matching the rider", "رائیڈر تلاش ہو رہا ہے"), FontSize = 16, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, TextColor = C("#111827") });
        sheet.Add(new Label
        {
            Text = viewers == 1
                ? L("1 Rider looking at this ride", "1 رائیڈر یہ سواری دیکھ رہا ہے")
                : viewers + L(" Riders looking at this ride", " رائیڈر یہ سواری دیکھ رہے ہیں"),
            FontSize = 13, HorizontalTextAlignment = TextAlignment.Center, TextColor = C("#6B7280")
        });
        {
            var pay = new Label { FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = C("#166534"), HorizontalTextAlignment = TextAlignment.Center };
            string YouPay(long fare)
            {
                long balance = (long)ride.Num("walletCredit");
                if (balance <= 0 || ride.Str("paymentChoice") is not ("" or "Cash")) return L("You will pay Rs. ", "آپ ادا کریں گے Rs. ") + Rupees(fare);
                long credit = Math.Min(balance, fare);
                long due = fare - credit;
                return due <= 0
                    ? L("Credits cover Rs. ", "کریڈٹ پورے کرتے ہیں Rs. ") + Rupees(fare)
                    : L("Credits Rs. ", "کریڈٹ Rs. ") + Rupees(credit) + L(" · Pay cash Rs. ", " · نقد Rs. ") + Rupees(due);
            }
            var card = FareBand(quote, fare =>
            {
                pay.Text = YouPay(fare);
                _ = Run(async () =>
                {
                    if (fare == current) return;
                    await api.Call("customer/trips/" + id + "/fare", new { version, fare });
                    await Dashboard();
                });
            }, searching: true);
            pay.Text = YouPay(current);
            sheet.Add(card);
            if ((long)ride.Num("walletCredit") > 0) sheet.Add(pay);
        }
        root.Add(sheet, 0, 1);
        Stage.Add(root);
    }

    void ConfirmCancel(string id)
    {
        var dim = new Grid { BackgroundColor = Color.FromRgba(15, 23, 42, 0.45) };
        var close = new TapGestureRecognizer();
        close.Tapped += (_, _) => Stage.Remove(dim);
        dim.GestureRecognizers.Add(close);
        var buttons = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 10, Margin = new Thickness(0, 16, 0, 0) };
        var yes = new Button { Text = L("Yes, Cancel", "ہاں، منسوخ"), BackgroundColor = C("#EF4444"), TextColor = Colors.White, CornerRadius = 8, FontAttributes = FontAttributes.Bold };
        var no = new Button { Text = L("No", "نہیں"), BackgroundColor = C("#22C55E"), TextColor = Colors.White, CornerRadius = 8, FontAttributes = FontAttributes.Bold };
        yes.Clicked += (_, _) => _ = Run(() => UpdateTrip(id, "cancel", reason: "Customer cancelled"));
        no.Clicked += (_, _) => Stage.Remove(dim);
        buttons.Add(yes);
        buttons.Add(no, 1, 0);
        var card = new Border
        {
            Content = new VerticalStackLayout
            {
                Spacing = 0,
                Children =
                {
                    new Label { Text = L("Are you sure? Multiple cancellations may lead to blocking.", "کیا آپ کو یقین ہے؟ بار بار منسوخی سے اکاؤنٹ رک سکتا ہے۔"), FontSize = 18, HorizontalTextAlignment = TextAlignment.Center, TextColor = C("#111827") },
                    buttons
                }
            },
            BackgroundColor = Colors.White, StrokeThickness = 0, Padding = new Thickness(16, 22, 16, 16), Margin = new Thickness(22, 0),
            WidthRequest = 340, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
            StrokeShape = new RoundRectangle { CornerRadius = 16 }
        };
        var keep = new TapGestureRecognizer();
        keep.Tapped += (_, _) => { };
        card.GestureRecognizers.Add(keep);
        dim.Add(card);
        Stage.Add(dim);
    }
}

sealed class GreenRing : Microsoft.Maui.Graphics.IDrawable
{
    public void Draw(Microsoft.Maui.Graphics.ICanvas canvas, Microsoft.Maui.Graphics.RectF dirty)
    {
        canvas.StrokeColor = Microsoft.Maui.Graphics.Color.FromArgb("#16A34A");
        canvas.StrokeSize = 5;
        canvas.StrokeLineCap = Microsoft.Maui.Graphics.LineCap.Round;
        float inset = 6;
        canvas.DrawArc(inset, inset, dirty.Width - inset * 2, dirty.Height - inset * 2, -80, 250, false, false);
    }
}

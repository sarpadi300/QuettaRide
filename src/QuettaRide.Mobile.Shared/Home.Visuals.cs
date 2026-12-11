using Microsoft.Maui.Controls.Shapes;

namespace QuettaRide.Mobile;

public partial class Home
{
    static bool MotionEnabled => Android.Animation.ValueAnimator.AreAnimatorsEnabled();
    const string PageEntrance = "RidePageEntrance";

    void AnimateSearchRow(View row, int index)
    {
        if (!visible || !MotionEnabled || index >= 8) return;
        const string effect = "PlaceResultIn";
        row.Loaded += (_, _) =>
        {
            if (!visible || !MotionEnabled) return;
            var delay = Math.Min(index, 5) * 22;
            var length = (uint)(175 + delay);
            void Set(double p) { row.TranslationY = 7 * (1 - p); row.Opacity = .70 + .30 * p; }
            Set(0);
            var entrance = new Animation();
            entrance.Add((double)delay / length, 1, new Animation(Set, easing: Easing.CubicOut));
            entrance.Commit(row, effect, length: length, finished: (_, _) => Set(1));
        };
        row.Unloaded += (_, _) => row.AbortAnimation(effect);
    }

    void SetPageMotion(double progress)
    {
        Body.TranslationY = (1 - progress) * 8;
        Body.Opacity = .88 + .12 * progress;
    }

    void EnterPage()
    {
        Body.AbortAnimation(PageEntrance);
        SetPageMotion(1);
        if (!visible || Body.Handler == null || !MotionEnabled) return;
        new Animation(SetPageMotion).Commit(Body, PageEntrance, length: 180, easing: Easing.CubicOut,
            finished: (_, _) => SetPageMotion(1));
    }

    static void PressFeedback(Button button)
    {
        const string animation = "ButtonPress";
        void ScaleTo(double target, uint duration)
        {
            button.AbortAnimation(animation);
            if (!MotionEnabled) { button.Scale = 1; return; }
            new Animation(value => button.Scale = value, button.Scale, target)
                .Commit(button, animation, length: duration, easing: Easing.CubicOut);
        }
        button.Pressed += (_, _) => ScaleTo(.975, 80);
        button.Released += (_, _) => ScaleTo(1, 140);
        button.Unloaded += (_, _) => { button.AbortAnimation(animation); button.Scale = 1; };
    }

    void WelcomeScene()
    {
        if (Body.Children.Count == 0 || Body.Children[0] is not Label title) return;
        Body.Remove(title);
        title.TextColor = Colors.White;
        title.FontSize = 34;
        title.Margin = new Thickness(17, 20, 17, 13);
        title.VerticalOptions = LayoutOptions.End;
        var art = new Image { Source = "quetta_street.jpg", Aspect = Aspect.AspectFill, HeightRequest = 164 };
        var scene = new Grid { MinimumHeightRequest = 164, IsClippedToBounds = true,
            BackgroundColor = C("#15253d") };
        scene.Add(art);
        scene.Add(new BoxView { InputTransparent = true, Background = new LinearGradientBrush(
            new GradientStopCollection { new GradientStop(Colors.Transparent, 0), new GradientStop(C("#20132B21"), .34f),
                new GradientStop(C("#F0142C24"), 1) }, new Point(0, 0), new Point(0, 1)) });
        scene.Add(title);
        var frame = Panel(scene, 0, 21);
        frame.StrokeThickness = 0;
        AutomationProperties.SetIsInAccessibleTree(art, false);
        if (animateWelcome)
        {
            art.Loaded += (_, _) =>
            {
                if (visible && MotionEnabled)
                    new Animation(p => art.Scale = 1.055 - .055 * p).Commit(art, "WelcomePan",
                        length: 850, easing: Easing.CubicOut, finished: (_, _) => art.Scale = 1);
            };
            art.Unloaded += (_, _) => art.AbortAnimation("WelcomePan");
        }
        Body.Add(frame);
    }

    bool animateWelcome;

    static string VehicleArt(string type) => type switch
    {
        "Bike" => "vehicle_bike", "Rickshaw" => "vehicle_rickshaw", "Car" or "CarBusiness" => "vehicle_car", "Cargo" => "vehicle_cargo", _ => ""
    };

    static Image VehiclePicture(string type, double height) => new()
    {
        Source = VehicleArt(type), HeightRequest = height, Aspect = Aspect.AspectFit,
        HorizontalOptions = LayoutOptions.Center, WidthRequest = height * 1.8
    };

    void PartnerAvailability(bool online, View status, View review)
    {
        var row = new Grid { ColumnSpacing = 12, ColumnDefinitions =
            { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var words = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 4 };
        words.Add(status);
        words.Add(review);
        row.Add(words);
        var type = profile.Str("vehicleType");
        if (VehicleArt(type).Length > 0)
        {
            var image = VehiclePicture(type, 38);
            AutomationProperties.SetIsInAccessibleTree(image, false);
            row.Add(image, 1, 0);
        }
        var card = Panel(row);
        card.Padding = new Thickness(18, 16);
        card.SetAppThemeColor(BackgroundColorProperty, C(online ? "#E5F0FF" : "#F0F3F8"), C(online ? "#183457" : "#222D40"));
        card.SetAppTheme<Brush>(Border.StrokeProperty,
            new SolidColorBrush(C(online ? "#94B9E9" : "#CFD8E6")), new SolidColorBrush(C(online ? "#486F9E" : "#435166")));
        Body.Add(card);
    }

    string lastSearchSignal = "";

    void SearchNotice(string id, string message)
    {
        var row = new Grid { ColumnSpacing = 12, ColumnDefinitions =
            { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        var signal = new Grid { WidthRequest = 44, HeightRequest = 44, VerticalOptions = LayoutOptions.Center };
        var ring = new Ellipse { Stroke = C("#647ea4"), StrokeThickness = 2, WidthRequest = 36, HeightRequest = 36,
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center };
        signal.Add(ring);
        signal.Add(new Ellipse { Fill = C("#395785"), HeightRequest = 12, WidthRequest = 12,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center });
        AutomationProperties.SetIsInAccessibleTree(signal, false);
        row.Add(signal);
        row.Add(Caption(message), 1, 0);
        if (id != lastSearchSignal)
        {
            lastSearchSignal = id;
            ring.Loaded += (_, _) =>
            {
                if (!visible || !MotionEnabled) return;
                new Animation(progress =>
                {
                    double phase = (progress * 2) % 1;
                    ring.Scale = .48 + .52 * phase;
                    ring.Opacity = 1 - .75 * phase;
                }).Commit(ring, "RiderSearch", length: 1400,
                    finished: (_, _) => { ring.Scale = 1; ring.Opacity = .65; });
            };
            ring.Unloaded += (_, _) => ring.AbortAnimation("RiderSearch");
        }
        Body.Add(Panel(row, 14));
    }

    void VehiclePicker(IEnumerable<string> available, bool requote = false)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        foreach (var type in available.Distinct())
        {
            bool selected = type == (service=="Parcel"?"Parcel":vehicle);
            int column = grid.ColumnDefinitions.Count;
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var stack = new VerticalStackLayout { Spacing = 3, Padding = new Thickness(2, 8) };
            stack.Add(type=="Parcel"?new Image{Source="service_parcel",HeightRequest=32,Aspect=Aspect.AspectFit}:VehiclePicture(type, 32));
            var label = Copy(VehicleName(type), 15, selected);
            label.HorizontalTextAlignment = TextAlignment.Center;
            stack.Add(label);
            if (classEstimates.TryGetValue(type, out var priced))
            {
                var price = Copy("Rs. " + (priced.Num("fare") / 100.0).ToString("0.##"), 16, true);
                price.HorizontalTextAlignment = TextAlignment.Center;
                price.TextColor = C(selected ? "#15803D" : "#6B7280");
                stack.Add(price);
            }
            else if (type != "Parcel")
            {
                var missing = Caption(L("Fare not set", "کرایہ نہیں"));
                missing.HorizontalTextAlignment = TextAlignment.Center;
                stack.Add(missing);
            }
            var indicator = new BoxView { HeightRequest = 3, WidthRequest = 28, CornerRadius = 2,
                HorizontalOptions = LayoutOptions.Center, Opacity = selected ? 1 : 0, Color = C("#16A34A") };
            stack.Add(indicator);
            var content = new Grid();
            AutomationProperties.SetIsInAccessibleTree(stack, false);
            content.Add(stack);
            var action = new Button { BackgroundColor = Colors.Transparent, CornerRadius = 15,
                Padding = 0, MinimumWidthRequest = 0 };
            SemanticProperties.SetDescription(action, VehicleName(type) + (selected ? L(", selected", "، منتخب") : ""));
            action.Clicked += (_, _) =>
            {
                if (selected) return;
                string previousService = service, previousVehicle = vehicle;
                _ = Run(async () =>
                {
                    service = type == "Parcel" ? "Parcel" : "Ride";
                    vehicle = type == "Parcel" ? "Bike" : type;
                    if (requote && classEstimates.TryGetValue(type, out var cached))
                    {
                        estimate = cached;
                        offeredFarePaisa = null;
                        await LoadAvailability();
                        ShowQuote();
                        return;
                    }
                    if (requote && type != "Parcel" && !CustomerVehicleTypes().Contains(type))
                    {
                        service = previousService;
                        vehicle = previousVehicle;
                        throw new InvalidOperationException(L(VehicleName(type) + " fare is not published yet. Ask the office to set this vehicle rate.",
                            VehicleName(type) + " کا کرایہ ابھی شائع نہیں ہوا۔ دفتر سے یہ شرح مقرر کروائیں۔"));
                    }
                    if (requote && pickup != null && destination != null) await RequestOffer();
                    else await Dashboard();
                });
            };
            content.Add(action);
            var tile = Panel(content, 0, 15);
            tile.StrokeThickness = selected ? 2 : 1;
            if (selected)
            {
                tile.SetAppThemeColor(BackgroundColorProperty, C("#DCFCE7"), C("#14532D"));
                tile.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(C("#16A34A")), new SolidColorBrush(C("#86EFAC")));
            }
            grid.Add(tile, column, 0);
        }
        if (grid.ColumnDefinitions.Count > 0) Body.Add(grid);
    }

    string lastProgressTrip = "", lastProgressState = "";

    void TripProgress(string id, string state)
    {
        string[] states = ["Searching", "Assigned", "Arrived", "InProgress", "Completed"];
        int current = Array.IndexOf(states, state);
        if (current < 0) return;
        string[] labels = [L("Search", "تلاش"), L("Matched", "بکنگ"), L("Pickup", "پک اپ"),
            L("Riding", "سفر"), L("Finish", "اختتام")];
        var grid = new Grid { RowDefinitions = { new RowDefinition(24), new RowDefinition(GridLength.Auto) }, RowSpacing = 4 };
        foreach (var label in labels) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        bool changed = id != lastProgressTrip || state != lastProgressState;
        lastProgressTrip = id;
        lastProgressState = state;
        for (int i = 0; i < labels.Length; i++)
        {
            var track = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
            void Rail(int column, bool reached)
            {
                var rail = new BoxView { HeightRequest = 2, VerticalOptions = LayoutOptions.Center };
                rail.SetAppThemeColor(BoxView.ColorProperty, C(reached ? "#324f7a" : "#c8ced8"), C(reached ? "#a8bad4" : "#404c5d"));
                track.Add(rail, column);
            }
            if (i > 0) Rail(0, i <= current);
            if (i < labels.Length - 1) Rail(1, i < current);
            var dot = new Border { WidthRequest = i == current ? 17 : 10, HeightRequest = i == current ? 17 : 10,
                HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
                StrokeShape = new Ellipse(), StrokeThickness = 2 };
            dot.SetAppThemeColor(BackgroundColorProperty, C(i == current ? "#F4C36A" : i < current ? "#324f7a" : "#FFFFFF"),
                C(i == current ? "#F4C36A" : i < current ? "#a8bad4" : "#19212d"));
            dot.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(C(i <= current ? "#284167" : "#9ca8bb")),
                new SolidColorBrush(C(i <= current ? "#a8bad4" : "#60718a")));
            track.Add(dot);
            Grid.SetColumnSpan(dot, 2);
            if (i == current && changed)
            {
                dot.Loaded += (_, _) =>
                {
                    if (visible && MotionEnabled)
                        new Animation(p => dot.Scale = 1 + .22 * Math.Sin(Math.PI * p)).Commit(dot, "TripStage", length: 460);
                };
                dot.Unloaded += (_, _) => dot.AbortAnimation("TripStage");
            }
            grid.Add(track, i, 0);
            var caption = Copy(labels[i], 12, i == current);
            caption.HorizontalTextAlignment = TextAlignment.Center;
            grid.Add(caption, i, 1);
        }
        SemanticProperties.SetDescription(grid, L("Trip progress", "سفر کی پیش رفت") + " · " + State(state));
        Body.Add(Panel(grid, 10));
    }
}

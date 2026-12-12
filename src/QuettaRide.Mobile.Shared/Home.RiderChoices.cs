using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls.Shapes;

namespace QuettaRide.Mobile;

public partial class Home
{
    string riderSort = Preferences.Get("rider-offer-sort", "recommended");
    JsonNode? riderResponses;
    DateTimeOffset? responseClock;
    long responseTimestamp;
    string presentedSearch = "";
    readonly HashSet<string> presentedOffers = [];

    void SetRiderResponses(JsonNode? search)
    {
        riderResponses = search;
        responseClock = DateTimeOffset.TryParse(search.Str("serverTime"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
            out var clock) ? clock : null;
        responseTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
        riderResponses?.AsObject().Remove("serverTime");
    }

    bool OfferIsCurrent(JsonNode offer)
    {
        if (responseClock == null || !DateTimeOffset.TryParse(offer.Str("expires"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var end)) return true;
        return end > responseClock.Value + System.Diagnostics.Stopwatch.GetElapsedTime(responseTimestamp);
    }

    static bool CustomerSelects(JsonNode? ride) => ride?["customerChooses"]?.GetValue<bool>() == true;
    bool ChoosingRider(JsonNode? ride) => !Partner && CustomerSelects(ride) && ride.Str("state") == "Searching";

    string SortName(string key) => key switch
    {
        "eta" => L("Soonest pickup", "جلد ترین آمد"),
        "rating" => L("Highest rating", "زیادہ ریٹنگ"),
        _ => L("Recommended", "تجویز کردہ")
    };

    async Task<JsonNode?> RiderResponses(JsonNode? ride)
    {
        if (!ChoosingRider(ride)) return null;
        return await api.Call("customer/ride-searches/" + ride.Str("id") + "/offers?sort=" + riderSort);
    }

    string PickupEstimate(JsonNode offer)
    {
        if (offer["etaSeconds"] == null) return L("Pickup ETA unavailable", "آمد کا تخمینہ دستیاب نہیں");
        var minutes = Math.Max(1, Math.Ceiling(offer.Num("etaSeconds") / 60));
        bool geographical = offer.Str("etaSource").Contains("Development", StringComparison.OrdinalIgnoreCase) ||
            offer.Str("etaSource").Contains("geographic", StringComparison.OrdinalIgnoreCase);
        string eta = (geographical ? L("Approximate pickup", "آمد کا اندازاً وقت") : L("Estimated pickup", "آمد کا تخمینہ")) +
            $" · {minutes:0} " + L("min", "منٹ");
        if (offer["pickupMetres"] != null)
            eta += $" · {offer.Num("pickupMetres") / 1000:0.0} " + L("km", "کلومیٹر");
        return eta;
    }

    string OfferRating(JsonNode offer) => offer["stars"] == null || offer.Num("ratingCount") == 0
        ? L("New · no ratings", "نیا · کوئی ریٹنگ نہیں")
        : $"{offer.Num("stars"):0.0}/5 · {offer.Num("ratingCount"):0} " + L("ratings", "ریٹنگز");

    string OfferUntil(JsonNode row) =>
        DateTimeOffset.TryParse(row.Str("expires"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var until)
            ? until.ToLocalTime().ToString("T", ur ? CultureInfo.GetCultureInfo("ur-PK") : CultureInfo.CurrentCulture)
            : "";

    void ShowRiderResponses(JsonNode ride, JsonNode search)
    {
        if (presentedSearch != ride.Str("id"))
        {
            presentedSearch = ride.Str("id");
            presentedOffers.Clear();
        }
        var quote = ride["quote"]!;
        var close = OfferUntil(search);
        Body.Add(Caption(quote.Str("pickup")+" → "+quote.Str("destination")));
        var replies = search["offers"]!.AsArray().OfType<JsonNode>().Where(OfferIsCurrent).ToArray();
        if (replies.Length == 0)
        {
            SearchNotice(ride.Str("id"), L("Waiting for riders to respond. Available profiles will appear here for you to choose.",
                "رائیڈرز کے جواب کا انتظار ہے۔ دستیاب رائیڈرز کی پروفائلز یہاں ظاہر ہوں گی تاکہ آپ انتخاب کر سکیں۔"));
            if (close.Length > 0) Text(L("Search closes at ", "تلاش ختم ہونے کا وقت ") + close, 14);
        }
        else
        {
            Section(L("Rider responses", "رائیڈرز کے جواب") + $" ({replies.Length})");
            Link(L("Sort riders", "رائیڈرز کی ترتیب"), SortName(riderSort), async () =>
            {
                var choice = await SelectOption(L("Sort riders", "رائیڈرز کی ترتیب"), ["recommended", "eta", "rating"], SortName);
                if (choice == null || choice == riderSort) return;
                riderSort = choice;
                Preferences.Set("rider-offer-sort", choice);
                await Dashboard();
            });
            if (riderSort == "recommended")
                Body.Add(Caption(L("Similar pickup times are ranked by rating and completed trips.",
                    "آمد کے قریب اوقات میں ترتیب ریٹنگ اور مکمل سفروں کے مطابق ہے۔")));
            string[] colors = ["#ECFDF5", "#EFF6FF", "#FFF7ED", "#F5F3FF", "#FDF2F8"];
            for (int index = 0; index < replies.Length; index++)
            {
                var offer = replies[index];
                var name = offer.Str("name");
                var vehicleDescription = L("Verified vehicle", "تصدیق شدہ گاڑی") + " · " + VehicleName(offer.Str("vehicleType"));
                var plateSuffix = new string(offer.Str("plate").Where(char.IsLetterOrDigit).TakeLast(3).ToArray());
                if (plateSuffix.Length > 0) vehicleDescription += " · ••• " + plateSuffix;
                var profile = new VerticalStackLayout { Spacing = 5 };
                var identity = new Grid { ColumnSpacing = 10, ColumnDefinitions =
                    { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
                var initial = Copy(string.IsNullOrWhiteSpace(name) ? "•" : StringInfo.GetNextTextElement(name.Trim()), 19, true);
                initial.HorizontalTextAlignment = TextAlignment.Center;
                var avatar = Panel(initial, 0, 20);
                avatar.WidthRequest = avatar.HeightRequest = 40;
                avatar.VerticalOptions = LayoutOptions.Center;
                avatar.SetAppThemeColor(BackgroundColorProperty, C("#dee5f0"), C("#303c4d"));
                AutomationProperties.SetIsInAccessibleTree(avatar, false);
                var heading = Copy(name, 21, true);
                SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level3);
                var title = new VerticalStackLayout { Spacing = 1 };
                title.Add(heading);
                title.Add(Caption(vehicleDescription));
                identity.Add(avatar);
                identity.Add(title, 1, 0);
                profile.Add(identity);
                profile.Add(Copy(OfferRating(offer), 16, true));
                profile.Add(Caption($"{offer.Num("completedTrips"):0} " + L("completed trips", "مکمل سفر")));
                profile.Add(Copy(PickupEstimate(offer), 16));
                long fare = (long)offer.Num("fare");
                long basis = (long)search.Num("fare");
                profile.Add(Copy("PKR " + (fare / 100m).ToString("0.##"), 22, true));
                if (fare > basis)
                    profile.Add(Caption("+PKR " + ((fare - basis) / 100m).ToString("0.##") + " " + L("counter", "کاؤنٹر")));
                var expires = OfferUntil(offer);
                if (expires.Length > 0) profile.Add(Caption(L("Offer valid until ", "پیشکش کا آخری وقت ") + expires));
                var choices = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(2, GridUnitType.Star)) }, ColumnSpacing = 8 };
                var decline = new Button { Text = L("Decline", "مسترد"), BackgroundColor = C("#F1F5F9"), TextColor = C("#475569"), CornerRadius = 10, TextTransform = TextTransform.None, FontAttributes = FontAttributes.Bold };
                var accept = new Button { Text = fare > basis ? L("Accept PKR ", "قبول PKR ") + (fare / 100m).ToString("0.##") : L("Choose ", "منتخب کریں · ") + name, BackgroundColor = C("#16A34A"), TextColor = Colors.White, CornerRadius = 10, TextTransform = TextTransform.None, FontAttributes = FontAttributes.Bold };
                string searchId = ride.Str("id");
                string offerId = offer.Str("offerId");
                decline.Clicked += (_, _) => _ = Run(() => DecideCounter(searchId, offerId, false));
                accept.Clicked += (_, _) => _ = Run(() => fare > basis ? DecideCounter(searchId, offerId, true) : ConfirmRider(searchId, offer, search.Money("fare")));
                choices.Add(decline);
                choices.Add(accept, 1, 0);
                profile.Add(choices);
                var card = Panel(profile);
                card.BackgroundColor = C(colors[index % colors.Length]);
                if (presentedOffers.Add(offer.Str("offerId")))
                {
                    card.Loaded += (_, _) =>
                    {
                        if (visible && MotionEnabled)
                            new Animation(p => card.TranslationY = 7 * (1 - p)).Commit(card, "OfferArrival",
                                length: 220, easing: Easing.CubicOut, finished: (_, _) => card.TranslationY = 0);
                    };
                    card.Unloaded += (_, _) => card.AbortAnimation("OfferArrival");
                }
                Body.Add(card);
            }
        }
        Button(L("Refresh rider responses", "رائیڈرز کے جواب تازہ کریں"), () => Dashboard(), true);
    }

    async Task ConfirmRider(string searchId, JsonNode offer, string fare)
    {
        var name = offer.Str("name");
        var confirmed = await DisplayAlertAsync(L("Confirm this rider?", "اس رائیڈر کی تصدیق کریں؟"),
            string.Join(Environment.NewLine, name, PickupEstimate(offer), L("Fixed fare", "طے شدہ کرایہ") + " · " + fare),
            L("Confirm rider", "رائیڈر کی تصدیق کریں"), L("Back to riders", "رائیڈرز پر واپس"));
        if (!confirmed) return;
        if (!OfferIsCurrent(offer))
        {
            await Dashboard();
            Feedback(L("This offer expired. Check the latest rider responses.", "پیشکش کی مدت ختم ہوئی۔ تازہ جوابات دیکھیں۔"), true);
            return;
        }
        try { await api.Call("customer/ride-searches/" + searchId + "/select", new { offerId = offer.Str("offerId") }); }
        catch (Exception ex)
        {
            await Dashboard();
            if (trip.Str("id") != searchId || trip.Str("state") != "Assigned")
                Feedback(L("Selection could not be confirmed. ", "انتخاب کی تصدیق نہیں ہوئی۔ ") + ex.Message, true);
            return;
        }
        RideAudio.Play(RideCue.Confirm);
        await Dashboard();
    }

    void CounterStack(JsonNode ride, VerticalStackLayout host)
    {
        if (ride["counters"] is not JsonArray rows || rows.Count == 0) return;
        foreach (var offer in rows.OfType<JsonNode>())
        {
            long fare = (long)offer.Num("fare");
            long basis = (long)offer.Num("baseFare");
            var card = new VerticalStackLayout { Spacing = 6, Padding = new Thickness(14, 12) };
            var head = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            head.Add(new Label { Text = L("Rider Counter-Offer Received!", "رائیڈر کی کاؤنٹر آفر!"), FontAttributes = FontAttributes.Bold, FontSize = 16, TextColor = C("#92400E") });
            int left = 15;
            if (DateTimeOffset.TryParse(offer.Str("expires"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var until))
                left = Math.Max(0, (int)Math.Ceiling((until - DateTimeOffset.UtcNow).TotalSeconds));
            var timer = new Label { Text = left + L("s to accept", " سیکنڈ"), FontSize = 12, TextColor = C("#B45309"), HorizontalTextAlignment = TextAlignment.End };
            head.Add(timer, 1, 0);
            card.Add(head);
            var bar = new Grid { HeightRequest = 6 };
            bar.Add(new BoxView { Color = C("#FDE68A"), CornerRadius = 3 });
            bar.Add(new BoxView { Color = C("#F59E0B"), WidthRequest = Math.Max(12, 220 * Math.Min(left, 60) / 60d), HorizontalOptions = LayoutOptions.Start, CornerRadius = 3 });
            card.Add(bar);
            string name = offer.Str("name");
            var who = new VerticalStackLayout { Spacing = 1 };
            who.Add(new Label { Text = name.Length > 0 ? name : L("Rider", "رائیڈر"), FontAttributes = FontAttributes.Bold, FontSize = 16, TextColor = C("#111827") });
            var detail = string.Join(" · ", new[] { offer.Str("vehicle"), offer.Str("plate") }.Where(part => part.Length > 0));
            if (detail.Length > 0) who.Add(new Label { Text = detail, FontSize = 12, TextColor = C("#64748B") });
            if (offer.Num("pickupKm") > 0) who.Add(new Label { Text = offer.Num("pickupKm").ToString("0.0") + L(" km away", " کلومیٹر دور"), FontSize = 12, TextColor = C("#64748B") });
            card.Add(who);
            card.Add(new Label { Text = L("Offered Fare: PKR ", "پیش کردہ کرایہ: PKR ") + (fare / 100m).ToString("0.##"), FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = C("#15803D") });
            if (fare > basis)
                card.Add(new Label { Text = "+PKR " + ((fare - basis) / 100m).ToString("0.##") + " " + L("from your initial PKR ", "آپ کے ابتدائی PKR ") + (basis / 100m).ToString("0.##"), TextColor = C("#16A34A"), FontSize = 13 });
            var buttons = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
            string tripId = ride.Str("id");
            string offerId = offer.Str("offerId");
            var decline = new Button { Text = L("Decline", "مسترد"), BackgroundColor = C("#F3F4F6"), TextColor = C("#374151"), CornerRadius = 12, TextTransform = TextTransform.None, FontAttributes = FontAttributes.Bold, HeightRequest = 46 };
            var accept = new Button { Text = L("Accept PKR ", "قبول PKR ") + (fare / 100m).ToString("0.##"), BackgroundColor = C("#16A34A"), TextColor = Colors.White, CornerRadius = 12, TextTransform = TextTransform.None, FontAttributes = FontAttributes.Bold, HeightRequest = 46 };
            decline.Clicked += (_, _) => _ = Run(() => DecideCounter(tripId, offerId, false));
            accept.Clicked += (_, _) => _ = Run(() => DecideCounter(tripId, offerId, true));
            buttons.Add(decline);
            buttons.Add(accept, 1, 0);
            card.Add(buttons);
            card.Add(new Label { Text = L("Negotiating helps find riders faster in Quetta", "بات چیت سے کوئٹہ میں رائیڈر جلد ملتا ہے"), FontSize = 11, TextColor = C("#9CA3AF"), HorizontalTextAlignment = TextAlignment.Center });
            host.Add(new Border
            {
                Content = card, BackgroundColor = C("#FFFBEB"), StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 18 }
            });
        }
    }

    async Task DecideCounter(string tripId, string offerId, bool accept)
    {
        await api.Call("customer/trips/" + tripId + "/counters/" + offerId, new { accept });
        RideAudio.Play(accept ? RideCue.Confirm : RideCue.Cancel);
        Flash(accept ? L("Offer accepted. Rider is coming.", "آفر قبول۔ رائیڈر آ رہا ہے۔") : L("Offer declined", "آفر مسترد"));
        await Dashboard();
    }

    void SearchEnded(JsonNode ride)
    {
        Notice(L("This search ended without an assignment.", "یہ تلاش رائیڈر تفویض ہوئے بغیر ختم ہو گئی۔"));
        Button(L("Search again at this fare", "اسی کرائے پر دوبارہ تلاش کریں"), async () =>
        {
            await api.Call("customer/ride-searches/" + ride.Str("id") + "/retry", new { });
            await Dashboard();
        });
        Button(L("Review a new fare", "نیا کرایہ دیکھیں"), async () =>
        {
            var q = ride["quote"]!;
            service = "Ride";
            vehicle = q.Str("vehicleType");
            pickup = Point(q.Str("pickup"), q.Num("pickLat"), q.Num("pickLng"));
            destination = Point(q.Str("destination"), q.Num("dropLat"), q.Num("dropLng"));
            note = ride.Str("note");
            await Dashboard();
        }, true);
    }
}

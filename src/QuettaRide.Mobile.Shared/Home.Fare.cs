using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    long? offeredFarePaisa;

    View FareControls(JsonNode quote, Label amount)
    {
        long original = (long)quote.Num("fare");
        long selected = offeredFarePaisa ?? original;
        amount.Text = $"PKR {selected / 100m:0.##}";
        return FareStepButtons(quote, () => selected, fare =>
        {
            selected = fare;
            offeredFarePaisa = fare == original ? null : fare;
            amount.Text = $"PKR {fare / 100m:0.##}";
        });
    }

    View FareStepButtons(JsonNode quote, Func<long> currentFare, Action<long> changeFare)
    {
        long step = (long)quote.Num("offerStepPaisa");
        if (step <= 0) step = 500;
        long minimum = quote["fareDetails"] == null ? Math.Max(step, 500) : Math.Max(1, (long)quote["fareDetails"].Num("minimumOfferPaisa"));
        long maximum = quote.Num("maximumOfferPaisa") > 0 ? (long)quote.Num("maximumOfferPaisa") : currentFare() + step * 20;
        int rupees = Math.Max(1, (int)Math.Round(step / 100.0));
        var amount = new Label
        {
            FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Colors.White,
            HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.NoWrap
        };
        var hint = new Label
        {
            Text = L("Your offered fare", "آپ کا پیش کردہ کرایہ"), FontSize = 11, TextColor = C("#DCFCE7"),
            HorizontalTextAlignment = TextAlignment.Center
        };
        var center = new VerticalStackLayout { Spacing = 0, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        center.Add(amount);
        center.Add(hint);
        var lower = Step();
        var higher = Step();
        var grid = new Grid
        {
            HeightRequest = 64, MinimumHeightRequest = 64,
            ColumnDefinitions = { new ColumnDefinition(64), new ColumnDefinition(GridLength.Star), new ColumnDefinition(64) },
            Padding = new Thickness(6, 0)
        };
        grid.Add(lower);
        grid.Add(center, 1, 0);
        grid.Add(higher, 2, 0);
        var pill = new Grid { HeightRequest = 64, MinimumHeightRequest = 64 };
        pill.Add(new BoxView { Color = C("#15803D"), CornerRadius = 32, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill });
        pill.Add(grid);
        lower.Clicked += (_, _) => Change(-step);
        higher.Clicked += (_, _) => Change(step);
        Refresh();
        return pill;

        Button Step() => new()
        {
            TextColor = Colors.White, BackgroundColor = C("#14532D"), FontSize = 16, FontAttributes = FontAttributes.Bold,
            WidthRequest = 48, HeightRequest = 48, MinimumWidthRequest = 48, MinimumHeightRequest = 48,
            CornerRadius = 24, Padding = 0, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
        };

        bool Allowed(long fare) => fare >= minimum && fare <= maximum;

        void Change(long delta)
        {
            long next = currentFare() + delta;
            if (busy || !Allowed(next)) return;
            changeFare(next);
            Refresh();
        }

        void Refresh()
        {
            long current = currentFare();
            amount.Text = "Rs. " + (current / 100m).ToString("0.##");
            bool up = Allowed(current + step);
            bool down = Allowed(current - step);
            higher.Text = "+" + rupees;
            lower.Text = "−" + rupees;
            higher.IsEnabled = up;
            lower.IsEnabled = down;
            higher.Opacity = up ? 1 : .45;
            lower.Opacity = down ? 1 : .45;
        }
    }

    void FareDetails(JsonNode? quote, bool reviewingOffer = false)
    {
        if (quote == null || quote.Str("serviceType") != "Ride") return;
        string fare = quote.Money("fare");
        if (quote["fareDetails"] is not JsonNode basis)
        {
            Card(Stat(L("Agreed fare", "طے شدہ کرایہ"), fare));
            return;
        }
        string km = (quote.Num("metres") / 1000).ToString("0.##");
        string min = (quote.Num("seconds") / 60).ToString("0.#");
        var summary = new List<View> {
            Stat(reviewingOffer ? L("Estimated fare", "تخمینی کرایہ") : L("Fixed trip fare", "سفر کا طے شدہ کرایہ"), fare),
            Caption(L("Base", "بنیادی کرایہ") + " " + basis.Money("basePaisa") + " · " + km + " km × " + basis.Money("perKmPaisa"))
        };
        if (basis.Num("perMinutePaisa")>0)
            summary.Add(Caption(min + " min × " + basis.Money("perMinutePaisa")));
        summary.Add(Caption(L("Minimum", "کم از کم") + " " + basis.Money("minimumPaisa") + " · " +
            L("Round up to", "راؤنڈنگ") + " " + basis.Money("roundingPaisa")));
        if (basis.Num("vehicleMultiplierBps")!=10000)
            summary.Add(Caption(L("Vehicle rate", "گاڑی کی شرح") + " × " + (basis.Num("vehicleMultiplierBps") / 10000).ToString("0.##")));
        var adjustment = basis.Num("customerAdjustmentPaisa");
        if (adjustment != 0) summary.Add(Caption(L("Customer adjustment", "صارف کی تبدیلی") + $" · PKR {adjustment / 100:+0.##;-0.##}"));
        var discount = (basis.Num("beforeDiscountPaisa")-quote.Num("fare")+adjustment)/100;
        if (discount > 0)
        {
            string code = basis.Str("promo");
            string label = code.Length > 0 ? L("Promo", "پرومو") + " " + code : L("Discount", "رعایت");
            summary.Add(Stat(label, "−PKR " + discount.ToString("0.##")));
        }
        Card(summary.ToArray());
    }
}

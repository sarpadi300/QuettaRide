using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls.Shapes;

namespace QuettaRide.Mobile;

public partial class Home
{
    string parcelName = "", parcelPhone = "", parcelDescription = "", parcelCod = "0";
    string deliveryTrip = "", deliveryCode = "", goodsReceived = "";

    void ParcelFields(Layout? host = null)
    {
        void Add(View view) => (host ?? Body).Add(view);
        if (host != null)
        {
            var card = new VerticalStackLayout { Spacing = 6 };
            card.Add(new Label
            {
                Text = L("Who receives this parcel?", "پارسل کسے ملے گا؟"),
                FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = C("#0F172A")
            });
            var name = QuoteInput(L("Recipient name", "وصول کنندہ کا نام"), parcelName, card);
            name.MaxLength = 80;
            name.TextColor = C("#0F172A");
            name.TextChanged += (_, e) => parcelName = e.NewTextValue ?? "";
            var phone = QuoteInput(L("Mobile 03xxxxxxxxx", "موبائل 03xxxxxxxxx"), parcelPhone, card);
            phone.Keyboard = Keyboard.Telephone;
            phone.MaxLength = 16;
            phone.TextColor = C("#0F172A");
            phone.TextChanged += (_, e) => parcelPhone = e.NewTextValue ?? "";
            var description = QuoteInput(L("What are you sending? Books, clothes…", "کیا بھیج رہے ہیں؟ کتاب، کپڑے…"), parcelDescription, card);
            description.MaxLength = 80;
            description.TextColor = C("#0F172A");
            description.TextChanged += (_, e) => parcelDescription = e.NewTextValue ?? "";
            int cap = (int)info.Num("parcelCapRupees");
            if (cap <= 0) cap = 10000;
            var value = QuoteInput(L("Goods value PKR, up to " + cap, "سامان کی قیمت، زیادہ سے زیادہ " + cap), parcelCod == "0" ? "" : parcelCod, card);
            value.Keyboard = Keyboard.Numeric;
            value.MaxLength = 7;
            value.TextColor = C("#0F172A");
            value.TextChanged += (_, e) => parcelCod = string.IsNullOrWhiteSpace(e.NewTextValue) ? "0" : e.NewTextValue;
            Add(new Border
            {
                Content = card, BackgroundColor = C("#F8FAFC"), Stroke = C("#86EFAC"), StrokeThickness = 1.2,
                Padding = new Thickness(10, 8), StrokeShape = new RoundRectangle { CornerRadius = 12 }
            });
            return;
        }
        var heading = Copy(L("Parcel & recipient", "پارسل اور وصول کنندہ"), 18, true);
        heading.Margin = new Thickness(0, 8, 0, 0);
        Add(heading);
        var legacyName = Field(L("Recipient name", "وصول کنندہ کا نام"), parcelName, null, host);
        legacyName.MaxLength = 80;
        legacyName.TextChanged += (_, e) => parcelName = e.NewTextValue ?? "";
        var legacyPhone = Field(L("Recipient mobile number", "وصول کنندہ کا موبائل نمبر"), parcelPhone, Keyboard.Telephone, host);
        legacyPhone.MaxLength = 24;
        legacyPhone.TextChanged += (_, e) => parcelPhone = e.NewTextValue ?? "";
        var legacyWhat = Field(L("What are you sending?", "آپ کیا بھیج رہے ہیں؟"), parcelDescription, null, host);
        legacyWhat.MaxLength = 80;
        legacyWhat.TextChanged += (_, e) => parcelDescription = e.NewTextValue ?? "";
        var cod = Field(L("Goods cash on delivery (PKR)", "سامان کی وصولی پر نقد رقم (روپے)"), parcelCod, Keyboard.Numeric, host);
        cod.TextChanged += (_, e) => parcelCod = e.NewTextValue ?? "";
        Add(Caption(L("Enter zero for prepaid goods. The delivery fare is charged separately.",
            "پہلے سے ادا شدہ سامان کے لیے صفر درج کریں۔ ڈیلیوری کا کرایہ الگ ہے۔")));
    }

    static string? PakistanMobile(string? raw)
    {
        var value = new string((raw ?? "").Where(c => char.IsDigit(c) || c == '+').ToArray());
        if (value.StartsWith("00")) value = "+" + value[2..];
        if (value.StartsWith("03") && value.Length == 11) value = "+92" + value[1..];
        else if (value.StartsWith('3') && value.Length == 10) value = "+92" + value;
        else if (value.StartsWith("923") && value.Length == 12) value = "+" + value;
        return value.Length == 13 && value.StartsWith("+923") && value[4..].All(char.IsDigit) ? value : null;
    }

    static long? GoodsPaisa(string value)
    {
        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var rupees)
            || rupees < 0 || rupees > 100_000 || decimal.Round(rupees, 2) != rupees) return null;
        return (long)(rupees * 100);
    }

    object ParcelBooking()
    {
        var name = parcelName.Trim();
        if (name.Length is < 1 or > 80)
            throw new InvalidOperationException(L("Enter the recipient name. Up to 80 letters.", "وصول کنندہ کا نام درج کریں۔ زیادہ سے زیادہ 80 حروف۔"));
        var phone = PakistanMobile(parcelPhone);
        if (phone == null)
            throw new InvalidOperationException(L("Enter the recipient mobile, for example 03001234567.", "وصول کنندہ کا موبائل درج کریں، مثلاً 03001234567۔"));
        var amount = GoodsPaisa(string.IsNullOrWhiteSpace(parcelCod) ? "0" : parcelCod);
        int cap = (int)info.Num("parcelCapRupees");
        if (cap <= 0) cap = 10000;
        if (amount == null || amount.Value > cap * 100L) throw new InvalidOperationException(L("Parcel value must be from PKR 0 to " + cap + ". The office sets this limit.",
            "پارسل کی قیمت صفر سے " + cap + " روپے تک ہونی چاہیے۔ یہ حد دفتر مقرر کرتا ہے۔"));
        var what = parcelDescription.Trim();
        if (what.Length == 0) what = "Parcel";
        if (what.Length > 80) what = what[..80];
        return new { recipientName = name, recipientPhone = phone, description = what, codPaisa = amount.Value };
    }

    void ClearParcel()
    {
        parcelName = parcelPhone = parcelDescription = "";
        parcelCod = "0";
        deliveryTrip = deliveryCode = goodsReceived = "";
    }

    void ParcelDetails(JsonNode ride, JsonNode parcel)
    {
        Section(L("Parcel delivery", "پارسل ڈیلیوری"));
        if (parcel.Str("description").Length > 0)
            Card(Stat(L("Item the customer named", "گاہک نے جو چیز لکھی"), parcel.Str("description")));
        if (parcel.Str("recipientName").Length > 0)
            Card(Stat(L("Recipient", "وصول کنندہ"), parcel.Str("recipientName")));
        if (Partner && parcel.Str("recipientPhone").Length > 0)
            Link(L("Call recipient", "وصول کنندہ کو کال کریں"), parcel.Str("recipientPhone"), () => Dial(parcel.Str("recipientPhone")));
        if (parcel["collectedPaisa"] != null)
            Card(Stat(L("Goods cash collected", "سامان کی وصول شدہ رقم"), parcel.Money("collectedPaisa")),
                Caption(TripDate(parcel.Str("deliveredAt"))));
        else
            Card(Stat(L("Goods cash on delivery", "سامان کی وصولی پر نقد رقم"), parcel.Money("codPaisa")));
        if (!Partner && ride.Str("state") == "InProgress")
        {
            if (parcel.Str("deliveryCode").Length > 0)
                Card(Stat(L("Delivery code — give this at the end", "ڈیلیوری کوڈ — آخر میں دیں"), parcel.Str("deliveryCode")),
                    Caption(L("This code stays until the rider enters it. It is the customer's confirmation that the parcel was received.",
                        "یہ کوڈ آخر تک رہے گا۔ رائیڈر اسے درج کرے تو پارسل وصولی کی تصدیق ہو جاتی ہے۔")));
            else
                Card(Caption(L("The delivery code is not on screen. Issue a new one. The rider enters it to finish.",
                    "ڈیلیوری کوڈ نظر نہیں آ رہا۔ نیا کوڈ جاری کریں۔ رائیڈر اسے آخر میں درج کرے گا۔")));
            Button(L("New delivery code", "نیا ڈیلیوری کوڈ"), () => UpdateTrip(ride.Str("id"), "reset-delivery-code"));
        }
    }

    void DeliveryControls(string id, JsonNode parcel)
    {
        if (deliveryTrip != id) { deliveryTrip = id; deliveryCode = ""; }
        long cod = (long)parcel.Num("codPaisa");
        var cash = new VerticalStackLayout { Spacing = 2 };
        cash.Add(new Label { Text = L("Collect cash", "نقد وصول کریں"), FontSize = 12, TextColor = C("#FDE68A") });
        cash.Add(new Label { Text = "PKR " + (cod / 100m).ToString("0.##"), FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = C("#FBBF24") });
        cash.Add(new Label
        {
            Text = cod <= 0
                ? L("No goods cash. The delivery code is enough.", "سامان کی نقد رقم نہیں۔ ڈیلیوری کوڈ کافی ہے۔")
                : L("This goods amount is already agreed. Do not type it.", "سامان کی یہ رقم پہلے سے طے ہے۔ اسے دوبارہ نہ لکھیں۔"),
            FontSize = 12, TextColor = C("#E2E8F0")
        });
        Body.Add(new Border
        {
            Content = cash, BackgroundColor = C("#111D32"), Stroke = C("#F59E0B"), StrokeThickness = 1.4,
            Padding = new Thickness(12, 10), StrokeShape = new RoundRectangle { CornerRadius = 14 }
        });
        var boxes = new Entry[6];
        var row = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Center };
        var finish = new Button
        {
            Text = "✓  " + L("Verify code and finish", "کوڈ دیکھیں اور مکمل کریں") + " · PKR " + (cod / 100m).ToString("0.##"),
            BackgroundColor = C("#16A34A"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold,
            CornerRadius = 12, HeightRequest = 48, TextTransform = TextTransform.None
        };
        finish.Clicked += (_, _) => _ = Run(async () =>
        {
            var pin = string.Concat(boxes.Select(box => box.Text));
            if (pin.Length != 6)
                throw new InvalidOperationException(L("Enter the 6-digit delivery code from the customer.", "گاہک کا 6 ہندسوں والا ڈیلیوری کوڈ درج کریں۔"));
            await api.Call("trips/" + id, new { action = "complete", deliveryCode = pin, codCollectedPaisa = cod });
            RideAudio.Play(RideCue.Confirm);
            deliveryTrip = deliveryCode = goodsReceived = "";
            await Details(id);
        });
        finish.IsEnabled = false;
        finish.Opacity = 0.45;
        var frames = new Border[6];
        void Paint()
        {
            deliveryCode = string.Concat(boxes.Select(box => box.Text));
            bool ready = deliveryCode.Length == 6;
            finish.IsEnabled = ready;
            finish.Opacity = ready ? 1 : 0.45;
            for (int n = 0; n < 6; n++)
                if (frames[n] != null) frames[n].Stroke = C((boxes[n].Text ?? "").Length == 1 ? "#22C55E" : "#334155");
        }
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            var box = new Entry
            {
                Keyboard = Keyboard.Numeric, MaxLength = 1, FontSize = 20, FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center, TextColor = Colors.White, BackgroundColor = C("#080E1A"),
                WidthRequest = 40, HeightRequest = 46, FlowDirection = FlowDirection.LeftToRight
            };
            boxes[i] = box;
            int revision = 0;
            box.TextChanged += (_, _) =>
            {
                var digits = new string((box.Text ?? "").Where(char.IsDigit).ToArray());
                if (index == 0 && digits.Length > 1)
                {
                    int mine = ++revision;
                    box.Dispatcher.Dispatch(() =>
                    {
                        if (mine != revision) return;
                        for (int n = 0; n < 6; n++)
                            boxes[n].Text = n < digits.Length ? digits[n].ToString() : "";
                        boxes[Math.Min(5, digits.Length)].Focus();
                    });
                    return;
                }
                var digit = digits.Length > 0 ? digits[..1] : "";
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
                if (digit.Length == 1 && index < 5) boxes[index + 1].Focus();
            };
            row.Add(frames[i] = new Border
            {
                Content = box, BackgroundColor = C("#080E1A"), Stroke = C("#334155"), StrokeThickness = 1.5,
                WidthRequest = 40, HeightRequest = 46, Padding = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }
            });
        }
        var pinCard = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(10, 12) };
        pinCard.Add(new Label { Text = L("Delivery code", "ڈیلیوری کوڈ"), FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center });
        pinCard.Add(new Label { Text = L("6 digits from the customer. No cash to type.", "گاہک کے 6 ہندسے۔ رقم لکھنے کی ضرورت نہیں۔"), FontSize = 12, TextColor = C("#CBD5E1"), HorizontalTextAlignment = TextAlignment.Center });
        pinCard.Add(row);
        pinCard.Add(finish);
        Body.Add(new Border
        {
            Content = pinCard, BackgroundColor = C("#111D32"), Stroke = C("#1E293B"), StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 }
        });
    }
}

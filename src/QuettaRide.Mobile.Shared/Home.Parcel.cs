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
            var description = QuoteInput(L("What are you sending? Optional", "کیا بھیج رہے ہیں؟ اختیاری"), parcelDescription, card);
            description.MaxLength = 80;
            description.TextColor = C("#0F172A");
            description.TextChanged += (_, e) => parcelDescription = e.NewTextValue ?? "";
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
        if (amount == null) throw new InvalidOperationException(L("Enter a goods amount from PKR 0 to 100,000 with up to two decimal places.",
            "سامان کی رقم صفر سے ایک لاکھ روپے تک درج کریں۔"));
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
        if (parcel.Str("recipientName").Length > 0)
            Card(Stat(L("Recipient", "وصول کنندہ"), parcel.Str("recipientName")), Caption(parcel.Str("description")));
        if (Partner && parcel.Str("recipientPhone").Length > 0)
            Link(L("Call recipient", "وصول کنندہ کو کال کریں"), parcel.Str("recipientPhone"), () => Dial(parcel.Str("recipientPhone")));
        if (parcel["collectedPaisa"] != null)
            Card(Stat(L("Goods cash collected", "سامان کی وصول شدہ رقم"), parcel.Money("collectedPaisa")),
                Caption(TripDate(parcel.Str("deliveredAt"))));
        else
            Card(Stat(L("Goods cash on delivery", "سامان کی وصولی پر نقد رقم"), parcel.Money("codPaisa")));
        if (!Partner && parcel.Str("deliveryCode").Length > 0)
        {
            Card(Stat(L("Recipient delivery code", "ڈیلیوری کا کوڈ"), parcel.Str("deliveryCode")),
                Caption(L("Send this to the recipient. They give it to the rider when receiving the goods.",
                    "یہ کوڈ وصول کنندہ کو بھیجیں۔ وہ سامان وصول کرتے وقت رائیڈر کو دے گا۔")));
            Button(L("Issue new delivery code", "نیا ڈیلیوری کوڈ جاری کریں"), () => UpdateTrip(ride.Str("id"), "reset-delivery-code"), secondary: true);
        }
    }

    void DeliveryControls(string id, JsonNode parcel)
    {
        if (deliveryTrip != id) { deliveryTrip = id; deliveryCode = goodsReceived = ""; }
        var code = Field(L("Code from recipient", "وصول کنندہ کا کوڈ"), deliveryCode, Keyboard.Numeric);
        code.MaxLength = 6;
        code.FlowDirection = FlowDirection.LeftToRight;
        code.TextChanged += (_, e) => deliveryCode = e.NewTextValue ?? "";
        if (parcel.Num("codPaisa") > 0)
        {
            var goods = Field(L("Goods cash received (PKR)", "سامان کی وصول شدہ رقم (روپے)"), goodsReceived, Keyboard.Numeric);
            goods.TextChanged += (_, e) => goodsReceived = e.NewTextValue ?? "";
        }
        Button(L("Confirm delivery", "ڈیلیوری کی تصدیق کریں"), async () =>
        {
            var amount = parcel.Num("codPaisa") == 0 ? 0L : GoodsPaisa(goodsReceived);
            if (amount == null || amount.Value != (long)parcel.Num("codPaisa"))
                throw new InvalidOperationException(L("Enter the exact goods cash received.", "سامان کی وصول شدہ درست رقم درج کریں۔"));
            await api.Call("trips/" + id, new { action = "complete", deliveryCode, codCollectedPaisa = amount.Value });
            RideAudio.Play(RideCue.Confirm);
            deliveryTrip = deliveryCode = goodsReceived = "";
            await Details(id);
        });
    }
}

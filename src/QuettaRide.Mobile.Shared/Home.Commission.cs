using System.Globalization;
using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    async Task CommissionAccount()
    {
        var account = await api.Call("partner/commission");
        var mode = account.Str("mode");
        Start("commission",L("Rider commission","رائیڈر کمیشن"));
        Card(Stat(L("Available commission credit","دستیاب کمیشن کریڈٹ"),account.Money("credit")),
            Stat(L("Commission due","واجب الادا کمیشن"),account.Money("due")));
        if (mode!="Legacy")
        {
            Card(Stat(L("Commission mode","کمیشن کا طریقہ"),PaymentMode(mode)),
                Stat(L("Dues limit for new rides","نئی رائیڈز کے لیے واجبات کی حد"),account.Money("limit")));
            if (account.Num("due")>=account.Num("limit"))
                Notice(L("Clear your dues to take new rides.","نئی رائیڈ لینے کے لیے واجبات ادا کریں۔"));
            foreach (var method in new[]{"JazzCash","Easypaisa"})
            {
                string number = account.Str(method=="JazzCash"?"jazzCash":"easypaisa");
                if (number.Length==0) continue;
                if (mode=="Before")
                    Link(L("Top up via ","کریڈٹ جمع کریں بذریعہ ")+method,number,
                        () => CommissionSlip(method,number,"Before",0));
                if (account.Num("due")>0)
                    Link(L("Clear dues via ","واجبات ادا کریں بذریعہ ")+method,number,
                        () => CommissionSlip(method,number,"After",(long)account.Num("due")));
            }
        }
        Section(L("Your receiving numbers","آپ کے وصولی نمبر"));
        var jazzCash = Field("JazzCash",account.Str("riderJazzCash"),Keyboard.Telephone);
        var easypaisa = Field("Easypaisa",account.Str("riderEasypaisa"),Keyboard.Telephone);
        Button(L("Save receiving numbers","وصولی نمبر محفوظ کریں"),async () =>
        {
            await api.Call("partner/receiving",new { jazzCash=jazzCash.Text??"", easypaisa=easypaisa.Text??"" });
            await CommissionAccount();
        },secondary:true);
        Section(L("Submitted payment slips","جمع شدہ ادائیگی رسیدیں"));
        foreach (var row in account["transfers"]!.AsArray().OfType<JsonNode>())
            Card(Stat(row.Str("method")+" · "+row.Money("amount"),row.Str("state")),
                Caption(row.Str("reference")+" "+row.Str("reason")));
        Back(Earnings);
    }

    string PaymentMode(string mode) => mode=="Before" ? L("Charge Before","پیشگی ادائیگی") : L("Charge After","بعد میں ادائیگی");

    Task CommissionSlip(string method,string number,string mode,long due)
    {
        Start("commission-slip",L("Submit payment slip","ادائیگی کی رسید جمع کریں"));
        Card(Stat(method,number));
        Notice(L("Send the transfer to this Quetta Ride number. Upload your receipt for staff verification.",
            "اس کوئٹہ رائیڈ نمبر پر رقم بھیجیں اور تصدیق کے لیے رسید اپ لوڈ کریں۔"));
        Entry? amount = mode=="Before" ? Field(L("Amount (PKR)","رقم (روپے)"),"",Keyboard.Numeric) : null;
        if (amount==null) Card(Stat(L("Full amount due","کل واجب الادا رقم"),$"PKR {due/100m:0.##}"));
        var reference = Field(L("Transfer reference","منتقلی کا حوالہ"));
        reference.MaxLength=100;
        Button(L("Choose slip and submit","رسید منتخب کر کے جمع کریں"),async () =>
        {
            long paisa = due;
            if (amount!=null)
            {
                if (!decimal.TryParse(amount.Text,NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out var rupees) ||
                    rupees is <= 0 or > 100_000 || decimal.Round(rupees,2)!=rupees)
                    throw new InvalidOperationException(L("Enter a valid amount in PKR.","روپوں میں درست رقم درج کریں۔"));
                paisa=(long)(rupees*100);
            }
            if (string.IsNullOrWhiteSpace(reference.Text))
                throw new InvalidOperationException(L("Enter the transfer reference.","منتقلی کا حوالہ درج کریں۔"));
            var file = await FilePicker.PickAsync(new PickOptions { FileTypes=FilePickerFileType.Images });
            if (file==null) return;
            await using var stream = await file.OpenReadAsync();
            using var data = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read=await stream.ReadAsync(buffer))>0)
            {
                if (data.Length+read>5_000_000)
                    throw new InvalidOperationException(L("Choose a JPEG or PNG under 5 MB.","پانچ ایم بی سے کم کی تصویر منتخب کریں۔"));
                data.Write(buffer,0,read);
            }
            await api.Call(FormattableString.Invariant($"partner/commission/slip?method={method}&mode={mode}&amount={paisa}&receiver={Uri.EscapeDataString(number)}&reference={Uri.EscapeDataString(reference.Text.Trim())}"),file:data.ToArray());
            await CommissionAccount();
        });
        Back(CommissionAccount);
        return Task.CompletedTask;
    }

    async Task CreditWallet()
    {
        var account = await api.Call("partner/credit");
        Start("credit", L("Commission credit", "کمیشن کریڈٹ"));
        Notice(L("This pays the company commission. It is not the cash you earned from rides.",
            "یہ کمپنی کا کمیشن ہے۔ یہ سواری سے کمائی ہوئی رقم نہیں۔"));
        Card(Stat(L("Credit balance", "کریڈٹ بیلنس"), account.Money("balance")),
            Stat(L("Grace limit", "حد"), account.Money("limit")));
        if (account["trial"]?.GetValue<bool>() == true)
            Notice(L("Free trial is active. Commission is not taken from this credit.", "مفت مدت چل رہی ہے۔ اس کریڈٹ سے کمیشن نہیں کٹے گا۔"));
        if (account["blocked"]?.GetValue<bool>() == true && account.Str("message").Length > 0)
            Notice(account.Str("message"));
        if (account.Str("easypaisa").Length > 0) Card(Stat("EasyPaisa", account.Str("easypaisa")));
        if (account.Str("jazzCash").Length > 0) Card(Stat("JazzCash", account.Str("jazzCash")));
        if (account.Str("bank").Length > 0) Card(Stat(L("Bank", "بینک"), account.Str("bank")));
        Section(L("I have paid", "میں نے رقم بھیج دی"));
        var amount = Field(L("Amount (PKR)", "رقم (روپے)"), "", Keyboard.Numeric);
        var reference = Field(L("Transaction ID", "ٹرانزیکشن نمبر"));
        reference.MaxLength = 80;
        async Task Send(string method)
        {
            if (!decimal.TryParse(amount.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var rupees) ||
                rupees is <= 0 or > 100_000 || decimal.Round(rupees, 2) != rupees)
                throw new InvalidOperationException(L("Enter a valid amount in PKR.", "روپوں میں درست رقم درج کریں۔"));
            if (string.IsNullOrWhiteSpace(reference.Text))
                throw new InvalidOperationException(L("Enter the transaction ID.", "ٹرانزیکشن نمبر درج کریں۔"));
            await api.Call("partner/credit/topup", new { amount = (long)(rupees * 100), method, reference = reference.Text.Trim() });
            await CreditWallet();
        }
        Button("EasyPaisa", () => Send("Easypaisa"));
        Button("JazzCash", () => Send("JazzCash"), secondary: true);
        Button(L("Bank transfer", "بینک"), () => Send("Bank"), secondary: true);
        Section(L("Requests", "درخواستیں"));
        foreach (var row in account["pending"]?.AsArray().OfType<JsonNode>() ?? [])
            Card(Stat(row.Str("method") + " · " + row.Money("amount"), row.Str("state")), Caption(row.Str("reference")));
        Back(RiderHome);
    }

    void DirectRidePayment(JsonNode ride,JsonNode payment)
    {
        if (payment["ready"]?.GetValue<bool>()!=true)
        {
            if (Partner)
                Button(L("At drop-off · Request payment","منزل پر ادائیگی طلب کریں"),
                    () => UpdateTrip(ride.Str("id"),"request-payment"));
            return;
        }
        string method = payment.Str("method");
        string fare = ride["quote"].Money("fare");
        Section(L("Pay the rider","رائیڈر کو ادائیگی کریں"));
        Card(Stat(PaymentLabel(method),fare));
        if (method!="Cash") Card(Stat(L("Rider receiving number","رائیڈر کا وصولی نمبر"),payment.Str("receiver")));
        if (Partner)
            Button(L("Confirm payment received and complete","وصولی کی تصدیق کریں اور رائیڈ مکمل کریں"),async () =>
            {
                if (await DisplayAlertAsync(L("Confirm payment received","وصولی کی تصدیق کریں"),fare,
                    L("Confirm","تصدیق کریں"),L("Back","واپس")))
                    await UpdateTrip(ride.Str("id"),"confirm-payment",amount:(long)ride["quote"].Num("fare"));
            });
        else
            Notice(L("Pay the agreed fare at drop-off. Your rider will confirm when they receive it.",
                "منزل پر طے شدہ کرایہ ادا کریں۔ رقم ملنے پر رائیڈر تصدیق کرے گا۔"));
    }
}

using System.Text.Json.Nodes;
namespace QuettaRide.Mobile;

public partial class Home
{
    string instalmentId = "";

    void InstalmentConsent()
    {
        var basket = shopEstimate!;
        var terms = basket["instalments"]!;
        Start("instalmentconsent", L("Apply for instalments", "اقساط کی درخواست"));
        Card(Stat(L("Merchant", "دکان"), basket.Str("store")), Stat(L("Goods subtotal", "اشیا کی قیمت"), basket.Money("goodsPaisa")),
             Stat(L("Finance provider", "مالیاتی ادارہ"), terms.Str("provider")));
        Section(L("Provider terms", "ادارے کی شرائط"));
        Card(Caption(terms.Str("terms")), Caption(terms.Str("applicationUrl")));
        Notice(L("By continuing, you agree to these terms and ask City Ride to record a referral. Apply on the provider’s website for its decision. Your basket stays unbooked.",
            "جاری رکھنے سے آپ ان شرائط سے اتفاق کرتے ہیں اور سٹی رائیڈ کو حوالہ درج کرنے کی اجازت دیتے ہیں۔ فیصلہ حاصل کرنے کے لیے ادارے کی ویب سائٹ پر درخواست دیں۔ آپ کی ٹوکری کا آرڈر بک نہیں ہوگا۔"));
        Button(L("Agree and create referral", "اتفاق کریں اور حوالہ بنائیں"), async () =>
        {
            var application = await api.Call("customer/instalments", new { quoteId = basket["quote"].Str("id"), revision = terms.Str("revision"), consent = true });
            await InstalmentDetails(application.Str("id"));
        });
        Back(() => { ShopReview(); return Task.CompletedTask; });
    }

    async Task InstalmentHistory()
    {
        var rows = (await api.Call("customer/instalments")).AsArray();
        Start("instalments", L("My instalment applications", "اقساط کی درخواستیں"));
        foreach (var row in rows.OfType<JsonNode>())
            Link(row.Str("store"), row.Money("goodsPaisa") + " · " + InstalmentStatus(row.Str("status")), () => InstalmentDetails(row.Str("id")));
        if (rows.Count == 0) Notice(L("You have no instalment applications.", "آپ کی اقساط کی کوئی درخواست نہیں ہے۔"));
        Back(ShopHome);
    }

    string InstalmentStatus(string status) => status switch
    {
        "Awaiting provider" => L("Awaiting provider", "ادارے کے فیصلے کا انتظار"),
        "Provider approved" => L("Provider approved", "ادارے نے منظوری دی"),
        "Provider declined" => L("Provider declined", "ادارے نے مسترد کیا"),
        _ => status
    };

    async Task InstalmentDetails(string id)
    {
        var record = await api.Call("customer/instalments/" + id);
        instalmentId = id;
        Start("instalmentdetail", L("Instalment application", "اقساط کی درخواست"));
        Card(Stat(L("Status", "حالت"), InstalmentStatus(record.Str("status"))),
             Stat(L("Finance provider", "مالیاتی ادارہ"), record.Str("provider")),
             Stat(record.Str("store"), record.Money("goodsPaisa")), Stat(L("Referral number", "حوالہ نمبر"), record.Str("id")));
        if (record["applicationUrl"] != null)
        {
            var uri = new Uri(record.Str("applicationUrl"));
            Link(L("Continue on provider website", "ادارے کی ویب سائٹ پر جائیں"), uri.Host, async () =>
            {
                if (!await Browser.Default.OpenAsync(uri, BrowserLaunchMode.External))
                    Feedback(L("The provider website could not be opened.", "ادارے کی ویب سائٹ نہیں کھل سکی۔"), true);
            });
        }
        Notice(L("Your referral is separate from a shop order. The merchant and provider arrange the purchase after a decision.",
            "یہ حوالہ خریداری کے آرڈر سے الگ ہے۔ فیصلے کے بعد دکان اور مالیاتی ادارہ خریداری کا انتظام کرتے ہیں۔"));
        Section(L("Terms you accepted", "آپ کی منظور کردہ شرائط"));
        Card(Caption(record.Str("acceptedTerms")), Caption(TripDate(record.Str("consentedAt"))));
        Back(InstalmentHistory);
    }
}
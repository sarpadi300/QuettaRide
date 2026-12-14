using System.Text.Json.Nodes;
namespace QuettaRide.Mobile;
public partial class Home
{
    void OpenMenu(object? sender, EventArgs e)
    {
        if (!Partner) { _ = Run(CustomerProfile); return; }
        MenuItems.Clear();
        if (MenuItems.Parent is ScrollView sheet)
            sheet.BackgroundColor = Color.FromArgb(Partner ? "#12233D" : "#128A3E");
        var name = Copy(profile?.Str("name") is { Length: > 0 } person ? person : L("Profile", "پروفائل"), 22, true);
        name.TextColor = Colors.White;
        MenuItems.Add(name);
        var mobile = Copy(profile?.Str("phone") ?? "", 14);
        mobile.TextColor = Color.FromArgb("#D1FAE5");
        if (mobile.Text.Length > 0) MenuItems.Add(mobile);
        void Row(string title, Func<Task> act)
        {
            var label = new Label
            {
                Text = title, TextColor = Colors.White, FontSize = 18, FontAttributes = FontAttributes.Bold,
                Padding = new Thickness(2, 14)
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => { Drawer.IsVisible = false; await Run(act); };
            label.GestureRecognizers.Add(tap);
            SemanticProperties.SetDescription(label, title);
            MenuItems.Add(label);
            MenuItems.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#34D399") });
        }
        Row(L("Home", "گھر"), () => Dashboard());
        Row(L("Bookings", "بکنگ"), BookingsHome);
        Row(L("Wallet", "والیٹ"), WalletHome);
        if (!Partner) Row(L("Saved places", "محفوظ مقامات"), SavedPlaces);
        Row(L("Call us", "کال کریں"), CallSupport);
        Row(L("Contact us", "ہم سے رابطہ کریں"), ContactUs);
        Row(L("Account", "اکاؤنٹ"), Account);
        var language = new Label
        {
            Text = ur ? "English" : "اردو", TextColor = Colors.White, FontSize = 18, FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(2, 14)
        };
        var languageTap = new TapGestureRecognizer();
        languageTap.Tapped += (_, _) => { Drawer.IsVisible = false; SwitchLanguage(null, EventArgs.Empty); };
        language.GestureRecognizers.Add(languageTap);
        MenuItems.Add(language);
        MenuItems.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#34D399") });
        Row(L("Notifications", "اطلاعات"), () =>
        {
            var intent = new Android.Content.Intent(Android.Provider.Settings.ActionAppNotificationSettings);
            intent.PutExtra(Android.Provider.Settings.ExtraAppPackage, Android.App.Application.Context.PackageName);
            Platform.CurrentActivity?.StartActivity(intent);
            return Task.CompletedTask;
        });
        if (!Partner) Row(L("Become a rider", "رائیڈر بنیں"), () =>
        {
            Start("partner-note", L("Become a rider", "رائیڈر بنیں"));
            Notice(L("Riders use the separate Quetta Ride Rider app. Ask the office for the rider download.",
                "رائیڈرز الگ کوئٹہ رائیڈ رائیڈر ایپ استعمال کرتے ہیں۔ دفتر سے رائیڈر ایپ حاصل کریں۔"));
            Button(L("Contact the office", "دفتر سے رابطہ کریں"), ContactUs);
            Back();
            return Task.CompletedTask;
        });
        Row(L("Close menu", "مینو بند کریں"), () => Task.CompletedTask);
        Drawer.IsVisible=true;
    }
    void CloseMenu(object? sender,TappedEventArgs _)=>Drawer.IsVisible=false;

    string bookingsTab = "progress";

    Task CallSupport()
    {
        var phone = info.Str("supportPhone");
        if (phone.Length == 0) return ContactUs();
        try { if (PhoneDialer.Default.IsSupported) PhoneDialer.Default.Open(phone); }
        catch (Exception) { return ContactUs(); }
        return Task.CompletedTask;
    }
    readonly Queue<string> seenNotices=[];
    string alertTrip="",alertKind="";
    int alertGeneration;
    async Task OnLiveNotice(string id,string kind,string tripId)
    {
        if(!visible || !api.LoggedIn)return;
        if (!Partner && tripId.Length > 0 && kind is "Completed" or "CashRecorded" or "WalletPayment" or "DirectPaymentRecorded")
        {
            if (id.Length > 0)
            {
                if (seenNotices.Contains(id)) return;
                seenNotices.Enqueue(id);
                if (seenNotices.Count > 180) seenNotices.Dequeue();
            }
            try
            {
                var ended = await api.Call("trips/" + tripId);
                if (!visible || !api.LoggedIn) return;
                if (ended.Str("state") == "Completed")
                {
                    detailFromHistory = false;
                    ShowDetails(tripId, ended);
                }
            }
            catch (Exception) { }
            return;
        }
        if(id.Length>0){
            if(seenNotices.Contains(id))return;
            seenNotices.Enqueue(id);if(seenNotices.Count>180)seenNotices.Dequeue();
        }
        string message=kind switch{
            "Offer"=>L("New ride request","سواری کی نئی درخواست"),
            "FareChanged"=>L("Fare offer updated","کرایے کی پیشکش تبدیل ہوگئی"),
            "Searching"=>Partner?"":L("Ride booked. Finding a rider.","سواری بک ہو گئی۔ رائیڈر تلاش ہو رہا ہے۔"),
            "Assigned"=>Partner?L("Ride confirmed. Head to the pickup.","سواری کنفرم۔ پک اپ کی طرف جائیں۔"):L("Rider is coming","رائیڈر آ رہا ہے"),
            "Arrived"=>Partner?L("You are at the pickup","آپ پک اپ پر پہنچ گئے"):L("Rider has arrived","رائیڈر پہنچ گیا"),
            "InProgress"=>L("Ride started","سفر شروع ہو گیا"),
            "Completed" or "CashRecorded" or "WalletPayment" or "DirectPaymentRecorded"=>L("Ride ended","سفر ختم ہو گیا"),
            "CounterReceived"=>Partner?L("Counter offer sent. Waiting for the customer.","کاؤنٹر آفر بھیج دی گئی۔ صارف کا انتظار ہے۔"):L("Rider counter-offer received","رائیڈر کی کاؤنٹر آفر آ گئی"),
            "CounterDeclined"=>L("Counter offer declined","کاؤنٹر آفر مسترد ہو گئی"),
            "ProposalReceived" or "ResponseAccepted"=>L("Rider accepted the offer","رائیڈر نے پیشکش قبول کر لی"),
            "OfferDeclined" or "ResponseDeclined" or "ProposalWithdrawn" or "OfferClosed"=>L("Rider declined or the offer closed","رائیڈر نے پیشکش بند کر دی"),
            "RideMessage"=>L("New ride message","سفر کا نیا پیغام"),
            "Cancelled"=>L("Ride cancelled","سواری منسوخ ہوگئی"),
            "NoRiderFound"=>L("No rider found","کوئی رائیڈر نہیں ملا"),
            "PickupReminder"=>L("Pickup time is running out","پک اپ کا وقت ختم ہو رہا ہے"),
            _=>""};
        int revision=message.Length==0?alertGeneration:++alertGeneration;
        await Poll();
        if(message.Length==0 || revision!=alertGeneration || !visible || !api.LoggedIn || kind=="RideMessage" && screen=="chat" && chatId==tripId)return;
        if(Partner && (kind is "Offer" or "FareChanged")){
            try{
                var rows=screen=="home"&&!busy?offers:await api.Call("partner/offers");
                var list=rows.AsArray();var match=list.FirstOrDefault(x=>x.Str("tripId")==tripId);
                if(match!=null)message+=" · "+match.Str("customerName")+"\n"+match.Str("pickup")+" → "+match.Str("destination")+" · "+match.Money("fare");
                if(list.Count>1)message+=" ("+list.Count+")";
            }catch(HttpRequestException){}
        }
        if(revision!=alertGeneration || !visible || !api.LoggedIn)return;
        alertKind=kind;alertTrip=tripId;RideAlert.Text=message;RideAlert.IsVisible=true;
        await Task.Delay(7000);if(revision==alertGeneration)RideAlert.IsVisible=false;
    }
    void Flash(string message)
    {
        if (message.Length==0) return;
        int revision=++alertGeneration;
        alertKind="step";alertTrip="";
        RideAlert.Text=message;RideAlert.IsVisible=true;
        _=HideFlash(revision);
    }
    async Task HideFlash(int revision)
    {
        await Task.Delay(7000);
        if (revision==alertGeneration) RideAlert.IsVisible=false;
    }
    async void OpenAlert(object? sender,EventArgs e)
    {
        RideAlert.IsVisible=false;
        if(alertKind=="RideMessage" && alertTrip.Length>0)await Run(()=>OpenChat(alertTrip));
        else await Run(()=>Dashboard());
    }
}

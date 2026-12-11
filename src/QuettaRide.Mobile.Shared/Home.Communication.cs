using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;
public partial class Home
{
    void PendingFare(JsonNode ride)
    {
        var quote = ride["quote"]!;
        long current = (long)quote.Num("fare");
        long version = (long)ride.Num("fareVersion");
        string Money(long paisa) => "Rs. " + (paisa / 100m).ToString("0.##");
        var offerText = Copy(Money(current), 22, true);
        var controls = FareStepButtons(quote, () => current, fare =>
        {
            current = fare;
            offerText.Text = Money(fare);
            _ = Run(() => UpdateOffer(fare));
        });
        Card(Caption(L("Current offer", "موجودہ پیشکش")), offerText,
            controls, Caption(L("Initial estimate", "ابتدائی کرایہ") + " · " + ride.Money("initialFare")));

        async Task UpdateOffer(long fare)
        {
            try { await api.Call("customer/trips/" + ride.Str("id") + "/fare", new { version, fare }); }
            finally { await Dashboard(); }
        }
    }

    void RatingForm(string id)
    {
        Section(Partner?L("Rate the customer","صارف کی درجہ بندی"):L("Rate this ride","سفر کی درجہ بندی"));
        int stars=0;
        var row=new Grid{ColumnSpacing=2};
        var choices=new List<Button>();
        for(int i=1;i<=5;i++){
            int value=i;row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var b=new Button{Text="☆",FontSize=29,MinimumHeightRequest=48,MinimumWidthRequest=0,Padding=0,BackgroundColor=Colors.Transparent};
            b.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty,C("#865514"),C("#F4CD80"));
            SemanticProperties.SetDescription(b,value+" "+L("stars","ستارے"));
            b.Clicked+=(_,_)=>{stars=value;for(int k=0;k<choices.Count;k++)choices[k].Text=k<stars?"★":"☆";};choices.Add(b);row.Add(b,i-1);
        }
        Body.Add(row);
        var comment=Field(L("Feedback (optional)","رائے (اختیاری)"));comment.MaxLength=500;
        Button(L("Save feedback","رائے محفوظ کریں"),async()=>{
            if(stars==0)throw new InvalidOperationException(L("Select a star rating.","ستاروں سے درجہ بندی منتخب کریں۔"));
            await api.Call((Partner?"partner":"customer")+"/trips/"+id+"/rating",new{stars,message=comment.Text?.Trim()??""});
            RideAudio.Play(RideCue.Confirm);Feedback(L("Feedback saved.","رائے محفوظ ہوگئی۔"));
        },true);
    }

    Task Funding(string method,string id)
    {
        Start("funding",PaymentLabel(method));
        var instructions=PaymentInstructions(method);
        if(instructions.Length==0)Notice(L("Contact support for current transfer instructions.","موجودہ ہدایات کے لیے سپورٹ سے رابطہ کریں۔"));
        else {Notice(instructions);Text(L("After transfer, submit the reference. Once finance approves the credit, return to the receipt and pay from your wallet.","منتقلی کا حوالہ درج کریں۔ تصدیق پر رسید سے والیٹ کے ذریعے ادائیگی کریں۔"));WalletRequestForm(false,method);}
        Back(()=>Details(id));return Task.CompletedTask;
    }

    string chatId="",chatFingerprint="",chatOperation="",chatPendingText="";
    VerticalStackLayout? chatRows;
    Entry? chatInput;
    Button? chatSend;
    async Task OpenChat(string id)
    {
        Start("chat",L("Ride chat","سفر کی چیٹ"));
        if (Body.Count > 0) Body.RemoveAt(0);
        if(chatId!=id){chatPendingText=chatOperation="";}
        chatId=id;chatFingerprint="";
        var bar = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 8) };
        var min = new Button { Text = "–", FontSize = 22, WidthRequest = 44, HeightRequest = 40, BackgroundColor = Colors.Transparent };
        var close = new Button { Text = "✕", FontSize = 18, WidthRequest = 44, HeightRequest = 40, BackgroundColor = Colors.Transparent, TextColor = C("#EF4444") };
        min.Clicked += (_, _) => { if (chatRows != null) chatRows.IsVisible = !chatRows.IsVisible; };
        close.Clicked += (_, _) => _ = Run(() => Details(id));
        bar.Add(new Label { Text = L("Ride chat", "سفر کی چیٹ"), FontSize = 22, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center });
        bar.Add(min, 1, 0);
        bar.Add(close, 2, 0);
        Body.Insert(0, bar);
        var phone = "";
        try { phone = (await api.Call((Partner ? "partner" : "customer") + "/trips/" + id)).Str("contact"); } catch (Exception) { }
        if (phone.Length > 0)
        {
            var calls = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
            var dial = new Button { Text = L("Call", "کال"), BackgroundColor = C("#16A34A"), TextColor = Colors.White, CornerRadius = 12 };
            var whats = new Button { Text = "WhatsApp", BackgroundColor = C("#25D366"), TextColor = Colors.White, CornerRadius = 12 };
            dial.Clicked += (_, _) => _ = Run(() => Dial(phone));
            whats.Clicked += (_, _) => _ = Run(async () =>
            {
                var digits = new string(phone.Where(char.IsDigit).ToArray());
                if (!await Launcher.Default.TryOpenAsync(new Uri("https://wa.me/" + digits))) await Dial(phone);
            });
            calls.Add(dial);
            calls.Add(whats, 1, 0);
            Body.Insert(1, calls);
        }
        chatRows=new VerticalStackLayout{Spacing=8};Body.Add(chatRows);
        chatInput=Field(L("Message","پیغام"),chatPendingText);chatInput.MaxLength=500;
        chatInput.TextChanged+=(_,e)=>{var text=e.NewTextValue??"";if(text!=chatPendingText){chatOperation="";chatPendingText=text;}};
        chatSend=Button(L("Send message","پیغام بھیجیں"),async()=>{
            string message=chatPendingText.Trim();if(message.Length==0)return;
            if(chatOperation=="")chatOperation=Guid.NewGuid().ToString();
            await api.Call("trips/"+id+"/chat",new{operation=chatOperation,text=message});
            chatInput.Text="";chatOperation=chatPendingText="";await RefreshChat();
        });
        await RefreshChat();
    }
    async Task RefreshChat()
    {
        string id=chatId;
        var data=await api.Call("trips/"+id+"/chat");
        if(screen!="chat" || chatId!=id || chatRows==null)return;
        var signature=data.ToJsonString();if(signature==chatFingerprint)return;chatFingerprint=signature;
        chatRows.Clear();
        var messages=data["messages"]!.AsArray();
        if(messages.Count==0)chatRows.Add(Caption(L("No messages yet.","ابھی کوئی پیغام نہیں۔")));
        foreach(var m in messages.OfType<JsonNode>()){
            bool mine=m["mine"]?.GetValue<bool>()==true;
            var stack=new VerticalStackLayout{Spacing=2};stack.Add(Copy(m.Str("text"),16));stack.Add(Caption(TripDate(m.Str("created"))));
            var bubble=Panel(stack,10,14);bubble.HorizontalOptions=mine?LayoutOptions.End:LayoutOptions.Start;
            if(mine)bubble.SetAppThemeColor(BackgroundColorProperty,C("#dae1ec"),C("#23344d"));chatRows.Add(bubble);
        }
        chatInput!.IsEnabled=chatSend!.IsEnabled=data["canSend"]!.GetValue<bool>();
        if(!chatSend.IsEnabled)chatRows.Add(Caption(L("This ride has ended. Chat is closed.","سفر ختم ہو گیا ہے۔ چیٹ بند ہے۔")));
    }
    Task ContactUs()
    {
        Start("contact",L("Contact us","ہم سے رابطہ کریں"));
        void Contact(string title,string number,string icon,Func<Task> open){
            var group=new VerticalStackLayout{Spacing=8,Padding=new Thickness(4,12)};
            group.Add(new Image{Source=icon,HeightRequest=46,Aspect=Aspect.AspectFit});
            var button=ActionButton(title,open);button.IsEnabled=number.Length>0;group.Add(button);
            if(number.Length==0)group.Add(Caption(L("Contact number awaiting activation.","رابطہ نمبر کی تصدیق باقی ہے۔")));
            Body.Add(Panel(group));
        }
        var phone=info.Str("supportPhone").Trim();var wa=info.Str("supportWhatsApp").Trim();
        Contact(L("Call support","سپورٹ کو کال کریں"),phone,"service_call",()=>Dial(phone));
        if(info.Str("supportHours").Length>0)Body.Add(Caption(info.Str("supportHours")));
        Contact(L("WhatsApp support","واٹس ایپ سپورٹ"),wa,"service_chat",async()=>{
            if(!await Launcher.Default.TryOpenAsync(new Uri("https://wa.me/"+wa.TrimStart('+'))))throw new InvalidOperationException(L("WhatsApp could not open.","واٹس ایپ نہیں کھل سکا۔"));
        });
        Back();return Task.CompletedTask;
    }
}

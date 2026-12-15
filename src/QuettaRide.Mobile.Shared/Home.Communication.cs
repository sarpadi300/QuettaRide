using System.Text.Json.Nodes;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;

namespace QuettaRide.Mobile;
public partial class Home
{
    void PendingFare(JsonNode ride)
    {
        var quote = ride["quote"]!;
        long current = (long)quote.Num("fare");
        long version = (long)ride.Num("fareVersion");
        long initial = (long)ride.Num("initialFare");
        var host = new VerticalStackLayout { Spacing = 6, Padding = new Thickness(10, 10) };
        host.Add(new Label
        {
            Text = L("Your offer", "آپ کی پیشکش") + " · " + quote.Str("pickup") + " → " + quote.Str("destination"),
            TextColor = C("#CBD5E1"), FontSize = 12, HorizontalTextAlignment = TextAlignment.Center, MaxLines = 2
        });
        host.Add(FareStepButtons(quote, () => current, fare =>
        {
            current = fare;
            _ = Run(() => UpdateOffer(fare));
        }));
        if (initial > 0 && initial != current)
            host.Add(new Label
            {
                Text = L("First estimate PKR ", "پہلا تخمینہ PKR ") + (initial / 100m).ToString("0.##"),
                TextColor = C("#94A3B8"), FontSize = 12, HorizontalTextAlignment = TextAlignment.Center
            });
        Body.Add(new Border
        {
            Content = host, BackgroundColor = C("#111D32"), Stroke = C("#1E293B"), StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 }
        });

        async Task UpdateOffer(long fare)
        {
            try { await api.Call("customer/trips/" + ride.Str("id") + "/fare", new { version, fare }); }
            finally { await Dashboard(); }
        }
    }

    void FeedbackPopup(JsonNode ride)
    {
        string id = ride.Str("id");
        if (Preferences.Get("skip-rate-" + id, false) || ride["rated"]?.GetValue<bool>() == true) return;
        feedbackOpen = !Partner;
        int stars = 0;
        var picked = new HashSet<string>();
        var dim = new Grid { BackgroundColor = Color.FromRgba(15, 23, 42, 0.55) };
        void ClosePopup()
        {
            feedbackOpen = false;
            Preferences.Set("skip-rate-" + id, true);
            Stage.Clear();
            Stage.IsVisible = false;
            Stage.BackgroundColor = Colors.Transparent;
        }
        var close = new Button { Text = "✕", BackgroundColor = Colors.Transparent, TextColor = C("#6B7280"), WidthRequest = 36, HeightRequest = 36, HorizontalOptions = LayoutOptions.End, Padding = 0 };
        close.Clicked += (_, _) => { ClosePopup(); _ = Run(() => Dashboard()); };
        var starRow = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 6 };
        var starButtons = new List<Button>();
        for (int i = 1; i <= 5; i++)
        {
            int value = i;
            var star = new Button { Text = "☆", FontSize = 32, BackgroundColor = Colors.Transparent, TextColor = C("#D1D5DB"), Padding = 0, WidthRequest = 42, HeightRequest = 42 };
            star.Clicked += (_, _) =>
            {
                stars = value;
                for (int k = 0; k < starButtons.Count; k++)
                {
                    starButtons[k].Text = k < stars ? "★" : "☆";
                    starButtons[k].TextColor = k < stars ? C("#F5B301") : C("#D1D5DB");
                }
            };
            starButtons.Add(star);
            starRow.Add(star);
        }
        var chips = new FlexLayout { Wrap = FlexWrap.Wrap, JustifyContent = FlexJustify.Center, AlignItems = FlexAlignItems.Center };
        void Chip(string english, string urdu, bool bad)
        {
            bool on = false;
            var chip = new Button
            {
                Text = L(english, urdu), TextTransform = TextTransform.None, FontSize = 13, CornerRadius = 16,
                Padding = new Thickness(12, 4), Margin = new Thickness(4), HeightRequest = 34,
                BackgroundColor = bad ? C("#FEF2F2") : C("#ECFDF5"), TextColor = bad ? C("#B91C1C") : C("#166534")
            };
            chip.Clicked += (_, _) =>
            {
                on = !on;
                if (on) picked.Add(english); else picked.Remove(english);
                chip.BackgroundColor = on ? (bad ? C("#FECACA") : C("#86EFAC")) : (bad ? C("#FEF2F2") : C("#ECFDF5"));
            };
            chips.Add(chip);
        }
        if (Partner)
        {
            Chip("Polite", "مہذب", false);
            Chip("On time", "وقت پر", false);
            Chip("Clear pin", "واضح پن", false);
            Chip("Smooth payment", "آسان ادائیگی", false);
            Chip("Respectful", "بااحترام", false);
            Chip("Late pickup", "دیر سے پک اپ", true);
            Chip("Wrong pin", "غلط پن", true);
            Chip("Rude", "بدتمیز", true);
        }
        else
        {
            Chip("Good", "اچھا", false);
            Chip("Polite", "مہذب", false);
            Chip("Careful driving", "احتیاط سے چلانا", false);
            Chip("Decent", "باوقار", false);
            Chip("Satisfied", "مطمئن", false);
            Chip("Bad", "برا", true);
            Chip("Uncareful", "لاپرواہ", true);
            Chip("Overspeed", "تیز رفتاری", true);
        }
        var comment = new Editor
        {
            Placeholder = Partner ? L("Add a comment (optional)...", "اختیاری رائے لکھیں...") : L("Write an optional comment...", "اختیاری رائے لکھیں..."),
            HeightRequest = 80, MaxLength = 400, BackgroundColor = C("#F9FAFB")
        };
        var skip = new Button { Text = L("Skip", "چھوڑیں"), BackgroundColor = C("#E5E7EB"), TextColor = C("#374151"), CornerRadius = 10, TextTransform = TextTransform.None };
        var submit = new Button { Text = L("Submit Feedback", "رائے بھیجیں"), BackgroundColor = C("#16A34A"), TextColor = Colors.White, CornerRadius = 10, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None };
        skip.Clicked += (_, _) => { ClosePopup(); _ = Run(() => Dashboard()); };
        submit.Clicked += (_, _) => _ = Run(async () =>
        {
            int score = stars;
            if (score == 0) score = picked.Any(word => word is "Bad" or "Uncareful" or "Overspeed" or "Late pickup" or "Wrong pin" or "Rude") ? 2 : picked.Count > 0 ? 5 : 0;
            if (score == 0) throw new InvalidOperationException(L("Select a star or a word.", "ستارہ یا لفظ منتخب کریں۔"));
            var note = string.Join(", ", picked);
            if (!string.IsNullOrWhiteSpace(comment.Text)) note = (note.Length > 0 ? note + ". " : "") + comment.Text.Trim();
            if (note.Length > 500) note = note[..500];
            await api.Call((Partner ? "partner" : "customer") + "/trips/" + id + "/rating", new { stars = score, message = note });
            feedbackOpen = false;
            Preferences.Set("skip-rate-" + id, true);
            RideAudio.Play(RideCue.Confirm);
            ClosePopup();
            await Dashboard();
        });
        var buttons = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 10 };
        buttons.Add(skip);
        buttons.Add(submit, 1, 0);
        long fare = (long)ride["quote"].Num("fare");
        string paid = ride["walletPaid"]?.GetValue<bool>() == true ? L("Paid wallet", "والیٹ") : L("Paid Cash", "نقد");
        var card = new Border
        {
            Content = new VerticalStackLayout
            {
                Spacing = 10, Padding = new Thickness(16, 12, 16, 16),
                Children =
                {
                    close,
                    new Label { Text = "✓", FontSize = 28, TextColor = C("#16A34A"), HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = L("Ride Completed!", "سفر مکمل!"), FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = C("#111827"), HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = "PKR " + Rupees(fare) + " · " + paid, FontSize = 13, TextColor = C("#166534"), HorizontalTextAlignment = TextAlignment.Center },
                    starRow,
                    new Label { Text = Partner ? L("How was the customer?", "صارف کیسا تھا؟") : L("How was your ride?", "سفر کیسا رہا؟"), FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = C("#111827"), HorizontalTextAlignment = TextAlignment.Center },
                    chips,
                    comment,
                    buttons
                }
            },
            BackgroundColor = Colors.White, StrokeThickness = 0, Padding = 0, Margin = new Thickness(18, 0),
            VerticalOptions = LayoutOptions.Center, StrokeShape = new RoundRectangle { CornerRadius = 22 }
        };
        dim.Add(card);
        Stage.BackgroundColor = Colors.Transparent;
        Stage.IsVisible = true;
        Stage.Clear();
        Stage.Add(dim);
    }

    Task Funding(string method,string id)
    {
        Start("funding",PaymentLabel(method));
        var instructions=PaymentInstructions(method);
        if(instructions.Length==0)Notice(L("Contact support for current transfer instructions.","موجودہ ہدایات کے لیے سپورٹ سے رابطہ کریں۔"));
        else {Notice(instructions);Text(L("After transfer, submit the reference. Once finance approves the credit, return to the receipt and pay from your wallet.","منتقلی کا حوالہ درج کریں۔ تصدیق پر رسید سے والیٹ کے ذریعے ادائیگی کریں۔"));WalletRequestForm(false,method);}
        Back(()=>Details(id));return Task.CompletedTask;
    }

    string chatId="",chatFingerprint="",chatOperation="",chatPendingText="",chatName="";
    VerticalStackLayout? chatRows;
    Entry? chatInput;
    Button? chatSend;
    async Task OpenChat(string id)
    {
        Start("chat", L("Ride chat", "سفر کی چیٹ"));
        Glass(true);
        if (chatId != id) { chatPendingText = chatOperation = ""; }
        chatId = id;
        chatFingerprint = "";
        JsonNode? ride = null;
        try { ride = await api.Call((Partner ? "partner" : "customer") + "/trips/" + id); } catch (Exception) { }
        string phone = ride?.Str("contact") ?? "";
        if (phone.Length == 0) phone = ride?.Str("passengerPhone") ?? "";
        string name = Partner
            ? (ride?.Str("customerName") is { Length: > 0 } customer ? customer : ride?.Str("passengerName") is { Length: > 0 } passenger ? passenger : L("Customer", "صارف"))
            : (ride?.Str("partner") is { Length: > 0 } riderName ? riderName : L("Rider", "رائیڈر"));
        chatName = name;
        var quote = ride?["quote"];
        string fare = quote == null ? "" : "PKR " + Rupees((long)quote.Num("fare"));
        string where = quote?.Str("destination") ?? "";
        string starsValue = Partner
            ? (ride != null && ride.Num("customerStars") > 0 ? ride.Num("customerStars").ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ★" : "")
            : (ride != null && ride.Num("riderStars") > 0 ? ride.Num("riderStars").ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ★" : "");
        string vehicle = string.Join(" · ", new[] { ride?.Str("vehicle") is { Length: > 0 } kind ? kind : quote?.Str("vehicleType") ?? "", ride?.Str("plate") ?? "" }.Where(part => part.Length > 0));
        var root = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            BackgroundColor = Colors.White
        };
        var head = new Grid
        {
            BackgroundColor = C("#1B8F4A"), Padding = new Thickness(8, 10, 12, 12), ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }
        };
        var closeChat = new Button
        {
            Text = "✕", TextColor = Colors.White, BackgroundColor = C("#DC2626"), BorderColor = Colors.White, BorderWidth = 2,
            CornerRadius = 22, WidthRequest = 44, HeightRequest = 44, Padding = 0, FontSize = 22, FontAttributes = FontAttributes.Bold
        };
        SemanticProperties.SetDescription(closeChat, L("Close chat", "چیٹ بند کریں"));
        closeChat.Clicked += (_, _) => _ = Run(() => Details(id));
        var avatar = new Border
        {
            Content = new Label { Text = name.Length > 0 ? name[..1].ToUpperInvariant() : "Q", TextColor = C("#166534"), FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center },
            BackgroundColor = Colors.White, WidthRequest = 40, HeightRequest = 40, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 20 }
        };
        var titles = new VerticalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center };
        var title = new Label { Text = name, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 16 };
        titles.Add(starsValue.Length > 0 ? new Label { Text = name + "  " + starsValue, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 16 } : title);
        if (vehicle.Length > 0) titles.Add(new Label { Text = vehicle, TextColor = Color.FromRgba(255, 255, 255, 0.9), FontSize = 12 });
        var call = new Button { Text = "☎", TextColor = Colors.White, BackgroundColor = C("#15803D"), CornerRadius = 17, WidthRequest = 34, HeightRequest = 34, Padding = 0, FontSize = 16 };
        var whats = new Button { Text = "W", TextColor = Colors.White, BackgroundColor = C("#16A34A"), CornerRadius = 17, WidthRequest = 34, HeightRequest = 34, Padding = 0, FontAttributes = FontAttributes.Bold, FontSize = 15 };
        call.Clicked += (_, _) => _ = Run(() => Reach(phone, false));
        whats.Clicked += (_, _) => _ = Run(() => Reach(phone, true));
        head.Add(closeChat);
        head.Add(avatar, 1, 0);
        head.Add(titles, 2, 0);
        head.Add(call, 3, 0);
        head.Add(whats, 4, 0);
        root.Add(head);
        string pickupName = quote?.Str("pickup") ?? "";
        string vehicleKind = quote?.Str("vehicleType") ?? ride?.Str("vehicle") ?? "";
        var strip = new Grid
        {
            BackgroundColor = C("#DCFCE7"), Padding = new Thickness(12, 8), ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        strip.Add(new Label
        {
            Text = pickupName.Length > 0 ? L("Pickup: ", "پک اپ: ") + pickupName : (where.Length > 0 ? where : ""),
            TextColor = C("#14532D"), FontSize = 12, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.TailTruncation
        });
        strip.Add(new Label
        {
            Text = (fare.Length > 0 ? fare : "") + (vehicleKind.Length > 0 ? " · " + VehicleName(vehicleKind) : ""),
            TextColor = C("#14532D"), FontSize = 12, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center
        }, 1, 0);
        root.Add(strip, 0, 1);
        chatRows = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12, 12) };
        root.Add(new ScrollView { Content = chatRows }, 0, 2);
        var quick = new HorizontalStackLayout { Spacing = 6, Padding = new Thickness(10, 4) };
        async Task SendText(string message, bool typed)
        {
            message = message.Trim();
            if (message.Length == 0) return;
            string operation = typed ? (chatOperation.Length > 0 ? chatOperation : Guid.NewGuid().ToString()) : Guid.NewGuid().ToString();
            await api.Call("trips/" + id + "/chat", new { operation, text = message });
            if (typed && chatInput != null) chatInput.Text = "";
            chatOperation = chatPendingText = "";
            await RefreshChat();
        }
        foreach (var reply in new[] { L("I am here", "میں یہاں ہوں"), L("Where are you?", "آپ کہاں ہیں؟"), L("Please call me", "مجھے کال کریں"), L("2 mins away", "2 منٹ دور") })
        {
            string text = reply;
            var chip = new Button
            {
                Text = text, TextTransform = TextTransform.None, FontSize = 12, TextColor = C("#166534"),
                BackgroundColor = Colors.White, BorderColor = C("#86EFAC"), BorderWidth = 1, CornerRadius = 14,
                Padding = new Thickness(10, 0), HeightRequest = 32
            };
            chip.Clicked += (_, _) => _ = Run(() => SendText(text, false));
            quick.Add(chip);
        }
        root.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = quick }, 0, 3);
        chatInput = new Entry
        {
            Text = chatPendingText, Placeholder = L("Type a message...", "پیغام لکھیں..."), MaxLength = 500,
            BackgroundColor = Colors.White, TextColor = Colors.Black, PlaceholderColor = C("#64748B")
        };
        PaintEntryInk(chatInput);
        fields.Add(chatInput);
        chatInput.TextChanged += (_, e) => { var text = e.NewTextValue ?? ""; if (text != chatPendingText) { chatOperation = ""; chatPendingText = text; } };
        chatSend = new Button { Text = "➤", TextColor = Colors.White, BackgroundColor = C("#16A34A"), CornerRadius = 20, WidthRequest = 40, HeightRequest = 40, Padding = 0 };
        chatSend.Clicked += (_, _) => _ = Run(() => SendText(chatPendingText, true));
        var composer = new Grid
        {
            Padding = new Thickness(10, 6, 10, 12), ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        composer.Add(new Border { Content = chatInput, Stroke = C("#E5E7EB"), StrokeThickness = 1, Padding = new Thickness(10, 0), BackgroundColor = Colors.White, StrokeShape = new RoundRectangle { CornerRadius = 18 } });
        composer.Add(chatSend, 1, 0);
        root.Add(composer, 0, 4);
        Stage.Add(root);
        await RefreshChat();
    }
    async Task Reach(string phone, bool whatsApp)
    {
        if (string.IsNullOrWhiteSpace(phone))
            throw new InvalidOperationException(L("This ride has no phone number yet.", "اس سفر پر ابھی فون نمبر نہیں۔"));
        if (whatsApp) await OpenWhatsApp(phone);
        else await Dial(phone);
    }

    static void PaintEntryInk(Entry entry)
    {
        entry.TextColor = Colors.Black;
        entry.PlaceholderColor = Color.FromArgb("#64748B");
        entry.BackgroundColor = Colors.White;
#if ANDROID
        void Paint()
        {
            if (entry.Handler?.PlatformView is not Android.Widget.EditText native) return;
            native.SetTextColor(Android.Graphics.Color.Black);
            native.SetHintTextColor(Android.Graphics.Color.ParseColor("#64748B"));
            native.Background = null;
        }
        entry.HandlerChanged += (_, _) => Paint();
        Paint();
#endif
    }

    async Task OpenWhatsApp(string phone)
    {
        var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());
        if (digits.StartsWith("00")) digits = digits[2..];
        else if (digits.StartsWith('0') && digits.Length >= 10) digits = "92" + digits[1..];
        if (digits.Length < 10)
            throw new InvalidOperationException(L("This number cannot open WhatsApp.", "یہ نمبر واٹس ایپ نہیں کھول سکتا۔"));
        foreach (var target in new[] { "whatsapp://send?phone=" + digits, "https://api.whatsapp.com/send?phone=" + digits, "https://wa.me/" + digits })
            if (await Launcher.Default.TryOpenAsync(new Uri(target))) return;
        throw new InvalidOperationException(L("WhatsApp is not installed on this phone.", "اس فون پر واٹس ایپ موجود نہیں۔"));
    }

    async Task RefreshChat()
    {
        string id = chatId;
        var data = await api.Call("trips/" + id + "/chat");
        if (screen != "chat" || chatId != id || chatRows == null) return;
        var signature = data.ToJsonString();
        if (signature == chatFingerprint) return;
        chatFingerprint = signature;
        chatRows.Clear();
        var messages = data["messages"]!.AsArray();
        if (messages.Count == 0) chatRows.Add(new Label { Text = L("No messages yet.", "ابھی کوئی پیغام نہیں۔"), TextColor = C("#9CA3AF"), HorizontalTextAlignment = TextAlignment.Center });
        foreach (var m in messages.OfType<JsonNode>())
        {
            bool mine = m["mine"]?.GetValue<bool>() == true;
            var bubble = new Border
            {
                Padding = new Thickness(12, 8), StrokeThickness = 0, MaximumWidthRequest = 260,
                BackgroundColor = mine ? C("#1FA855") : C("#F3F4F6"),
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(mine ? 16 : 4, 16, 16, mine ? 4 : 16) },
                Content = new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label { Text = m.Str("text"), TextColor = mine ? Colors.White : Colors.Black, FontSize = 15 },
                        new Label { Text = TripDate(m.Str("created")) + (mine ? "  ✓✓" : ""), TextColor = mine ? Color.FromRgba(255, 255, 255, 0.85) : C("#6B7280"), FontSize = 11, HorizontalTextAlignment = mine ? TextAlignment.End : TextAlignment.Start }
                    }
                }
            };
            if (mine) { bubble.HorizontalOptions = LayoutOptions.End; chatRows.Add(bubble); }
            else
            {
                var row = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Start };
                row.Add(new Border
                {
                    Content = new Label { Text = chatName.Length > 0 ? chatName[..1].ToUpperInvariant() : "Q", FontSize = 12, TextColor = C("#166534"), HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center },
                    BackgroundColor = C("#DCFCE7"), WidthRequest = 28, HeightRequest = 28, StrokeThickness = 0, VerticalOptions = LayoutOptions.End,
                    StrokeShape = new RoundRectangle { CornerRadius = 14 }
                });
                row.Add(bubble);
                chatRows.Add(row);
            }
        }
        bool open = data["canSend"]!.GetValue<bool>();
        chatInput!.IsEnabled = chatSend!.IsEnabled = open;
        if (!open) chatRows.Add(new Label { Text = L("This ride has ended. Chat is closed.", "سفر ختم ہو گیا ہے۔ چیٹ بند ہے۔"), TextColor = C("#6B7280"), HorizontalTextAlignment = TextAlignment.Center });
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
        Contact(L("WhatsApp support","واٹس ایپ سپورٹ"),wa,"service_chat",()=>OpenWhatsApp(wa));
        Back();return Task.CompletedTask;
    }
}

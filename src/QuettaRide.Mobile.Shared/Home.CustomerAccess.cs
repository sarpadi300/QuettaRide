using System.Text.Json.Nodes;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Controls.Shapes;

namespace QuettaRide.Mobile;

public partial class Home
{
    Entry MobileNumberField()
    {
        var number = Field(L("Mobile number", "موبائل نمبر"), PakistanLocalDigits(phone), Keyboard.Numeric);
        number.Placeholder = "3001234567";
        number.MaxLength = 16;
        return number;
    }

    static string PakistanLocalDigits(string? raw)
    {
        var digits = System.Text.RegularExpressions.Regex.Replace(raw ?? "", @"\D", "");
        if (digits.StartsWith("0092")) digits = digits[4..];
        if (digits.StartsWith("92") && digits.Length >= 3 && digits[2] == '3') digits = digits[2..];
        else if (digits.StartsWith("92") && digits.Length > 10) digits = digits[2..];
        if (digits.StartsWith("0") && digits.Length > 1) digits = digits[1..];
        if (digits.Length > 10) digits = digits[..10];
        return digits;
    }

    static bool PakistanReady(string? raw)
    {
        var local = PakistanLocalDigits(raw);
        return local.Length == 10 && local[0] == '3';
    }

    void HoldUntilPakistanNumber(Entry entry, params Button[] gates)
    {
        void Apply()
        {
            var local = PakistanLocalDigits(entry.Text);
            if ((entry.Text ?? "") != local)
            {
                entry.Text = local;
                return;
            }
            var ready = local.Length == 10 && local[0] == '3';
            foreach (var gate in gates)
            {
                gate.IsEnabled = ready;
                gate.Opacity = ready ? 1 : 0.42;
            }
        }
        entry.TextChanged += (_, _) => Apply();
        Apply();
    }

    string ReadMobileNumber(Entry field)
    {
        var local = PakistanLocalDigits(field.Text);
        if (local.Length == 10 && local[0] == '3') return "+92" + local;
        field.Focus();
        throw new Exception(L("Enter the 10 digits after +92, for example 3001234567.", "پلس 92 کے بعد 10 ہندسے درج کریں، مثلاً 3001234567۔"));
    }

    Entry CustomerPassword(string label)
    {
        var password = Field(label);
        password.IsPassword = true;
        password.MaxLength = 128;
        return password;
    }

    string ReadNewPassword(Entry entry)
    {
        if (entry.Text is { Length: >= 8 } value && !string.IsNullOrWhiteSpace(value)) return value;
        entry.Focus();
        throw new Exception(L("Use at least 8 characters for your password.", "پاس ورڈ کم از کم 8 حروف کا رکھیں۔"));
    }

    void CustomerLogin(bool signup)
    {
        if (signup) SignUpForm();
        else SignWelcome();
    }

    void SignWelcome()
    {
        Start("login", L("Sign in", "سائن ان کریں"));
        ScenicSheet(out var sheet);
        sheet.Add(ScenicTitle(L("Welcome back", "خوش آمدید")));
        sheet.Add(ScenicNote(L("Rides and deliveries across Quetta.", "کوئٹہ میں سواری اور ترسیل۔")));
        sheet.Add(ScenicCaption(L("Mobile number", "موبائل نمبر")));
        var number = ScenicPhone(phone, out var box);
        sheet.Add(box);
        Task Next()
        {
            phone = ReadMobileNumber(number);
            SignPassword();
            return Task.CompletedTask;
        }
        number.Completed += (_, _) => { if (PakistanReady(number.Text)) _ = Run(Next); };
        var next = ScenicGold(L("Next", "آگے"), Next);
        sheet.Add(next);
        HoldUntilPakistanNumber(number, next);
        sheet.Add(ScenicSwap(L("Don't have an account?", "اکاؤنٹ نہیں ہے؟"), L("Sign up", "سائن اپ"), () => { SignUpForm(); return Task.CompletedTask; }));
        ConnectionLink(sheet, () => SignWelcome());
    }

    void SignPassword()
    {
        Start("login", L("Welcome back", "خوش آمدید"));
        ScenicSheet(out var sheet);
        sheet.Add(ScenicTitle(L("Welcome back", "خوش آمدید")));
        var phonePill = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            Padding = new Thickness(12, 8), BackgroundColor = Partner ? C("#080E1A") : C("#F8FAFC")
        };
        var phoneText = new Label { Text = phone, FontSize = 15, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        if (Partner) phoneText.TextColor = C("#E2E8F0");
        else phoneText.SetAppThemeColor(Label.TextColorProperty, C("#111827"), C("#F8FAFC"));
        var change = new Button
        {
            Text = L("Change", "تبدیل"), TextColor = C("#4ADE80"), BackgroundColor = Color.FromRgba(34, 197, 94, 0.15),
            FontSize = 12, FontAttributes = FontAttributes.Bold, CornerRadius = 12, HeightRequest = 30, Padding = new Thickness(10, 0),
            TextTransform = TextTransform.None
        };
        change.Clicked += (_, _) => _ = Run(() => { SignWelcome(); return Task.CompletedTask; });
        phonePill.Add(phoneText);
        phonePill.Add(change, 1, 0);
        sheet.Add(new Border
        {
            Content = phonePill, BackgroundColor = Partner ? C("#080E1A") : Colors.Transparent,
            Stroke = Partner ? C("#1E293B") : C("#E5E7EB"), StrokeThickness = 1, Padding = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 }
        });
        sheet.Add(ScenicCaption(L("Password", "پاس ورڈ")));
        var password = ScenicSecret(L("Password", "پاس ورڈ"), out var box);
        sheet.Add(box);
        var forgot = new Button
        {
            Text = L("Forgot password?", "پاس ورڈ بھول گئے؟"), TextColor = C("#C4922E"), BackgroundColor = Colors.Transparent,
            FontAttributes = FontAttributes.Bold, HorizontalOptions = LayoutOptions.End, Padding = new Thickness(0, 0),
            TextTransform = TextTransform.None
        };
        forgot.Clicked += (_, _) => _ = Run(() => { ForgotPassword(); return Task.CompletedTask; });
        sheet.Add(forgot);
        async Task Submit()
        {
            var value = password.Text ?? "";
            if (value.Length == 0) { password.Focus(); throw new Exception(L("Enter your password.", "اپنا پاس ورڈ درج کریں۔")); }
            if (showConnection && serverDraft.Length > 0) api.SetAddress(serverDraft);
            var session = await api.Call(Partner ? "auth/partner/login" : "auth/customer/login", new { phone, password = value });
            await api.Save(session);
            password.Text = "";
            Start("loading", L("Preparing your ride...", "آپ کی سواری تیار ہو رہی ہے..."));
            await Dashboard();
        }
        password.Completed += (_, _) => _ = Run(Submit);
        sheet.Add(ScenicGold(L("Sign in", "سائن ان کریں"), Submit));
        if (!Partner)
            sheet.Add(ScenicLine(L("Sign in via SMS (OTP)", "ایس ایم ایس سے سائن ان کریں"), () => { PhoneLogin(); return Task.CompletedTask; }));
        sheet.Add(ScenicSwap(L("Don't have an account?", "اکاؤنٹ نہیں ہے؟"), L("Sign up", "سائن اپ"), () => { SignUpForm(); return Task.CompletedTask; }));
    }

    void SignUpForm()
    {
        Start("signup", L("Sign up", "سائن اپ کریں"));
        ScenicSheet(out var sheet, !Partner);
        sheet.Add(ScenicTitle(Partner ? L("Create Rider Account", "رائیڈر اکاؤنٹ بنائیں") : L("Create an account", "اکاؤنٹ بنائیں")));
        sheet.Add(ScenicNote(Partner
            ? L("Register to start earning in Quetta", "کوئٹہ میں کمائی شروع کرنے کے لیے رجسٹر ہوں")
            : L("Enter your details to start riding & delivering", "سواری اور ترسیل شروع کرنے کے لیے تفصیل درج کریں")));
        sheet.Add(ScenicCaption(L("Full name", "پورا نام")));
        var name = ScenicInput(L("Full name", "پورا نام"), "", Keyboard.Default, false, out var nameBox);
        sheet.Add(nameBox);
        sheet.Add(ScenicCaption(L("Mobile number", "موبائل نمبر")));
        var number = ScenicPhone(phone, out var phoneBox);
        sheet.Add(phoneBox);
        var password = ScenicSecret(L("Password", "پاس ورڈ"), out var passBox);
        var confirm = ScenicSecret(L("Confirm password", "پاس ورڈ دوبارہ"), out var confirmBox);
        if (Partner)
        {
            var passRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
            var left = new VerticalStackLayout { Spacing = 4 };
            left.Add(ScenicCaption(L("Password", "پاس ورڈ")));
            left.Add(passBox);
            var right = new VerticalStackLayout { Spacing = 4 };
            right.Add(ScenicCaption(L("Confirm", "دوبارہ")));
            right.Add(confirmBox);
            passRow.Add(left);
            passRow.Add(right, 1, 0);
            sheet.Add(passRow);
        }
        else
        {
            sheet.Add(ScenicCaption(L("Password", "پاس ورڈ")));
            sheet.Add(passBox);
            sheet.Add(ScenicCaption(L("Confirm password", "پاس ورڈ دوبارہ")));
            sheet.Add(confirmBox);
        }
        Entry? mail = null, card = null, plate = null;
        string vehicleKind = "Bike";
        if (Partner)
        {
            mail = ScenicInput("name@example.com", "", Keyboard.Email, false, out var mailBox);
            mail.MaxLength = 254;
            card = ScenicInput("XXXXX-XXXXXXX-X", "", Keyboard.Numeric, false, out var cardBox);
            card.MaxLength = 15;
            MaskCnic(card);
            var idRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
            var mailCol = new VerticalStackLayout { Spacing = 4 };
            mailCol.Add(ScenicCaption(L("Email", "ای میل")));
            mailCol.Add(mailBox);
            var cardCol = new VerticalStackLayout { Spacing = 4 };
            cardCol.Add(ScenicCaption(L("CNIC number", "شناختی کارڈ نمبر")));
            cardCol.Add(cardBox);
            idRow.Add(mailCol);
            idRow.Add(cardCol, 1, 0);
            sheet.Add(idRow);
            sheet.Add(ScenicCaption(L("Select your vehicle type", "گاڑی کی قسم")));
            var vehicleRow = new FlexLayout { Wrap = FlexWrap.Wrap, JustifyContent = FlexJustify.Start };
            string VehicleLabel(string kind) => kind switch
            {
                "CarBusiness" => L("Car Business", "کار بزنس"),
                "Cargo" => L("Cargo", "کارگو"),
                "Rickshaw" => L("Rickshaw", "رکشہ"),
                _ => kind
            };
            foreach (var kind in new[] { "Bike", "Rickshaw", "Car", "CarBusiness", "Cargo" })
            {
                var choice = kind;
                bool on = choice == vehicleKind;
                var chip = new Button
                {
                    Text = VehicleLabel(choice), TextTransform = TextTransform.None, FontSize = 12, CornerRadius = 16,
                    Padding = new Thickness(10, 2), Margin = new Thickness(0, 0, 6, 6), HeightRequest = 34,
                    BackgroundColor = on ? C("#EAB308") : C("#080E1A"),
                    TextColor = on ? C("#080E1A") : C("#CBD5E1"),
                    BorderColor = on ? C("#EAB308") : C("#334155"), BorderWidth = 1
                };
                chip.Clicked += (_, _) =>
                {
                    vehicleKind = choice;
                    foreach (var child in vehicleRow.Children.OfType<Button>())
                    {
                        child.BackgroundColor = C("#080E1A");
                        child.TextColor = C("#CBD5E1");
                        child.BorderColor = C("#334155");
                    }
                    chip.BackgroundColor = C("#EAB308");
                    chip.TextColor = C("#080E1A");
                    chip.BorderColor = C("#EAB308");
                };
                vehicleRow.Add(chip);
            }
            sheet.Add(vehicleRow);
            sheet.Add(ScenicCaption(L("Vehicle registration, if you have it", "رجسٹریشن، اگر ہو")));
            plate = ScenicInput(L("Registration", "رجسٹریشن"), "", Keyboard.Default, false, out var plateBox);
            plate.MaxLength = 24;
            sheet.Add(plateBox);
        }
        bool agreed = false;
        var agree = new Button
        {
            Text = "☐  " + L("I agree to the Terms of Service and Privacy Policy", "میں شرائط اور رازداری کی پالیسی سے متفق ہوں"),
            BackgroundColor = Colors.Transparent, TextColor = C("#374151"), FontSize = 13,
            HorizontalOptions = LayoutOptions.Start, Padding = new Thickness(0, 4), TextTransform = TextTransform.None
        };
        if (Partner) agree.TextColor = C("#CBD5E1");
        agree.Clicked += (_, _) =>
        {
            agreed = !agreed;
            agree.Text = (agreed ? "☑  " : "☐  ") + L("I agree to the Terms of Service and Privacy Policy", "میں شرائط اور رازداری کی پالیسی سے متفق ہوں");
        };
        sheet.Add(agree);
        var links = new HorizontalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.Start };
        void OpenDoc(string label, string url)
        {
            var link = new Button
            {
                Text = label, TextColor = C("#C4922E"), BackgroundColor = Colors.Transparent, FontSize = 13,
                Padding = new Thickness(0, 0), FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None
            };
            link.Clicked += async (_, _) =>
            {
                try { await Launcher.Default.OpenAsync(url); }
                catch (Exception) { Feedback(L("The page could not be opened.", "صفحہ نہیں کھل سکا۔"), true); }
            };
            links.Add(link);
        }
        OpenDoc(L("Terms", "شرائط"), "https://ride.sarpadi.com/p/terms");
        links.Add(new Label { Text = "·", FontSize = 13, TextColor = C("#4B5563"), VerticalOptions = LayoutOptions.Center });
        OpenDoc(L("Privacy", "رازداری"), "https://ride.sarpadi.com/p/privacy");
        sheet.Add(links);
        async Task Submit()
        {
            var person = (name.Text ?? "").Trim();
            if (person.Length < 2) { name.Focus(); throw new Exception(L("Enter your full name.", "اپنا پورا نام درج کریں۔")); }
            phone = ReadMobileNumber(number);
            var value = ReadNewPassword(password);
            if ((confirm.Text ?? "") != value) { confirm.Focus(); throw new Exception(L("The two passwords do not match.", "دونوں پاس ورڈ ایک جیسے نہیں۔")); }
            if (!agreed) throw new Exception(L("Please agree to the Terms of Service and Privacy Policy.", "براہ کرم شرائط اور رازداری کی پالیسی سے اتفاق کریں۔"));
            if (showConnection && serverDraft.Length > 0) api.SetAddress(serverDraft);
            JsonNode session;
            try
            {
                session = Partner
                    ? await api.Call("auth/partner/signup", new { phone, password = value, name = person, email = mail?.Text ?? "", cnic = card?.Text ?? "", vehicle = vehicleKind, plate = plate?.Text ?? "" })
                    : await api.Call("auth/customer/signup", new { phone, password = value, name = person });
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Conflict && ex.Message.Contains("already", StringComparison.OrdinalIgnoreCase))
            {
                NumberTaken();
                return;
            }
            await api.Save(session);
            password.Text = confirm.Text = "";
            if (Partner)
            {
                Start("loading", L("Waiting for approval", "منظوری کا انتظار"));
                await Dashboard();
                return;
            }
            CustomerAccountDetails();
        }
        name.ReturnType = ReturnType.Next;
        name.Completed += (_, _) => number.Focus();
        password.Completed += (_, _) => confirm.Focus();
        confirm.Completed += (_, _) => { if (PakistanReady(number.Text)) _ = Run(Submit); };
        var signup = ScenicDark(L("Sign up", "سائن اپ"), Submit);
        signup.HeightRequest = 46;
        foreach (var entry in fields) entry.HeightRequest = 42;
        sheet.Add(signup);
        HoldUntilPakistanNumber(number, signup);
        sheet.Add(ScenicSwap(L("Already have an account?", "پہلے سے اکاؤنٹ ہے؟"), L("Sign in", "سائن ان"), () => { SignWelcome(); return Task.CompletedTask; }));
        ConnectionLink(sheet, SignUpForm);
    }

    void NumberTaken()
    {
        Start("signup", L("Sign in", "سائن ان کریں"));
        ScenicSheet(out var sheet);
        sheet.Add(ScenicTitle(L("This number already has an account", "یہ نمبر پہلے سے رجسٹرڈ ہے")));
        sheet.Add(ScenicNote(L("Sign in, or reset the password if you forgot it.", "سائن ان کریں، یا پاس ورڈ بھول گئے ہیں تو اسے دوبارہ بنائیں۔")));
        sheet.Add(new Label { Text = phone, FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = C("#1F2937"), Margin = new Thickness(2, 4, 0, 8) });
        sheet.Add(ScenicGold(L("Sign in", "سائن ان کریں"), () => { SignPassword(); return Task.CompletedTask; }));
        sheet.Add(ScenicLine(L("Forgot password?", "پاس ورڈ بھول گئے؟"), () => { ForgotPassword(); return Task.CompletedTask; }));
        if (!Partner)
            sheet.Add(ScenicLine(L("Sign in via SMS (OTP)", "ایس ایم ایس سے سائن ان کریں"), () => { PhoneLogin(); return Task.CompletedTask; }));
        sheet.Add(ScenicSwap(L("Not your number?", "یہ آپ کا نمبر نہیں؟"), L("Use a different number", "دوسرا نمبر"), () => { SignUpForm(); return Task.CompletedTask; }));
    }

    Entry ScenicPhone(string value, out View box)
    {
        var entry = new Entry
        {
            Text = PakistanLocalDigits(value), Placeholder = "3001234567", FontSize = 16, HeightRequest = Partner ? 40 : 48,
            BackgroundColor = Colors.Transparent, Keyboard = Keyboard.Numeric, MaxLength = 16, FlowDirection = FlowDirection.LeftToRight
        };
        if (Partner) { entry.TextColor = Colors.White; entry.PlaceholderColor = C("#64748B"); }
        else
        {
            entry.TextColor = C("#111827");
            entry.PlaceholderColor = C("#9CA3AF");
            entry.SetAppThemeColor(Entry.TextColorProperty, C("#111827"), Colors.White);
            entry.SetAppThemeColor(Entry.PlaceholderColorProperty, C("#9CA3AF"), C("#94A3B8"));
        }
        var prefix = new Label { Text = "🇵🇰  +92", FontSize = 15, TextColor = Partner ? C("#4ADE80") : C("#1F2937"), VerticalOptions = LayoutOptions.Center };
        if (!Partner) prefix.SetAppThemeColor(Label.TextColorProperty, C("#1F2937"), C("#4ADE80"));
        var line = new BoxView { WidthRequest = 1, Color = C("#E5E7EB"), Margin = new Thickness(10, 12) };
        var row = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            Padding = new Thickness(14, 0, 8, 0)
        };
        row.Add(prefix);
        row.Add(line, 1, 0);
        row.Add(entry, 2, 0);
        box = ScenicFrame(row);
        fields.Add(entry);
        return entry;
    }

    void ConnectionLink(VerticalStackLayout sheet, Action again)
    {
        if (showConnection)
        {
            var host = ScenicInput(L("API server", "اے پی آئی سرور"), serverDraft.Length > 0 ? serverDraft : api.Address, Keyboard.Url, false, out var hostBox);
            host.TextChanged += (_, e) => serverDraft = e.NewTextValue ?? "";
            sheet.Add(hostBox);
        }
        else sheet.Add(ScenicLine(L("Connection settings", "کنکشن کی ترتیبات"), () => { showConnection = true; again(); return Task.CompletedTask; }));
    }

    internal static string FormatCnic(string? raw)
    {
        var digits = new string((raw ?? "").Where(char.IsDigit).Take(13).ToArray());
        if (digits.Length <= 5) return digits;
        if (digits.Length <= 12) return digits[..5] + "-" + digits[5..];
        return digits[..5] + "-" + digits[5..12] + "-" + digits[12..];
    }

    void MaskCnic(Entry entry)
    {
        entry.Keyboard = Keyboard.Telephone;
        entry.IsSpellCheckEnabled = false;
        entry.IsTextPredictionEnabled = false;
        entry.MaxLength = 15;
#if ANDROID
        void Hook()
        {
            if (entry.Handler?.PlatformView is not Android.Widget.EditText native) return;
            if (native.Tag is CnicWatcher) return;
            var watcher = new CnicWatcher(native);
            native.Tag = watcher;
            native.AddTextChangedListener(watcher);
        }
        entry.HandlerChanged += (_, _) => Hook();
        Hook();
#else
        entry.Unfocused += (_, _) =>
        {
            var text = FormatCnic(entry.Text);
            if ((entry.Text ?? "") == text) return;
            try { entry.Text = text; } catch (Exception) { }
        };
#endif
    }

    void CustomerAccountDetails()
    {
        Start("accountdetails", L("Secure your account", "اپنا اکاؤنٹ محفوظ کریں"));
        ScenicSheet(out var sheet);
        sheet.Add(ScenicTitle(L("Secure your account", "اپنا اکاؤنٹ محفوظ کریں")));
        sheet.Add(ScenicNote(L("Add the CNIC and email of this number. They are how you reset a forgotten password.", "شناختی کارڈ اور ای میل درج کریں۔ بھولا ہوا پاس ورڈ انہی سے دوبارہ بنے گا۔")));
        sheet.Add(ScenicCaption(L("CNIC number", "شناختی کارڈ نمبر")));
        var cnic = ScenicInput("XXXXX-XXXXXXX-X", "", Keyboard.Numeric, false, out var cnicBox);
        cnic.MaxLength = 15;
        MaskCnic(cnic);
        sheet.Add(cnicBox);
        sheet.Add(ScenicCaption(L("Email", "ای میل")));
        var email = ScenicInput("name@example.com", "", Keyboard.Email, false, out var emailBox);
        email.MaxLength = 254;
        sheet.Add(emailBox);
        cnic.ReturnType = ReturnType.Next;
        cnic.Completed += (_, _) => email.Focus();
        async Task Save()
        {
            await api.Call("customer/account-details", new { cnic = cnic.Text ?? "", email = email.Text ?? "" });
            Start("loading", L("Opening ride booking", "بکنگ کھل رہی ہے"));
            await Dashboard();
        }
        email.Completed += (_, _) => _ = Run(Save);
        sheet.Add(ScenicGold(L("Save and book a ride", "محفوظ کریں اور سواری بک کریں"), Save));
        sheet.Add(ScenicSwap("", L("Sign out", "سائن آؤٹ"), async () => { await api.Call("auth/logout", new { }); EndSession(); }));
    }

    string shownResetCode = "";

    void ForgotPassword() => CustomerRecovery(false);

    void CustomerRecovery(bool hasCode)
    {
        if (hasCode && shownResetCode.Length == 4) ShowResetCode(shownResetCode);
        else AskOwner();
    }

    void AskOwner()
    {
        Start("recovery", L("Reset your password", "پاس ورڈ دوبارہ بنائیں"));
        ScenicSheet(out var sheet);
        sheet.Add(ScenicTitle(L("Reset your password", "پاس ورڈ دوبارہ بنائیں")));
        sheet.Add(ScenicNote(L("Enter the mobile number, email and CNIC saved on that account.", "اسی نمبر کا ای میل اور شناختی کارڈ درج کریں۔")));
        sheet.Add(ScenicCaption(L("Mobile number", "موبائل نمبر")));
        var number = ScenicPhone(phone, out var phoneBox);
        sheet.Add(phoneBox);
        sheet.Add(ScenicCaption(L("Email", "ای میل")));
        var email = ScenicInput("name@example.com", "", Keyboard.Email, false, out var emailBox);
        email.MaxLength = 254;
        sheet.Add(emailBox);
        sheet.Add(ScenicCaption(L("CNIC number", "شناختی کارڈ نمبر")));
        var cnic = ScenicInput("XXXXX-XXXXXXX-X", "", Keyboard.Numeric, false, out var cnicBox);
        cnic.MaxLength = 15;
        MaskCnic(cnic);
        sheet.Add(cnicBox);
        async Task Confirm()
        {
            phone = ReadMobileNumber(number);
            var result = await api.Call(Partner ? "auth/partner/owner-code" : "auth/customer/owner-code", new { phone, email = email.Text ?? "", cnic = cnic.Text ?? "" });
            shownResetCode = result.Str("code");
            if (shownResetCode.Length != 4) throw new Exception(L("The reset code did not arrive. Try again.", "کوڈ نہیں ملا۔ دوبارہ کوشش کریں۔"));
            ShowResetCode(shownResetCode);
        }
        cnic.Completed += (_, _) => { if (PakistanReady(number.Text)) _ = Run(Confirm); };
        var confirmOwner = ScenicGold(L("Confirm and show code", "تصدیق کریں اور کوڈ دیکھیں"), Confirm);
        sheet.Add(confirmOwner);
        HoldUntilPakistanNumber(number, confirmOwner);
        sheet.Add(ScenicSwap(L("Remembered it?", "پاس ورڈ یاد آگیا؟"), L("Sign in", "سائن ان"), () => { SignPassword(); return Task.CompletedTask; }));
    }

    void ShowResetCode(string code)
    {
        Start("reset", L("Reset your password", "پاس ورڈ دوبارہ بنائیں"));
        ScenicSheet(out var sheet);
        sheet.Add(ScenicTitle(L("Your code", "آپ کا کوڈ")));
        sheet.Add(ScenicNote(L("Type these 4 digits, then choose a new password. The code lasts 10 minutes.", "یہ 4 ہندسے لکھیں، پھر نیا پاس ورڈ رکھیں۔ کوڈ 10 منٹ کے لیے ہے۔")));
        sheet.Add(new Label
        {
            Text = code, FontSize = 40, FontAttributes = FontAttributes.Bold, TextColor = C("#C4922E"),
            CharacterSpacing = 10, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 4)
        });
        sheet.Add(ScenicCaption(L("Enter the code", "کوڈ درج کریں")));
        var typed = ScenicInput("0000", "", Keyboard.Numeric, false, out var codeBox);
        typed.MaxLength = 4;
        sheet.Add(codeBox);
        sheet.Add(ScenicCaption(L("New password", "نیا پاس ورڈ")));
        var password = ScenicSecret(L("New password", "نیا پاس ورڈ"), out var passBox);
        sheet.Add(passBox);
        sheet.Add(ScenicCaption(L("Confirm password", "پاس ورڈ دوبارہ")));
        var confirm = ScenicSecret(L("Confirm password", "پاس ورڈ دوبارہ"), out var confirmBox);
        sheet.Add(confirmBox);
        async Task Save()
        {
            if ((typed.Text ?? "") != code) { typed.Focus(); throw new Exception(L("Type the 4-digit code shown above.", "اوپر دیا گیا 4 ہندسوں کا کوڈ لکھیں۔")); }
            var value = ReadNewPassword(password);
            if ((confirm.Text ?? "") != value) { confirm.Focus(); throw new Exception(L("The two passwords do not match.", "دونوں پاس ورڈ ایک جیسے نہیں۔")); }
            await api.Call(Partner ? "auth/partner/reset" : "auth/customer/reset", new { phone, code, password = value });
            shownResetCode = "";
            SignPassword();
            Feedback(L("Password updated. Sign in with your new password.", "پاس ورڈ تبدیل ہو گیا۔ نئے پاس ورڈ سے سائن ان کریں۔"));
        }
        confirm.Completed += (_, _) => _ = Run(Save);
        sheet.Add(ScenicGold(L("Save new password", "نیا پاس ورڈ محفوظ کریں"), Save));
        sheet.Add(ScenicLine(L("Check the details again", "تفصیل دوبارہ دیکھیں"), () => { shownResetCode = ""; CustomerRecovery(false); return Task.CompletedTask; }));
    }
}

#if ANDROID
sealed class CnicWatcher : Java.Lang.Object, Android.Text.ITextWatcher
{
    readonly Android.Widget.EditText field;
    bool busy;
    public CnicWatcher(Android.Widget.EditText field) => this.field = field;
    public void BeforeTextChanged(Java.Lang.ICharSequence? s, int start, int count, int after) { }
    public void OnTextChanged(Java.Lang.ICharSequence? s, int start, int before, int count) { }
    public void AfterTextChanged(Android.Text.IEditable? editable)
    {
        if (busy || editable == null) return;
        var now = editable.ToString();
        if (Home.FormatCnic(now) == now) return;
        busy = true;
        field.Post(() =>
        {
            bool removed = false;
            try
            {
                var current = field.Text ?? "";
                var formatted = Home.FormatCnic(current);
                if (formatted == current) return;
                field.RemoveTextChangedListener(this);
                removed = true;
                field.SetText(formatted, Android.Widget.TextView.BufferType.Normal);
                int end = Math.Min(formatted.Length, field.Text?.Length ?? 0);
                if (end >= 0) field.SetSelection(end);
            }
            catch (Exception) { }
            finally
            {
                if (removed) field.AddTextChangedListener(this);
                busy = false;
            }
        });
    }
}
#endif

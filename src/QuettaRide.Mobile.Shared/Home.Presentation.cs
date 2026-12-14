using System.Text.Json.Nodes;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;

namespace QuettaRide.Mobile;

public partial class Home
{
    static Color C(string value) => Color.FromArgb(value);

    static void Ink(Label label, string light, string dark) =>
        label.SetAppThemeColor(Label.TextColorProperty, C(light), C(dark));

    static Label Copy(string value, double size = 16, bool bold = false) => new()
    {
        Text = value,
        FontSize = size,
        FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
        VerticalOptions = LayoutOptions.Center
    };

    static Border Panel(View content, double padding = 16, double radius = 18)
    {
        var panel = new Border
        {
            Content = content,
            Padding = padding,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = radius }
        };
        panel.SetAppThemeColor(BackgroundColorProperty, C("#ffffff"), C("#19212d"));
        panel.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(C("#d2ddeb")), new SolidColorBrush(C("#3c4656")));
        return panel;
    }

    readonly List<Entry> fields = [];
    string currentTitle = "";
    Func<Task>? backTarget;
    Brush? savedTopBar;
    bool deskDark;

    void UsePartnerDesk(bool on)
    {
        if (on)
        {
            savedTopBar ??= TopBar.Background;
            TopBar.Background = new SolidColorBrush(C("#0B1220"));
            BrandRole.TextColor = C("#22C55E");
            BackgroundColor = C("#0B1220");
            PageScroll.BackgroundColor = C("#0B1220");
            deskDark = true;
            return;
        }
        if (!deskDark) return;
        if (savedTopBar != null) TopBar.Background = savedTopBar;
        BrandRole.TextColor = C("#CCD4E1");
        ClearValue(BackgroundColorProperty);
        PageScroll.ClearValue(BackgroundColorProperty);
        deskDark = false;
    }

    void Start(string view, string title)
    {
        placeSearch?.Close();
        placeSearch = null;
        UsePartnerDesk(false);
        bool changed = screen != view || title != currentTitle;
        animateWelcome = changed;
        screen = view;
        currentTitle = title;
        backTarget = null;
        fields.Clear();
        Body.Clear();
        Body.Spacing = 14;
        Glass(false);
        var heading = Copy(title, 29, true);
        heading.LineHeight = 1.12;
        heading.Margin = new Thickness(0, 0, 0, 3);
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        bool auth = view is "login" or "signup" or "recovery" or "reset" or "code" or "accountdetails" or "smslogin";
        bool bare = auth || view == "loading" || (!Partner && view is "home" or "search" or "quote" or "bookings" or "stops");
        if (!bare) Body.Add(heading);
        MenuButton.IsVisible=api.LoggedIn && view is not ("accountdetails" or "loading");
        Drawer.IsVisible=false;
        Feedback("");
        Tabs.IsVisible = MenuButton.IsVisible && view is not ("login" or "code");
        bool inHistory = view == "history" || view == "detail" && detailFromHistory;
        bool accountTab = view is "profile" or "partnerfile" or "bidding" or "about";
        StyleTab(RideTab, !inHistory && !accountTab);
        StyleTab(HistoryTab, inHistory);
        StyleTab(AccountTab, accountTab);
        if (changed)
        {
            EnterPage();
            Dispatcher.Dispatch(() => _ = PageScroll.ScrollToAsync(0, 0, false));
        }
        if (view == "loading") OpeningRide(title);
        PaintOfferDeck();
    }

    static void StyleTab(Button tab, bool selected)
    {
        tab.SetAppThemeColor(BackgroundColorProperty, C(selected ? "#DBEAFE" : "#ffffff"), C(selected ? "#29466C" : "#142033"));
        tab.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty, C(selected ? "#183E73" : "#424d5e"), C(selected ? "#f1f6fd" : "#c7ced8"));
        SemanticProperties.SetDescription(tab, selected ? tab.Text + (Preferences.Get("urdu", false) ? "، منتخب" : ", selected") : tab.Text);
    }

    void Feedback(string message, bool error = false)
    {
        bool changed = Status.Text != message;
        Spinner.IsRunning = Spinner.IsVisible = false;
        MessageBar.IsVisible = !string.IsNullOrEmpty(message);
        Status.Text = message;
        MessageBar.SetAppThemeColor(BackgroundColorProperty, C(error ? "#FCE9E3" : "#e0e6ef"), C(error ? "#532F2B" : "#2d3747"));
        Ink(Status, error ? "#812D22" : "#192e4e", error ? "#FFDCD3" : "#d8e4f7");
        if (error && changed && MessageBar.IsVisible) SemanticScreenReader.Default.Announce(message);
    }

    void Loading()
    {
        if (screen == "loading") return;
        Feedback(L("Loading…", "لوڈ ہو رہا ہے…"));
        Spinner.IsVisible = Spinner.IsRunning = true;
    }

    Label Text(string value, int size = 16)
    {
        var label = Copy(value, size);
        if (size <= 15) Ink(label, "#445061", "#c2cad5");
        Body.Add(label);
        return label;
    }

    Label Caption(string value)
    {
        var label = Copy(value, 14);
        Ink(label, "#445061", "#c2cad5");
        return label;
    }

    void Section(string title)
    {
        var heading = Copy(title, 21, true);
        heading.Margin = new Thickness(0, 12, 0, 0);
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        Body.Add(heading);
    }

    View Stat(string label, string value)
    {
        var stack = new VerticalStackLayout { Spacing = 2 };
        stack.Add(Caption(label));
        stack.Add(Copy(value, 19, true));
        return stack;
    }

    void Card(params View[] views)
    {
        var stack = new VerticalStackLayout { Spacing = 12 };
        foreach (var view in views) stack.Add(view);
        Body.Add(Panel(stack));
    }

    void Notice(string message)
    {
        var panel = Panel(Caption(message), 12, 13);
        panel.SetAppThemeColor(BackgroundColorProperty, C("#e6eaf1"), C("#232d3c"));
        Body.Add(panel);
    }

    Entry Field(string title, string value = "", Keyboard? keyboard = null, Layout? host = null)
    {
        var label = Copy(title, 14, true);
        var entry = new Entry
        {
            Text = value, FontSize = 17, MinimumHeightRequest = 48,
            Keyboard = keyboard ?? Keyboard.Default, BackgroundColor = Colors.Transparent,
            ReturnType = ReturnType.Done
        };
        entry.SetAppThemeColor(Entry.TextColorProperty, C("#17202d"), C("#f0f3f7"));
        entry.SetAppThemeColor(Entry.PlaceholderColorProperty, C("#505e72"), C("#b5becb"));
        if (keyboard == Keyboard.Numeric || keyboard == Keyboard.Telephone || keyboard == Keyboard.Url)
            entry.FlowDirection = FlowDirection.LeftToRight;
        SemanticProperties.SetDescription(entry, title);
        var group = new VerticalStackLayout { Spacing = 5 };
        group.Add(label);
        var fieldBorder = new Border
        {
            Content = entry, Padding = new Thickness(16, 6), StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 }
        };
        fieldBorder.SetAppThemeColor(BackgroundColorProperty, Color.FromRgba(255, 255, 255, 0.38), Color.FromRgba(255, 255, 255, 0.07));
        entry.Focused += (_, _) => fieldBorder.SetAppThemeColor(BackgroundColorProperty, Color.FromRgba(255, 255, 255, 0.72), Color.FromRgba(255, 255, 255, 0.14));
        entry.Unfocused += (_, _) => fieldBorder.SetAppThemeColor(BackgroundColorProperty, Color.FromRgba(255, 255, 255, 0.38), Color.FromRgba(255, 255, 255, 0.07));
        group.Add(fieldBorder);
        (host ?? Body).Add(group);
        fields.Add(entry);
        return entry;
    }

    Button ActionButton(string title, Func<Task> action, bool secondary = false)
    {
        var button = new Button
        {
            Text = title, FontSize = 16, FontAttributes = FontAttributes.Bold, TextTransform = TextTransform.None,
            MinimumHeightRequest = 50, Padding = new Thickness(16, 12), CornerRadius = 13, LineBreakMode = LineBreakMode.WordWrap
        };
        button.SetAppThemeColor(BackgroundColorProperty, C(secondary ? "#EAF1FB" : "#174C8F"), C(secondary ? "#253A56" : "#ADCFFF"));
        button.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty, C(secondary ? "#234670" : "#FFFFFF"), C(secondary ? "#d6dfed" : "#122138"));
        PressFeedback(button);
        button.Clicked += (_, _) => _ = Run(action);
        return button;
    }

    Button Button(string title, Func<Task> action, bool secondary = false)
    {
        var button = ActionButton(title, action, secondary);
        Body.Add(button);
        return button;
    }

    Button Danger(string title, Func<Task> action)
    {
        var button = Button(title, action, true);
        button.SetAppThemeColor(BackgroundColorProperty, C("#F7EAE5"), C("#482D28"));
        button.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty, C("#883D2C"), C("#FFCEC2"));
        return button;
    }

    View LinkRow(string title, string detail, Func<Task> action, string? icon = null)
    {
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 12 };
        var labels = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, Padding = new Thickness(15, 10) };
        labels.Add(Copy(title, 16, true));
        if (!string.IsNullOrWhiteSpace(detail)) labels.Add(Caption(detail));
        if (icon != null)
        {
            grid.ColumnDefinitions.Insert(0, new ColumnDefinition(GridLength.Auto));
            var badge = new Border
            {
                Content = new Image { Source = icon, WidthRequest = 22, HeightRequest = 22 },
                Padding = 8, Margin = new Thickness(10, 6), StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                VerticalOptions = LayoutOptions.Center, BackgroundColor = C("#EAF1FB")
            };
            AutomationProperties.SetIsInAccessibleTree(badge, false);
            grid.Add(badge);
            labels.Padding = new Thickness(0, 10);
        }
        grid.Add(labels, icon == null ? 0 : 1, 0);
        var arrow = new Polyline
        {
            Points = [new Point(1, 1), new Point(6, 6), new Point(1, 11)],
            WidthRequest = 8, HeightRequest = 12, VerticalOptions = LayoutOptions.Center,
            StrokeThickness = 2, Margin = new Thickness(12, 0), Rotation = ur ? 180 : 0
        };
        arrow.SetAppTheme<Brush>(Shape.StrokeProperty, new SolidColorBrush(C("#465265")), new SolidColorBrush(C("#acbcd5")));
        grid.Add(arrow, grid.ColumnDefinitions.Count - 1, 0);
        var target = new Button
        {
            MinimumHeightRequest = 52, BackgroundColor = Colors.Transparent, CornerRadius = 15, Padding = 0
        };
        AutomationProperties.SetIsInAccessibleTree(labels, false);
        AutomationProperties.SetIsInAccessibleTree(arrow, false);
        SemanticProperties.SetDescription(target, string.IsNullOrEmpty(detail) ? title : title + ", " + detail);
        target.Clicked += (_, _) => _ = Run(action);
        Grid.SetColumnSpan(target, grid.ColumnDefinitions.Count);
        grid.Add(target);
        return Panel(grid, 0, 15);
    }

    void Link(string title, string detail, Func<Task> action, string? icon = null) => Body.Add(LinkRow(title, detail, action, icon));

    void Back(Func<Task>? destination = null)
    {
        backTarget = destination ?? (() => Dashboard());
        Button(destination == null ? L("Back to ride", "سواری پر واپس") : L("Back", "واپس"), backTarget, true);
    }

    void Route(JsonNode? q, bool adjustable = false)
    {
        var content = new VerticalStackLayout { Spacing = 12 };
        void Stop(string label, string place, bool first)
        {
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 11 };
            var marker = new Border { StrokeThickness = 2, Stroke = C("#e8edf5"), WidthRequest = 12, HeightRequest = 12,
                StrokeShape = new RoundRectangle { CornerRadius = first ? 6 : 2 }, VerticalOptions = LayoutOptions.Center,
                BackgroundColor = first ? Colors.Transparent : C("#F4C663") };
            var stop = new VerticalStackLayout { Spacing = 1 };
            stop.Add(new Label { Text = label, FontSize = 13, TextColor = C("#c4cedd") });
            stop.Add(new Label { Text = place, FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Colors.White });
            row.Add(marker);
            row.Add(stop, 1, 0);
            content.Add(row);
        }
        content.Add(new Label {Text=ServiceSummary(q), FontSize=15, FontAttributes=FontAttributes.Bold, TextColor=C("#F4C663")});
        Stop(L("Pickup", "روانگی"), q.Str("pickup"), true);
        Stop(L("Destination", "منزل"), q.Str("destination"), false);
        content.Add(new BoxView { HeightRequest = 1, Color = C("#495971") });
        var fare = new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center, JustifyContent = FlexJustify.SpaceBetween };
        var price = new VerticalStackLayout { Spacing = 2, Margin = new Thickness(0, 0, 8, 0) };
        price.Add(new Label { Text = adjustable ? L("Your fare offer", "آپ کے کرایے کی پیشکش") : L("Fare", "کرایہ"), FontSize = 14, TextColor = C("#e5e9f0") });
        var amount = new Label { Text = q.Money("fare"), FontSize = 27, FontAttributes = FontAttributes.Bold, TextColor = C("#F8D487") };
        price.Add(amount);
        fare.Add(price);
        fare.Add(new Label { Text = q.Str("serviceType")=="Rental"?q.Money("hourlyRatePaisa")+L(" per hour"," فی گھنٹہ"):$"{q.Num("metres") / 1000:F1} {L("km", "کلومیٹر")} · {Math.Ceiling(q.Num("seconds") / 60)} {L("min", "منٹ")}", FontSize = 15, TextColor = Colors.White });
        content.Add(fare);
        if (adjustable) content.Add(FareControls(q!, amount));
        Body.Add(new Border { Content = content, BackgroundColor = C("#162c4c"), StrokeThickness = 0, Padding = new Thickness(18, 16), StrokeShape = new RoundRectangle { CornerRadius = 19 } });
        if (q.Str("provider").StartsWith("Google", StringComparison.Ordinal))
            Text(L("Google Maps motorcycle routes are in beta. Check local road conditions.", "گوگل میپس کے موٹر سائیکل راستے آزمائشی ہیں۔ مقامی سڑک کے حالات دیکھیں۔"), 13);
    }
}

using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    bool otherPassenger;
    string passengerName="",passengerPhone="",chosenPayment="Cash",fromDraft="",toDraft="";
    void ClearPassenger(){otherPassenger=false;passengerName=passengerPhone=fromDraft=toDraft="";chosenPayment="Cash";}
    string PaymentLabel(string value)=>value switch {"Wallet"=>L("Ride wallet","والیٹ"),"Bank"=>L("Bank transfer","بینک ٹرانسفر"),"Cash"=>L("Cash","نقد"),_=>value};
    string PaymentInstructions(string method)=>info["paymentChannels"].Str(method switch{"JazzCash"=>"jazzCash","Easypaisa"=>"easypaisa","Bank"=>"bank",_=>""});

    void FrontBooking()
    {
        var rates=info["vehicleRates"]?.AsArray().OfType<JsonNode>().Select(r=>r.Str("vehicleType")).ToHashSet()??[];
        var types=new List<string>();
        if(FeatureOn("Ride"))types.AddRange(new[]{"Bike","Rickshaw","Car","CarBusiness","Cargo"}.Where(rates.Contains));
        if(FeatureOn("Parcel") && rates.Contains("Bike"))types.Add("Parcel");
        if(types.Count>0&&!types.Contains(service=="Parcel"?"Parcel":vehicle)){
            service=types[0]=="Parcel"?"Parcel":"Ride";vehicle=service=="Ride"?types[0]:"Bike";
        }
        if (ManualRideMethods() is { } manual && !manual.Contains(chosenPayment)) chosenPayment="Cash";
        var offer=ActionButton(L("Offer","پیشکش"),RequestOffer);
        void EnableOffer(){offer.IsEnabled=types.Count>0&&pickup!=null&&destination!=null;offer.Opacity=offer.IsEnabled?1:.55;}
        const double mapHeight = 320;
        var mapHost=new Grid{HeightRequest=mapHeight};
        void RenderMap()
        {
            mapHost.Clear();
            var map=BookingMap.Create(DevelopmentMap,api.Address,pickup,destination,devicePoint:KnownDevicePoint(),embeddedHeight:mapHeight);
            SemanticProperties.SetDescription(map,L("Pickup and destination map","پک اپ اور منزل کا نقشہ"));mapHost.Add(map);
        }
        void Address(bool from)
        {
            var selected=from?pickup:destination;
            var title=from?L("From","کہاں سے"):L("To","کہاں تک");
            var input=new Entry{Text=selected?.Str("name")??(from?fromDraft:toDraft),Placeholder=from?L("Search pickup","پک اپ تلاش کریں"):L("Search destination","منزل تلاش کریں"),
                ClearButtonVisibility=ClearButtonVisibility.WhileEditing,MaxLength=100,FontSize=16,MinimumHeightRequest=48,ReturnType=ReturnType.Search};
            SemanticProperties.SetDescription(input,title);
            fields.Add(input);
            var row=new Grid{ColumnDefinitions={new ColumnDefinition(GridLength.Auto),new ColumnDefinition(GridLength.Star),new ColumnDefinition(GridLength.Auto)},ColumnSpacing=8};
            var routeLabel = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
            var marker = new Microsoft.Maui.Controls.Shapes.Rectangle {
                WidthRequest = 10, HeightRequest = 10, RadiusX = from ? 5 : 2, RadiusY = from ? 5 : 2,
                HorizontalOptions = LayoutOptions.Center
            };
            marker.SetAppTheme<Brush>(Microsoft.Maui.Controls.Shapes.Shape.FillProperty,
                new SolidColorBrush(C(from ? "#2865A5" : "#A75D12")), new SolidColorBrush(C(from ? "#96C6FF" : "#FFC880")));
            routeLabel.Add(marker);
            routeLabel.Add(Copy(title, 13, true));
            row.Add(routeLabel);row.Add(input,1);
            var pin=ActionButton(L("Pin","پن"),()=>Choose(from,prefill:from?fromDraft:toDraft),true);
            pin.Padding=new Thickness(10,4);row.Add(pin,2);
            Body.Add(Panel(row,8));
            var matches=new VerticalStackLayout{Spacing=4};Body.Add(matches);
            PlaceSearch? current=null;
            void Begin()
            {
                if(current!=null && placeSearch==current)return;
                placeSearch?.Close();
                current=new PlaceSearch((q,ct)=>api.Call("places?q="+Uri.EscapeDataString(q),cancellationToken:ct),
                    ()=>{matches.Clear();matches.Add(Caption(L("Searching…","تلاش جاری ہے…")));},
                    items=>{
                        matches.Clear();
                        if(items.Count==0 && !string.IsNullOrWhiteSpace(input.Text))matches.Add(Caption(L("No matches. Choose a map pin.","کوئی جگہ نہیں ملی۔ نقشے پر پن منتخب کریں۔")));
                        foreach(var item in items.OfType<JsonObject>().Take(6)){
                            var area=string.Join(", ",item.Str("area").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Take(2));
                            var tile=LinkRow(item.Str("name"),area,async ()=>{
                                if(from){pickup=item.DeepClone();fromDraft="";}else{destination=item.DeepClone();toDraft="";await RememberDestination(item);}
                                await Dashboard();
                            },"service_location");
                            AnimateSearchRow(tile,matches.Children.Count);matches.Add(tile);
                        }
                    },()=>{matches.Clear();matches.Add(ActionButton(L("Retry search","دوبارہ تلاش کریں"),()=>current!.Update(input.Text??"",true,DevelopmentMap),true));});
                placeSearch=current;
            }
            input.Focused+=(_,_)=>{Begin();if(selected==null && !string.IsNullOrWhiteSpace(input.Text))_=current!.Update(input.Text,false,DevelopmentMap);};
            input.TextChanged+=(_,e)=>{
                if(screen!="home"||!input.IsFocused)return;
                Begin();bool hadPin=selected!=null;selected=null;
                if(from){pickup=null;fromDraft=e.NewTextValue??"";}else{destination=null;toDraft=e.NewTextValue??"";}
                if(hadPin)RenderMap();
                EnableOffer();_=current!.Update(e.NewTextValue??"",false,false);
            };
            input.Completed+=(_,_)=>{Begin();_=current!.Update(input.Text??"",true,DevelopmentMap);};
            // A result remains tappable when the keyboard loses focus.
            frontResultLists.Add(matches);
            input.Focused+=(_,_)=>{foreach(var list in frontResultLists)if(list!=matches)list.Clear();};
        }
        frontResultLists.Clear();
        Address(true);
        Address(false);
        var currentLocation = ActionButton(
            RideClient.TestingBuild ? L("Use Quetta test location","کوئٹہ کا ٹیسٹ مقام استعمال کریں") :
                L("Use current location for pickup","پک اپ کے لیے موجودہ مقام استعمال کریں"),
            () => Choose(true, prefill: fromDraft, requestGps: true), true);
        Body.Add(currentLocation);
        RenderMap();Body.Add(Panel(mapHost,0));
        if(types.Count==0){Notice(L("Booking is currently unavailable.","فی الحال بکنگ دستیاب نہیں۔"));return;}
        VehiclePicker(types);
        var actions=new Grid{ColumnDefinitions={new ColumnDefinition(GridLength.Star),new ColumnDefinition(GridLength.Star)},ColumnSpacing=8};
        EnableOffer();actions.Add(offer);actions.Add(ActionButton(L("Payment","ادائیگی")+" · "+PaymentLabel(chosenPayment),PaymentOptions,true),1);Body.Add(actions);
        if(service=="Parcel"){ParcelFields();return;}
        var promo=Field(L("Promo code (optional)","پرومو کوڈ"),bookingPromo);promo.MaxLength=32;promo.TextChanged+=(_,e)=>bookingPromo=e.NewTextValue??"";
        var who=new Picker{Title=L("Passenger","مسافر"),MinimumHeightRequest=48};
        who.Items.Add(L("For myself","اپنے لیے"));who.Items.Add(L("For someone else","کسی اور کے لیے"));who.SelectedIndex=otherPassenger?1:0;
        who.SelectedIndexChanged+=(_,_)=>{if(who.SelectedIndex<0)return;otherPassenger=who.SelectedIndex==1;_=Run(()=>Dashboard());};Body.Add(who);
        if(otherPassenger){
            var name=Field(L("Passenger name","مسافر کا نام"),passengerName);name.MaxLength=80;name.TextChanged+=(_,e)=>passengerName=e.NewTextValue??"";
            var phone=Field(L("Passenger mobile number","مسافر کا موبائل نمبر"),passengerPhone,Keyboard.Telephone);phone.MaxLength=20;phone.TextChanged+=(_,e)=>passengerPhone=e.NewTextValue??"";
            Body.Add(Caption(L("The assigned rider can call this passenger. You can follow the ride here.","مقررہ رائیڈر مسافر کو کال کر سکتا ہے۔ آپ یہاں سفر دیکھ سکتے ہیں۔")));
        }
    }
    string bookingPromo="";
    readonly List<VerticalStackLayout> frontResultLists=[];
    string[]? ManualRideMethods() =>
        service=="Ride" && info["manualRidePayments"]?.GetValue<bool>()==true
            ? info["manualRideMethods"]?.AsArray().OfType<JsonValue>().Select(m=>m.GetValue<string>()).ToArray() ?? ["Cash"]
            : null;

    Task PaymentOptions()
    {
        Start("payment-choice",L("Payment method","ادائیگی کا طریقہ"));
        var methods = ManualRideMethods();
        bool manual = methods!=null;
        foreach(var method in methods ?? ["Cash","Wallet","JazzCash","Easypaisa","Bank"]){
            if(method=="Wallet")Section(L("Online","آن لائن"));
            bool available=manual || method is "Cash" or "Wallet" || PaymentInstructions(method).Length>0;
            string detail=method switch{"Cash"=>L("Pay at the end of the ride","سفر کے اختتام پر نقد ادا کریں"),"Wallet"=>L("Pay from your Quetta Ride balance","کوئٹہ رائیڈ والیٹ سے ادا کریں"),
                _=>available?L("Transfer to top up your ride wallet. Finance verifies the reference.","اپنے والیٹ کے لیے رقم بھیجیں۔ حوالہ نمبر کی تصدیق ہوگی۔"):L("Currently unavailable","فی الحال دستیاب نہیں")};
            if(manual && method!="Cash")detail=L("Transfer directly to your rider at drop-off.","منزل پر براہ راست رائیڈر کو رقم بھیجیں۔");
            if(available)Link(PaymentLabel(method),detail,async()=>{chosenPayment=method;await Dashboard();});
            else Card(Stat(PaymentLabel(method),detail));
        }
        Back();return Task.CompletedTask;
    }
}

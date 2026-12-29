using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    bool otherPassenger;
    string passengerName="",passengerPhone="",chosenPayment="Cash";
    void ClearPassenger(){otherPassenger=false;passengerName=passengerPhone="";chosenPayment="Cash";}
    string PaymentLabel(string value)=>value switch {"Wallet"=>L("Ride wallet","والیٹ"),"Bank"=>L("Bank transfer","بینک ٹرانسفر"),"Cash"=>L("Cash","نقد"),_=>value};
    string PaymentInstructions(string method)=>info["paymentChannels"].Str(method switch{"JazzCash"=>"jazzCash","Easypaisa"=>"easypaisa","Bank"=>"bank",_=>""});

    string bookingPromo="";
    string quotedPromo="";
    string[]? ManualRideMethods() =>
        service=="Ride" && info["manualRidePayments"]?.GetValue<bool>()==true
            ? info["manualRideMethods"]?.AsArray().OfType<JsonValue>().Select(m=>m.GetValue<string>()).ToArray() ?? ["Cash"]
            : null;

    Task PaymentOptions()
    {
        bool fromQuote = screen == "quote";
        Start("payment-choice",L("Payment method","ادائیگی کا طریقہ"));
        var methods = ManualRideMethods();
        bool manual = methods!=null;
        foreach(var method in methods ?? ["Cash","Wallet","JazzCash","Easypaisa","Bank"]){
            if(method=="Wallet")Section(L("Online","آن لائن"));
            bool available=manual || method is "Cash" or "Wallet" || PaymentInstructions(method).Length>0;
            string detail=method switch{"Cash"=>L("Pay at the end of the ride","سفر کے اختتام پر نقد ادا کریں"),"Wallet"=>L("Pay from your City Ride balance","سٹی رائیڈ والیٹ سے ادا کریں"),
                _=>available?L("Transfer to top up your ride wallet. Finance verifies the reference.","اپنے والیٹ کے لیے رقم بھیجیں۔ حوالہ نمبر کی تصدیق ہوگی۔"):L("Currently unavailable","فی الحال دستیاب نہیں")};
            if(manual && method!="Cash")detail=L("Transfer directly to your rider at drop-off.","منزل پر براہ راست رائیڈر کو رقم بھیجیں۔");
            if(available)Link(PaymentLabel(method),detail,async()=>{chosenPayment=method;if(fromQuote)ShowQuote();else await Dashboard();});
            else Card(Stat(PaymentLabel(method),detail));
        }
        Back(fromQuote ? () => { ShowQuote(); return Task.CompletedTask; } : null);return Task.CompletedTask;
    }
}

using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static string RateAmount(long value) => (value / 100m).ToString("0.##", CultureInfo.InvariantCulture);

    static async Task<string> VehicleRatePanel(RideDb db, IConfiguration config, string token)
    {
        var published=await db.Set<PublishedVehicleRate>().AsNoTracking().ToDictionaryAsync(r=>r.VehicleType);
        var body=new StringBuilder("<p class=section-hint>100% uses the base metered fare. A two-hour rental costs twice the hourly rate. A zero hourly rate closes new rentals for that vehicle.</p><div class=rate-board>");
        foreach(var vehicle in ServicePricing.Vehicles)
        {
            var row=published.GetValueOrDefault(vehicle);
            var rate=ServicePricing.Effective(config,vehicle,row);
            var waiting=row==null && rate==null;
            var source=row!=null ? "Published" : rate==null ? "Awaiting rates" :
                rate.ExampleRates ? "Development example" : "Configuration";
            var fields=Hidden("version",row?.Version??0)+
                Input("percent","Metered fare (%)","number",rate==null?"":RateAmount(rate.FareMultiplierBps),"min=0.01 max=1000 step=0.01")+
                Input("hourly","Hourly rental (PKR)","number",rate==null?"":RateAmount(rate.HourlyRatePaisa),"min=0 max=10000 step=0.01")+
                Input("reason","Reason for change",attributes:"maxlength=180");
            body.Append($"<div class=rate-card><div class=rate-head><h3>{E(vehicle)}</h3><span class='badge {(waiting?"amber":"green")}'>{E(source)}</span></div>"+
                Form("/admin/settings/rates/"+vehicle,token,fields,"Publish")+"</div>");
        }
        return "<section class=panel id=vehicle-rates><h2>Vehicle rates</h2>"+body+"</div></section>";
    }

    static async Task<IResult> PublishVehicleRate(string vehicle,HttpContext ctx,RideDb db,IConfiguration config)
    {
        ServicePricing.Vehicle(vehicle);
        var form=await ctx.Request.ReadFormAsync();
        var row=await db.Set<PublishedVehicleRate>().FindAsync(vehicle);
        if(!int.TryParse(form["version"],out var version) || version!=(row?.Version??0))
            throw new RuleError("These rates changed. Reload fares and coverage before publishing.",409);
        static int Hundredths(string value,decimal min,decimal max)
        {
            if(!decimal.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n) ||
                n<min || n>max || n*100!=decimal.Truncate(n*100))
                throw new RuleError("Enter a rate within the displayed range using up to two decimal places.",400);
            return (int)(n*100);
        }
        int multiplier=Hundredths(form["percent"].ToString(),0.01m,1000);
        int hourly=Hundredths(form["hourly"].ToString(),0,10000);
        var reason=Rules.Required(form["reason"],180);
        var before=ServicePricing.Effective(config,vehicle,row);
        if(row==null) { row=new PublishedVehicleRate { VehicleType=vehicle }; db.Add(row); }
        row.FareMultiplierBps=multiplier;
        row.HourlyRatePaisa=hourly;
        row.Version++;
        var old=before==null?"Unconfigured":$"{RateAmount(before.FareMultiplierBps)}%, PKR {RateAmount(before.HourlyRatePaisa)}/hour";
        Audit(db,ctx.User,"Published vehicle rates",vehicle,
            $"{vehicle}: {old} to {RateAmount(multiplier)}%, PKR {RateAmount(hourly)}/hour. {reason}");
        return Results.Redirect("/admin/settings?saved="+vehicle+"#vehicle-rates");
    }
}

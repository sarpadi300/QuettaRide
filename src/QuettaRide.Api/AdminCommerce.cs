using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static string CategoryLabel(string v)=>v switch {"Car"=>"Car-Eco","CarBusiness"=>"Car-AC","Rickshaw"=>"Rickshaw",_=>v};
    static long AmountField(IFormCollection f,string key,long scale,long maximum,long minimum=0){
        if(!decimal.TryParse(f[key],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n) || n<0 || n>maximum/(decimal)scale || n*scale<minimum || decimal.Truncate(n*scale)!=n*scale)
            throw new RuleError("Invalid value for "+key+".",400);
        return (long)(n*scale);
    }
    static string Choice(IFormCollection f,string key,params string[] choices)=>
        choices.Contains(f[key].ToString())?f[key].ToString():throw new RuleError("Invalid "+key+".",400);
    static string NumberBox(string key,string label,long value,int scale=100)=>
        Input(key,label,"number",(value/(decimal)scale).ToString("0.##",CultureInfo.InvariantCulture),scale==1?"min=0 step=1":"min=0 step=0.01");
    static void MapCommerce(RouteGroupBuilder admin){
        admin.MapGet("/reports",ReportsPage);
        admin.MapGet("/people/customers.pdf", CustomersPdf);
        admin.MapGet("/people/{role}",PeoplePage);
        admin.MapGet("/people/{role}/{id:guid}",PersonPage);
        admin.MapGet("/people/customers/{id:guid}/official.pdf",CustomerOfficialPdf);
        admin.MapPost("/people/riders/{id:guid}/desk",SaveRiderDesk);
        admin.MapPost("/people/{role}/{id:guid}/access",SetPersonAccess);
        admin.MapPost("/people/{role}/{id:guid}/password",ResetCustomerPassword);
        admin.MapPost("/people/customers/{id:guid}/profile",SaveCustomerProfile);
        admin.MapGet("/pricing",PricingPage);
        admin.MapGet("/promos",PromoPage);
        admin.MapGet("/targets",TargetsPage);
        admin.MapPost("/pricing",async(HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"settings"))return Results.Forbid();
            var f=await ctx.Request.ReadFormAsync();
            string vehicle=ServicePricing.Vehicle(f["vehicle"]);
            var row=await db.Set<CategoryFare>().FindAsync(vehicle);
            if(!int.TryParse(f["version"],out var version)||version!=(row?.Version??0))throw new RuleError("Fare policy changed. Reload before saving.");
            if(row==null){row=new(){Vehicle=vehicle};db.Add(row);}
            row.Base=AmountField(f,"base",100,1_000_000);
            row.Km=AmountField(f,"km",100,100_000);
            row.Minute=AmountField(f,"minute",100,100_000);
            row.Minimum=AmountField(f,"minimum",100,1_000_000,1);
            row.FuelKm=AmountField(f,"fuel",100,100_000);
            row.Peak=f.ContainsKey("peak");
            row.PeakFrom=(int)AmountField(f,"from",1,23);
            row.PeakTo=(int)AmountField(f,"to",1,23);
            if(row.Peak && row.PeakFrom==row.PeakTo)throw new RuleError("Choose distinct start and end hours.",400);
            row.PeakPercent=(int)AmountField(f,"multiplier",100,500,100);
            row.TaxBps=(int)AmountField(f,"tax",100,10000);
            row.CommissionBps=(int)AmountField(f,"commission",100,10000);
            row.Version++;
            if(vehicle is "Cargo" or "CarBusiness" && await db.Set<PublishedVehicleRate>().FindAsync(vehicle)==null)
                db.Add(new PublishedVehicleRate{VehicleType=vehicle,FareMultiplierBps=10000,Version=1});
            Audit(db,ctx.User,"Published fare policy",vehicle,"Version "+row.Version);
            return Results.Redirect("/admin/pricing?vehicle="+vehicle);
        });
        admin.MapPost("/promos",async(HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"finance"))return Results.Forbid();
            var f=await ctx.Request.ReadFormAsync();
            var code=Rules.Required(f["code"],32).ToUpperInvariant();
            if(!System.Text.RegularExpressions.Regex.IsMatch(code,"^[A-Z0-9_-]+$"))throw new RuleError("Use letters, digits, hyphens or underscores.",400);
            if(await db.Set<PromoRule>().FindAsync(code)!=null)throw new RuleError("This code already exists.");
            var kind=Choice(f,"kind","Percentage","Fixed");
            var expiry=LocalDate(f["expiry"].ToString());
            var row=new PromoRule{Code=code,Kind=kind,Ends=expiry.AddDays(1),Limit=(int)AmountField(f,"limit",1,10000000,1),
                Value=(int)AmountField(f,"value",100,kind=="Fixed"?10000000:10000,1),Minimum=AmountField(f,"minimum",100,10000000),
                Cap=AmountField(f,"cap",100,10000000),Active=f.ContainsKey("active")};
            if(row.Ends<=DateTime.UtcNow)throw new RuleError("Choose today or a future expiry date.",400);
            db.Add(row); Audit(db,ctx.User,"Created promo",code,kind);return Results.Redirect("/admin/promos");
        });
        admin.MapPost("/promos/{code}/status",async(string code,HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"finance"))return Results.Forbid();
            var row=await db.Set<PromoRule>().FindAsync(code)??throw new RuleError("Unknown promo.",404);
            var f=await ctx.Request.ReadFormAsync();row.Active=Choice(f,"status","Active","Inactive")=="Active";
            Audit(db,ctx.User,"Changed promo status",code,row.Active?"Active":"Inactive");return Results.Redirect("/admin/promos");
        });
        admin.MapPost("/targets",async(HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"bonuses"))return Results.Forbid();
            await ServiceControls.Require(db,"Bonus");
            var f=await ctx.Request.ReadFormAsync();var metric=Choice(f,"metric","Rides","Revenue");
            var t=new RideTarget{Metric=metric,Period=Choice(f,"period","Daily","Weekly","Monthly"),
                Threshold=AmountField(f,"threshold",metric=="Rides"?1:100,1000000000,1),Reward=AmountField(f,"reward",100,10000000,1),
                Automatic=Choice(f,"payment","Manual","Automatic")=="Automatic",Starts=DateTime.UtcNow};
            db.Add(t);Audit(db,ctx.User,"Created rider target",t.Id.ToString(),t.Period+" "+metric);return Results.Redirect("/admin/targets");
        });
        admin.MapPost("/targets/pay",async(HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"bonuses"))return Results.Forbid();
            var f=await ctx.Request.ReadFormAsync();var award=await db.Set<TargetAward>().FindAsync(f["operation"].ToString())??throw new RuleError("Unknown award.",404);
            if(!award.Posted){Commerce.Post(db,award,(await db.Set<RideTarget>().FindAsync(award.TargetId))!);Audit(db,ctx.User,"Posted rider reward",award.RiderId.ToString(),award.Operation);}
            return Results.Redirect("/admin/targets");
        });
    }
    static DateTime LocalDate(string text){
        if(!DateOnly.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var d)||d.Year is <2000 or >2100)throw new RuleError("Choose a valid date.",400);
        return DateTime.SpecifyKind(d.ToDateTime(TimeOnly.MinValue).AddHours(-5),DateTimeKind.Utc);
    }
    static async Task<IResult> PricingPage(HttpContext ctx,RideDb db,IAntiforgery af,IConfiguration cfg,string? vehicle){
        if(!StaffAccess.Has(ctx.User,"settings"))return Results.Forbid();
        vehicle=ServicePricing.Vehicle(vehicle??"Bike");
        var p=await db.Set<Policy>().OrderByDescending(x=>x.Created).FirstAsync();
        var legacy=ServicePricing.Effective(cfg,vehicle,await db.Set<PublishedVehicleRate>().FindAsync(vehicle));
        long Scale(long n)=>(long)decimal.Round(n*(legacy?.FareMultiplierBps??10000)/10000m);
        var r=await db.Set<CategoryFare>().FindAsync(vehicle)??new(){Vehicle=vehicle,Base=Scale(p.Base),Km=Scale(p.PerKm),Minute=Scale(p.PerMinute),Minimum=Scale(p.Minimum),CommissionBps=p.CommissionBps,PeakPercent=120,PeakFrom=17,PeakTo=20};
        var tabs=string.Concat(ServicePricing.Vehicles.Select(v=>$"<a href='/admin/pricing?vehicle={v}' {(v==vehicle?"aria-current=page":"")}>{E(CategoryLabel(v))}</a>"));
        var fields=Hidden("vehicle",vehicle)+Hidden("version",r.Version)+NumberBox("base","Start fare (PKR)",r.Base)+NumberBox("km","Per kilometre (PKR)",r.Km)+
            NumberBox("minute","Per trip minute (PKR)",r.Minute)+NumberBox("minimum","Minimum fare (PKR)",r.Minimum)+NumberBox("fuel","Fuel adjustment (PKR/km)",r.FuelKm)+
            Check("peak","Enable peak pricing",r.Peak)+NumberBox("from","Peak start hour (0–23, Quetta)",r.PeakFrom,1)+NumberBox("to","Peak end hour (0–23, exclusive)",r.PeakTo,1)+
            NumberBox("multiplier","Peak multiplier",r.PeakPercent)+NumberBox("tax","Tax (%)",r.TaxBps)+NumberBox("commission","Platform commission (%)",r.CommissionBps);
        var preview="<section class=panel id=fare-preview><h2>Fare calculator</h2><div class=fields>"+NumberBox("distance","Distance (km)",500)+NumberBox("duration","Trip minutes",15,1)+NumberBox("hour","Quetta hour",DateTime.UtcNow.AddHours(5).Hour,1)+"</div><output aria-live=polite></output></section><script src='/fare-preview.js' defer></script>";
        return ConsolePage(ctx,"Fare policy","Published rates apply to new on-demand ride quotes.", "<nav class=rate-tabs>"+tabs+"</nav>"+Panel(CategoryLabel(vehicle),Form("/admin/pricing",Token(ctx,af),fields,"Save fare policy"))+preview);
    }
    static async Task<IResult> PromoPage(HttpContext ctx,RideDb db,IAntiforgery af,int? days,int? rides){
        if(!StaffAccess.Has(ctx.User,"finance"))return Results.Forbid();
        var token=Token(ctx,af);
        var span=Math.Clamp(days??30,1,366);
        var minimum=Math.Clamp(rides??10,1,10000);
        var since=DateTime.UtcNow.AddDays(-span);
        var matches=await (from t in db.Set<Trip>() join a in db.Set<Account>() on t.CustomerId equals a.Id
            where t.State=="Completed" && t.Completed>=since
            group t by new {a.Id,a.Name,a.Phone} into g
            where g.Count()>=minimum
            orderby g.Count() descending
            select new {g.Key.Name,g.Key.Phone,Count=g.Count()}).Take(40).ToListAsync();
        var audience=Form("/admin/promos","",NumberBox("days","Look back (days)",span,1)+NumberBox("rides","Completed rides at least",minimum,1),"Find customers").Replace("method=post","method=get");
        var list=matches.Count==0?"<p>No customer has that many completed rides in this window.</p>":
            "<div class=table-scroll><table><thead><tr><th>Customer</th><th>Phone</th><th>Rides</th></tr></thead><tbody>"+
            string.Concat(matches.Select(m=>$"<tr><td>{E(m.Name)}</td><td>{E(m.Phone)}</td><td>{m.Count}</td></tr>"))+"</tbody></table></div>";
        var body=new StringBuilder(Panel("Who should get a promo",audience+list+"<p class=field-hint>Create a code below, then send it to these customers. A public occasion, such as Eid or exam week, can use one code for everyone.</p>"));
        body.Append(Panel("Create promo code",Form("/admin/promos",token,Input("code","Code name",attributes:"maxlength=32")+Input("expiry","Expiry date","date")+
            NumberBox("limit","Total booking uses",100,1)+Select("kind","Discount type",["Percentage","Fixed"])+NumberBox("value","Discount value (% or PKR)",1000)+
            NumberBox("minimum","Minimum ride fare (PKR)",0)+NumberBox("cap","Percentage discount cap (PKR, 0 for unlimited)",0)+Check("active","Active",true),"Create code")));
        foreach(var p in await db.Set<PromoRule>().OrderBy(x=>x.Code).ToListAsync())
            body.Append(Panel(p.Code,$"<p>{E(p.Kind)} · {RateAmount(p.Value)}{(p.Kind=="Percentage"?"%":" PKR")} · {p.Used}/{p.Limit} used · expires {p.Ends.AddHours(5).AddDays(-1):yyyy-MM-dd}</p>"+Form("/admin/promos/"+p.Code+"/status",token,Select("status","Status",["Active","Inactive"],p.Active?"Active":"Inactive"),"Save status")));
        return ConsolePage(ctx,"Promos & discounts","Filter riders of the service by how many trips they finished, then publish one code or a code for everyone.","<div class=promo-desk>"+body+"</div>");
    }
    static async Task<IResult> TargetsPage(HttpContext ctx,RideDb db,IAntiforgery af){
        if(!StaffAccess.Has(ctx.User,"bonuses"))return Results.Forbid();
        var token=Token(ctx,af);
        var b=new StringBuilder(Panel("Create recurring target",Form("/admin/targets",token,Select("period","Period",["Daily","Weekly","Monthly"])+
            Select("metric","Milestone",["Rides","Revenue"])+NumberBox("threshold","Completed rides or revenue (PKR)",10,1)+NumberBox("reward","Wallet reward (PKR)",10000)+
            Select("payment","Disbursement",["Manual","Automatic"]),"Create target")));
        foreach(var t in await db.Set<RideTarget>().OrderByDescending(x=>x.Starts).ToListAsync())
            b.Append(Panel(t.Period+" "+t.Metric,$"<p>{(t.Metric=="Revenue"?Rules.Pkr(t.Threshold):t.Threshold.ToString())} · Reward {Rules.Pkr(t.Reward)} · {(t.Automatic?"Automatic":"Manual")}</p>"));
        var awards=await (from a in db.Set<TargetAward>() join user in db.Set<Account>() on a.RiderId equals user.Id orderby a.Posted,a.PeriodStart descending select new{a,user.Name}).ToListAsync();
        foreach(var x in awards)b.Append(Panel(x.Name,$"<p>{x.a.PeriodStart.AddHours(5):yyyy-MM-dd} · {(x.a.Posted?"Paid":"Awaiting payout")}</p>"+(x.a.Posted?"":Form("/admin/targets/pay",token,Hidden("operation",x.a.Operation),"Credit rider wallet"))));
        return ConsolePage(ctx,"Rider targets & rewards","Periods follow Quetta time. Completed rides count from target creation. Weekly periods start on Monday.","<div class=target-desk>"+b+"</div>");
    }
}

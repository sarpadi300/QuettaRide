using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static string ReportCell(string value){
        string attr="";
        if(long.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out var n))
            attr=$" data-n=\"{n.ToString(CultureInfo.InvariantCulture)}\"";
        else if(value.StartsWith("PKR ",StringComparison.Ordinal)&&decimal.TryParse(value.AsSpan(4),NumberStyles.Number,CultureInfo.InvariantCulture,out var money))
            attr=$" data-n=\"{money.ToString(CultureInfo.InvariantCulture)}\"";
        return $"<td{attr}>{E(value)}</td>";
    }
    static string DataTable(string[] headings,IEnumerable<string[]> rows){
        var list=rows as IReadOnlyList<string[]>??rows.ToArray();
        var b=new StringBuilder("<div class=fast-report><div class='fast-bar no-print'><label class=fast-search>");
        b.Append(Icon("search"));
        b.Append("<input type=search placeholder='Instant search' aria-label='Filter rows in this table' autocomplete=off></label>");
        b.Append("<span class=fast-meta aria-live=polite></span><label class=fast-size>Show<select aria-label='Rows per page'><option>25</option><option>50</option><option selected>100</option><option value=0>All</option></select></label>");
        b.Append("<button type=button class='tone-gold fast-export'>Export view</button></div>");
        b.Append("<div class=table-scroll><table class=report-table><thead><tr>");
        for(int i=0;i<headings.Length;i++)b.Append($"<th scope=col data-col='{i}' tabindex=0 aria-sort=none>{E(headings[i])}<span class=sort-mark aria-hidden=true></span></th>");
        b.Append("</tr><tr class='col-filters no-print'>");
        foreach(var h in headings)b.Append($"<th><input type=search aria-label='Filter {E(h)}' placeholder=Filter autocomplete=off></th>");
        b.Append("</tr></thead><tbody>");
        foreach(var row in list){b.Append("<tr>");foreach(var cell in row)b.Append(ReportCell(cell));b.Append("</tr>");}
        b.Append($"<tr class=fast-empty{(list.Count>0?" hidden":"")}><td colspan='{headings.Length}'>No matching records.</td></tr>");
        b.Append("</tbody></table></div><nav class='fast-pager no-print' aria-label='Report pages' hidden><button type=button class=tone-ghost data-page=prev>Previous</button><span class=fast-page></span><button type=button class=tone-ghost data-page=next>Next</button></nav></div>");
        return b.ToString();
    }
    static string ReportKpis(params (string Label,string Value)[] items){
        var b=new StringBuilder("<dl class=report-kpis>");
        foreach(var item in items){
            var hint=item.Label switch{
                "Riders"=>"Active in selected period",
                "Assigned trips"=>"Total trips dispatched",
                "Completed"=>"In the selected dates",
                "Completed fares"=>"Net revenue generated",
                "Customers"=>"With bookings in range",
                "Bookings"=>"Trips in the selected dates",
                "Gross fares"=>"Before commission",
                "Days"=>"Days with rides",
                "Events"=>"Staff changes",
                _=>""};
            b.Append($"<div><dt>{E(item.Label)}</dt><dd>{E(item.Value)}</dd>{(hint.Length==0?"":$"<small>{E(hint)}</small>")}</div>");
        }
        return b.Append("</dl>").ToString();
    }
    static string CsvCell(string? value){
        var v=value??"";
        if(v.Length>0&&"=-+@\t\r".Contains(v[0]))v="'"+v;
        return v.IndexOfAny(new[]{',','"','\n','\r'})>=0?"\""+v.Replace("\"","\"\"")+"\"":v;
    }
    static byte[] ReportCsv(IReadOnlyList<string> headings,IReadOnlyList<string[]> rows){
        var b=new StringBuilder().Append('\uFEFF').AppendLine(string.Join(",",headings.Select(CsvCell)));
        foreach(var row in rows)b.AppendLine(string.Join(",",row.Select(CsvCell)));
        return Encoding.UTF8.GetBytes(b.ToString());
    }
    static string ReportHref(string? type,string start,string end,string? vehicle,string? status,bool csv){
        var parts=new List<string>();
        void Add(string key,string? val){if(!string.IsNullOrEmpty(val))parts.Add(key+"="+Uri.EscapeDataString(val));}
        Add("type",type);Add("start",start);Add("end",end);
        if(type!="System audit logs"){Add("vehicle",vehicle);Add("status",status);}
        if(csv)Add("export","csv");
        return "/admin/reports?"+string.Join("&",parts);
    }
    static string ReportPdfHref(string? type,string start,string end,string? vehicle,string? status){
        var href=ReportHref(type,start,end,vehicle,status,false);
        return href+(href.Contains('?')?"&":"?")+"export=pdf";
    }
    static async Task<IResult> ReportsPage(HttpContext ctx,RideDb db,string? type,string? start,string? end,string? vehicle,string? status,string? export){
        var types=new List<string>();
        if(StaffAccess.Has(ctx.User,"riders"))types.Add("Rider performance");
        if(StaffAccess.Has(ctx.User,"bookings"))types.AddRange(["Customer activity","Date-wise completed rides"]);
        if(StaffAccess.Has(ctx.User,"finance"))types.Add("Financial summary");
        if(ctx.User.IsInRole(StaffAccess.Owner))types.Add("System audit logs");
        type??=types.FirstOrDefault();
        if(type==null||!types.Contains(type))return Results.Forbid();
        var today=DateTime.UtcNow.AddHours(5);
        start??=today.AddDays(-29).ToString("yyyy-MM-dd");end??=today.ToString("yyyy-MM-dd");
        var from=LocalDate(start);var until=LocalDate(end).AddDays(1);
        if(until<=from || until>from.AddDays(366))throw new RuleError("Choose a date range of 1 to 366 days.",400);
        vehicle??="All";status??="All";
        var filters=Select("type","Report",types,type)+Input("start","Start date","date",start)+Input("end","End date","date",end);
        string[] headings;List<string[]> data;string kpis;
        if(type=="System audit logs"){
            var audit=await db.Set<Audit>().Where(a=>a.At>=from&&a.At<until).OrderByDescending(a=>a.At).ToListAsync();
            headings=["Quetta time","Staff","Action","Subject","Reason"];
            data=audit.Select(a=>new[]{a.At.AddHours(5).ToString("yyyy-MM-dd HH:mm"),a.Actor,a.Action,a.Subject,a.Reason}).ToList();
            kpis=ReportKpis(("Events",audit.Count.ToString("N0")),("Staff",audit.Select(a=>a.Actor).Distinct(StringComparer.OrdinalIgnoreCase).Count().ToString("N0")));
        }else{
            var states=new[]{"All","Searching","Assigned","Arrived","InProgress","Completed","Cancelled","NoRiderFound"};
            if(!states.Contains(status)||vehicle!="All"&&!ServicePricing.Vehicles.Contains(vehicle))throw new RuleError("Unknown report filter.",400);
            bool completed=type is "Date-wise completed rides" or "Financial summary";
            if(completed)status="Completed";
            filters+=Select("vehicle","Vehicle type",new[]{"All"}.Concat(ServicePricing.Vehicles),vehicle)+Select("status","Ride status",completed?["Completed"]:states,status);
            var trips=from t in db.Set<Trip>() join q in db.Set<Quote>() on t.QuoteId equals q.Id
                join customer in db.Set<Account>() on t.CustomerId equals customer.Id
                join rider in db.Set<Account>() on t.RiderId equals (Guid?)rider.Id into riders
                from rider in riders.DefaultIfEmpty()
                let date=completed?t.Completed:t.Created
                where date>=(@from) && date<until && (vehicle=="All"||vehicle==q.VehicleType) && (status=="All"||status==t.State)
                select new{t.CustomerId,t.RiderId,Customer=customer.Name,Rider=rider==null?"Unassigned":rider.Name,t.State,q.Fare,q.Commission,Date=date};
            var rows=await trips.ToListAsync();
            if(type=="Rider performance"){
                var groups=rows.Where(r=>r.RiderId!=null).GroupBy(r=>new{r.RiderId,r.Rider}).OrderByDescending(g=>g.Count()).ToList();
                headings=["Rider","Assigned trips","Completed","Completed fares"];
                data=groups.Select(g=>new[]{g.Key.Rider!,g.Count().ToString(),g.Count(r=>r.State=="Completed").ToString(),Rules.Pkr(g.Where(r=>r.State=="Completed").Sum(r=>r.Fare))}).ToList();
                kpis=ReportKpis(("Riders",groups.Count.ToString("N0")),("Assigned trips",groups.Sum(g=>g.Count()).ToString("N0")),("Completed",groups.Sum(g=>g.Count(r=>r.State=="Completed")).ToString("N0")),("Completed fares",Rules.Pkr(groups.Sum(g=>g.Where(r=>r.State=="Completed").Sum(r=>r.Fare)))));
            }else if(type=="Customer activity"){
                var groups=rows.GroupBy(r=>new{r.CustomerId,r.Customer}).OrderByDescending(g=>g.Count()).ToList();
                headings=["Customer","Bookings","Completed","Completed fares"];
                data=groups.Select(g=>new[]{g.Key.Customer,g.Count().ToString(),g.Count(r=>r.State=="Completed").ToString(),Rules.Pkr(g.Where(r=>r.State=="Completed").Sum(r=>r.Fare))}).ToList();
                kpis=ReportKpis(("Customers",groups.Count.ToString("N0")),("Bookings",groups.Sum(g=>g.Count()).ToString("N0")),("Completed",groups.Sum(g=>g.Count(r=>r.State=="Completed")).ToString("N0")),("Completed fares",Rules.Pkr(groups.Sum(g=>g.Where(r=>r.State=="Completed").Sum(r=>r.Fare)))));
            }else{
                var days=rows.GroupBy(r=>r.Date!.Value.AddHours(5).Date).OrderBy(g=>g.Key).ToList();
                bool finance=type=="Financial summary";
                headings=finance?["Completion date","Rides","Gross fares","Commission","Fare less commission"]:["Completion date","Completed rides","Gross fares"];
                data=days.Select(g=>finance
                    ? new[]{g.Key.ToString("yyyy-MM-dd"),g.Count().ToString(),Rules.Pkr(g.Sum(r=>r.Fare)),Rules.Pkr(g.Sum(r=>r.Commission)),Rules.Pkr(g.Sum(r=>r.Fare-r.Commission))}
                    : new[]{g.Key.ToString("yyyy-MM-dd"),g.Count().ToString(),Rules.Pkr(g.Sum(r=>r.Fare))}).ToList();
                kpis=finance
                    ? ReportKpis(("Days",days.Count.ToString("N0")),("Rides",rows.Count.ToString("N0")),("Gross fares",Rules.Pkr(rows.Sum(r=>r.Fare))),("Commission",Rules.Pkr(rows.Sum(r=>r.Commission))),("Fare less commission",Rules.Pkr(rows.Sum(r=>r.Fare-r.Commission))))
                    : ReportKpis(("Days",days.Count.ToString("N0")),("Completed rides",rows.Count.ToString("N0")),("Gross fares",Rules.Pkr(rows.Sum(r=>r.Fare))));
            }
        }
        if(string.Equals(export,"pdf",StringComparison.OrdinalIgnoreCase)){
            var prefs=await db.Set<OperationsPreferences>().FindAsync(1);
            var book=SiteDesk.Load();
            var phone=string.Join(" · ",new[]{book.Phone,book.Toll,prefs?.SupportPhone}.Where(x=>!string.IsNullOrWhiteSpace(x)));
            var slug=new string(type.ToLowerInvariant().Select(c=>char.IsLetterOrDigit(c)?c:'-').ToArray());
            return Results.File(LetterPdf.Build(type,$"{start} to {end} · Quetta time",headings,data,book.Office,phone,"ride.sarpadi.com"),"application/pdf",$"quetta-ride-{slug}-{start}-to-{end}.pdf");
        }
        if(string.Equals(export,"csv",StringComparison.OrdinalIgnoreCase)){
            var slug=new string(type.ToLowerInvariant().Select(c=>char.IsLetterOrDigit(c)?c:'-').ToArray());
            return Results.File(ReportCsv(headings,data),"text/csv",$"quetta-ride-{slug}-{start}-to-{end}.csv");
        }
        var presets="<div class='preset-row no-print' role=group aria-label='Quick dates'><button type=button class=tone-ghost data-span=0>Today</button><button type=button class=tone-ghost data-span=6>7 days</button><button type=button class=tone-ghost data-span=29>30 days</button><button type=button class=tone-ghost data-span=month>This month</button><button type=button class=tone-ghost data-span=89>90 days</button></div>";
        var context=$"<p class=report-range>{E(start)} through {E(end)} · Quetta time"+(type=="System audit logs"?"":$" · {E(vehicle)} · {E(status)}")+"</p>";
        var tools=$"<div class=heading-tools><a class='action tone-gold' href='{E(ReportHref(type,start,end,vehicle,status,true))}'>{Icon("download")}<span>Download CSV</span></a><a class='action tone-navy' href='{E(ReportPdfHref(type,start,end,vehicle,status))}'>{Icon("download")}<span>Download PDF</span></a><button type=button class=tone-teal onclick='window.print()'>{Icon("print")}<span>Print Report</span></button></div>";
        return ConsolePage(ctx,"Reports & exports","Pick a report and dates. Search, sort and column filters run instantly on this page.",
            $"<form class='fields report-filter' method=get>{filters}{presets}<button class=tone-teal>Run report</button></form>"+Panel(type,kpis+context+DataTable(headings,data)),tools);
    }
    static bool CanSeePerson(HttpContext ctx,string role)=>role switch{"riders"=>StaffAccess.Has(ctx.User,"riders"),"customers"=>StaffAccess.Has(ctx.User,"bookings"),_=>false};
    static async Task<IResult> PeoplePage(string role,HttpContext ctx,IAntiforgery af,RideDb db,string? q,int? page){
        if(!CanSeePerson(ctx,role))return Results.Forbid();
        string filter=q?.Trim()??"",accountRole=role=="riders"?"Partner":"Customer";
        int index=Math.Clamp(page??0,0,10000);
        var people=await db.Set<Account>().Where(a=>a.Role==accountRole&&(filter==""||a.Name.Contains(filter)||a.Phone.Contains(filter))).OrderBy(a=>a.Name).ThenBy(a=>a.Id).Skip(index*30).Take(31).ToListAsync();
        var shown=people.Take(30).ToList();
        var ids=shown.Select(a=>a.Id).ToArray();
        var token=Token(ctx,af);
        string table;
        if(!riderRole(role))
        {
            var completed=await (from t in db.Set<Trip>() join quote in db.Set<Quote>() on t.QuoteId equals quote.Id
                             where ids.Contains(t.CustomerId) && t.State=="Completed"
                             select new { t.CustomerId, quote.Fare }).ToListAsync();
            var trips=completed.GroupBy(x=>x.CustomerId).Select(g=>new { Id=g.Key, Trips=g.Count(), Spend=g.Sum(x=>x.Fare) }).ToList();
            var ratingRows=await (from rating in db.Set<CustomerRating>() join t in db.Set<Trip>() on rating.TripId equals t.Id
                             where ids.Contains(t.CustomerId)
                             select new { t.CustomerId, rating.Stars }).ToListAsync();
            var stars=ratingRows.GroupBy(x=>x.CustomerId).Select(g=>new { Id=g.Key, Avg=g.Average(x=>(double)x.Stars) }).ToList();
            var creds=await db.Set<CustomerCredential>().Where(c=>ids.Contains(c.AccountId)).ToDictionaryAsync(c=>c.AccountId);
            var rows=string.Concat(shown.Select(a=>{
                var trip=trips.FirstOrDefault(x=>x.Id==a.Id);
                var star=stars.FirstOrDefault(x=>x.Id==a.Id);
                int count=trip?.Trips??0; long spend=trip?.Spend??0;
                creds.TryGetValue(a.Id,out var cred);
                var tier=CustomerTier(count,spend,star?.Avg);
                var accessLabel=a.Enabled?"Suspend":"Activate";
                var mark = !a.Enabled && SiteDesk.Marks().TryGetValue(a.Id.ToString(), out var saved) ? saved : a.Enabled ? "Active" : "Suspended";
                return $"<tr><td class=amount>{a.Id.ToString()[..8]}</td><td><a href='/admin/people/customers/{a.Id}'>{E(a.Name)}</a></td><td class=amount>{E(a.Phone)}</td><td>{(cred?.Email==null?"—":"On file")}</td><td>{(cred?.Cnic==null?"—":"On file")}</td><td>{Badge(tier)}</td><td class=amount>{count}</td><td>{Badge(mark)}</td><td class=row-actions><a class='pill view' href='/admin/people/customers/{a.Id}'>View</a>"+
                    Form($"/admin/standing",token,Hidden("id",a.Id)+Hidden("action",a.Enabled?"suspend":"activate")+Hidden("back","customers"),accessLabel,"row-review hold")+
                    Form($"/admin/standing",token,Hidden("id",a.Id)+Hidden("action","block")+Hidden("back","customers"),"Block","row-review block")+"</td></tr>";
            }));
            table=rows.Length==0?Empty("No customers found","Registered customers appear here."):"<div class=table-scroll><table class=desk-table><thead><tr><th>ID</th><th>Name</th><th>Mobile</th><th>Email</th><th>CNIC</th><th>Rank</th><th>Rides</th><th>Status</th><th>Actions</th></tr></thead><tbody>"+rows+"</tbody></table></div><p class=field-hint>Rank follows completed rides, spend and stars. Gold is the highest, then Silver, then Regular. Suspend blocks sign-in. The account stays so ride history is kept.</p>";
        }
        else
        {
            var links=string.Concat(shown.Select(a=>$"<tr><td><a href='/admin/people/riders/{a.Id}'>{E(a.Name)}</a></td><td class=amount>{E(a.Phone)}</td><td>{Badge(a.Enabled?"Active":"Suspended")}</td><td><a class='pill view' href='/admin/people/riders/{a.Id}'>View</a></td></tr>"));
            table=links.Length==0?Empty("No riders found","Registered riders appear here."):"<div class=table-scroll><table class=desk-table><thead><tr><th>Name</th><th>Mobile</th><th>Status</th><th></th></tr></thead><tbody>"+links+"</tbody></table></div>";
        }
        return ConsolePage(ctx,role=="riders"?"Rider ranks & profiles":"Customers","Search by name or mobile number. Open a row for the full record.",Panel("Directory",Search("Name or mobile",filter,"Search")+table+Pager(index,people.Count>30,filter)));
    }
    static bool riderRole(string role)=>role=="riders";
    static string CustomerTier(int trips,long spend,double? stars) =>
        trips>=40 || spend>=8_000_000 || (stars>=4.8 && trips>=15) ? "Gold" :
        trips>=10 || spend>=2_000_000 || (stars>=4.4 && trips>=4) ? "Silver" : "Regular";
    static async Task<IResult> SetPersonAccess(string role,Guid id,HttpContext ctx,RideDb db)
    {
        if(!CanSeePerson(ctx,role)) return Results.Forbid();
        var person=await db.Set<Account>().FindAsync(id);
        if(person==null||person.Role!=(role=="riders"?"Partner":"Customer")) throw new RuleError("Account not found.",404);
        var enabled=(await ctx.Request.ReadFormAsync())["enabled"]=="true";
        person.Enabled=enabled;
        Audit(db,ctx.User,enabled?"Activated account":"Suspended account",id.ToString(),role);
        return Results.Redirect("/admin/people/"+role+"?q="+Uri.EscapeDataString(person.Phone));
    }
    static async Task<IResult> ResetCustomerPassword(string role,Guid id,HttpContext ctx,RideDb db)
    {
        if(role!="customers"||!CanSeePerson(ctx,role)) return Results.Forbid();
        var person=await db.Set<Account>().FindAsync(id);
        if(person is not { Role: "Customer" }) throw new RuleError("Customer not found.",404);
        var form=await ctx.Request.ReadFormAsync();
        var next=form["password"].ToString();
        if(next.Length<8||next.Length>128||next!=form["confirm"].ToString()) throw new RuleError("Use 8 to 128 characters and make both password fields match.",400);
        var credential=await db.Set<CustomerCredential>().FindAsync(id) ?? throw new RuleError("This customer signs in by SMS, so there is no password to reset.",404);
        credential.PasswordHash=new PasswordHasher<CustomerCredential>().HashPassword(credential,next);
        credential.ResetCode=null; credential.ResetUntil=null; credential.ResetAttempts=0;
        Audit(db,ctx.User,"Reset customer password",id.ToString(),"Set from the admin desk");
        return Results.Redirect("/admin/people/customers/"+id);
    }
    static async Task<IResult> PersonPage(string role,Guid id,HttpContext ctx,IAntiforgery af,RideDb db,int? page){
        if(!CanSeePerson(ctx,role))return Results.Forbid();
        bool rider=role=="riders";
        var person=await db.Set<Account>().FindAsync(id);
        if(person==null||person.Role!=(rider?"Partner":"Customer"))return Results.NotFound();
        var trips=from t in db.Set<Trip>() join q in db.Set<Quote>() on t.QuoteId equals q.Id where rider?t.RiderId==id:t.CustomerId==id select new{t.Id,t.State,t.Created,q.Fare,q.VehicleType,q.FareBasisJson};
        var done=trips.Where(x=>x.State=="Completed");
        int count=await done.CountAsync();
        var stars=rider?await (from r in db.Set<Rating>() join t in db.Set<Trip>() on r.TripId equals t.Id where t.RiderId==id select (double?)r.Stars).AverageAsync():
            await (from r in db.Set<CustomerRating>() join t in db.Set<Trip>() on r.TripId equals t.Id where t.CustomerId==id select (double?)r.Stars).AverageAsync();
        var initials=string.Concat(person.Name.Split(' ',StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p=>char.ToUpperInvariant(p[0])));
        if(initials.Length==0) initials="QR";
        var token=Token(ctx,af);
        var mark=person.Enabled?"Active":"Suspended";
        var code=(rider?"#RDR-":"#CUST-")+person.Id.ToString("N")[..6].ToUpperInvariant();
        var actions=rider
            ? "<a class='pill edit' href='/admin/rider-files?id="+id+"'>Edit rider</a>"+
              Form("/admin/standing",token,Hidden("id",id)+Hidden("action","approve")+Hidden("back","riders"),"Approve","row-review approve")+
              Form("/admin/standing",token,Hidden("id",id)+Hidden("action","suspend")+Hidden("back","riders"),"Suspend","row-review hold")+
              Form("/admin/standing",token,Hidden("id",id)+Hidden("action","block")+Hidden("back","riders"),"Block","row-review block")+
              $"<a class='action tone-navy' href='/admin/rider-files/{id}/agreement'>Export official PDF</a>"
            : "<a class='pill edit' href='#password'>Edit profile</a>"+
              Form("/admin/standing",token,Hidden("id",id)+Hidden("action",person.Enabled?"suspend":"activate")+Hidden("back","customers"),person.Enabled?"Suspend":"Activate","row-review hold")+
              Form("/admin/standing",token,Hidden("id",id)+Hidden("action","block")+Hidden("back","customers"),"Block","row-review block")+
              "<button type=button class='action tone-navy' onclick='window.print()'>Export official PDF</button>";
        var b=new StringBuilder($"<p class=crumb>Fleet & Users / {(rider?"Rider ranks & profiles":"Customers")} / {E(person.Name)} ({code})</p>"+
            $"<section class=profile-hero><div class=avatar aria-hidden=true>{E(initials)}</div><div class=hero-copy><h2>{E(person.Name)} <span class=pid>{code}</span> {Badge(mark)}</h2><p>{E(person.Phone)} · {count} completed rides · Rating {(stars is null?"Unrated":stars.Value.ToString("0.0"))}</p></div><div class=hero-actions>{actions}</div></section>");
        if(!rider)
        {
            var spend=await done.SumAsync(x=>x.Fare);
            var wallet=await Wallet.Available(db,id);
            var cred=await db.Set<CustomerCredential>().FindAsync(id);
            string Shown(string? value)=>string.IsNullOrWhiteSpace(value)?"—":value.Contains('@')||value.Count(c=>c=='-')>=2?value:"On file";
            var tier=CustomerTier(count,spend,stars);
            b.Append("<p class=profile-line>Phone: "+E(person.Phone)+" · CNIC: "+E(Shown(cred?.Cnic))+" · Email: "+E(Shown(cred?.Email))+" · Rank: "+Badge(tier)+"</p>");
            b.Append("<div class=split-cards id=password>"+
                Panel("Account security",Form($"/admin/people/customers/{id}/password",token,Input("password","New password","password",attributes:"minlength=8 maxlength=128 autocomplete=new-password")+Input("confirm","Confirm new password","password",attributes:"minlength=8 maxlength=128 autocomplete=new-password"),"Reset password")+
                    "<p class=field-hint>Rank is Gold, Silver or Regular from completed rides, spend and stars. Suspending keeps the ride history and blocks sign-in.</p>")+
                Panel("Spending", "<dl class=mini-stats><div class=spend><dt>Total spend</dt><dd>"+Rules.Pkr(spend)+"</dd></div><div class=rides><dt>Completed rides</dt><dd>"+count+"</dd></div><div class=wallet><dt>Wallet balance</dt><dd>"+Rules.Pkr(wallet)+"</dd></div></dl>")+
                "</div>");
        }
        if(rider){
            var offers=db.Set<Offer>().Where(o=>o.RiderId==id && o.State!="Pending" && o.State!="Cancelled");
            int total=await offers.CountAsync();
            int accepted=await offers.CountAsync(o=>o.State=="Accepted"||o.State=="Proposed"||o.State=="Selected");
            double rate=total==0?0:100d*accepted/total;
            string tier=count>=500&&rate>=90&&stars>=4.8?"Platinum":count>=150&&rate>=80&&stars>=4.5?"Gold":count>=30&&rate>=65&&stars>=4?"Silver":"Bronze";
            var profile=await db.Set<Rider>().SingleOrDefaultAsync(r=>r.AccountId==id);
            SiteDesk.Riders().TryGetValue(id.ToString(), out var file);
            file ??= new RiderFile();
            b.Append($"<p class=profile-line>Father: {E(string.IsNullOrEmpty(file.FatherName)?"—":file.FatherName)} · CNIC: {E(string.IsNullOrEmpty(file.Cnic)?"—":file.Cnic)} · Mobile: {E(person.Phone)}</p>");
            b.Append("<div class=split-cards>"+
                Panel("Rider rank", $"<p class=rank-name>{E(tier)}</p><p>Acceptance {rate:0.#}% ({accepted}/{total})</p><p>Rating {(stars is null?"unrated":stars.Value.ToString("0.0"))} · {count} completed rides</p>")+
                Panel("Vehicle", $"<p class=rank-name>{E(CategoryLabel(profile?.VehicleType ?? "Bike"))}</p><p>{(file.AlsoDelivery?"Also available for parcel delivery":"Passenger rides")}</p><p>Registration {E(string.IsNullOrEmpty(profile?.Plate)?"—":profile!.Plate)}</p>")+
                Panel("Licence and wallet", $"<p>Licence {E(string.IsNullOrEmpty(file.Licence)?"—":file.Licence)}</p><p>Issued {E(string.IsNullOrEmpty(file.LicenceFrom)?"—":file.LicenceFrom)} · Expires {E(string.IsNullOrEmpty(file.LicenceTo)?"—":file.LicenceTo)}</p><p class=rank-name>Wallet {Rules.Pkr(await Wallet.Available(db,id))}</p>")+
                "</div>");
            var docs=await db.Set<Document>().Where(d=>d.RiderId==id&&d.Status!="Replaced").OrderByDescending(d=>d.Created).ToListAsync();
            var docRows=string.Concat(docs.DistinctBy(x=>x.Kind).Select(d=>$"<tr><td>{E(d.Kind)}</td><td>{Time(d.Created)}</td><td>{Badge(d.Status)}</td><td><a class='pill view' href='/admin/doc/{d.Id}'>View file</a></td></tr>"));
            b.Append(Panel("Document verification", docRows.Length==0?Empty("No documents","Uploaded CNIC, licence and vehicle papers appear here."):
                "<div class=table-scroll><table class=desk-table><thead><tr><th>Document</th><th>Added</th><th>Status</th><th>Actions</th></tr></thead><tbody>"+docRows+"</tbody></table></div>"));
            foreach(var t in await db.Set<RideTarget>().ToListAsync()){
                var now=DateTime.UtcNow;var progress=await Commerce.Progress(db,t,id,now);var since=Commerce.PeriodStart(t,now);
                var award=await db.Set<TargetAward>().FirstOrDefaultAsync(x=>x.RiderId==id&&x.TargetId==t.Id&&x.PeriodStart==since);
                string Unit(long n)=>t.Metric=="Revenue"?Rules.Pkr(n):n.ToString();
                b.Append(Panel(t.Period+" "+t.Metric,$"<progress value='{Math.Min(progress,t.Threshold)}' max='{t.Threshold}'></progress> {Unit(progress)} / {Unit(t.Threshold)} · {Rules.Pkr(t.Reward)} · {(award==null?"In progress":award.Posted?"Paid":"Awaiting payout")}"));
            }
        }else b.Append("");
        int index=Math.Clamp(page??0,0,10000);
        var history=await trips.OrderByDescending(x=>x.Created).ThenBy(x=>x.Id).Skip(index*40).Take(41).ToListAsync();
        b.Append(Panel("Ride history",DataTable(["Quetta date","Vehicle","State","Fare","Applied promo"],history.Take(40).Select(x=>new[]{x.Created.AddHours(5).ToString("yyyy-MM-dd"),CategoryLabel(x.VehicleType),x.State,Rules.Pkr(x.Fare),FareBasis.Read(new Quote{FareBasisJson=x.FareBasisJson})?.Promo??"—"}))+Pager(index,history.Count>40,"")));
        return ConsolePage(ctx,person.Name,rider?"Rider ranks and profile":"Customer profile",b.ToString());
    }
}

using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapDashboard(RouteGroupBuilder admin)
    {
        admin.MapGet("", Overview);
        admin.MapGet("/deception", DeceptionPage);
        admin.MapPost("/deception/warn", WarnDeception);
        admin.MapPost("/deception/suspend", SuspendDeception);
        admin.MapGet("/find", FindPage);
        admin.MapGet("/access-denied",(HttpContext ctx) =>
            ConsolePage(ctx,"Access restricted","Your account does not have permission to use this workspace.",
                "<a class=action href='/admin'>Back to overview</a>",status:403));
        admin.MapGet("/activity",ActivityPage).RequireAuthorization(policy => policy.RequireRole(StaffAccess.Owner));
        var controls = admin.MapGroup("/features").RequireAuthorization(policy =>
            policy.RequireAssertion(c => StaffAccess.Has(c.User,"features")));
        controls.MapGet("",FeaturesPage);
        controls.MapPost("/{code}",UpdateFeature);
        var accounts = admin.MapGroup("/access").RequireAuthorization(policy => policy.RequireRole(StaffAccess.Owner));
        accounts.MapGet("",AdministratorList);
        accounts.MapGet("/new",(HttpContext ctx,IAntiforgery af) =>
            AccessForm(ctx,af,null,[],true));
        accounts.MapGet("/{id}",EditAdmin);
        accounts.MapPost("/new",CreateAdmin);
        accounts.MapPost("/{id}",UpdateAdmin);
        admin.MapGet("/profile",(HttpContext ctx,IAntiforgery af,string? saved)=>ProfilePage(ctx,af,null,saved=="1"));
        admin.MapPost("/profile/password",ChangeOwnPassword);
    }

    static async Task<IResult> Overview(HttpContext ctx, RideDb db, IAntiforgery af)
    {
        bool Can(string code) => StaffAccess.Has(ctx.User, code);
        var alerts = Can("bookings") || Can("riders") ? await Deception.Scan(db) : [];
        var metrics = new StringBuilder();
        void Metric(string name, int count, string icon, string tone, string url)
        {
            metrics.Append($"<div class='metric {tone}'><dt><span class=metric-icon>{Icon(icon)}</span><span class=metric-label><a href='{url}'>{E(name)}</a></span></dt><dd>{count:N0}</dd></div>");
        }
        if (Can("bookings") || Can("riders"))
        {
            var high = alerts.Count(a => a.High);
            metrics.Append($"<div class='metric danger'><dt><span class=metric-icon>{Icon("shield")}</span><span class=metric-label><a href='/admin/deception'>Trick / Deception Alerts</a>" +
                (high > 0 ? "<small class=risk-chip>High Risk</small>" : "") + $"</span></dt><dd>{alerts.Count:N0}</dd></div>");
        }
        else if (Can("support"))
            Metric("Open complaints", await db.Set<Ticket>().CountAsync(t => t.Status == "Open"), "alerts", "hot", "/admin/support");
        if(Can("bookings"))
        {
            Metric("Searching for a rider",await db.Set<Trip>().CountAsync(t=>t.State=="Searching"),"dispatch","amber","/admin/dispatch?q=Searching");
            var midnight = DateTime.UtcNow.AddHours(5).Date.AddHours(-5);
            Metric("Bookings today",await db.Set<Trip>().CountAsync(t=>t.Created>=midnight),"clock","mint","/admin/dispatch");
        }
        if(Can("features"))
            Metric("Services paused",await db.Set<ServiceSwitch>().CountAsync(x=>!x.Enabled),"settings","amber","/admin/features?state=off");
        var body = new StringBuilder();
        string complaintPanel = "";
        if(Can("support"))
        {
            var openTickets=await (from t in db.Set<Ticket>().AsNoTracking()
                                   join a in db.Set<Account>().AsNoTracking() on t.AccountId equals a.Id
                                   where t.Status=="Open"
                                   orderby t.Created descending
                                   select new{t.Id,t.Message,t.Created,t.TripId,a.Name,a.Role}).Take(8).ToListAsync();
            int openCount=await db.Set<Ticket>().CountAsync(t=>t.Status=="Open");
            if(openCount>0)
                body.Append($"<a class=safety-alert href='/admin/support'><strong>{openCount} open complaint{(openCount==1?"":"s")}</strong><span>Review them before other work. A customer or rider is waiting.</span></a>");
            var complaintRows=openTickets.Count==0
                ? "<p class=field-hint>No open complaints.</p>"
                : "<div class=table-scroll><table class=desk-table><thead><tr><th>From</th><th>Complaint</th><th>When</th><th></th></tr></thead><tbody>"+
                  string.Concat(openTickets.Select(t=>$"<tr><td>{E(t.Name)}<small>{E(t.Role)}</small></td><td>{E(t.Message.Length>140?t.Message[..140]:t.Message)}</td><td>{Time(t.Created)}</td><td><a class='pill edit' href='/admin/support'>Review</a></td></tr>"))+
                  "</tbody></table></div>";
            if (openCount > 0)
                complaintPanel = Panel("Priority complaints", complaintRows + "<p><a href='/admin/support'>Open the complaints desk</a></p>");
        }
        body.Append("<div class=stat-board>");
        body.Append(await DeskStats(ctx, db));
        if (metrics.Length > 0) body.Append("<dl class=metrics>" + metrics + "</dl>");
        body.Append("</div>");
        if (Can("bookings") || Can("riders")) body.Append(TrickBoard(ctx, af, alerts, true));
        if (complaintPanel.Length > 0) body.Append(complaintPanel);
        var links = StaffAccess.Modules.Where(m=>Can(m.Code) && m.Code!="support").DistinctBy(m=>m.Url)
            .Select(m=>WorkspaceLink(m.Url,m.Label,m.Icon)).ToList();
        if(Can("support")) links.Insert(0, WorkspaceLink("/admin/support","Support cases","support"));
        if(ctx.User.IsInRole(StaffAccess.Owner))
        {
            links.Add(WorkspaceLink("/admin/access","Administrators","riders"));
            links.Add(WorkspaceLink("/admin/operations","Staff and alerts","alerts"));
        }
        body.Append(Panel("Workspaces",links.Count>0 ? "<div class=work-grid>"+string.Concat(links)+"</div>" :
            Empty("No workspaces assigned","Contact your super admin to request access.")));
        if(ctx.User.IsInRole(StaffAccess.Owner))
        {
            var events=await db.Set<Audit>().OrderByDescending(a=>a.At).ThenByDescending(a=>a.Id).Take(8).ToListAsync();
            body.Append(Panel("Recent staff activity",ActivityTable(events)+
                "<a class=activity-link href='/admin/activity'>View all staff activity</a>"));
        }
        return ConsolePage(ctx,"Operations overview","Quetta service activity and your assigned workspaces.",body.ToString());
    }

    static async Task<string> DeskStats(HttpContext ctx,RideDb db)
    {
        bool Can(string code) => StaffAccess.Has(ctx.User,code);
        if(!Can("bookings") && !Can("riders") && !Can("finance")) return "";
        var cards = new StringBuilder("<dl class='metrics desk-stats'>");
        void Card(string name,string value,string icon,string tone,string url) =>
            cards.Append($"<div class='metric {tone}'><dt><span class=metric-icon>{Icon(icon)}</span><span class=metric-label><a href='{url}'>{E(name)}</a></span></dt><dd>{E(value)}</dd></div>");
        if(Can("bookings"))
            Card("Total rides",(await db.Set<Trip>().CountAsync()).ToString("N0"),"dispatch","blue","/admin/dispatch");
        if(Can("riders"))
        {
            Card("Active riders",(await db.Set<Rider>().CountAsync(r=>r.Approved)).ToString("N0"),"riders","mint","/admin/riders?status=Approved");
            Card("Pending approvals",(await db.Set<Rider>().CountAsync(r=>r.Review=="Pending")).ToString("N0"),"alerts","amber","/admin/riders?status=Pending");
        }
        if(Can("bookings") || Can("finance"))
        {
            var midnight = DateTime.UtcNow.AddHours(5).Date.AddHours(-5);
            var revenue = await (from t in db.Set<Trip>() join q in db.Set<Quote>() on t.QuoteId equals q.Id
                                 where t.State=="Completed" && t.Completed!=null && t.Completed>=midnight select (long?)q.Fare).SumAsync() ?? 0;
            Card("Daily revenue",Rules.Pkr(revenue),"finance","teal","/admin/reports");
        }
        cards.Append("</dl>");
        return cards.ToString();
    }

    static async Task<IResult> DeceptionPage(HttpContext ctx, RideDb db, IAntiforgery af)
    {
        if (!StaffAccess.Has(ctx.User, "bookings") && !StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var alerts = await Deception.Scan(db);
        return ConsolePage(ctx, "Trick / Deception Alerts",
            "Customer cancels checked against the rider's chat, the cancelled route, and the next start.",
            TrickBoard(ctx, af, alerts, false));
    }

    static async Task<IResult> WarnDeception(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "riders") && !StaffAccess.Has(ctx.User, "bookings")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["rider"], out var rider) || !Guid.TryParse(form["trip"], out var trip))
            throw new RuleError("Choose an alert.", 400);
        var account = await db.Set<Account>().FindAsync(rider);
        if (account is not { Role: "Partner" }) throw new RuleError("Rider not found.", 404);
        db.Add(new Notice { AccountId = rider, Kind = "DeceptionWarning", TripId = trip, Due = DateTime.UtcNow });
        Audit(db, ctx.User, "Warned rider", rider.ToString(), "Trick / deception on trip " + trip);
        return Results.Redirect(SafeAdmin(form["back"]));
    }

    static async Task<IResult> SuspendDeception(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["rider"], out var id) || !Guid.TryParse(form["trip"], out var trip))
            throw new RuleError("Choose a rider.", 400);
        var account = await db.Set<Account>().FindAsync(id) ?? throw new RuleError("Rider not found.", 404);
        if (account.Role != "Partner") throw new RuleError("Rider not found.", 404);
        var row = await db.Set<Rider>().SingleOrDefaultAsync(r => r.AccountId == id);
        if (row?.Review is "Approved (development)" or "Testing")
            throw new RuleError("This demo rider stays approved. Suspend a live rider only.", 400);
        account.Enabled = false;
        var marks = SiteDesk.Marks();
        marks[id.ToString()] = "Suspended";
        SiteDesk.SaveMarks(marks);
        if (row != null) { row.Online = false; row.Review = "Suspended"; }
        await db.Set<Session>().Where(s => s.AccountId == id && !s.Revoked).ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true));
        db.Add(new Notice { AccountId = id, Kind = "DeceptionWarning", TripId = trip, Due = DateTime.UtcNow });
        Audit(db, ctx.User, "Suspended rider", id.ToString(), "Trick / deception on trip " + trip);
        return Results.Redirect("/admin");
    }

    static string SafeAdmin(string? back)
    {
        if (string.IsNullOrEmpty(back) || !back.StartsWith("/admin", StringComparison.Ordinal)) return "/admin";
        if (back.Contains('\\') || back.Contains("//") || back.Contains("..") || back.Length > 80) return "/admin";
        return back;
    }

    static string TrickBoard(HttpContext ctx, IAntiforgery af, List<Deception.Alert> alerts, bool overview)
    {
        var token = Token(ctx, af);
        var back = overview ? "/admin" : "/admin/deception";
        bool canSuspend = StaffAccess.Has(ctx.User, "riders");
        bool canWarn = canSuspend || StaffAccess.Has(ctx.User, "bookings");
        var shown = overview ? alerts.Take(4).ToList() : alerts;
        var high = alerts.Count(a => a.High);
        var head = "<header class=trick-head><div><h2>Trick / Deception Detection Alerts" +
            (high > 0 ? $" <span class=risk-pill>High Risk ({high})</span>" : "") +
            "</h2><p>Recent suspicious customer-rider collusion and false cancellations detected via route tracking</p></div>" +
            (overview && alerts.Count > shown.Count ? "<a class=trick-all href='/admin/deception'>View All Alerts</a>" : "") +
            "</header>";
        if (shown.Count == 0)
            return "<section class='panel trick-panel'>" + head +
                "<p class=field-hint>No trick alerts in the last 2 days. A customer cancel is flagged only when the rider's next start lines up with that trip.</p></section>";
        var rows = new StringBuilder();
        foreach (var a in shown)
        {
            var who = $"<a class=trick-code href='/admin/people/riders/{a.RiderId}'>#{E(a.RiderCode)}</a>" +
                $"<div class=trick-name>{Icon("user")}<span>{E(a.RiderName)}</span><em>{E(a.Vehicle)}</em></div>" +
                $"<span class='trick-score{(a.High ? " high" : "")}'>{a.Score}% Trick Probability</span>";
            var book = $"<b>{E(a.CancelLine)}</b><div>Customer Pickup: <strong>{E(a.Pickup)}</strong> → Dropoff: <strong>{E(a.Dropoff)}</strong></div>" +
                "<div class=trick-status>Status: <span class='badge red'>Cancelled by Customer</span></div>";
            var acts = $"<a class='trick-btn gps' href='/admin/trip/{a.TripId}'>{Icon("dispatch")} View GPS Trace</a><div class=trick-pair>";
            if (canWarn) acts += TrickAct("/admin/deception/warn", token, a, back, "Warn", "warn");
            if (canSuspend) acts += TrickAct("/admin/deception/suspend", token, a, back, "Suspend", "stop");
            acts += "</div>";
            rows.Append($"<tr><td class=trick-who>{who}</td><td class=trick-book>{book}</td><td class=trick-trace>{E(a.TraceLine)}</td><td class=trick-actions>{acts}</td></tr>");
        }
        var note = shown[0].High
            ? "System alert: High probability of an offline ride to bypass the company commission. This does not take money by itself."
            : "System alert: Possible offline ride. Check the cancelled trip against the rider's next start. This does not take money by itself.";
        return "<section class='panel trick-panel'>" + head +
            "<div class=table-scroll><table class='desk-table trick-table'><thead><tr><th>Rider Info</th><th>Cancelled Booking Details</th><th>Post-Cancel GPS & Next Booking Trace</th><th>Actions</th></tr></thead><tbody>" +
            rows + "</tbody></table></div><p class=trick-note>" + Icon("alerts") + E(note) + "</p></section>";
    }

    static string TrickAct(string action, string token, Deception.Alert alert, string back, string label, string tone) =>
        $"<form method=post action='{action}'>{token}{Hidden("rider", alert.RiderId)}{Hidden("trip", alert.TripId)}{Hidden("back", back)}<button class='trick-btn {tone}' type=submit>{E(label)}</button></form>";

    static async Task<IResult> FindPage(HttpContext ctx,RideDb db,string? q)
    {
        var term = q?.Trim() ?? "";
        if(term.Length < 2)
            return ConsolePage(ctx,"Search","Look across customers, riders and rides.",
                Empty("Type at least two characters","The top search looks through names, mobile numbers, plates and ride ids."));
        var body = new StringBuilder();
        if(StaffAccess.Has(ctx.User,"bookings"))
        {
            var customers = await db.Set<Account>().AsNoTracking().Where(a=>a.Role=="Customer" && (a.Name.Contains(term) || a.Phone.Contains(term)))
                .OrderBy(a=>a.Name).Take(20).ToListAsync();
            body.Append(Panel("Customers", customers.Count==0 ? Empty("No customers","Try another name or mobile number.")
                : "<ul class=find-list>"+string.Concat(customers.Select(a=>$"<li><a href='/admin/people/customers/{a.Id}'>{E(a.Name)}</a><span>{E(a.Phone)}</span></li>"))+"</ul>"));
        }
        if(StaffAccess.Has(ctx.User,"riders"))
        {
            var riders = await (from r in db.Set<Rider>() join a in db.Set<Account>() on r.AccountId equals a.Id
                                where a.Name.Contains(term) || a.Phone.Contains(term) || r.Plate.Contains(term)
                                orderby a.Name select new { a.Id, a.Name, a.Phone, r.Plate, r.Review }).Take(20).ToListAsync();
            body.Append(Panel("Riders", riders.Count==0 ? Empty("No riders","Try a name, mobile number or plate.")
                : "<ul class=find-list>"+string.Concat(riders.Select(a=>$"<li><a href='/admin/riders?q={Uri.EscapeDataString(a.Plate.Length>0?a.Plate:a.Name)}'>{E(a.Name)}</a><span>{E(a.Phone)} · {E(a.Plate)} · {E(a.Review)}</span></li>"))+"</ul>"));
        }
        if(StaffAccess.Has(ctx.User,"bookings") && Guid.TryParse(term,out var id))
        {
            var trip = await db.Set<Trip>().AsNoTracking().FirstOrDefaultAsync(t=>t.Id==id);
            body.Append(Panel("Ride", trip==null ? Empty("No ride with that id","Paste the full ride id.")
                : $"<p><a href='/admin/trip/{trip.Id}'>{E(trip.State)}</a> · {Time(trip.Created)}</p>"));
        }
        if(body.Length==0) body.Append(Empty("Nothing you can search","This login cannot open customers, riders or rides."));
        return ConsolePage(ctx,"Search","Results for "+term,body.ToString());
    }

    static string WorkspaceLink(string url,string title,string icon) =>
        $"<a class='work-link work-{icon}' href='{url}'>{Icon(icon)}<strong>{E(title)}</strong><span aria-hidden=true>›</span></a>";

    static IResult ProfilePage(HttpContext ctx,IAntiforgery af,string? error,bool saved)
    {
        var name = ctx.User.Identity?.Name ?? "Staff";
        var note = saved ? "<p role=status class=feedback>Password updated.</p>" : "";
        var alert = string.IsNullOrEmpty(error) ? "" : $"<p class=notice role=alert>{E(error)}</p>";
        var fields = Input("current","Current password","password",attributes:"autocomplete=current-password") +
            Input("next","New password","password",attributes:"minlength=12 maxlength=128 autocomplete=new-password") +
            Input("confirm","Confirm new password","password",attributes:"minlength=12 maxlength=128 autocomplete=new-password");
        var account = $"<dl class=facts><div><dt>Username</dt><dd>{E(name)}</dd></div><div><dt>Access</dt><dd>{E(StaffRole(ctx))}</dd></div></dl>";
        var password = note + alert + Form("/admin/profile/password",Token(ctx,af),fields,"Update password") +
            "<p class=field-hint>At least 12 characters, with upper and lower case, a number, and a symbol.</p>";
        return ConsolePage(ctx,"Your profile","Account details for this staff login.",
            Panel("Profile",account) + $"<div id=password>{Panel("Edit password",password)}</div>");
    }

    static async Task<IResult> ChangeOwnPassword(HttpContext ctx,UserManager<IdentityUser> users,SignInManager<IdentityUser> sign,RideDb db,IAntiforgery af)
    {
        var form = await ctx.Request.ReadFormAsync();
        var next = form["next"].ToString();
        if (next.Length is < 12 or > 128 || next != form["confirm"].ToString())
            return ProfilePage(ctx,af,"New password must be 12 to 128 characters and both new fields must match.",false);
        var user = await users.GetUserAsync(ctx.User) ?? throw new RuleError("Sign in again.",401);
        if (await users.IsLockedOutAsync(user))
            return ProfilePage(ctx,af,"This account is locked. Try again later.",false);
        var result = await users.ChangePasswordAsync(user,form["current"].ToString(),next);
        if (!result.Succeeded)
            return ProfilePage(ctx,af,result.Errors.Any(e => e.Code == "PasswordMismatch")
                ? "Current password is not correct."
                : "Use 12 to 128 characters with upper and lower case, a number, and a symbol.",false);
        Audit(db,ctx.User,"Changed own password",user.Id,"Staff updated their password");
        await sign.RefreshSignInAsync(user);
        return Results.Redirect("/admin/profile?saved=1");
    }

    static string ActivityTable(List<Audit> events) => events.Count==0
        ? Empty("No activity found","Staff changes that match this view will appear here.")
        : "<div class=table-scroll><table><thead><tr><th>Action</th><th>Staff member</th><th>Change</th><th>Quetta time</th></tr></thead><tbody>"+
          string.Concat(events.Select(a=>$"<tr><td>{E(a.Action)}</td><td>{E(a.Actor)}</td><td>{E(a.Reason)}</td><td>{Time(a.At)}</td></tr>"))+"</tbody></table></div>";

    static async Task<IResult> ActivityPage(HttpContext ctx,RideDb db,string? q,int? page)
    {
        var index=Math.Clamp(page??0,0,10000);
        var term=q?.Trim()??"";
        var events=await db.Set<Audit>().AsNoTracking()
            .Where(a=>term=="" || a.Actor.Contains(term) || a.Action.Contains(term) || a.Reason.Contains(term) || a.Subject.Contains(term))
            .OrderByDescending(a=>a.At).ThenByDescending(a=>a.Id).Skip(index*30).Take(31).ToListAsync();
        return ConsolePage(ctx,"Staff activity","Review changes to administrator access, service availability and daily operations.",
            Panel("Audit history",Search("Find activity",term,"Staff member, action or change")+ActivityTable(events.Take(30).ToList())+Pager(index,events.Count>30,term)));
    }

    static async Task<IResult> FeaturesPage(HttpContext ctx,RideDb db,IAntiforgery af,string? saved,string? state)
    {
        var rows=await db.Set<ServiceSwitch>().AsNoTracking().ToDictionaryAsync(x=>x.Code);
        var token=Token(ctx,af);
        var body=new StringBuilder();
        state=state is "on" or "off" ? state : "all";
        var active=ServiceControls.Features.Count(f=>rows.TryGetValue(f.Code,out var row)&&row.Enabled);
        string Filter(string key,string label,int count) =>
            $"<a href='/admin/features?state={key}'{(state==key?" aria-current=page":"")}>{label} <b>{count}</b></a>";
        if(ServiceControls.Features.FirstOrDefault(f=>f.Code==saved) is {} updated)
            body.Append($"<p role=status class=feedback>{E(updated.Name)} settings saved.</p>");
        body.Append("<p class=note-banner>Service switch changes automatically sync across Fares, Rider Registration, and the Customer Mobile App.</p>");
        body.Append("<nav class=filter-tabs aria-label='Service status'>"+Filter("all","All",ServiceControls.Features.Length)+
            Filter("on","On",active)+Filter("off","Off",ServiceControls.Features.Length-active)+"</nav>");
        var visible=ServiceControls.Features.Where(f=>rows.ContainsKey(f.Code)&&(state=="all" || rows[f.Code].Enabled==(state=="on"))).ToList();
        if(visible.Count==0) body.Append(Panel("Service availability",Empty(state=="off"?"No paused services":"No enabled services","Choose All to see every service switch.")));
        foreach(var group in visible.GroupBy(f=>f.Group).OrderBy(g=>g.Key=="Vehicles"?0:1).ThenBy(g=>g.Key))
        {
            var cards=new StringBuilder();
            foreach(var f in group)
            {
                var row=rows[f.Code];
                var art = f.Code switch { "Bike"=>"vehicle-bike.png", "Rickshaw"=>"vehicle-rick.png", "Car"=>"vehicle-eco.png", "CarBusiness"=>"vehicle-ac.png", "Cargo"=>"vehicle-van.png", _=>"" };
                var picture = art=="" ? "<span class=svc-fallback aria-hidden=true>"+Icon("switches")+"</span>" : $"<img class=svc-art src='/{art}' alt=''>";
                var chip = f.Code switch {
                    "Bike" or "Rickshaw" => "<span class='chip mint'>✓ Delivery Enabled</span>",
                    "Cargo" or "Parcel" => "<span class='chip mint'>✓ Cargo & Delivery</span>",
                    "Car" or "CarBusiness" => "<span class='chip gray'>Passenger Only</span>",
                    _ => ""
                };
                var edit = art=="" ? "" : "<a class='pill edit' href='/admin/pricing'>Edit</a>";
                var remove = art=="" || !row.Enabled ? "" : Form("/admin/features/"+f.Code,token,Hidden("state",state)+Hidden("version",row.Version)+Hidden("enabled","false"),"Delete","switch-delete");
                cards.Append($"<div class='switch-card svc-row {(row.Enabled?"is-on":"is-off")}'>{picture}<div><strong>{E(f.Name)}</strong><p>{E(f.Scope)}</p></div>{chip}"+
                    Form("/admin/features/"+f.Code,token,Hidden("state",state)+Hidden("version",row.Version)+Hidden("enabled",row.Enabled?"false":"true"),
                        row.Enabled?"Turn off":"Turn on","switch-action")+
                    $"<span class='lamp {(row.Enabled?"on":"off")}'><i></i>{(row.Enabled?"Active":"Paused")}</span>{edit}{remove}</div>");
            }
            if(group.Key=="Vehicles")
                body.Append("<section class=panel><div class=svc-head><div><h2>Vehicles & Services</h2><p>Manage vehicle categories, availability, and delivery options.</p></div><a class='action tone-navy' href='/admin/pricing'>+ Add New Vehicle / Service</a></div>"+cards+"<p class=field-hint>Newly added or updated services automatically propagate to active Fares, Rider Registration forms, and the City Ride Customer Mobile App.</p></section>");
            else body.Append(Panel(group.Key,cards.ToString()));
        }
        return ConsolePage(ctx,"Service switches","Control new requests across City Ride. Active trips can continue to completion.",
            "<p class=crumb>Configuration / Service switches</p>"+body);
    }

    static async Task<IResult> UpdateFeature(string code,HttpContext ctx,RideDb db)
    {
        var feature=ServiceControls.Features.FirstOrDefault(f=>f.Code==code) ?? throw new RuleError("Unknown service.",404);
        var row=await db.Set<ServiceSwitch>().FindAsync(code) ?? throw new RuleError("Service unavailable.",404);
        var form=await ctx.Request.ReadFormAsync();
        if(!bool.TryParse(form["enabled"],out var enabled) || !int.TryParse(form["version"],out var version))
            throw new RuleError("Invalid service setting.",400);
        if(version!=row.Version) throw new RuleError("This setting changed. Reload service switches before saving.",409);
        if(enabled!=row.Enabled)
        {
            row.Enabled=enabled;
            row.Version++;
            Audit(db,ctx.User,"Updated service switch",code,feature.Name+(enabled?" on":" off"));
        }
        var state=form["state"].ToString();
        return Results.Redirect("/admin/features?saved="+code+(state is "on" or "off" ? "&state="+state : ""));
    }

    static async Task<IResult> AdministratorList(HttpContext ctx,RideDb db,UserManager<IdentityUser> users,string? q,int? page)
    {
        var index=Math.Clamp(page??0,0,10000);
        var query=q?.Trim().ToUpperInvariant()??"";
        var list=await db.Users.Where(u=>query=="" || u.NormalizedUserName!.Contains(query))
            .OrderBy(u=>u.NormalizedUserName).ThenBy(u=>u.Id).Skip(index*30).Take(31).ToListAsync();
        var rows=new StringBuilder();
        var pageUsers=list.Take(30).ToList();
        var ids=pageUsers.Select(u=>u.Id).ToArray();
        var grants=await StaffAccess.EffectiveGrants(db).Where(g=>ids.Contains(g.UserId)).ToListAsync();
        var userRoles=await (from m in db.UserRoles join r in db.Roles on m.RoleId equals r.Id
                             where ids.Contains(m.UserId) select new { m.UserId, r.Name }).ToListAsync();
        foreach(var user in pageUsers)
        {
            var roles=userRoles.Where(r=>r.UserId==user.Id).Select(r=>r.Name).ToList();
            var owner=roles.Contains(StaffAccess.Owner);
            var role=owner?"Super admin":roles.Contains(StaffAccess.Scoped)?"Delegated admin":string.Join(", ",roles);
            var name=owner?E(user.UserName):$"<a href='/admin/access/{E(user.Id)}'>{E(user.UserName)}</a>";
            var enabled=!await users.IsLockedOutAsync(user);
            var codes=grants.Where(g=>g.UserId==user.Id).Select(g=>g.Code).ToHashSet();
            var labels=StaffAccess.Modules.Where(m=>codes.Contains(m.Code)).Select(m=>"<li>"+E(m.Label)+"</li>").ToArray();
            var summary=owner?"All workspaces and staff management":labels.Length==0?"No workspaces assigned":
                $"<details class=permission-summary><summary>{labels.Length} assigned</summary><ul>{string.Concat(labels)}</ul></details>";
            rows.Append($"<tr><td>{name}</td><td>{E(role)}</td><td>{summary}</td><td><span class='badge {(enabled?"green":"red")}'>{(enabled?"Enabled":"Locked")}</span></td><td>{(user.TwoFactorEnabled?"Enrolled":"Pending")}</td></tr>");
        }
        var table=rows.Length==0?Empty("No matching accounts","Try a different username.") :
            "<div class=table-scroll><table><thead><tr><th>Username</th><th>Access profile</th><th>Permissions</th><th>Status</th><th>Authenticator</th></tr></thead><tbody>"+rows+"</tbody></table></div>";
        return ConsolePage(ctx,"Administrators","Create staff logins and choose which operations each person can perform.",
            Panel("Staff directory",Search("Find staff",q,"Username")+table+Pager(index,list.Count>30,q)),
            "<a class=action href='/admin/access/new'>Add administrator</a>");
    }

    static IResult AccessForm(HttpContext ctx,IAntiforgery af,IdentityUser? user,IEnumerable<string> selected,bool enabled)
    {
        var choices=selected.ToHashSet();
        var fields=user==null ? Input("name","Username",attributes:"maxlength=80 autocomplete=off")+
            Input("password","Initial password","password",attributes:"minlength=12 autocomplete=new-password") :
            Hidden("version",user.ConcurrencyStamp!);
        fields+="<fieldset class=grant-box><legend>Workspace permissions</legend><p class=field-hint>Dispatch and cash settlement include booking timelines. Editing products includes the shop catalogue.</p><div class=grant-grid>"+
            string.Concat(StaffAccess.Modules.Select(m=>Check("grant."+m.Code,m.Label,choices.Contains(m.Code))))+"</div></fieldset>";
        if(user!=null) fields+=Check("enabled","Account enabled",enabled)+Input("reason","Reason for this change",attributes:"maxlength=180");
        return ConsolePage(ctx,user==null?"Add administrator":"Access for "+user.UserName,
            "Select the permissions this account needs. Only a super admin can manage other staff accounts.",
            Panel("Account access",Form(user==null?"/admin/access/new":"/admin/access/"+user.Id,Token(ctx,af),fields,user==null?"Create administrator":"Save access")),
            "<a class=action href='/admin/access'>Staff directory</a>");
    }

    static async Task<IdentityUser> Editable(string id,UserManager<IdentityUser> users)
    {
        var user=await users.FindByIdAsync(id) ?? throw new RuleError("Staff account unavailable.",404);
        if(await users.IsInRoleAsync(user,StaffAccess.Owner)) throw new RuleError("This super admin account is protected.",403);
        return user;
    }
    static async Task<IResult> EditAdmin(string id,HttpContext ctx,UserManager<IdentityUser> users,IAntiforgery af,IUserClaimsPrincipalFactory<IdentityUser> factory)
    {
        var user=await Editable(id,users);
        var principal=await factory.CreateAsync(user);
        return AccessForm(ctx,af,user,principal.FindAll(StaffAccess.Claim).Select(c=>c.Value),!await users.IsLockedOutAsync(user));
    }
    static HashSet<string> Grants(IFormCollection form)
    {
        var selected=form.Keys.Where(k=>k.StartsWith("grant.",StringComparison.Ordinal)).Select(k=>k[6..]).ToHashSet();
        if(selected.Any(code=>!StaffAccess.Modules.Any(m=>m.Code==code))) throw new RuleError("Unknown permission.",400);
        if(selected.Contains("dispatch") || selected.Contains("finance")) selected.Add("bookings");
        if(selected.Contains("catalogue")) selected.Add("merchants");
        return selected;
    }
    static async Task Assign(IdentityUser user,HashSet<string> grants,RideDb db,UserManager<IdentityUser> users)
    {
        var old=await users.GetRolesAsync(user);
        if(!old.SequenceEqual([StaffAccess.Scoped]))
        {
            Setup.Check(await users.RemoveFromRolesAsync(user,old));
            Setup.Check(await users.AddToRoleAsync(user,StaffAccess.Scoped));
        }
        var current=await db.Set<StaffUserPermission>().Where(g=>g.UserId==user.Id).ToListAsync();
        db.RemoveRange(current.Where(g=>!grants.Contains(g.Code)));
        foreach(var code in grants.Except(current.Select(g=>g.Code)))
            db.Add(new StaffUserPermission { UserId=user.Id, Code=code });
    }
    static async Task<IResult> CreateAdmin(HttpContext ctx,RideDb db,UserManager<IdentityUser> users)
    {
        var form=await ctx.Request.ReadFormAsync();
        var grants=Grants(form);
        var user=new IdentityUser(Rules.Required(form["name"],80));
        Setup.Check(await users.CreateAsync(user,form["password"].ToString()));
        await Assign(user,grants,db,users);
        Audit(db,ctx.User,"Created delegated admin",user.Id,$"{user.UserName} · {string.Join(", ",grants.Order())}");
        return Results.Redirect("/admin/access");
    }
    static async Task<IResult> UpdateAdmin(string id,HttpContext ctx,RideDb db,UserManager<IdentityUser> users)
    {
        var user=await Editable(id,users);
        var form=await ctx.Request.ReadFormAsync();
        if(form["version"]!=user.ConcurrencyStamp) throw new RuleError("This account changed. Reload its access settings.",409);
        var reason=Rules.Required(form["reason"],180);
        var grants=Grants(form);
        await Assign(user,grants,db,users);
        var enabled=form.ContainsKey("enabled");
        Setup.Check(await users.SetLockoutEndDateAsync(user,enabled?null:DateTimeOffset.MaxValue));
        Setup.Check(await users.UpdateSecurityStampAsync(user));
        Audit(db,ctx.User,"Changed administrator access",user.Id,$"{user.UserName} · {(enabled?"enabled":"disabled")} · {string.Join(", ",grants.Order())} · {reason}");
        return Results.Redirect("/admin/access");
    }
}

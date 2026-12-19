using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;
public static partial class AdminEndpoints
{
    static string E(object? v)=>WebUtility.HtmlEncode(v?.ToString()??"");
    static string Time(DateTime v)=>DateTime.SpecifyKind(v,DateTimeKind.Utc).AddHours(5).ToString("dd MMM HH:mm");
    static string Token(HttpContext ctx,IAntiforgery af)=>"<input type=hidden name=__RequestVerificationToken value='"+E(af.GetAndStoreTokens(ctx).RequestToken)+"'>";
    static string Hidden(string name,object v)=>$"<input type=hidden name='{name}' value='{E(v)}'>";
    static void Audit(RideDb db,ClaimsPrincipal u,string action,string subject,string reason)=>db.Add(new Audit{Actor=u.Identity!.Name!,Action=action,Subject=subject,Reason=reason,At=DateTime.UtcNow});
    public static void Map(WebApplication app,string root)
    {
        string? passwordOnlyUser = app.Configuration["StaffLogin:PasswordOnlyUsername"]?.Trim();
        bool requireMfa = !app.Environment.IsDevelopment();
        bool showCodeInitially = requireMfa && string.IsNullOrEmpty(passwordOnlyUser);

        app.MapGet("/admin/login", (HttpContext ctx, IAntiforgery af) => LoginPage(ctx, af, showCodeInitially));
        app.MapPost("/admin/login", async (HttpContext ctx, IAntiforgery af, SignInManager<IdentityUser> sign, UserManager<IdentityUser> users) =>
        {
            await af.ValidateRequestAsync(ctx);
            var form = await ctx.Request.ReadFormAsync();
            string username = form["user"].ToString();
            var user = await users.FindByNameAsync(username);
            if (user == null || !(await sign.CheckPasswordSignInAsync(user, form["password"].ToString(), lockoutOnFailure: true)).Succeeded)
                return LoginPage(ctx, af, showCodeInitially, username, "Sign-in failed. Check your username and password and try again.");

            bool passwordOnly = !string.IsNullOrEmpty(passwordOnlyUser) &&
                string.Equals(user.NormalizedUserName, users.NormalizeName(passwordOnlyUser), StringComparison.Ordinal);
            if (!passwordOnly && (requireMfa || user.TwoFactorEnabled))
            {
                if (!user.TwoFactorEnabled || !await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, form["code"].ToString()))
                    return LoginPage(ctx, af, true, username, "Enter your password and a current authenticator code. Contact your administrator if you need to enroll.");
            }
            if (user.AccessFailedCount > 0 && !(await users.ResetAccessFailedCountAsync(user)).Succeeded)
                return LoginPage(ctx, af, showCodeInitially, username, "Sign-in failed. Try again.");
            await sign.SignInAsync(user, false);
            return Results.Redirect("/admin");
        }).RequireRateLimiting("phone");
        var admin=app.MapGroup("/admin").RequireAuthorization().AddEndpointFilter(async(c,next)=>{
            try {
                if(HttpMethods.IsPost(c.HttpContext.Request.Method))await c.HttpContext.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(c.HttpContext);
                return await next(c);
            }
            catch(RuleError error) when(WantsHtml(c.HttpContext)) {return ErrorPage(c.HttpContext,error.Status,error.Message);}
            catch(AntiforgeryValidationException) when(WantsHtml(c.HttpContext)) {return ErrorPage(c.HttpContext,400,"The form expired. Open a fresh copy and try again.");}
        }).AddEndpointFilter<WriteFilter>();
        admin.MapGet("/operations",StaffPage);
        MapWallet(admin);
        MapCommission(admin);
        MapCommerce(admin);
        MapCommutes(admin);
        admin.MapPost("/operations",async(HttpContext ctx,RideDb db)=>{
            if(!ctx.User.IsInRole("Administrator"))return Results.Forbid();
            var f=await ctx.Request.ReadFormAsync();var phone=f["phone"].ToString().Trim();var hours=f["hours"].ToString().Trim();
            if(phone!=""&&!System.Text.RegularExpressions.Regex.IsMatch(phone,@"^\+[1-9][0-9]{7,14}$"))throw new RuleError("Use an international phone number.",400);
            if(hours.Length>160||phone!=""&&hours=="")throw new RuleError("Enter staffed hours for this number.",400);
            var row=await db.Set<OperationsPreferences>().FindAsync(1);
            if(row==null){row=new(){Id=1};db.Add(row);}
            var channels=await db.Set<RideChannels>().FindAsync(1);
            if(channels==null){channels=new(){Id=1};db.Add(channels);}
            if(f.ContainsKey("whatsapp")){
                var wa=f["whatsapp"].ToString().Trim();
                if(wa!=""&&!System.Text.RegularExpressions.Regex.IsMatch(wa,@"^\+[1-9][0-9]{7,14}$"))throw new RuleError("Use an international WhatsApp number.",400);
                channels.WhatsApp=wa;
                string ReadChannel(string key){var value=f[key].ToString().Trim();return value.Length<=400?value:throw new RuleError("Keep payment instructions under 400 characters.",400);}
                channels.JazzCash=ReadChannel("jazzcash");channels.Easypaisa=ReadChannel("easypaisa");channels.Bank=ReadChannel("bank");
            }
            row.SupportPhone=phone;row.SupportHours=hours;row.PushEnabled=f.ContainsKey("push");
            if(f.ContainsKey("counters")){
                var steps=Rides.CounterRupees(f["counters"].ToString());
                if(steps.Length==0)throw new RuleError("Enter counter steps such as 10,20.",400);
                row.CounterSteps=string.Join(",",steps);
            }
            if(int.TryParse(f["parcelcap"].ToString(),out var parcelCap) && parcelCap is >=1000 and <=100000)
                row.ParcelCapRupees=parcelCap;
            Audit(db,ctx.User,"Updated contact and alerts","Operations","Saved");
            return Results.Redirect("/admin/operations");
        });
        admin.MapPost("/staff/access",async(HttpContext ctx,RideDb db,UserManager<IdentityUser> users)=>{
            if(!ctx.User.IsInRole("Administrator"))return Results.Forbid();
            var f=await ctx.Request.ReadFormAsync();var role=f["role"].ToString();var reason=Rules.Required(f["reason"],180);
            var user=await users.FindByIdAsync(f["id"].ToString());
            if(user==null||await users.IsInRoleAsync(user,StaffAccess.Scoped)||await users.IsInRoleAsync(user,"Administrator")||role is not ("Finance" or "Dispatcher" or "Support"))
                throw new RuleError("Choose a staff account and role.",400);
            var old=await users.GetRolesAsync(user);
            Setup.Check(await users.RemoveFromRolesAsync(user,old));Setup.Check(await users.AddToRoleAsync(user,role));
            Setup.Check(await users.SetLockoutEndDateAsync(user,f.ContainsKey("enabled")?null:DateTimeOffset.MaxValue));
            Setup.Check(await users.UpdateSecurityStampAsync(user));
            Audit(db,ctx.User,"Updated staff access",user.Id,reason);return Results.Redirect("/admin/operations");
        });
        admin.MapPost("/logout",async(SignInManager<IdentityUser> s)=>{await s.SignOutAsync();return Results.Redirect("/admin/login");});
        MapDashboard(admin);
        MapSite(admin);
        MapZoneEditor(admin);
        foreach (var scope in new[] { "live", "completed", "requests", "cancelled" })
            admin.MapGet("/dispatch/" + scope, DispatchPage).RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User, "bookings")));
        admin.MapGet("/dispatch", DispatchPage).RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User, "bookings")));
        admin.MapGet("/dispatch/positions", LivePositions).RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User, "bookings")));
        admin.MapGet("/alerts.json", AlertFeed);
        admin.MapGet("/trip/{id:guid}",TripPage).RequireAuthorization(policy => policy.RequireAssertion(c => StaffAccess.Has(c.User,"bookings")));
        admin.MapPost("/trip/{id:guid}/cancel",async(Guid id,HttpContext ctx,RideDb db,Rides rides)=>{if(!StaffAccess.Has(ctx.User,"dispatch"))return Results.Forbid();var t=await db.Set<Trip>().FindAsync(id)??throw new RuleError("Trip unavailable.",404);var reason=(await ctx.Request.ReadFormAsync())["reason"].ToString();if(t.State=="InProgress")await rides.StaffClose(id,reason,false);else await rides.Command(t.CustomerId,id,new("cancel",Reason:reason));Audit(db,ctx.User,"Cancelled trip",id.ToString(),reason);return Results.Redirect($"/admin/trip/{id}");});
        admin.MapPost("/trip/{id:guid}/finish",async(Guid id,HttpContext ctx,RideDb db,Rides rides)=>{if(!StaffAccess.Has(ctx.User,"dispatch"))return Results.Forbid();var reason=(await ctx.Request.ReadFormAsync())["reason"].ToString();await rides.StaffClose(id,reason,true);Audit(db,ctx.User,"Finished stuck trip",id.ToString(),reason);return Results.Redirect($"/admin/trip/{id}");});
        admin.MapPost("/trip/{id:guid}/correct",async(Guid id,HttpContext ctx,RideDb db,Rides rides)=>{
            if(!StaffAccess.Has(ctx.User,"finance"))return Results.Forbid();
            var trip=await db.Set<Trip>().FindAsync(id)??throw new RuleError("Trip unavailable.",404);
            var cash=await db.Set<Cash>().SingleOrDefaultAsync(c=>c.TripId==id)??throw new RuleError("Collection missing.");
            var form=await ctx.Request.ReadFormAsync();var op=Rules.Required(form["operation"],80);
            if(!long.TryParse(form["after"],out var after)||after is <0 or >10000000)throw new RuleError("Invalid cash amount.",400);
            var reason=Rules.Required(form["reason"],240);
            var prior=await db.Set<CashCorrection>().SingleOrDefaultAsync(c=>c.Operation==op);
            if(prior!=null){
                if(prior.CashId!=cash.Id||prior.After!=after||prior.Reason!=reason)throw new RuleError("Correction key already used.");
                return Results.Redirect($"/admin/trip/{id}");
            }
            var current=cash.Corrected??cash.Collected;
            if(!long.TryParse(form["before"],out var before)||current!=before)throw new RuleError("Collection changed. Reload the receipt.");
            if(current==after)throw new RuleError("Amount already matches.");
            db.Add(new CashCorrection{CashId=cash.Id,Operation=op,Operator=ctx.User.Identity!.Name!,Created=DateTime.UtcNow,Reason=reason,Before=before,After=after});
            cash.Corrected=after;
            Audit(db,ctx.User,"Corrected cash",id.ToString(),reason);
            rides.Event(trip,"CashCorrected",Rules.Pkr(before)+" → "+Rules.Pkr(after),null);
            return Results.Redirect($"/admin/trip/{id}");
        });
        admin.MapPost("/trip/{id:guid}/offer",async(Guid id,HttpContext ctx,RideDb db,Rides rides)=>{
            if(!StaffAccess.Has(ctx.User,"dispatch"))return Results.Forbid();
            var trip=await db.Set<Trip>().FindAsync(id)??throw new RuleError("Trip unavailable.",404);
            var form=await ctx.Request.ReadFormAsync();
            var reason=Rules.Required(form["reason"],200);
            if(!Guid.TryParse(form["rider"],out var rider))throw new RuleError("Choose a rider.",400);
            await rides.OfferTo(trip,rider,reason);
            Audit(db,ctx.User,"Offered trip to "+rider,id.ToString(),reason);
            return Results.Redirect($"/admin/trip/{id}");
        });
        admin.MapGet("/riders",RidersPage);
        admin.MapGet("/riders.pdf",RidersPdf);
        admin.MapPost("/riders/add",async(HttpContext ctx,RideDb db,Accounts accounts)=>{
            if(!StaffAccess.Has(ctx.User,"riders"))return Results.Forbid();
            var form=await ctx.Request.ReadFormAsync();
            var phone=Rules.Phone(form["phone"]);
            if(Accounts.Synthetic(phone))throw new RuleError("Choose a rider's own mobile number.",400);
            if(await db.Set<Account>().AnyAsync(a=>a.Role=="Partner" && a.Phone==phone))
                throw new RuleError("A rider with this mobile number already exists.",409);
            var plate=form["plate"].ToString().Trim();
            var account=new Account{Role="Partner",Phone=phone,Name=Rules.Required(form["name"],80)};
            var rider=new Rider{AccountId=account.Id,Plate=plate.Length==0?"":Rules.Required(plate,24),VehicleType=ServicePricing.Vehicle(form["vehicle"].ToString())};
            db.Add(account);
            db.Add(rider);
            await accounts.SetPartnerPassword(account.Id, form["password"].ToString(), form["confirm"].ToString(), form["email"].ToString(), form["cnic"].ToString());
            Audit(db,ctx.User,"Created rider",account.Id.ToString(),"Added from rider management");
            return Results.Redirect("/admin/riders?q="+Uri.EscapeDataString(account.Name));
        });
        admin.MapGet("/doc/{id:guid}",async(Guid id,HttpContext ctx,RideDb db)=>{if(!StaffAccess.Has(ctx.User,"riders"))return Results.Forbid();var d=await db.Set<Document>().FindAsync(id)??throw new RuleError("Document missing.",404);return Results.File(Path.Combine(root,"documents",d.FileKey),d.ContentType);});
        admin.MapPost("/people/riders/{id:guid}/upload", async (Guid id, HttpContext ctx, RideDb db) =>
        {
            if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
            if (await db.Set<Account>().FindAsync(id) is not { Role: "Partner" }) return Results.NotFound();
            var form = await ctx.Request.ReadFormAsync();
            var kind = form["kind"].ToString();
            if (kind is not ("identity" or "licence" or "bike" or "photo")) throw new RuleError("Choose a document.", 400);
            var file = form.Files.GetFile("file");
            if (file == null || file.Length is < 12 or > 5_000_000) throw new RuleError("Use a JPEG or PNG under 5 MB.", 400);
            var doc = new Document { RiderId = id, Kind = kind, FileKey = Guid.NewGuid().ToString("N"), ContentType = file.ContentType == "image/png" ? "image/png" : "image/jpeg", Created = DateTime.UtcNow, Status = "Pending" };
            var dir = Directory.CreateDirectory(Path.Combine(root, "documents"));
            await using (var stream = file.OpenReadStream())
                await PrivateImages.Store(stream, Path.Combine(dir.FullName, doc.FileKey), kind == "photo", ctx.RequestAborted);
            await db.Set<Document>().Where(d => d.RiderId == id && d.Kind == kind && d.Status != "Replaced").ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, "Replaced"));
            db.Add(doc);
            Audit(db, ctx.User, "Uploaded rider document", id.ToString(), kind);
            var back = form["back"].ToString();
            return Results.Redirect(back.StartsWith("/admin/", StringComparison.Ordinal) ? back : "/admin/people/riders/" + id);
        });
        admin.MapPost("/doc/{id:guid}/mark", async (Guid id, HttpContext ctx, RideDb db) =>
        {
            if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
            var doc = await db.Set<Document>().FindAsync(id) ?? throw new RuleError("Document missing.", 404);
            var form = await ctx.Request.ReadFormAsync();
            var status = form["status"].ToString();
            if (status is not ("Approved" or "Rejected")) throw new RuleError("Unknown document status.", 400);
            doc.Status = status;
            doc.Reviewed = DateTime.UtcNow;
            Audit(db, ctx.User, status + " document", doc.RiderId.ToString(), doc.Kind);
            var back = form["back"].ToString();
            return Results.Redirect(back.StartsWith("/admin/", StringComparison.Ordinal) ? back : "/admin/riders");
        });
        admin.MapPost("/review",async(HttpContext ctx,RideDb db)=>{if(!StaffAccess.Has(ctx.User,"riders"))return Results.Forbid();var f=await ctx.Request.ReadFormAsync();var id=Guid.Parse(f["id"].ToString());var r=await db.Set<Rider>().SingleAsync(x=>x.AccountId==id);var docs=(await db.Set<Document>().Where(x=>x.RiderId==id&&x.Status!="Replaced").OrderByDescending(x=>x.Created).ToListAsync()).DistinctBy(x=>x.Kind).ToList();var reason=Rules.Required(f["reason"],240);
            var action=f["decision"].ToString();if(action is not ("Approve" or "Reject" or "Suspend"))throw new RuleError("Unknown review.",400);
            if(action=="Approve" && MissingApprovalItems(r, docs).Count > 0) return Results.Redirect("/admin/riders?q="+Uri.EscapeDataString(r.Plate));
            r.Approved=action=="Approve";if(!r.Approved)r.Online=false;r.Review=action switch{"Approve"=>"Approved","Reject"=>"Rejected",_=>"Suspended"};r.Reason=reason;
            foreach(var d in docs){d.Status=r.Review;d.Reviewed=DateTime.UtcNow;}Audit(db,ctx.User,r.Review,id.ToString(),reason);return Results.Redirect("/admin/riders");});
        admin.MapGet("/support",SupportPage);
        MapIncidents(admin);
        admin.MapPost("/support",async(HttpContext ctx,RideDb db)=>{if(!StaffAccess.Has(ctx.User,"support"))return Results.Forbid();var f=await ctx.Request.ReadFormAsync();var t=await db.Set<Ticket>().FindAsync(Guid.Parse(f["id"].ToString()))??throw new RuleError("Case unavailable.",404);t.Status=f["status"]=="Resolved"?"Resolved":"Open";t.AssignedTo=ctx.User.Identity!.Name!;db.Add(new TicketNote{TicketId=t.Id,Actor=t.AssignedTo,Message=Rules.Required(f["note"],1200),Created=DateTime.UtcNow});Audit(db,ctx.User,"Support update",t.Id.ToString(),t.Status);return Results.Redirect("/admin/support");});
        admin.MapPost("/support/credit",async(HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"finance"))return Results.Forbid();
            var f=await ctx.Request.ReadFormAsync();
            var ticket=await db.Set<Ticket>().FindAsync(Guid.Parse(f["id"].ToString()))??throw new RuleError("Case unavailable.",404);
            var trip=await db.Set<Trip>().FindAsync(ticket.TripId)??throw new RuleError("This case has no trip.",404);
            if(trip.RiderId==null)throw new RuleError("This trip has no rider yet.",409);
            if(!decimal.TryParse(f["amount"],System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out var rupees)||rupees<=0||rupees>100000)
                throw new RuleError("Enter an amount up to PKR 100,000.",400);
            long paisa=(long)decimal.Round(rupees*100m);
            string operation="case:"+ticket.Id.ToString("N");
            if(await db.Set<WalletEntry>().AnyAsync(x=>x.Operation==operation))throw new RuleError("This case was already settled.",409);
            db.Add(new WalletEntry{AccountId=trip.CustomerId,Kind="Credit",Amount=paisa,State="Posted",Operation=operation,Reference="Complaint credit"});
            db.Add(new WalletEntry{AccountId=trip.RiderId.Value,Kind="Charge",Amount=-paisa,State="Posted",Operation=operation,Reference="Complaint charge"});
            db.Add(new TicketNote{TicketId=ticket.Id,Actor=ctx.User.Identity!.Name!,Message="Moved "+Rules.Pkr(paisa)+" from the rider wallet to the customer as ride credit.",Created=DateTime.UtcNow});
            Audit(db,ctx.User,"Settled complaint",ticket.Id.ToString(),Rules.Pkr(paisa));
            return Results.Redirect("/admin/support");
        });
        admin.MapGet("/finance",FinancePage);
        admin.MapPost("/finance/policy", SaveCreditPolicy);
        admin.MapPost("/finance/credit", SaveRiderCredit);
        admin.MapPost("/finance/trial", SaveRiderTrial);
        admin.MapPost("/finance/grace", SaveRiderGrace);
        admin.MapPost("/finance/topup/{id:guid}", DecideTopUp);
        MapCompanies(admin);
        MapMerchants(admin);
        MapBonuses(admin);
        MapInstalments(admin);
        admin.MapPost("/settle",async(HttpContext ctx,RideDb db)=>{if(!StaffAccess.Has(ctx.User,"finance"))return Results.Forbid();var f=await ctx.Request.ReadFormAsync();var op=Rules.Required(f["operation"],80);if(op.StartsWith("commission:",StringComparison.OrdinalIgnoreCase))throw new RuleError("Invalid settlement identifier.",400);if(await db.Set<Settlement>().AnyAsync(x=>x.Operation==op))return Results.Redirect("/admin/finance");var id=Guid.Parse(f["rider"].ToString());var due=await ManualPayments.Due(db,id);var reversible=await db.Set<Settlement>().Where(x=>x.RiderId==id&&!x.Operation.StartsWith("commission:")).SumAsync(x=>x.Amount);if(!long.TryParse(f["amount"],out var n)||n==0||n>due||n< -reversible)throw new RuleError("Amount outside the outstanding or reversible balance.");var reason=Rules.Required(f["reason"]);db.Add(new Settlement{RiderId=id,Amount=n,Operation=op,Reason=reason,Admin=ctx.User.Identity!.Name!,Created=DateTime.UtcNow});await RiderCredits.Restore(db,id,n,ctx.User.Identity!.Name!,reason);Audit(db,ctx.User,"Settlement",id.ToString(),reason);return Results.Redirect("/admin/finance");});
        admin.MapGet("/finance.csv",async(HttpContext ctx,RideDb db,DateTime? from,DateTime? to)=>{if(!StaffAccess.Has(ctx.User,"finance"))return Results.Forbid();var rows=await db.Set<Cash>().Where(x=>(from==null||x.Created>=from)&&(to==null||x.Created<to)).OrderByDescending(x=>x.Created).Take(10000).ToListAsync();return Results.File(Encoding.UTF8.GetBytes("Trip,Rider,UTC,ExpectedPaisa,ReportedPaisa,CollectedPaisa,CommissionPaisa\n"+string.Join("\n",rows.Select(x=>$"{x.TripId},{x.RiderId},{x.Created:O},{x.Expected},{x.Collected},{x.Corrected??x.Collected},{x.Commission}"))),"text/csv","collections.csv");});
        admin.MapGet("/settings",SettingsPage);
        admin.MapPost("/settings/rates/{vehicle}",PublishVehicleRate)
            .RequireAuthorization(p=>p.RequireAssertion(c=>StaffAccess.Has(c.User,"settings")));
        admin.MapPost("/fare",async(HttpContext ctx,RideDb db)=>{
            if(!StaffAccess.Has(ctx.User,"settings")) return Results.Forbid();
            var form=await ctx.Request.ReadFormAsync();
            int Number(string key,int maximum,int minimum=0) =>
                int.TryParse(form[key],out var value) && value>=minimum && value<=maximum ? value :
                throw new RuleError("Enter a valid fare policy value.",400);
            var current=await db.Set<Policy>().OrderByDescending(x=>x.Created).FirstAsync();
            if(form.ContainsKey("version") && form["version"]!=current.Id.ToString())
                throw new RuleError("The fare policy changed. Reload settings before publishing.",409);
            var policy=new Policy {
                Created=DateTime.UtcNow, Base=Number("base",1000000), PerKm=Number("km",100000),
                PerMinute=form.ContainsKey("minute")?Number("minute",100000):current.PerMinute,
                RoundTo=form.ContainsKey("round")?Number("round",100000,1):current.RoundTo,
                Minimum=Number("min",1000000), CommissionBps=Number("bps",10000)
            };
            db.Add(policy);
            Audit(db,ctx.User,"Fare policy",policy.Id.ToString(),"Published");
            return Results.Redirect("/admin/settings");
        });
        admin.MapPost("/area",async(HttpContext ctx,RideDb db)=>{if(!StaffAccess.Has(ctx.User,"settings"))return Results.Forbid();var f=await ctx.Request.ReadFormAsync();if(!double.TryParse(f["lat"],out var lat)||!double.TryParse(f["lng"],out var lng)||!double.TryParse(f["radius"],out var km)||!double.IsFinite(km)||km is <=0 or >100)throw new RuleError("Invalid boundary.",400);new Place("Centre",lat,lng).Validate();var a=await db.Set<Area>().FirstAsync();a.Lat=lat;a.Lng=lng;a.RadiusKm=km;a.Enabled=f.ContainsKey("enabled");Audit(db,ctx.User,"Area changed",a.Id.ToString(),"Boundary saved");return Results.Redirect("/admin/settings");});
        admin.MapPost("/staff",async(HttpContext ctx,UserManager<IdentityUser> users,RideDb db)=>{if(!ctx.User.IsInRole("Administrator"))return Results.Forbid();var f=await ctx.Request.ReadFormAsync();var role=f["role"].ToString();if(role is not ("Support" or "Finance" or "Dispatcher"))throw new RuleError("Invalid role.",400);var u=new IdentityUser(Rules.Required(f["name"],80));Setup.Check(await users.CreateAsync(u,f["password"].ToString()));Setup.Check(await users.AddToRoleAsync(u,role));Audit(db,ctx.User,"Created staff",u.Id,role);return Results.Redirect("/admin/settings");});
    }
}

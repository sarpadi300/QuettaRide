using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
namespace QuettaRide;
public record ProfileEdit(string Name,string? Plate,string? VehicleType=null);
public record Toggle(bool Online);
public record Answer(bool Accept, long? CounterFare = null);
public record Feedback(string Message,int Stars=0);
public record DeviceInput(string Token);
public static class MobileEndpoints
{
    public static void Map(RouteGroupBuilder api,string root)
    {
        var m=api.MapGroup("").RequireAuthorization("mobile");
        TripIncidents.Map(m);
        var c=m.MapGroup("/customer").RequireAuthorization("Customer");
        Rides.MapSelection(c);
        Rides.MapCommunication(m,c);
        DeliveryBatches.Map(c);
        var p=m.MapGroup("/partner").RequireAuthorization("Partner");
        ManualPayments.Map(p);
        RiderCredits.Map(p);
        p.MapPost("/trips/{id:guid}/rating",async(Guid id,Feedback req,ClaimsPrincipal u,RideDb db)=>{
            await ServiceControls.Require(db,"Ratings");
            var trip=await Owned(id,u,db);
            if(trip.RiderId!=u.Id()||trip.State!="Completed"||req.Stars is <1 or >5||(req.Message?.Length??0)>500)throw new RuleError("Invalid customer rating.",400);
            var row=await db.Set<CustomerRating>().FindAsync(id);
            if(row==null){row=new CustomerRating{TripId=id};db.Add(row);}
            row.Stars=req.Stars;row.Comment=req.Message??"";return Results.NoContent();
        });
        p.MapGet("/bonuses",(ClaimsPrincipal user,RideDb db)=>PartnerBonuses.Progress(db,user.Id()));
        PartnerTraining.Map(p);
        Instalments.Map(c);
        m.MapPost("/account/close",(CodeRequest proof,ClaimsPrincipal u,Accounts accounts,Rides rides)=>accounts.Close(u.Id(),proof,rides)).RequireRateLimiting("phone");
        m.MapPost("/auth/logout",async(ClaimsPrincipal u,RideDb db)=>{await db.Set<Session>().Where(x=>x.AccountId==u.Id()&&!x.Revoked).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Revoked,true));await db.Set<Device>().Where(x=>x.AccountId==u.Id()).ExecuteDeleteAsync();return Results.NoContent();});
        m.MapGet("/me",async(ClaimsPrincipal u,RideDb db)=>{
            var a=(await db.Set<Account>().FindAsync(u.Id()))!;
            var r=await db.Set<Rider>().SingleOrDefaultAsync(x=>x.AccountId==a.Id);
            var policy=r==null ? null : await ManualPayments.Settings(db);
            bool commissionBlocked=policy is {Mode:not "Legacy"} && await ManualPayments.Due(db,a.Id)>=policy.Limit;
            bool creditBlocked=r!=null && await RiderCredits.BlockMessage(db,a.Id)!=null;
            var needsCustomerDetails = a.Role=="Customer" && await Accounts.NeedsCustomerDetails(db,a.Id);
            return new{a.Name,a.Phone,a.Role,needsCustomerDetails,plate=r?.Plate,vehicleType=r?.VehicleType,online=r?.Online,approved=r?.Approved,review=r?.Review,reason=r?.Reason,commissionBlocked,creditBlocked};
        });
        m.MapPost("/me",async(ProfileEdit input,ClaimsPrincipal u,RideDb db,Rides rides)=>{
            var a=(await db.Set<Account>().FindAsync(u.Id()))!;
            if(a.Role=="Partner"){
                var locked=await db.Set<Rider>().SingleAsync(x=>x.AccountId==a.Id);
                if(AdminEndpoints.OfficeLocked(locked))throw new RuleError("This account is approved. Only the office can change it.",403);
            }
            a.Name=Rules.Required(input.Name,80);
            if(a.Role=="Partner"&&(input.Plate!=null||input.VehicleType!=null)){
                var r=await db.Set<Rider>().SingleAsync(x=>x.AccountId==a.Id);
                var plate=input.Plate==null?r.Plate:Rules.Required(input.Plate,24);
                var vehicle=input.VehicleType==null?r.VehicleType:ServicePricing.Vehicle(input.VehicleType);
                if(r.Plate!=plate||r.VehicleType!=vehicle){
                    if(await rides.Current(a.Id)!=null)throw new RuleError("Finish the current booking before changing vehicles.");
                    if(await db.Set<CommuteDeparture>().AnyAsync(d=>d.RiderId==a.Id&&d.State=="Scheduled"&&d.EndUtc>DateTime.UtcNow))
                        throw new RuleError("Ask dispatch to cancel outstanding scheduled departures before changing vehicles.");
                    if(r.Plate.Length>0)
                        await db.Set<Document>().Where(d=>d.RiderId==a.Id&&d.Kind=="bike").ExecuteUpdateAsync(s=>s.SetProperty(d=>d.Status,"Replaced"));
                    await db.Set<Offer>().Where(o=>o.RiderId==a.Id&&(o.State=="Pending"||o.State=="Proposed")).ExecuteUpdateAsync(s=>s.SetProperty(o=>o.State,"Cancelled"));
                    r.Plate=plate;r.VehicleType=vehicle;r.Approved=false;r.Online=false;r.Review="Pending";r.Reason="";
                }
            }
            return Results.NoContent();
        });
        m.MapPost("/device",async(DeviceInput input,ClaimsPrincipal u,RideDb db)=>{var token=Rules.Required(input.Token,4096);var d=await db.Set<Device>().SingleOrDefaultAsync(x=>x.Token==token);if(d==null){d=new Device{Token=token};db.Add(d);}d.AccountId=u.Id();d.Updated=DateTime.UtcNow;return Results.NoContent();});
        m.MapGet("/places",(string? q,IAddresses maps,CancellationToken cancellationToken)=>
            maps.Search((q??"").Length<=100?q??"":throw new RuleError("Search too long.",400),cancellationToken));
        c.MapGet("/availability",(double lat,double lng,string vehicleType,Rides rides)=>rides.Availability(lat,lng,vehicleType));
        c.MapPost("/quotes",(EstimateRequest req,ClaimsPrincipal u,Rides rides)=>rides.Quote(u.Id(),req));
        c.MapGet("/companies",async(ClaimsPrincipal u,RideDb db)=>await CompanyBilling.Choices(db,u.Id()).OrderBy(x=>x.Name).ThenBy(x=>x.Id).Select(x=>new{x.Id,x.Name}).ToListAsync());
        c.MapPost("/book",async(Booking req,ClaimsPrincipal u,Rides rides)=>{var t=await rides.Book(u.Id(),req);return new{t.Id,t.State};});
        m.MapGet("/active",async(ClaimsPrincipal u,Rides rides)=>{var t=await rides.Current(u.Id());return Results.Ok(new{trip=t==null?null:await rides.View(t,u.Id())});});
        m.MapGet("/history",async(int? page,string? state,ClaimsPrincipal u,RideDb db)=>await (from t in HistoryTrips(db,u.Id(),state) join q in db.Set<Quote>() on t.QuoteId equals q.Id
            orderby t.Created descending, t.Id descending select new{t.Id,t.State,t.Created,q.Fare,q.Pickup,q.Destination,q.ServiceType,q.VehicleType,q.RentalHours}).Skip(Math.Clamp(page??0,0,10000)*30).Take(30).ToListAsync());
        m.MapGet("/history-count",async(string? state,ClaimsPrincipal u,RideDb db)=>new{total=await HistoryTrips(db,u.Id(),state).CountAsync()});
        c.MapGet("/bookings",async(string? tab,int? page,ClaimsPrincipal u,RideDb db)=>{
            var index=Math.Clamp(page??0,0,10000);
            if(tab is not ("progress" or "done"))return Results.Ok(Array.Empty<object>());
            var trips=db.Set<Trip>().Where(t=>t.CustomerId==u.Id());
            trips=tab=="progress"
                ? trips.Where(t=>t.State=="Searching"||t.State=="Assigned"||t.State=="Arrived"||t.State=="InProgress")
                : trips.Where(t=>t.State=="Completed"||t.State=="Cancelled"||t.State=="NoRiderFound");
            var rows=await (from t in trips join q in db.Set<Quote>() on t.QuoteId equals q.Id
                orderby t.Created descending, t.Id descending
                select new{t.Id,t.State,t.Created,q.Fare,q.Pickup,q.Destination,q.ServiceType,q.VehicleType}).Skip(index*30).Take(30).ToListAsync();
            return Results.Ok(rows);
        });
        c.MapGet("/portrait", async (ClaimsPrincipal u) =>
        {
            var path = Path.Combine(root, "portraits", u.Id() + ".jpg");
            var image = File.Exists(path) ? Convert.ToBase64String(await File.ReadAllBytesAsync(path)) : "";
            return Results.Ok(new { image });
        });
        c.MapPost("/portrait", async (HttpRequest request, ClaimsPrincipal u) =>
        {
            if (request.ContentLength is null or < 12 or > 5_000_000) throw new RuleError("Choose a JPEG or PNG up to 5 MB.", 400);
            var dir = Directory.CreateDirectory(Path.Combine(root, "portraits"));
            await PrivateImages.Store(request.Body, Path.Combine(dir.FullName, u.Id() + ".jpg"), true, request.HttpContext.RequestAborted);
            return Results.NoContent();
        });
        m.MapGet("/trips/{id:guid}",async(Guid id,ClaimsPrincipal u,Rides rides,RideDb db)=>{var t=await Owned(id,u,db);return await rides.View(t,u.Id());});
        m.MapPost("/trips/{id:guid}",(Guid id,TripCommand req,ClaimsPrincipal u,Rides rides)=>rides.Command(u.Id(),id,req));
        c.MapPost("/trips/{id:guid}/counters/{offerId:guid}",(Guid id,Guid offerId,Answer req,ClaimsPrincipal u,Rides rides)=>rides.AnswerOffer(u.Id(),id,offerId,req.Accept));
        m.MapPost("/trips/{id:guid}/support",async(Guid id,Feedback req,ClaimsPrincipal u,RideDb db)=>{await Owned(id,u,db);var s=new Ticket{TripId=id,AccountId=u.Id(),Message=Rules.Required(req.Message,1200),Created=DateTime.UtcNow};db.Add(s);return new{s.Id,s.Status};});
        m.MapGet("/support",async(ClaimsPrincipal u,RideDb db)=>await db.Set<Ticket>().Where(t=>t.AccountId==u.Id()).OrderByDescending(x=>x.Created).Take(50).Select(t=>new{t.Id,t.Message,t.Status,notes=db.Set<TicketNote>().Where(x=>x.TicketId==t.Id).OrderBy(x=>x.Created).Select(x=>x.Message).ToList()}).ToListAsync());
        c.MapPost("/trips/{id:guid}/rating",async(Guid id,Feedback req,ClaimsPrincipal u,RideDb db)=>{var t=await Owned(id,u,db);await ServiceControls.Require(db,"Ratings");if(t.State!="Completed"||req.Stars is <1 or >5||(req.Message?.Length??0)>500)throw new RuleError("Invalid rating.",400);var row=await db.Set<Rating>().SingleOrDefaultAsync(x=>x.TripId==id);if(row==null){row=new Rating{TripId=id};db.Add(row);}row.Stars=req.Stars;row.Comment=req.Message??"";return Results.NoContent();});
        p.MapPost("/location",async(PositionInput req,ClaimsPrincipal u,Rides rides)=>{await rides.Location(u.Id(),req);return Results.NoContent();});
        p.MapPost("/online",async(Toggle req,ClaimsPrincipal u,Rides rides)=>{await rides.Online(u.Id(),req.Online);return Results.NoContent();});
        p.MapGet("/offers",async(ClaimsPrincipal u,RideDb db,PickupRoute approach,Rides rides)=>{
            var steps=await rides.CounterRupees();
            var rows=await (from o in db.Set<Offer>() join t in db.Set<Trip>() on o.TripId equals t.Id join q in db.Set<Quote>() on t.QuoteId equals q.Id
            where o.RiderId==u.Id()&&(o.State=="Pending"||o.State=="Proposed"||o.State=="Countered")&&t.State=="Searching"&&o.Expires>DateTime.UtcNow orderby o.Expires
            select new{o.Id,o.TripId,o.State,o.CounterFare,t.CustomerChooses,o.Expires,o.PickupKm,quote=q,customerId=t.CustomerId,customerName=db.Set<Account>().Where(a=>a.Id==t.CustomerId).Select(a=>a.Name).FirstOrDefault()}).Take(30).ToListAsync();
            var result=new List<object>();
            if(rows.Count==0)return result;
            var listedAt=DateTime.UtcNow;
            var ids=rows.Select(x=>x.customerId).Distinct().ToArray();
            var raw=await (from rate in db.Set<CustomerRating>() join trip in db.Set<Trip>() on rate.TripId equals trip.Id where ids.Contains(trip.CustomerId) select new{trip.CustomerId,rate.Stars}).ToListAsync();
            var praise=raw.GroupBy(x=>x.CustomerId).ToDictionary(g=>g.Key,g=>(stars:g.Average(x=>(double)x.Stars),n:g.Count()));
            var zones=await MapZones.Active(db);
            var position=await db.Set<Position>().AsNoTracking().SingleOrDefaultAsync(p=>p.RiderId==u.Id());
            var tripIds=rows.Select(x=>x.TripId).Distinct().ToArray();
            var parcels=await db.Set<Parcel>().Where(p=>tripIds.Contains(p.TripId)).Select(p=>new{p.TripId,p.Description,p.CodPaisa}).ToListAsync();
            foreach(var row in rows){
                if(row.Expires<=listedAt)continue;
                var q=row.quote;
                if(position!=null && !MapZones.CanOffer(zones,q,position))continue;
                var route=position==null?null:await approach.For(u.Id(),q);
                double stars=0; int reviews=0;
                if(praise.TryGetValue(row.customerId,out var score)){stars=Math.Round(score.stars,1);reviews=score.n;}
                var goods=parcels.FirstOrDefault(p=>p.TripId==row.TripId);
                result.Add(new{row.Id,row.TripId,row.State,row.CounterFare,counterSteps=steps,row.customerName,customerStars=stars,customerReviews=reviews,row.CustomerChooses,row.Expires,row.PickupKm,serverTime=listedAt,approach=route,q.ServiceType,q.VehicleType,q.RentalHours,q.HourlyRatePaisa,q.Pickup,q.Destination,q.Fare,q.Commission,q.Metres,q.Seconds,q.Provider,parcelItem=goods?.Description??"",parcelValuePaisa=goods?.CodPaisa??0L});
            }
            return result;
        });
        c.MapGet("/trips/{id:guid}/photo/{photo:guid}",async(Guid id,Guid photo,ClaimsPrincipal u,RideDb db)=>{
            var trip=await Owned(id,u,db);
            if(!Rules.Assigned(trip.State)||trip.RiderId==null)return Results.NotFound();
            var d=await db.Set<Document>().SingleOrDefaultAsync(x=>x.Id==photo&&x.RiderId==trip.RiderId&&x.Kind=="photo"&&x.Status=="Approved");
            if(d==null)return Results.NotFound();
            var bytes=await File.ReadAllBytesAsync(Path.Combine(root,"documents",d.FileKey));
            return Results.Ok(new{image=Convert.ToBase64String(bytes)});
        });
        p.MapPost("/offers/{id:guid}",async(Guid id,Answer req,ClaimsPrincipal u,Rides rides,RideDb db)=>{
            var t=await rides.Respond(u.Id(),id,req.Accept,req.CounterFare);var offer=await db.Set<Offer>().FindAsync(id);
            return new{t.Id,t.State,t.CustomerChooses,offerState=offer?.State};
        });
        p.MapGet("/earnings",async(ClaimsPrincipal u,RideDb db)=>{
            var id=u.Id();var rows=db.Set<Cash>().Where(x=>x.RiderId==id);var midnight=DateTime.UtcNow.AddHours(5).Date.AddHours(-5);
            long held=await rows.SumAsync(x=>x.Corrected??(long?)x.Collected)??0,commission=await rows.SumAsync(x=>(long?)x.Commission)??0,paid=await db.Set<Settlement>().Where(x=>x.RiderId==id).SumAsync(x=>(long?)x.Amount)??0;
            long goodsCollected=await ParcelFlow.Collections(db,id).SumAsync(x=>x.CollectedPaisa)??0;
            var charges=db.Set<CompanyCharge>().Where(x=>x.RiderId==id);
            long companyNet=await charges.SumAsync(x=>(long?)(x.Amount-x.Commission))??0;
            long todayCompany=await charges.Where(x=>x.Created>=midnight).SumAsync(x=>(long?)(x.Amount-x.Commission))??0;
            long todayCash=await rows.Where(x=>x.Created>=midnight).SumAsync(x=>(long?)((x.Corrected??x.Collected)-x.Commission))??0;
            var credits=db.Set<WalletEntry>().Where(x=>x.AccountId==id && x.State=="Posted" && (x.Kind=="Earning" || x.Kind=="Bonus"));
            long walletEarnings=await credits.SumAsync(x=>x.Amount);
            long todayWallet=await credits.Where(x=>x.Created>=midnight).SumAsync(x=>x.Amount);
            long todayCollected=await rows.Where(x=>x.Created>=midnight).SumAsync(x=>(long?)(x.Corrected??x.Collected))??0;
            int todayRides=await db.Set<Trip>().CountAsync(t=>t.RiderId==id && t.State=="Completed" && t.Completed>=midnight);
            int totalRides=await db.Set<Trip>().CountAsync(t=>t.RiderId==id && t.State=="Completed");
            var rated=from r in db.Set<Rating>() join t in db.Set<Trip>() on r.TripId equals t.Id where t.RiderId==id select r.Stars;
            double stars=await rated.AverageAsync(x=>(double?)x)??0;
            int reviews=await rated.CountAsync();
            return new{held,commission,goodsCollected,companyNet,walletEarnings,settled=paid,due=await ManualPayments.Due(db,id),
                net=held-commission+companyNet+walletEarnings,todayNet=todayCash+todayCompany+todayWallet,todayCollected,todayRides,totalRides,stars,reviews,
                settlements=await db.Set<Settlement>().Where(x=>x.RiderId==id).OrderByDescending(x=>x.Created).Take(30).Select(x=>new{x.Amount,x.Created,x.Reason}).ToListAsync()};});
        p.MapGet("/documents",async(ClaimsPrincipal u,RideDb db)=>{
            var rows=await db.Set<Document>().Where(d=>d.RiderId==u.Id()).OrderByDescending(d=>d.Created).Select(d=>new{d.Kind,d.Status}).ToListAsync();
            return rows.GroupBy(d=>d.Kind).Select(g=>g.First()).ToList();
        });
        p.MapGet("/document-rules",()=>SiteDesk.DocumentRules().Select(r=>new{r.Kind,r.Title,r.AppUpload,r.Required,r.Custom}));
        p.MapPost("/documents/{kind}",async(string kind,HttpRequest request,ClaimsPrincipal u,RideDb db)=>{
            if(kind is not ("identity" or "licence" or "bike" or "photo"))throw new RuleError("Unknown document.",400);
            var rider=await db.Set<Rider>().SingleAsync(x=>x.AccountId==u.Id());
            if(AdminEndpoints.OfficeLocked(rider))throw new RuleError("This account is approved. Only the office can change documents.",403);
            if(!SiteDesk.UploadInApp(kind))throw new RuleError("Bring the original to the Quetta Ride office. The app cannot upload this document.",403);
            if(request.ContentLength is null or <12 or >5_000_000)throw new RuleError("Select a JPEG or PNG up to 5 MB.",400);
            var d=new Document{RiderId=u.Id(),Kind=kind,FileKey=Guid.NewGuid().ToString("N"),ContentType="image/jpeg",Created=DateTime.UtcNow};
            var dir=Directory.CreateDirectory(Path.Combine(root,"documents"));
            await PrivateImages.Store(request.Body,Path.Combine(dir.FullName,d.FileKey),kind=="photo",request.HttpContext.RequestAborted);
            db.Add(d);
            rider.Approved=false;rider.Online=false;rider.Review="Pending";return new{d.Id,d.Status};});
    }
    static IQueryable<Trip> HistoryTrips(RideDb db,Guid id,string? state)
    {
        var trips=db.Set<Trip>().Where(t=>t.CustomerId==id || t.RiderId==id);
        return (state??"").Trim().ToLowerInvariant() switch
        {
            "cancelled"=>trips.Where(t=>t.State=="Cancelled" || t.State=="NoRiderFound"),
            "all"=>trips.Where(t=>t.State=="Completed" || t.State=="Cancelled" || t.State=="NoRiderFound"),
            _=>trips.Where(t=>t.State=="Completed")
        };
    }
    static async Task<Trip> Owned(Guid id,ClaimsPrincipal u,RideDb db)=>await db.Set<Trip>().SingleOrDefaultAsync(x=>x.Id==id&&(x.CustomerId==u.Id()||x.RiderId==u.Id()))??throw new RuleError("Trip unavailable.",404);
}

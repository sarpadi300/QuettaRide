using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;
public record Booking(Guid QuoteId,string Operation,string Note,ParcelInput? Parcel=null,Guid? CompanyId=null,long? OfferedFarePaisa=null,Passenger? Passenger=null,string? PaymentChoice=null,bool? UseCredits=null);
public record PositionInput(double Lat,double Lng,double Accuracy,DateTimeOffset Observed);
public record TripCommand(string Action,string? Pin=null,long? Amount=null,string? Reason=null,string? Operation=null,string? DeliveryCode=null,long? CodCollectedPaisa=null);
public sealed partial class Rides(RideDb db,IRoutes routes,IConfiguration cfg,IDataProtectionProvider protection,PickupRoute approach,ILogger<Rides> log)
{
    readonly IDataProtector pins=protection.CreateProtector("trip-start-pin-v1");
    readonly IDataProtector deliveryCodes=protection.CreateProtector("parcel-delivery-code-v1");
    int Setting(string name,int fallback)=>cfg.GetValue("Dispatch:"+name,fallback);
    static DateTime Now=>DateTime.UtcNow;
    public static bool Inside(Area a,double lat,double lng)=>a.Enabled&&Rules.Km(a.Lat,a.Lng,lat,lng)<=a.RadiusKm;
    public async Task<object> Quote(Guid customer,EstimateRequest req) { var q=await CreateQuote(customer,req); return QuoteView(q,approach.Preview(q.Id)); }
    public async Task<Quote> CreateQuote(Guid customer,EstimateRequest req)
    {
        if(req.ServiceType is not ("Ride" or "Rental" or "Parcel" or "Shop"))throw new RuleError("Unknown booking service.",400);
        await ServiceControls.Require(db,req.ServiceType,req.VehicleType);
        var rental=req.ServiceType=="Rental";
        var vehicle=ServicePricing.Vehicle(req.VehicleType);
        var published=await db.Set<PublishedVehicleRate>().FindAsync(vehicle);
        var rate=ServicePricing.Effective(cfg,vehicle,published)??throw new RuleError("This vehicle is unavailable.",422);
        if((rental && (req.RentalHours is <2 or >10 || rate.HourlyRatePaisa==0)) || (!rental && req.RentalHours!=0))
            throw new RuleError("Choose an available hourly rental of 2 to 10 hours.",422);
        if(req.ServiceType=="Shop" && req.VehicleType!="Bike")
            throw new RuleError("Choose a bike for shopping.",422);
        if(req.ServiceType=="Parcel" && req.VehicleType is not ("Bike" or "Rickshaw"))
            throw new RuleError("Choose a bike for a small delivery, or a rickshaw for a larger one.",422);
        if(req.Pickup==null)throw new RuleError("Choose a pickup.",400);
        var destination=req.Destination??(rental?req.Pickup:throw new RuleError("Choose a destination.",400));
        req.Pickup.Validate();destination.Validate();
        var areas=await db.Set<Area>().Where(x=>x.Enabled).ToListAsync();
        var strict=SiteDesk.AreasEnforced();
        var area=areas.FirstOrDefault(x=>Inside(x,req.Pickup.Lat,req.Pickup.Lng)&&Inside(x,destination.Lat,destination.Lng))
            ?? (strict ? null : areas.OrderBy(x=>Rules.Km(x.Lat,x.Lng,req.Pickup.Lat,req.Pickup.Lng)).FirstOrDefault())
            ?? throw new RuleError(strict ? "This route is outside the marked service area." : "Service area is not configured yet.",422);
        if(strict) MapZones.CheckStops(await MapZones.Active(db),vehicle,req.Pickup.Lat,req.Pickup.Lng,destination.Lat,destination.Lng);
        var roundTrip=rental && req.Pickup.Lat==destination.Lat && req.Pickup.Lng==destination.Lng;
        var estimate=roundTrip?new RouteEstimate(0,0,"Hourly reservation"):await routes.Estimate(req.Pickup,destination,req.VehicleType);
        if(!roundTrip&&(estimate.Metres<100||estimate.Seconds<=0))throw new RuleError("Choose a different destination.",422);
        var policy=await db.Set<Policy>().OrderByDescending(x=>x.Created).FirstAsync();
        var baseFare=Rules.Fare(policy.Base,policy.PerKm,policy.PerMinute,policy.Minimum,policy.RoundTo,estimate.Metres,estimate.Seconds);
        var fare=rental?checked(rate.HourlyRatePaisa*req.RentalHours):checked((long)decimal.Ceiling(baseFare*(decimal)rate.FareMultiplierBps/(10_000m*policy.RoundTo))*policy.RoundTo);
        var q=new Quote{CustomerId=customer,AreaId=area.Id,PolicyId=policy.Id,VehicleType=req.VehicleType,ServiceType=req.ServiceType,RentalHours=req.RentalHours,HourlyRatePaisa=rental?rate.HourlyRatePaisa:0,Pickup=req.Pickup.Name,PickLat=req.Pickup.Lat,PickLng=req.Pickup.Lng,Destination=destination.Name,DropLat=destination.Lat,DropLng=destination.Lng,Metres=estimate.Metres,Seconds=estimate.Seconds,Provider=estimate.Provider,Fare=fare,Commission=Rules.Commission(fare,policy.CommissionBps),Expires=Now.AddMinutes(3)};
        q.FareBasisJson = FareBasis.Capture(policy, rate, baseFare, fare);
        await Commerce.Price(db,q,req,policy,Now);
        db.Add(q);
        var path = estimate.EncodedPath;
        if (string.IsNullOrEmpty(path) && !roundTrip && !cfg.GetValue("Development:Simulation", false))
            path = await PickupRoute.StreetPath(req.Pickup, destination);
        approach.RememberPreview(q.Id, path);
        return q;
    }
    public static bool NegotiableFare(string? service) => service is "Ride" or "Parcel";
    public async Task<int> ParcelCapRupees()
    {
        int cap = (await db.Set<OperationsPreferences>().FindAsync(1))?.ParcelCapRupees ?? 0;
        return cap is >= 1000 and <= 100000 ? cap : 10000;
    }
    public static object QuoteView(Quote q,string? roadPath=null)
    {
        var fareDetails=FareBasis.Read(q);
        var offerStepPaisa=NegotiableFare(q.ServiceType) && fareDetails!=null ? FareBasis.OfferStep : 0;
        return new{q.Id,roadPath,fareDetails,offerStepPaisa,maximumOfferPaisa=FareBasis.MaximumCash,q.ServiceType,q.VehicleType,q.RentalHours,q.HourlyRatePaisa,q.Pickup,q.Destination,q.Metres,q.Seconds,q.Fare,q.Commission,q.Provider,q.Expires,q.PickLat,q.PickLng,q.DropLat,q.DropLng,currency="PKR",unit="paisa"};
    }
    public async Task<Trip> Book(Guid customer,Booking req,bool shopCheckout=false,bool batchDispatch=false,bool customerChooses=false)
    {
        await Accounts.RequireCustomerDetails(db,customer);
        var key=Rules.Required(req.Operation,80);
        var previous=await db.Set<Trip>().SingleOrDefaultAsync(x=>x.CustomerId==customer&&x.BookingKey==key);
        if(previous!=null){
            if(previous.QuoteId!=req.QuoteId||previous.CompanyId!=req.CompanyId||previous.CustomerChooses!=customerChooses)throw new RuleError("Booking key already used.");
            var bookedQuote=(await db.Set<Quote>().FindAsync(previous.QuoteId))!;
            var savedAdjustment=FareBasis.Read(bookedQuote)?.CustomerAdjustmentPaisa??0;
            long retryFare=req.OfferedFarePaisa??(bookedQuote.Fare-savedAdjustment);
            var agreement=await db.Set<TripArrangement>().FindAsync(previous.Id);
            var passenger=CleanPassenger(req.Passenger);
            if(passenger?.Name!=agreement?.PassengerName || passenger?.Phone!=agreement?.PassengerPhone || (req.PaymentChoice??"Cash")!=(agreement?.PaymentChoice??"Cash"))
                throw new RuleError("Booking key already used for different passenger or payment details.");
            if(retryFare!=(agreement?.FirstOffer??bookedQuote.Fare) || (req.OfferedFarePaisa.HasValue && !NegotiableFare(bookedQuote.ServiceType)))
                throw new RuleError("Booking key already used with a different fare.");
            bool spendCredits=req.UseCredits!=false;
            if((FareBasis.Read(bookedQuote)?.SpendCredits??true)!=spendCredits)
                throw new RuleError("Booking key already used with a different credit choice.");
            await ParcelFlow.CheckRetry(db,previous.Id,req.Parcel);
            return previous;
        }
        var q=await db.Set<Quote>().FindAsync(req.QuoteId);
        if(q==null||q.CustomerId!=customer)throw new RuleError("Quote unavailable.",404);
        await ServiceControls.Require(db,q.ServiceType,q.VehicleType);
        if(customerChooses) await ServiceControls.Require(db,"RiderChoice");
        if(batchDispatch) await ServiceControls.Require(db,"Batch");
        if(req.CompanyId.HasValue) await ServiceControls.Require(db,"Company");
        if(q.ServiceType=="Parcel" && req.Parcel?.CodPaisa>0) await ServiceControls.Require(db,"COD");
        if(q.ServiceType is "Parcel" or "Shop" && req.Parcel?.CodPaisa > await ParcelCapRupees()*100L)
            throw new RuleError("Parcel value is above the office limit.",400);
        if(customerChooses&&q.ServiceType!="Ride")throw new RuleError("Rider selection is available for rides only.",400);
        if(q.ServiceType=="Shop"&&!shopCheckout)throw new RuleError("Confirm the basket through shop checkout.",409);
        if(!batchDispatch&&await db.Set<DeliveryDrop>().AnyAsync(d=>d.QuoteId==req.QuoteId))
            throw new RuleError("Confirm this delivery from its batch.");
        if(q.Expires<=Now)throw new RuleError("Quote expired. Request a new estimate.");
        if(req.CompanyId is Guid company && !await CompanyBilling.Choices(db,customer).AnyAsync(c=>c.Id==company))
            throw new RuleError("Company billing is unavailable for this account.",403);
        var a=await db.Set<Area>().FindAsync(q.AreaId);
        if(SiteDesk.AreasEnforced())
        {
            MapZones.CheckStops(await MapZones.Active(db),q.VehicleType,q.PickLat,q.PickLng,q.DropLat,q.DropLng);
            if(a==null||!Inside(a,q.PickLat,q.PickLng)||!Inside(a,q.DropLat,q.DropLng)) throw new RuleError("Route outside the current service area.");
        }
        else if(a==null) throw new RuleError("Service area is not configured yet.",422);
        if(await db.Set<Trip>().AnyAsync(x=>x.CustomerId==customer && (x.State=="Searching"||x.State=="Assigned"||x.State=="Arrived"||x.State=="InProgress")))throw new RuleError("You already have an active ride.");
        if((req.Note?.Length??0)>200)throw new RuleError("Keep the pickup note under 200 characters.",400);
        if(req.OfferedFarePaisa is long offer)
        {
            var basis=FareBasis.Read(q);
            if(!NegotiableFare(q.ServiceType) || basis==null)throw new RuleError("Fare adjustment is unavailable for this quote.",400);
            if(offer<=0 || offer<basis.MinimumOfferPaisa || offer>FareBasis.MaximumCash || (offer-q.Fare)%FareBasis.OfferStep!=0)
                throw new RuleError("Choose a fare within the allowed range in PKR 5 steps.",400);
            if(offer!=q.Fare)
            {
                var policy=await db.Set<Policy>().FindAsync(q.PolicyId)??throw new RuleError("Fare policy unavailable.");
                q.FareBasisJson=System.Text.Json.JsonSerializer.Serialize(basis with {CustomerAdjustmentPaisa=offer-q.Fare});
                q.Fare=offer;
                q.Commission=Rules.Commission(offer,basis.CategoryCommissionBps??policy.CommissionBps);
            }
        }
        if(req.UseCredits==false)
        {
            var basis=FareBasis.Read(q);
            if(basis is {SpendCredits:true})
                q.FareBasisJson=System.Text.Json.JsonSerializer.Serialize(basis with {SpendCredits=false});
        }
        var t=new Trip{QuoteId=q.Id,CustomerId=customer,CompanyId=req.CompanyId,CustomerChooses=customerChooses,BookingKey=key,Note=req.Note??"",Created=Now,Deadline=Now.AddSeconds(Setting("SearchSeconds",150))};
        await Commerce.Redeem(db,q);
        await AddArrangement(t,req,q);
        ParcelFlow.Add(db,t,q.ServiceType,req.Parcel,deliveryCodes);
        db.Add(t);Event(t,"Searching","Requested",customer);return t;
    }
    public void Event(Trip t,string kind,string detail,Guid? actor)
    {
        db.Add(new TripEvent{TripId=t.Id,Kind=kind,Detail=detail,Actor=actor,At=Now});
        Notice(t.CustomerId,kind,t.Id);
        if(t.RiderId.HasValue)Notice(t.RiderId.Value,kind,t.Id);
    }
    void Notice(Guid account,string kind,Guid trip)=>db.Add(new Notice{AccountId=account,Kind=kind,TripId=trip,Due=Now});
    public async Task Location(Guid id,PositionInput input)
    {
        new Place("GPS",input.Lat,input.Lng).Validate();
        var observed=input.Observed.UtcDateTime;
        if(observed<Now.AddMinutes(-2)||observed>Now.AddSeconds(10)||!double.IsFinite(input.Accuracy)||input.Accuracy is <=0 or >100)throw new RuleError("A fresh, accurate GPS fix is needed.",422);
        var pos=await db.Set<Position>().SingleOrDefaultAsync(x=>x.RiderId==id);
        if(pos==null){pos=new Position{RiderId=id};db.Add(pos);}
        else if(observed<=pos.Observed)throw new RuleError("Location is older than the last fix.");
        var speed=pos.Observed==default?0:Rules.Km(pos.Lat,pos.Lng,input.Lat,input.Lng)*1000/(observed-pos.Observed).TotalSeconds;
        pos.Lat=input.Lat;pos.Lng=input.Lng;pos.Accuracy=input.Accuracy;pos.Observed=observed;pos.Received=Now;pos.Suspect=speed>65;
        var t=await Current(id);
        if(t!=null && t.RiderId==id){db.Add(new TrackPoint{TripId=t.Id,Lat=pos.Lat,Lng=pos.Lng,Accuracy=pos.Accuracy,Received=Now,Observed=pos.Observed});Notice(t.CustomerId,"Location",t.Id);}
    }
    public async Task Online(Guid id,bool online)
    {
        var r=await db.Set<Rider>().SingleAsync(x=>x.AccountId==id);
        if(online)
        {
            var settings = await ManualPayments.Settings(db);
            if (settings.Mode!="Legacy" && await ManualPayments.Due(db,id)>=settings.Limit)
                throw new RuleError("Clear your commission dues to take new rides.");
            if (await RiderCredits.BlockMessage(db, id) is string creditBlock) throw new RuleError(creditBlock);
            var p=await db.Set<Position>().SingleOrDefaultAsync(x=>x.RiderId==id);
            if(!r.Approved||!await db.Set<Account>().AnyAsync(x=>x.Id==id&&x.Enabled)||p==null||p.Observed<Now.AddSeconds(-Setting("FreshSeconds",90))||p.Suspect)throw new RuleError("Approval and a fresh GPS fix are required.");
            var reason=MapZones.Blocked(await MapZones.Active(db),"online",p.Lat,p.Lng,r.VehicleType,id);
            if(reason!=null)throw new RuleError(reason,422);
            if(!(await db.Set<Area>().Where(a=>a.Enabled).ToListAsync()).Any(a=>Inside(a,p.Lat,p.Lng)))throw new RuleError("Outside the service area.");
        }
        r.Online=online;
    }
    public Task<Trip?> Current(Guid account)=>db.Set<Trip>().SingleOrDefaultAsync(x=>(x.CustomerId==account||x.RiderId==account)&&(x.State=="Searching"||x.State=="Assigned"||x.State=="Arrived"||x.State=="InProgress"));
    public async Task<object> Availability(double lat,double lng,string vehicleType)
    {
        new Place("Pickup",lat,lng).Validate();
        ServicePricing.Vehicle(vehicleType);
        var area=(await db.Set<Area>().Where(a=>a.Enabled).ToListAsync()).FirstOrDefault(a=>Inside(a,lat,lng));
        // Pre-booking availability uses coarse geographic cells. Exact positions remain private until assignment.

        var vehicles=area==null?[]:await Eligible(new Quote{AreaId=area.Id,PickLat=lat,PickLng=lng,DropLat=lat,DropLng=lng,VehicleType=vehicleType},preview:true);
        var zones=vehicles.GroupBy(v=>(Lat:Math.Round(v.Lat,2),Lng:Math.Round(v.Lng,2)))
            .Select(g=>new{lat=g.Key.Lat,lng=g.Key.Lng,count=g.Count()}).OrderByDescending(g=>g.count).ToList();
        return new{vehicleType,available=vehicles.Count,zones};
    }
    async Task<List<(Guid Id,double Km,double Lat,double Lng)>> Eligible(Quote q,bool preview=false)
    {
        var started=System.Diagnostics.Stopwatch.GetTimestamp();
        var since=Now.AddSeconds(-Setting("FreshSeconds",90));var radius=Setting("RadiusMetres",4500);
        var area=await db.Set<Area>().FindAsync(q.AreaId);
        if(area==null||!Inside(area,q.PickLat,q.PickLng)||!Inside(area,q.DropLat,q.DropLng))return [];
        var zones=await MapZones.Active(db);
        bool Allowed(Position p) => MapZones.CanOffer(zones,q,p,preview);
        var searchLat=preview?Math.Round(q.PickLat,2):q.PickLat;
        var searchLng=preview?Math.Round(q.PickLng,2):q.PickLng;
        var now=Now;
        var expectedEnd=now.AddSeconds(Setting("PickupSeconds",600)+(q.RentalHours>0?q.RentalHours*3600:Math.Max(q.Seconds,60)));
        var query=from p in db.Set<Position>() join r in db.Set<Rider>() on p.RiderId equals r.AccountId
             join a in db.Set<Account>() on r.AccountId equals a.Id
             where a.Enabled&&r.Online&&r.Approved&&r.VehicleType==q.VehicleType&&!p.Suspect&&p.Observed>=since&&
             !db.Set<CommuteDeparture>().Any(d=>d.RiderId==a.Id&&d.State=="Scheduled"&&d.StartUtc<expectedEnd&&d.EndUtc>now)&&
             !db.Set<Trip>().Any(x=>x.RiderId==a.Id&&(x.State=="Assigned"||x.State=="Arrived"||x.State=="InProgress"))
             select p;
        if(db.Database.IsNpgsql()){
            var near=db.Database.SqlQuery<Guid>($"""SELECT "RiderId" AS "Value" FROM "Position" WHERE ST_DWithin("Geo",ST_SetSRID(ST_MakePoint({searchLng},{searchLat}),4326)::geography,{radius})""");
            query=query.Where(x=>near.Contains(x.RiderId));
        }
        var nearby=(await query.AsNoTracking().ToListAsync()).Where(x=>Inside(area,x.Lat,x.Lng) && Allowed(x)).Select(x=>(Id:x.RiderId,Km:Rules.Km(x.Lat,x.Lng,searchLat,searchLng),x.Lat,x.Lng)).Where(x=>x.Km*1000<=radius).OrderBy(x=>x.Km).ToList();
        var blockedCredit = await RiderCredits.BlockedIds(db, nearby.Select(x => x.Id).ToList());
        if (blockedCredit.Count > 0) nearby = nearby.Where(x => !blockedCredit.Contains(x.Id)).ToList();
        if (!preview && nearby.Count > 0 && q.ServiceType=="Ride")
        {
            var settings = await ManualPayments.Settings(db);
            var terms = await PaymentTerms(q);
            if (terms != null || settings.Mode!="Legacy")
            {
                var eligible = new List<(Guid Id,double Km,double Lat,double Lng)>();
                foreach (var candidate in nearby)
                    if (await ManualPayments.Ineligible(db, candidate.Id, q.Commission,
                        terms?.Mode??"Legacy", terms?.Method??"Cash", settings.Limit) == null)
                        eligible.Add(candidate);
                nearby = eligible;
            }
        }
        double elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        RideMetrics.Nearby.Record(elapsed);
        if(cfg.GetValue<bool>("Diagnostics:MeasureSearch"))log.LogInformation("Nearby rider search {Milliseconds} ms",elapsed);
        return nearby;
    }
    public async Task Dispatch(Trip t)
    {
        if(t.State is "Assigned" or "Arrived"){
            if(t.PickupDeadline<=Now){await Release(t,"Pickup timed out",null);}
            else if(t.Reminded==null&&t.PickupDeadline<=Now.AddSeconds(60)){t.Reminded=Now;Event(t,"PickupReminder","Pickup deadline approaching",null);}
            return;
        }
        if(t.State!="Searching")return;
        var offers=await RoundOffers(t).ToListAsync();
        foreach(var o in offers.Where(x=>OpenOffer(x.State)&&x.Expires<=Now))o.State="Expired";
        if(t.Deadline<=Now || (offers.Count>=Setting("MaxOffers",8)&&offers.All(x=>!OpenOffer(x.State)))){
            foreach(var o in offers.Where(x=>OpenOffer(x.State)))o.State="Expired";t.State="NoRiderFound";Event(t,t.State,"Search ended",null);return;
        }
        var pending=offers.Count(o=>o.State=="Pending");
        var slots=Math.Min(2-pending,Setting("MaxOffers",8)-offers.Count);
        if(slots<=0||(!t.CustomerChooses&&pending>0))return;
        var q=await db.Set<Quote>().FindAsync(t.QuoteId)??throw new RuleError("Quote missing.");
        foreach(var p in (await Eligible(q)).Where(p=>offers.All(x=>x.RiderId!=p.Id||x.State=="Cancelled")).Take(slots)){
            db.Add(new Offer{TripId=t.Id,RiderId=p.Id,Created=Now,Expires=new[]{Now.AddSeconds(Setting("OfferSeconds",120)),t.Deadline}.Min(),PickupKm=p.Km});Notice(p.Id,"Offer",t.Id);
        }
    }
    public async Task<List<Account>> DispatchChoices(Trip trip)
    {
        if(trip.State is not ("Searching" or "Assigned" or "Arrived"))return [];
        var quote=(await db.Set<Quote>().FindAsync(trip.QuoteId))!;
        var tried=await RoundOffers(trip).Where(o=>o.State!="Pending"&&o.State!="Cancelled").Select(o=>o.RiderId).ToListAsync();
        var nearby=(await Eligible(quote)).Select(r=>r.Id).Except(tried).Take(40).ToList();
        return await db.Set<Account>().Where(a=>nearby.Contains(a.Id)).OrderBy(a=>a.Name).ToListAsync();
    }
    public async Task OfferTo(Trip trip,Guid rider,string reason)
    {
        if(trip.State=="Searching"&&trip.Deadline<=Now)throw new RuleError("Search has ended.");
        if(!(await DispatchChoices(trip)).Any(a=>a.Id==rider))throw new RuleError("Rider is unavailable for this trip.");
        var offers=await RoundOffers(trip).ToListAsync();
        var chosen=offers.SingleOrDefault(o=>o.RiderId==rider&&o.State=="Pending");
        if((chosen==null&&offers.Count>=Setting("MaxOffers",8))||(chosen!=null&&chosen.Expires<=Now))
            throw new RuleError("Offer limit or deadline reached.");
        if(trip.RiderId.HasValue)await Release(trip,reason,null);
        if(!trip.CustomerChooses)foreach(var offer in offers.Where(o=>o.State=="Pending"&&o.RiderId!=rider))offer.State="Cancelled";
        if(chosen==null){
            var q=(await db.Set<Quote>().FindAsync(trip.QuoteId))!;
            var position=await db.Set<Position>().SingleAsync(p=>p.RiderId==rider);
            chosen=new Offer{TripId=trip.Id,RiderId=rider,Created=Now,PickupKm=Rules.Km(position.Lat,position.Lng,q.PickLat,q.PickLng),
                Expires=new[]{Now.AddSeconds(Setting("OfferSeconds",120)),trip.Deadline}.Min()};
            db.Add(chosen);
        }
        Notice(rider,"Offer",trip.Id);
        Event(trip,"DispatchOffer",reason,null);
    }
    public async Task<Trip> Respond(Guid id,Guid offerId,bool accept,long? counterFare=null)
    {
        var o=await db.Set<Offer>().FindAsync(offerId);
        if(o==null||o.RiderId!=id)throw new RuleError("Offer unavailable.",404);
        var t=(await db.Set<Trip>().FindAsync(o.TripId))!;
        if(accept&&o.State=="Accepted"&&t.RiderId==id)return t;
        if(!accept&&o.State is ("Declined" or "Withdrawn"))return t;
        if(t.State!="Searching"||!OpenOffer(o.State)||o.Expires<=Now||t.Deadline<=Now)throw new RuleError("Offer ended. Refresh for current offers.");
        if(!accept){
            if(o.State is ("Proposed" or "Countered")){o.State="Withdrawn";Notice(t.CustomerId,o.CounterFare==null?"ProposalWithdrawn":"CounterDeclined",t.Id);}
            else {o.State="Declined";Notice(t.CustomerId,"OfferDeclined",t.Id);}
            Notice(id,"ResponseDeclined",t.Id);
            return t;
        }
        if(counterFare is long total){await SendCounter(o,t,id,total);return t;}
        if(o.State=="Countered")throw new RuleError("Waiting for the customer to answer your counter.");
        var q=(await db.Set<Quote>().FindAsync(t.QuoteId))!;
        if(!(await Eligible(q)).Any(x=>x.Id==id))throw new RuleError("Rider is no longer eligible.");
        if(t.CustomerChooses){
            if(o.State!="Proposed"){
                o.State="Proposed";o.Expires=new[]{Now.AddSeconds(Math.Clamp(Setting("ProposalSeconds",60),1,600)),t.Deadline}.Min();
                Notice(t.CustomerId,"ProposalReceived",t.Id);Notice(id,"ResponseAccepted",t.Id);
            }
            return t;
        }
        return await Assign(t,o,id);
    }
    static bool OpenOffer(string state)=>state is "Pending" or "Proposed" or "Countered";
    Task<TripPaymentTerms?> PaymentTerms(Quote quote) =>
        (from terms in db.Set<TripPaymentTerms>() join trip in db.Set<Trip>() on terms.TripId equals trip.Id
         where trip.QuoteId == quote.Id select terms).SingleOrDefaultAsync();

    IQueryable<Offer> RoundOffers(Trip trip){
        var query=db.Set<Offer>().Where(o=>o.TripId==trip.Id);
        return trip.SearchRestarted is DateTime since?query.Where(o=>o.Created>=since):query;
    }
    async Task<Trip> Assign(Trip trip,Offer winner,Guid actor)
    {
        var quote = (await db.Set<Quote>().FindAsync(trip.QuoteId))!;
        if (await db.Set<TripPaymentTerms>().FindAsync(trip.Id) is { } terms)
        {
            var limit = (await ManualPayments.Settings(db)).Limit;
            var blocked = await ManualPayments.Ineligible(db, winner.RiderId, quote.Commission, terms.Mode, terms.Method, limit);
            if (blocked != null) throw new RuleError(blocked);
            terms.Receiver = await ManualPayments.RiderNumber(db, winner.RiderId, terms.Method);
        }
        winner.State="Accepted";trip.RiderId=winner.RiderId;trip.State="Assigned";
        trip.PickupDeadline=Now.AddSeconds(Setting("PickupSeconds",600));
        if (quote.ServiceType is "Parcel" or "Shop")
        {
            trip.PinCipher = null;
            trip.PinExpiry = null;
            trip.PinAttempts = 0;
            trip.LastPinAttempt = null;
        }
        else ResetPin(trip);
        var others=db.Set<Offer>().Where(o=>o.Id!=winner.Id&&(o.TripId==trip.Id||o.RiderId==winner.RiderId)&&(o.State=="Pending"||o.State=="Proposed"||o.State=="Countered"));
        var lost=await (from o in others join t in db.Set<Trip>() on o.TripId equals t.Id
            where o.State=="Proposed"||o.State=="Countered" select new{o.TripId,t.CustomerId,o.RiderId}).ToListAsync();
        await others.ExecuteUpdateAsync(u=>u.SetProperty(x=>x.State,"Cancelled"));
        foreach(var row in lost){
            if(row.TripId!=trip.Id)Notice(row.CustomerId,"ProposalWithdrawn",row.TripId);
            if(row.RiderId!=winner.RiderId)Notice(row.RiderId,"OfferClosed",row.TripId);
        }
        Event(trip,trip.State,trip.CustomerChooses?"Customer selected rider":"Offer accepted",actor);
        return trip;
    }
    public async Task StaffClose(Guid tripId, string reason, bool finish)
    {
        var t = await db.Set<Trip>().FindAsync(tripId) ?? throw new RuleError("Trip unavailable.", 404);
        if (!finish && t.State == "Cancelled") return;
        if (finish && t.State == "Completed") return;
        if (t.State is not ("Searching" or "Assigned" or "Arrived" or "InProgress"))
            throw new RuleError("This trip is already closed.");
        reason = Rules.Required(reason, 200);
        if (finish)
        {
            if (t.State != "InProgress") throw new RuleError("Only a trip that has started can be marked finished. Cancel it instead.");
            if (await db.Set<TripPaymentTerms>().FindAsync(t.Id) != null)
                throw new RuleError("This ride uses direct payment. Cancel it instead.");
            var delivery = await db.Set<Parcel>().FindAsync(t.Id);
            if (delivery != null && delivery.DeliveredAt == null)
            {
                delivery.DeliveredAt = DateTime.UtcNow;
                delivery.CollectedPaisa = delivery.CodPaisa;
                delivery.CodeCipher = null;
            }
            t.State = "Completed";
            t.Completed = Now;
            t.PinCipher = null;
            await Commerce.Earn(db, t);
            await CompanyBilling.Charge(db, t);
            Event(t, t.State, "Office marked the trip finished without a delivery code. " + reason, null);
            return;
        }
        t.State = "Cancelled";
        t.PinCipher = null;
        await db.Set<Offer>().Where(x => x.TripId == t.Id && (x.State == "Pending" || x.State == "Proposed" || x.State == "Countered"))
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.State, "Cancelled"));
        Event(t, t.State, "Office cancelled the stuck trip. " + reason, null);
    }
    public void ResetPin(Trip t)
    {
        t.PinCipher=pins.Protect(RandomNumberGenerator.GetInt32(10000).ToString("D4"));t.PinExpiry=t.PickupDeadline;t.PinAttempts=0;t.LastPinAttempt=null;
    }
    async Task Release(Trip t,string reason,Guid? actor)
    {
        await db.Set<TripShare>().Where(x=>x.TripId==t.Id).ExecuteDeleteAsync();
        Event(t,"Released",reason,actor);t.RiderId=null;t.PinCipher=null;t.PickupDeadline=null;t.Reminded=null;t.State="Searching";t.Deadline=Now.AddSeconds(Setting("SearchSeconds",150));
        await db.Set<Offer>().Where(x=>x.TripId==t.Id&&(x.State=="Pending"||x.State=="Proposed"||x.State=="Countered")).ExecuteUpdateAsync(u=>u.SetProperty(x=>x.State,"Cancelled"));
        Event(t,t.State,"Redispatch",actor);
    }
    public async Task<IResult> Command(Guid actor,Guid tripId,TripCommand req)
    {
        var t=await db.Set<Trip>().FindAsync(tripId);
        if(t==null||(t.CustomerId!=actor&&t.RiderId!=actor))throw new RuleError("Trip unavailable.",404);
        bool rider=t.RiderId==actor;
        switch(req.Action){
            case "reset-delivery-code" when !rider && t.State=="InProgress":
                var resetParcel=await db.Set<Parcel>().FindAsync(t.Id)??throw new RuleError("No parcel on this trip.");
                ParcelFlow.ResetCode(resetParcel,deliveryCodes);Event(t,"DeliveryCodeReset","Sender issued a new delivery code",actor);break;
            case "reset-pin" when !rider && t.State is "Assigned" or "Arrived":
                if(t.PickupDeadline<=Now)throw new RuleError("Pickup expired.");
                ResetPin(t);Event(t,"PinReset","Customer requested a new PIN",actor);break;
            case "cancel" when t.State=="Cancelled":break;
            case "cancel" when t.State is "Searching" or "Assigned" or "Arrived":
                var reason=Rules.Required(req.Reason,200);
                if(rider){await Release(t,reason,actor);break;}
                t.State="Cancelled";t.PinCipher=null;
                await db.Set<Offer>().Where(x=>x.TripId==t.Id&&(x.State=="Pending"||x.State=="Proposed"||x.State=="Countered")).ExecuteUpdateAsync(u=>u.SetProperty(x=>x.State,"Cancelled"));
                Event(t,t.State,reason,actor);break;
            case "arrive" when rider && t.State=="Arrived":break;
            case "arrive" when rider && t.State=="Assigned" && t.PickupDeadline>Now:t.State="Arrived";Event(t,t.State,"At pickup",actor);break;
            case "start" when rider && t.State=="InProgress":break;
            case "start" when rider && t.State=="Arrived":
                var started=await db.Set<Quote>().FindAsync(t.QuoteId);
                bool parcelTrip=started?.ServiceType is "Parcel" or "Shop";
                if(!parcelTrip)
                {
                    if(t.PinExpiry<=Now||t.PinAttempts>=5||t.PinCipher==null)throw new RuleError("PIN expired or locked.");
                    if(t.LastPinAttempt>Now.AddSeconds(-2))throw new RuleError("Wait before retrying.",429);
                    t.LastPinAttempt=Now;t.PinAttempts++;
                    if(pins.Unprotect(t.PinCipher)!=req.Pin)return Results.Json(new{error="Incorrect trip PIN."},statusCode:400);
                }
                t.State="InProgress";t.PinCipher=null;Event(t,t.State,parcelTrip?"Parcel picked up":"PIN verified",actor);break;
            case "request-payment" when rider && t.State=="InProgress":
                var requested = await db.Set<TripPaymentTerms>().FindAsync(t.Id)
                    ?? throw new RuleError("This ride does not use direct rider payment.");
                if (!requested.Ready)
                {
                    requested.Ready=true;
                    Event(t,"PaymentRequested","Rider requested the agreed fare at drop-off",actor);
                }
                break;
            case "confirm-payment" when rider && t.State=="Completed":
                if (await db.Set<TripPaymentTerms>().FindAsync(t.Id) == null)
                    throw new RuleError("This ride does not use direct rider payment.");
                break;
            case "confirm-payment" when rider && t.State=="InProgress":
                var terms = await db.Set<TripPaymentTerms>().FindAsync(t.Id)
                    ?? throw new RuleError("This ride does not use direct rider payment.");
                if (!terms.Ready) throw new RuleError("Request payment at drop-off first.");
                var fare = (await db.Set<Quote>().FindAsync(t.QuoteId))!;
                if (req.Amount != fare.Fare) throw new RuleError("Confirm the exact agreed fare.",400);
                var operation = Rules.Required(req.Operation,80);
                db.Add(new Cash { TripId=t.Id,RiderId=actor,Operation=operation,Expected=fare.Fare,
                    Collected=fare.Fare,Commission=fare.Commission,Created=Now });
                await RiderCredits.Charge(db, actor, t.Id, fare.Commission);
                t.State="Completed";t.Completed=Now;
                await Commerce.Earn(db,t);
                Event(t,t.State,"Destination reached; rider confirmed "+terms.Method+" payment",actor);
                Event(t,terms.Method=="Cash"?"CashRecorded":"DirectPaymentRecorded",Rules.Pkr(fare.Fare),actor);
                break;
            case "complete" when rider && t.State=="Completed":break;
            case "complete" when rider && t.State=="InProgress":
                if (await db.Set<TripPaymentTerms>().FindAsync(t.Id) != null)
                    throw new RuleError("Confirm the customer's payment to complete this ride.");
                var delivery=await db.Set<Parcel>().FindAsync(t.Id);
                if(delivery!=null && ParcelFlow.Confirm(delivery,req,deliveryCodes) is IResult error)return error;
                t.State="Completed";t.Completed=Now;
                await Commerce.Earn(db,t);
                await CompanyBilling.Charge(db,t);
                Event(t,t.State,delivery==null?"Destination reached":"Recipient code verified; goods collection recorded",actor);break;
            case "cash" when rider && t.State=="Completed":
                if (await db.Set<TripPaymentTerms>().FindAsync(t.Id) != null)
                    throw new RuleError("Payment was already confirmed for this ride.");
                if(await db.Set<WalletEntry>().AnyAsync(x=>x.TripId==t.Id && x.Kind=="Fare"))throw new RuleError("This fare was paid from the customer's wallet.");
                if(t.CompanyId.HasValue)throw new RuleError("The company pays the fare. No ride cash is due.");
                if((await db.Set<TripArrangement>().FindAsync(t.Id))?.PaymentChoice is { } choice && choice!="Cash")throw new RuleError("This booking uses online payment. No cash is due.");
                var op=Rules.Required(req.Operation,80);
                if(req.Amount is null or <0 or >FareBasis.MaximumCash)throw new RuleError("Invalid amount in paisa.",400);
                var prior=await db.Set<Cash>().SingleOrDefaultAsync(x=>x.TripId==t.Id);
                if(prior!=null){if(prior.Collected!=req.Amount)throw new RuleError("A different amount was already recorded.");break;}
                var q=(await db.Set<Quote>().FindAsync(t.QuoteId))!;
                long credit=await WalletShare(t,q);
                long cashDue=q.Fare-credit;
                bool exactFare=t.CustomerChooses || (FareBasis.Read(q)?.CustomerAdjustmentPaisa??0)!=0 || credit>0;
                if(exactFare && req.Amount!=cashDue)
                    throw new RuleError(credit>0
                        ? "Wallet credit covers part of this fare. Collect the remaining cash: "+Rules.Pkr(cashDue)+"."
                        : "Record the exact fare agreed with the customer. Report a collection discrepancy to support.",400);
                if(q.ServiceType is ("Parcel" or "Shop") && req.Amount>q.Fare)
                    throw new RuleError("Record only the delivery fare here. Goods cash is already recorded separately.",400);
                if(credit>=q.Fare)
                {
                    string id=t.Id.ToString("N");
                    db.Add(new WalletEntry{AccountId=t.CustomerId,TripId=t.Id,Kind="Fare",State="Posted",Amount=-q.Fare,Operation="trip-credit:"+id+":c",Reference="Ride credit"});
                    db.Add(new WalletEntry{AccountId=actor,TripId=t.Id,Kind="Earning",State="Posted",Amount=q.Fare-q.Commission,Operation="trip-credit:"+id+":r",Reference="Ride credit"});
                    await RiderCredits.Charge(db, actor, t.Id, q.Commission);
                    Event(t,"WalletPayment",Rules.Pkr(q.Fare),actor);
                    break;
                }
                if(credit>0)ApplyWalletShare(t,credit);
                db.Add(new Cash{TripId=t.Id,RiderId=actor,Operation=op,Expected=cashDue,Collected=req.Amount.Value,Commission=q.Commission,Created=Now});
                await RiderCredits.Charge(db, actor, t.Id, q.Commission);
                Event(t,"CashRecorded",Rules.Pkr(req.Amount.Value),actor);break;
            default:throw new RuleError("This action is unavailable in the current trip state.");
        }
        return Results.Ok(new{t.Id,t.State});
    }
    async Task<long> WalletShare(Trip t, Quote q)
    {
        if (t.CompanyId.HasValue || q.Fare <= 0) return 0;
        if (FareBasis.Read(q)?.SpendCredits == false) return 0;
        if ((await db.Set<TripArrangement>().FindAsync(t.Id))?.PaymentChoice is { } choice && choice != "Cash") return 0;
        if (await db.Set<TripPaymentTerms>().FindAsync(t.Id) != null) return 0;
        if (await db.Set<WalletEntry>().AnyAsync(x => x.TripId == t.Id && x.Kind == "Fare")) return 0;
        if (await db.Set<Cash>().AnyAsync(x => x.TripId == t.Id)) return 0;
        long available = await Wallet.Available(db, t.CustomerId);
        return available <= 0 ? 0 : Math.Min(available, q.Fare);
    }

    void ApplyWalletShare(Trip t, long credit)
    {
        string id = t.Id.ToString("N");
        db.Add(new WalletEntry { AccountId = t.CustomerId, TripId = t.Id, Kind = "Fare", State = "Posted", Amount = -credit, Operation = "trip-credit:" + id + ":c", Reference = "Ride credit" });
        db.Add(new WalletEntry { AccountId = t.RiderId!.Value, TripId = t.Id, Kind = "Earning", State = "Posted", Amount = credit, Operation = "trip-credit:" + id + ":r", Reference = "Ride credit" });
        Event(t, "WalletCredit", Rules.Pkr(credit), t.RiderId.Value);
    }

    public async Task<object> View(Trip t,Guid viewer)
    {
        var q=(await db.Set<Quote>().FindAsync(t.QuoteId))!;
        var partner=t.RiderId==null?null:await db.Set<Account>().FindAsync(t.RiderId);
        var customer=await db.Set<Account>().FindAsync(t.CustomerId);
        var bike=partner==null?null:await db.Set<Rider>().SingleAsync(x=>x.AccountId==partner.Id);
        var pos=partner==null||!Rules.Assigned(t.State)?null:await db.Set<Position>().SingleOrDefaultAsync(x=>x.RiderId==partner.Id);
        var cash=await db.Set<Cash>().SingleOrDefaultAsync(x=>x.TripId==t.Id);
        var walletPaid=t.State=="Completed" && cash==null && await db.Set<WalletEntry>().AnyAsync(x=>x.TripId==t.Id && x.Kind=="Fare");
        var photo=partner==null||!Rules.Assigned(t.State)?null:await db.Set<Document>().Where(d=>d.RiderId==partner.Id&&d.Kind=="photo"&&d.Status=="Approved").OrderByDescending(d=>d.Created).Select(d=>(Guid?)d.Id).FirstOrDefaultAsync();
        var parcel=ParcelFlow.View(await db.Set<Parcel>().FindAsync(t.Id),t,viewer,deliveryCodes);
        var agreement=await db.Set<TripArrangement>().FindAsync(t.Id);
        var terms=await db.Set<TripPaymentTerms>().FindAsync(t.Id);
        long walletCredit=0,cashDue=q.Fare;
        if(!walletPaid && cash==null && terms==null && !t.CompanyId.HasValue && (agreement?.PaymentChoice??"Cash")=="Cash" && t.State is not ("Cancelled" or "NoRiderFound"))
        {
            walletCredit=await WalletShare(t,q);
            cashDue=q.Fare-walletCredit;
        }
        double riderStars=0;
        if(partner!=null)
            riderStars=await db.Set<Rating>().Where(r=>db.Set<Trip>().Any(x=>x.Id==r.TripId && x.RiderId==partner.Id)).Select(r=>(double?)r.Stars).AverageAsync()??0;
        bool rated=t.State=="Completed" && (viewer==t.CustomerId
            ? await db.Set<Rating>().AnyAsync(r=>r.TripId==t.Id)
            : await db.Set<CustomerRating>().AnyAsync(r=>r.TripId==t.Id));
        double customerStars=0;
        if(viewer==t.RiderId)
            customerStars=await db.Set<CustomerRating>().Where(r=>db.Set<Trip>().Any(x=>x.Id==r.TripId && x.CustomerId==t.CustomerId)).Select(r=>(double?)r.Stars).AverageAsync()??0;
        var counters=await CounterCards(t,q,viewer);
        bool activeContact=Rules.Assigned(t.State);
        int viewers = t.State=="Searching" && viewer==t.CustomerId
            ? await db.Set<Offer>().CountAsync(o => o.TripId==t.Id && (o.State=="Pending" || o.State=="Seen"))
            : 0;
        return new{initialFare=q.Fare-(FareBasis.Read(q)?.CustomerAdjustmentPaisa??0),fareVersion=agreement?.Version??0,viewers,
          tripAmount=t.State is "Cancelled" or "NoRiderFound"?0:q.Fare, paymentChoice=agreement?.PaymentChoice??"Cash",
          manualPayment=terms==null?null:new{terms.Method,terms.Ready,receiver=t.State=="InProgress"&&terms.Ready?terms.Receiver:null},
          passengerName=(activeContact||viewer==t.CustomerId)?agreement?.PassengerName:null,
          passengerPhone=activeContact?agreement?.PassengerPhone:null,
          t.Id,t.State,t.CustomerChooses,t.Created,t.Completed,t.Note,quote=QuoteView(q,approach.Preview(q.Id)),t.PickupDeadline,partner=partner?.Name,customerName=viewer==t.RiderId?customer?.Name??"":"",customerStars,plate=bike?.Plate,vehicle=bike?.VehicleType??"",riderStars,photo,parcel,rated,walletCredit,cashDue,counters,
          approach=t is {State:"Assigned",RiderId:Guid rider}?await approach.For(rider,q):null,
          contact=Rules.Assigned(t.State)?(t.CustomerId==viewer?partner?.Phone:customer?.Phone):null,
          pin=t.CustomerId==viewer&&t.PinCipher!=null&&t.PinExpiry>Now?pins.Unprotect(t.PinCipher):null,
          position=pos==null||pos.Suspect?null:new{pos.Lat,pos.Lng,observed=DateTime.SpecifyKind(pos.Observed,DateTimeKind.Utc),pos.Accuracy,stale=pos.Observed<Now.AddSeconds(-Setting("FreshSeconds",90))},
            payment=walletPaid ? (object)new {method="Wallet",amount=q.Fare} : await CompanyBilling.Payment(db,t),walletPaid,
            sharingAvailable=t.CustomerId==viewer && Rules.Assigned(t.State) && TripSharing.BaseUrl(cfg)!=null,
          cash=cash==null?null:new{cash.Expected,collected=cash.Corrected??cash.Collected,reported=cash.Collected,cash.Commission,cash.Created},serverTime=Now};
    }
}

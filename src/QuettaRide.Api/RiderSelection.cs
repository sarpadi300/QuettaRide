using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public record ChooseOffer(Guid OfferId);
public sealed partial class Rides
{
    public static void MapSelection(RouteGroupBuilder customers)
    {
        customers.MapPost("/ride-searches",async(Booking req,ClaimsPrincipal user,Rides rides)=>{
            var trip=await rides.Book(user.Id(),req,customerChooses:true);
            return new{trip.Id,trip.State,trip.CustomerChooses};
        });
        customers.MapGet("/ride-searches/{id:guid}/offers",(Guid id,string? sort,ClaimsPrincipal user,Rides rides)=>rides.CustomerOffers(user.Id(),id,sort??"recommended"));
        customers.MapPost("/ride-searches/{id:guid}/select",async(Guid id,ChooseOffer req,ClaimsPrincipal user,Rides rides)=>{
            var trip=await rides.SelectRider(user.Id(),id,req.OfferId);
            return new{trip.Id,trip.State};
        });
        customers.MapPost("/ride-searches/{id:guid}/retry",async(Guid id,ClaimsPrincipal user,Rides rides)=>{
            var trip=await rides.RetrySearch(user.Id(),id);
            return new{trip.Id,trip.State,trip.Deadline};
        });
    }

    async Task<Trip> Search(Guid customer,Guid id)=>
        await db.Set<Trip>().SingleOrDefaultAsync(t=>t.Id==id&&t.CustomerId==customer&&t.CustomerChooses)??throw new RuleError("Ride search unavailable.",404);

    sealed record Proposal(Guid OfferId,string Name,string VehicleType,string Plate,long Fare,int? EtaSeconds,int? PickupMetres,
        string? EtaSource,double? Stars,int RatingCount,int CompletedTrips,DateTime Expires,int Rank=0);

    public async Task<object> CustomerOffers(Guid customer,Guid id,string sort)
    {
        if(sort is not ("recommended" or "eta" or "rating"))throw new RuleError("Choose recommended, eta or rating.",400);
        var trip=await Search(customer,id);
        var quote=(await db.Set<Quote>().FindAsync(trip.QuoteId))!;
        var result=new List<Proposal>();
        if(trip.State=="Searching"&&trip.Deadline>Now)
        {
            var eligible=(await Eligible(quote)).Select(x=>x.Id).ToArray();
            var options=await (from o in RoundOffers(trip) join r in db.Set<Rider>() on o.RiderId equals r.AccountId
                join a in db.Set<Account>() on o.RiderId equals a.Id join p in db.Set<Position>() on o.RiderId equals p.RiderId
                where eligible.Contains(o.RiderId)&&(o.State=="Proposed"||o.State=="Countered")&&o.Expires>DateTime.UtcNow
                select new{o.Id,o.RiderId,o.Expires,o.CounterFare,a.Name,r.VehicleType,r.Plate,Position=p}).AsNoTracking().ToListAsync();
            if(options.Count>0){
                var ids=options.Select(o=>o.RiderId).ToArray();
                var history=await (from t in db.Set<Trip>() where t.RiderId.HasValue&&ids.Contains(t.RiderId.Value)&&t.State=="Completed"
                    join rating in db.Set<Rating>() on t.Id equals rating.TripId into ratings
                    from rating in ratings.DefaultIfEmpty()
                    group (int?)rating.Stars by t.RiderId!.Value into g
                    select new{Rider=g.Key,Completed=g.Count(),Ratings=g.Count(s=>s!=null),Mean=g.Average(s=>(double?)s)})
                    .ToDictionaryAsync(x=>x.Rider);
                var withEta=await Task.WhenAll(options.Select(async o=>{
                    var route=await approach.ForPosition(o.Position,quote);
                    var stats=history.GetValueOrDefault(o.RiderId);
                    var suffix=o.Plate.Length>3?o.Plate[^3..]:"";
                    return new Proposal(o.Id,o.Name,o.VehicleType,suffix.Length>0?"••• "+suffix:"",o.CounterFare??quote.Fare,
                        route?.Seconds,route?.Metres,route?.Provider,stats?.Mean==null?null:Math.Round(stats.Mean.Value,2),
                        stats?.Ratings??0,stats?.Completed??0,o.Expires);
                }));
                // Route calls can take several seconds. Recheck availability before returning the results.
                var stillEligible=(await Eligible(quote)).Select(r=>r.Id).ToList();
                var open=(await (from o in db.Set<Offer>() join t in db.Set<Trip>() on o.TripId equals t.Id
                    where t.Id==id&&t.State=="Searching"&&(o.State=="Proposed"||o.State=="Countered")&&o.Expires>DateTime.UtcNow&&t.Deadline>DateTime.UtcNow&&stillEligible.Contains(o.RiderId)
                    select o.Id).ToListAsync()).ToHashSet();
                result.AddRange(withEta.Where(o=>open.Contains(o.OfferId)));
            }
        }
        int Eta(Proposal p)=>p.EtaSeconds??int.MaxValue;
        var ordered=sort switch{
            "eta"=>result.OrderBy(Eta).ThenByDescending(p=>p.Stars),
            "rating"=>result.OrderByDescending(p=>p.Stars).ThenByDescending(p=>p.RatingCount).ThenBy(Eta),
            _=>result.OrderBy(p=>Eta(p)/120).ThenByDescending(p=>p.Stars).ThenByDescending(p=>p.CompletedTrips).ThenBy(Eta)
        };
        var latest=await db.Set<Trip>().Where(t=>t.Id==id).Select(t=>new{t.State,t.Deadline}).SingleAsync();
        return new{searchId=id,latest.State,quote.Fare,quote.Pickup,quote.Destination,currency="PKR",unit="paisa",
            expires=latest.Deadline,serverTime=Now,sort,offers=latest.State=="Searching"&&latest.Deadline>Now?
                ordered.ThenBy(p=>p.OfferId).Select((p,i)=>p with{Rank=i+1}).ToList():[]};
    }

    async Task<Trip> SelectRider(Guid customer,Guid id,Guid offerId)
    {
        var trip=await Search(customer,id);
        var offer=await RoundOffers(trip).SingleOrDefaultAsync(o=>o.Id==offerId)??throw new RuleError("Rider offer unavailable.",404);
        if(offer.State=="Accepted"&&trip.RiderId==offer.RiderId)return trip;
        if(trip.State!="Searching"||trip.Deadline<=Now||offer.State is not ("Proposed" or "Countered")||offer.Expires<=Now)
            throw new RuleError("That offer has ended. Refresh the available riders.");
        var quote=(await db.Set<Quote>().FindAsync(trip.QuoteId))!;
        if(!(await Eligible(quote)).Any(r=>r.Id==offer.RiderId))throw new RuleError("This rider is no longer available.");
        if(offer.CounterFare is long agreed && agreed!=quote.Fare)await ApplyAgreedFare(trip,quote,agreed,customer);
        return await Assign(trip,offer,customer);
    }

    async Task<Trip> RetrySearch(Guid customer,Guid id)
    {
        var trip=await Search(customer,id);
        if(trip.State=="Searching"&&trip.SearchRestarted!=null&&trip.Deadline>Now)return trip;
        if(trip.State!="NoRiderFound")throw new RuleError("Only an ended search can be restarted.");
        var quote=(await db.Set<Quote>().FindAsync(trip.QuoteId))!;
        if(quote.Expires<=Now)throw new RuleError("Request a fresh fare before searching again.");
        if(await Current(customer)!=null)throw new RuleError("You already have an active booking.");
        MapZones.CheckStops(await MapZones.Active(db),quote.VehicleType,quote.PickLat,quote.PickLng,quote.DropLat,quote.DropLng);
        var area=await db.Set<Area>().FindAsync(quote.AreaId);
        if(area==null||!Inside(area,quote.PickLat,quote.PickLng)||!Inside(area,quote.DropLat,quote.DropLng))throw new RuleError("Route outside the current service area.");
        trip.State="Searching";trip.SearchRestarted=Now;trip.Deadline=Now.AddSeconds(Setting("SearchSeconds",150));
        Event(trip,"Searching","Customer restarted rider search",customer);
        return trip;
    }
}

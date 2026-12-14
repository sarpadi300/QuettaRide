using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class TripArrangement
{
    public Guid TripId { get; set; }
    public string? PassengerName { get; set; }
    public string? PassengerPhone { get; set; }
    public string PaymentChoice { get; set; } = "Cash";
    public long FirstOffer { get; set; }
    public int Version { get; set; }
}
public sealed class RideMessage : Row
{
    public Guid TripId { get; set; }
    public Guid Sender { get; set; }
    public Guid Operation { get; set; }
    public string Text { get; set; } = "";
    public DateTime Created { get; set; }
}
public sealed class RideChannels
{
    public int Id { get; set; }
    public string WhatsApp { get; set; } = "";
    public string JazzCash { get; set; } = "";
    public string Easypaisa { get; set; } = "";
    public string Bank { get; set; } = "";
    public string Instructions(string method) => method switch { "JazzCash" => JazzCash, "Easypaisa" => Easypaisa, "Bank" => Bank, _ => "" };
}
public sealed record Passenger(string Name,string Phone);
public sealed record FareChange(int Version,long Fare);
public sealed record SendRideMessage(Guid Operation,string Text);

public sealed partial class Rides
{
    public static void ConfigureBooking(ModelBuilder m)
    {
        m.Entity<RideChannels>().HasKey(x=>x.Id);
        m.Entity<TripArrangement>().HasKey(x=>x.TripId);
        m.Entity<TripArrangement>().HasOne<Trip>().WithOne().HasForeignKey<TripArrangement>(x=>x.TripId);
        m.Entity<RideMessage>().HasOne<Trip>().WithMany().HasForeignKey(x=>x.TripId);
        m.Entity<RideMessage>().HasIndex(x=>new{x.TripId,x.Created});
        m.Entity<RideMessage>().HasIndex(x=>new{x.TripId,x.Sender,x.Operation}).IsUnique();
    }
    public const string BookingSqlite = """
        CREATE TABLE IF NOT EXISTS RideChannels (Id INTEGER PRIMARY KEY, WhatsApp TEXT NOT NULL, JazzCash TEXT NOT NULL, Easypaisa TEXT NOT NULL, Bank TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS TripArrangement (TripId TEXT PRIMARY KEY REFERENCES Trip(Id) ON DELETE CASCADE, PassengerName TEXT, PassengerPhone TEXT, PaymentChoice TEXT NOT NULL, FirstOffer INTEGER NOT NULL, Version INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS RideMessage (Id TEXT PRIMARY KEY, TripId TEXT NOT NULL REFERENCES Trip(Id) ON DELETE CASCADE, Sender TEXT NOT NULL, Operation TEXT NOT NULL, Text TEXT NOT NULL, Created TEXT NOT NULL);
        CREATE INDEX IF NOT EXISTS IX_RideMessage_TripId_Created ON RideMessage(TripId,Created);
        CREATE UNIQUE INDEX IF NOT EXISTS IX_RideMessage_TripId_Sender_Operation ON RideMessage(TripId,Sender,Operation);
        """;
    static Passenger? CleanPassenger(Passenger? p) => p==null ? null : new(Rules.Required(p.Name,80),Rules.Phone(p.Phone));
    async Task AddArrangement(Trip t,Booking req,Quote q)
    {
        var passenger=CleanPassenger(req.Passenger);
        var method=req.PaymentChoice??"Cash";
        var settings = await ManualPayments.Settings(db);
        bool manual = q.ServiceType == "Ride" && !req.CompanyId.HasValue && settings.Mode != "Legacy";
        if (manual)
        {
            if (!ManualPayments.RideMethods(settings).Contains(method))
                throw new RuleError("Choose an available payment method for this ride.",400);
            db.Add(new TripPaymentTerms { TripId = t.Id, Mode = settings.Mode, Method = method });
        }
        if (passenger!=null && q.ServiceType!="Ride") throw new RuleError("Passenger details apply to rides only.",400);
        if (!manual && method!="Cash" && (req.CompanyId!=null || method!="Wallet" && (await db.Set<RideChannels>().FindAsync(1))?.Instructions(method) is not {Length:>0}))
            throw new RuleError("This payment method is unavailable.",400);
        db.Add(new TripArrangement { TripId=t.Id,PassengerName=passenger?.Name,PassengerPhone=passenger?.Phone,PaymentChoice=method,FirstOffer=q.Fare });
    }
    async Task<object> Reprice(Guid customer,Guid id,FareChange change)
    {
        var t=await db.Set<Trip>().SingleOrDefaultAsync(x=>x.Id==id && x.CustomerId==customer)??throw new RuleError("Ride unavailable.",404);
        if(t.State!="Searching" || t.Deadline<=Now)throw new RuleError("The search has ended. Refresh your ride.");
        var q=(await db.Set<Quote>().FindAsync(t.QuoteId))!;
        var basis=FareBasis.Read(q);
        if(!NegotiableFare(q.ServiceType) || basis==null)throw new RuleError("Fare adjustment is unavailable.");
        var a=await db.Set<TripArrangement>().FindAsync(id);
        if((a?.Version??0)!=change.Version)throw new RuleError("The offer has changed. Refresh your ride.",409);
        if(change.Fare<=0 || change.Fare<basis.MinimumOfferPaisa || change.Fare>FareBasis.MaximumCash || change.Fare % FareBasis.OfferStep != 0)
            throw new RuleError("Enter any fare in steps of PKR 5, up to the booking limit.",400);
        if(change.Fare==q.Fare) return new{q.Fare,version=a?.Version??0};
        if(a==null){a=new(){TripId=id,FirstOffer=q.Fare};db.Add(a);}
        var prior=q.Fare;
        var policy=(await db.Set<Policy>().FindAsync(q.PolicyId))!;
        q.FareBasisJson=System.Text.Json.JsonSerializer.Serialize(basis with {CustomerAdjustmentPaisa=basis.CustomerAdjustmentPaisa+change.Fare-prior});
        q.Fare=change.Fare;q.Commission=Rules.Commission(q.Fare,basis.CategoryCommissionBps??policy.CommissionBps);a.Version++;
        var previous=await RoundOffers(t).ToListAsync();
        var eligible=(await Eligible(q)).ToDictionary(x=>x.Id);
        var renew=previous.Where(o=>eligible.ContainsKey(o.RiderId)).Select(o=>o.RiderId).Distinct().ToList();
        foreach(var o in previous.Where(o=>OpenOffer(o.State)))o.State="Superseded";
        t.SearchRestarted=Now;
        foreach(var rider in renew){
            db.Add(new Offer{TripId=id,RiderId=rider,Created=t.SearchRestarted.Value,Expires=new[]{Now.AddSeconds(Setting("OfferSeconds",120)),t.Deadline}.Min(),PickupKm=eligible[rider].Km});
            Notice(rider,"FareChanged",id);
        }
        Event(t,"FareChanged",Rules.Pkr(prior)+" → "+Rules.Pkr(q.Fare),customer);
        return new{q.Fare,a.Version};
    }
    async Task<Trip> CommunicationTrip(Guid actor,Guid id) =>
        await db.Set<Trip>().SingleOrDefaultAsync(t=>t.Id==id && t.RiderId!=null && (t.CustomerId==actor || t.RiderId==actor))
        ?? throw new RuleError("Trip unavailable.",404);

    static void MapChat(RouteGroupBuilder mobile)
    {
        mobile.MapGet("/trips/{id:guid}/chat",async(Guid id,ClaimsPrincipal user,Rides rides,RideDb db)=>{
            var actor=user.Id();var t=await rides.CommunicationTrip(actor,id);
            var rows=await db.Set<RideMessage>().Where(x=>x.TripId==id).OrderByDescending(x=>x.Created).ThenByDescending(x=>x.Id)
                .Take(100).Select(x=>new{x.Id,x.Created,x.Text,mine=x.Sender==actor}).ToListAsync();
            rows.Reverse();return new{canSend=Rules.Assigned(t.State),messages=rows};
        });
        mobile.MapPost("/trips/{id:guid}/chat",async(Guid id,SendRideMessage req,ClaimsPrincipal user,Rides rides,RideDb db)=>{
            var actor=user.Id();var t=await rides.CommunicationTrip(actor,id);
            var message=Rules.Required(req.Text,500);
            if(req.Operation==Guid.Empty)throw new RuleError("Message identifier required.",400);
            var prior=await db.Set<RideMessage>().SingleOrDefaultAsync(x=>x.TripId==id && x.Sender==actor && x.Operation==req.Operation);
            if(prior!=null){if(prior.Text!=message)throw new RuleError("Message identifier already used.");return new{prior.Id};}
            if(!Rules.Assigned(t.State))throw new RuleError("Chat is closed for this ride.");
            var row=new RideMessage{TripId=id,Sender=actor,Operation=req.Operation,Text=message,Created=Now};
            db.Add(row);rides.Notice(actor==t.CustomerId?t.RiderId!.Value:t.CustomerId,"RideMessage",id);
            return new{row.Id};
        });
    }
    public static void MapCommunication(RouteGroupBuilder mobile,RouteGroupBuilder customers)
    {
        MapChat(mobile);
        customers.MapPost("/trips/{id:guid}/fare",(Guid id,FareChange req,ClaimsPrincipal user,Rides rides)=>rides.Reprice(user.Id(),id,req));
    }
}

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide.Tests;

internal static class OfferAlertChecks
{
    public static async Task Verify()
    {
        await using var connection=new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db=new RideDb(new DbContextOptionsBuilder<RideDb>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var now=new DateTime(2026,11,21,0,0,0,DateTimeKind.Utc);
        var customer=new Account{Phone="+923000000001",Role="Customer"};
        var rider=new Account{Phone="+923000000002",Role="Partner"};
        var area=new Area();
        var policy=new Policy{Created=now};
        var quote=new Quote{CustomerId=customer.Id,PolicyId=policy.Id,AreaId=area.Id};
        var trip=new Trip{CustomerId=customer.Id,QuoteId=quote.Id,State="Searching",Deadline=now.AddSeconds(25)};
        var first=new Offer{TripId=trip.Id,RiderId=rider.Id,Created=now,Expires=now.AddSeconds(30)};
        var notice=new Notice{Id=first.Id,TripId=trip.Id,AccountId=rider.Id,Kind="Offer",Due=now};
        db.AddRange(customer,rider,area,policy,quote,trip,first,notice);
        await db.SaveChangesAsync();

        async Task Expect(Notice n,DateTime at,DateTime? expected,string label)
        {
            if(await OfferAlert.Expiry(db,n,at)!=expected)
                throw new Exception("Unexpected offer alert expiry: "+label);
        }

        await Expect(notice,now,trip.Deadline,"trip deadline caps TTL");
        await Expect(notice,trip.Deadline,null,"expired retry");
        await Expect(new Notice{TripId=trip.Id,AccountId=rider.Id,Kind="Offer"},now,null,"legacy ID");
        await Expect(new Notice{Id=first.Id,TripId=trip.Id,AccountId=customer.Id,Kind="Offer"},now,null,"unrelated recipient");

        first.State="Superseded";
        trip.SearchRestarted=now.AddSeconds(2);
        await db.SaveChangesAsync();
        var revised=new Offer{TripId=trip.Id,RiderId=rider.Id,Created=trip.SearchRestarted.Value,Expires=now.AddSeconds(19)};
        var revision=new Notice{Id=revised.Id,TripId=trip.Id,AccountId=rider.Id,Kind="FareChanged",Due=now.AddSeconds(3)};
        db.AddRange(revised,revision);
        await db.SaveChangesAsync();
        await Expect(notice,now.AddSeconds(3),null,"old notice despite active replacement");
        await Expect(revision,now.AddSeconds(3),revised.Expires,"replacement goes to the same rider");
        await Expect(revision,revised.Expires,null,"expiry on offer boundary");
        trip.State="Assigned";
        await db.SaveChangesAsync();
        await Expect(revision,now.AddSeconds(4),null,"assigned trip is no longer offering");

        if(OfferAlert.RemainingSeconds(now.AddSeconds(2.8),now)!=2 ||
           OfferAlert.RemainingSeconds(now.AddSeconds(.9),now)!=0 ||
           OfferAlert.RemainingSeconds(now.AddSeconds(-1),now)!=0 ||
           OfferAlert.IsActionableKind("Assigned"))
            throw new Exception("TTL must round down and must not alter assignment notices.");
        Console.WriteLine("PASS actionable offer identity, expiry, supersession and Android TTL bounds.");
    }
}

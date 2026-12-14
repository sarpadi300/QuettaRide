using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed record CounterCard(Guid OfferId, string Name, string Vehicle, string Plate, long Fare, long BaseFare, DateTime Expires, double PickupKm);

public sealed partial class Rides
{
    public static int[] CounterRupees(string? raw)
    {
        var steps = (string.IsNullOrWhiteSpace(raw) ? "10,20" : raw)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, out var n) ? n : 0)
            .Where(n => n is >= 5 and <= 500 && n % 5 == 0)
            .Distinct()
            .Take(6)
            .ToArray();
        return steps.Length == 0 ? [10, 20] : steps;
    }

    public async Task<int[]> CounterRupees() =>
        CounterRupees((await db.Set<OperationsPreferences>().FindAsync(1))?.CounterSteps);

    async Task SendCounter(Offer offer, Trip trip, Guid rider, long total)
    {
        if (offer.State != "Pending" || offer.CounterFare != null)
            throw new RuleError("You can counter this ride only once.");
        var quote = (await db.Set<Quote>().FindAsync(trip.QuoteId))!;
        if (!NegotiableFare(quote.ServiceType) || FareBasis.Read(quote) == null)
            throw new RuleError("Counter offers are only for rides and parcels.");
        if (!(await Eligible(quote)).Any(x => x.Id == rider))
            throw new RuleError("Rider is no longer eligible.");
        var allowed = (await CounterRupees()).Select(step => quote.Fare + step * 100L).ToHashSet();
        if (!allowed.Contains(total) || total > FareBasis.MaximumCash)
            throw new RuleError("Choose one of the allowed fare increases.");
        offer.CounterFare = total;
        offer.State = "Countered";
        offer.Expires = new[] { Now.AddSeconds(Math.Clamp(Setting("ProposalSeconds", 60), 1, 600)), trip.Deadline }.Min();
        Event(trip, "CounterReceived", Rules.Pkr(quote.Fare) + " → " + Rules.Pkr(total), rider);
        Notice(rider, "CounterReceived", trip.Id);
    }

    async Task ApplyAgreedFare(Trip trip, Quote quote, long fare, Guid actor)
    {
        if (fare == quote.Fare) return;
        var basis = FareBasis.Read(quote);
        if (!NegotiableFare(quote.ServiceType) || basis == null)
            throw new RuleError("Fare adjustment is unavailable.");
        if (fare <= 0 || fare > FareBasis.MaximumCash)
            throw new RuleError("That fare is above the booking limit.", 400);
        var arrangement = await db.Set<TripArrangement>().FindAsync(trip.Id);
        if (arrangement == null)
        {
            arrangement = new TripArrangement { TripId = trip.Id, FirstOffer = quote.Fare };
            db.Add(arrangement);
        }
        var prior = quote.Fare;
        var policy = (await db.Set<Policy>().FindAsync(quote.PolicyId))!;
        quote.FareBasisJson = System.Text.Json.JsonSerializer.Serialize(basis with { CustomerAdjustmentPaisa = basis.CustomerAdjustmentPaisa + fare - prior });
        quote.Fare = fare;
        quote.Commission = Rules.Commission(fare, basis.CategoryCommissionBps ?? policy.CommissionBps);
        arrangement.Version++;
        Event(trip, "FareChanged", Rules.Pkr(prior) + " → " + Rules.Pkr(fare), actor);
    }

    public async Task<Trip> AnswerOffer(Guid customer, Guid tripId, Guid offerId, bool accept)
    {
        var trip = await db.Set<Trip>().SingleOrDefaultAsync(t => t.Id == tripId && t.CustomerId == customer)
            ?? throw new RuleError("Ride unavailable.", 404);
        var offer = await db.Set<Offer>().SingleOrDefaultAsync(o => o.Id == offerId && o.TripId == trip.Id)
            ?? throw new RuleError("Rider offer unavailable.", 404);
        if (!accept)
        {
            if (offer.State is not ("Countered" or "Proposed") || offer.Expires <= Now)
                throw new RuleError("That offer has ended. Refresh the ride.");
            offer.State = "Declined";
            Notice(offer.RiderId, offer.CounterFare == null ? "OfferDeclined" : "CounterDeclined", trip.Id);
            return trip;
        }
        if (trip.CustomerChooses && offer.CounterFare == null)
            return await SelectRider(customer, tripId, offerId);
        if (offer.State != "Countered" || offer.CounterFare is not long fare || offer.Expires <= Now || trip.State != "Searching" || trip.Deadline <= Now)
            throw new RuleError("That offer has ended. Refresh the ride.");
        var quote = (await db.Set<Quote>().FindAsync(trip.QuoteId))!;
        if (!(await Eligible(quote)).Any(r => r.Id == offer.RiderId))
            throw new RuleError("This rider is no longer available.");
        await ApplyAgreedFare(trip, quote, fare, customer);
        return await Assign(trip, offer, customer);
    }

    public async Task<List<CounterCard>> CounterCards(Trip trip, Quote quote, Guid viewer)
    {
        if (viewer != trip.CustomerId || trip.State != "Searching") return [];
        var rows = await (from offer in db.Set<Offer>()
            join account in db.Set<Account>() on offer.RiderId equals account.Id
            join rider in db.Set<Rider>() on offer.RiderId equals rider.AccountId
            where offer.TripId == trip.Id && offer.State == "Countered" && offer.CounterFare != null && offer.Expires > Now
            orderby offer.Created
            select new { offer.Id, account.Name, rider.VehicleType, rider.Plate, Fare = offer.CounterFare!.Value, offer.Expires, offer.PickupKm }).ToListAsync();
        return rows.Select(row =>
        {
            var suffix = row.Plate.Length > 3 ? row.Plate[^3..] : row.Plate;
            return new CounterCard(row.Id, row.Name, row.VehicleType, suffix.Length > 0 ? "••• " + suffix : "", row.Fare, quote.Fare, row.Expires, row.PickupKm);
        }).ToList();
    }
}

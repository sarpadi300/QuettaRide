using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static class Deception
{
    public sealed record Alert(
        Guid TripId,
        Guid RiderId,
        string RiderName,
        string Vehicle,
        string RiderCode,
        string OrderCode,
        string Pickup,
        string Dropoff,
        string CancelLine,
        string TraceLine,
        int Score,
        bool High,
        string Note);

    public static async Task<List<Alert>> Scan(RideDb db)
    {
        var since = DateTime.UtcNow.AddDays(-2);
        var cancelled = await db.Set<Trip>().AsNoTracking()
            .Where(t => t.State == "Cancelled" && t.RiderId != null && t.Created >= since)
            .OrderByDescending(t => t.Created)
            .Take(80)
            .ToListAsync();
        if (cancelled.Count == 0) return [];
        var tripIds = cancelled.Select(t => t.Id).ToList();
        var riderIds = cancelled.Select(t => t.RiderId!.Value).Distinct().ToList();
        var customerIds = cancelled.Select(t => t.CustomerId).Distinct().ToList();
        var events = await db.Set<TripEvent>().AsNoTracking()
            .Where(e => tripIds.Contains(e.TripId) && e.Kind == "Cancelled")
            .ToListAsync();
        var chats = await db.Set<RideMessage>().AsNoTracking()
            .Where(m => tripIds.Contains(m.TripId))
            .Select(m => new Chat(m.TripId, m.Sender, m.Created))
            .ToListAsync();
        var quoteIds = cancelled.Select(t => t.QuoteId).ToList();
        var later = await db.Set<Trip>().AsNoTracking()
            .Where(t => t.RiderId != null && riderIds.Contains(t.RiderId.Value) && t.Created >= since && t.State != "Cancelled" && t.State != "Searching" && t.State != "NoRiderFound")
            .ToListAsync();
        quoteIds.AddRange(later.Select(t => t.QuoteId));
        var customerTrips = await db.Set<Trip>().AsNoTracking()
            .Where(t => customerIds.Contains(t.CustomerId) && t.Created >= since && t.State != "Cancelled")
            .Select(t => new { t.Id, t.CustomerId, t.RiderId, t.QuoteId, t.Created })
            .ToListAsync();
        quoteIds.AddRange(customerTrips.Select(t => t.QuoteId));
        var quotes = await db.Set<Quote>().AsNoTracking().Where(q => quoteIds.Contains(q.Id)).ToDictionaryAsync(q => q.Id);
        var positions = await db.Set<Position>().AsNoTracking().Where(p => riderIds.Contains(p.RiderId) && !p.Suspect).ToListAsync();
        var tracks = await db.Set<TrackPoint>().AsNoTracking()
            .Where(p => tripIds.Contains(p.TripId))
            .Select(p => new Point(p.TripId, p.Lat, p.Lng, p.Observed))
            .ToListAsync();
        var names = await db.Set<Account>().AsNoTracking().Where(a => riderIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name);
        var vehicles = await db.Set<Rider>().AsNoTracking().Where(r => riderIds.Contains(r.AccountId)).ToDictionaryAsync(r => r.AccountId, r => r.VehicleType);
        var alerts = new List<Alert>();
        foreach (var trip in cancelled)
        {
            var cancel = events.Where(e => e.TripId == trip.Id && e.Actor == trip.CustomerId).OrderByDescending(e => e.At).FirstOrDefault();
            if (cancel == null || trip.RiderId == null || !quotes.TryGetValue(trip.QuoteId, out var quote)) continue;
            var riderId = trip.RiderId.Value;
            int score = 0;
            var chat = chats.Where(m => m.TripId == trip.Id && m.Sender == riderId && m.Created <= cancel.At)
                .OrderByDescending(m => m.Created).FirstOrDefault();
            double? chatMins = chat == null ? null : (cancel.At - chat.Created).TotalMinutes;
            if (chatMins is >= 0 and <= 4)
                score += 25;
            var nextTrip = later.Where(t => t.RiderId == riderId && t.Id != trip.Id && t.Created > cancel.At && t.Created <= cancel.At.AddMinutes(50))
                .OrderBy(t => t.Created).FirstOrDefault();
            var position = positions.FirstOrDefault(p => p.RiderId == riderId && p.Observed > cancel.At && p.Observed <= cancel.At.AddMinutes(50));
            double endLat = 0, endLng = 0;
            string endName = "";
            DateTime endAt = default;
            var haveEnd = false;
            if (nextTrip != null && quotes.TryGetValue(nextTrip.QuoteId, out var nextQuote))
            {
                endLat = nextQuote.PickLat;
                endLng = nextQuote.PickLng;
                endName = string.IsNullOrWhiteSpace(nextQuote.Pickup) ? "the next booking" : nextQuote.Pickup;
                endAt = nextTrip.Created;
                haveEnd = true;
            }
            else if (position != null)
            {
                endLat = position.Lat;
                endLng = position.Lng;
                endName = "the rider's next GPS fix";
                endAt = position.Observed;
                haveEnd = true;
            }
            if (!haveEnd) continue;
            var elapsed = (endAt - cancel.At).TotalMinutes;
            var fromDrop = Rules.Km(quote.DropLat, quote.DropLng, endLat, endLng) * 1000;
            if (fromDrop <= 500) score += 30;
            else if (fromDrop <= 1200) score += 20;
            var lastTrack = tracks.Where(p => p.TripId == trip.Id && p.Observed <= cancel.At).OrderByDescending(p => p.Observed).FirstOrDefault();
            var startLat = lastTrack?.Lat ?? quote.PickLat;
            var startLng = lastTrack?.Lng ?? quote.PickLng;
            var movedKm = Rules.Km(startLat, startLng, endLat, endLng);
            var expectedKm = Rules.Km(quote.PickLat, quote.PickLng, quote.DropLat, quote.DropLng);
            var matchedRoute = expectedKm > 1 && elapsed is >= 4 and <= 50 && Math.Abs(movedKm - expectedKm) <= expectedKm * 0.30;
            if (matchedRoute) score += 30;
            var together = customerTrips.Any(t => t.CustomerId == trip.CustomerId && t.Id != trip.Id && t.Created > cancel.At && t.Created <= cancel.At.AddHours(2)
                && (t.RiderId == riderId || quotes.TryGetValue(t.QuoteId, out var again) && Rules.Km(quote.DropLat, quote.DropLng, again.PickLat, again.PickLng) <= 0.5));
            if (together) score += 15;
            if (score < 55) continue;
            score = Math.Min(score, 99);
            var cancelLine = chatMins is >= 0 and <= 4
                ? "Order #" + Code("ORD", trip.Id) + " · Cancelled " + Mins(chatMins.Value) + " after the rider call or message"
                : "Order #" + Code("ORD", trip.Id) + " · Customer cancelled after the rider was assigned";
            var trace = (matchedRoute ? "Rider went offline · Moved " + movedKm.ToString("0.0") + " km along the cancelled route → " : "After the cancel, the rider showed up again → ")
                + "Next online ping / booking started at " + endName + " (" + Math.Round(fromDrop) + "m from the cancelled drop-off) " + Mins(elapsed) + " later";
            alerts.Add(new Alert(
                trip.Id, riderId,
                names.GetValueOrDefault(riderId, "Rider"),
                vehicles.GetValueOrDefault(riderId, "Bike"),
                Code("RDR", riderId), Code("ORD", trip.Id),
                quote.Pickup, quote.Destination, cancelLine, trace, score, score >= 75,
                score >= 75
                    ? "High probability of an offline ride to bypass the company commission."
                    : "Possible offline ride. Check the cancelled trip against the rider's next start."));
        }
        return alerts.OrderByDescending(a => a.Score).ThenBy(a => a.RiderName).Take(20).ToList();
    }

    public static string Code(string prefix, Guid id) => prefix + "-" + id.ToString("N")[..4].ToUpperInvariant();
    static string Mins(double minutes)
    {
        var n = Math.Max(0, (int)Math.Round(minutes));
        return n == 1 ? "1 min" : n + " mins";
    }

    sealed record Chat(Guid TripId, Guid Sender, DateTime Created);
    sealed record Point(Guid TripId, double Lat, double Lng, DateTime Observed);
}

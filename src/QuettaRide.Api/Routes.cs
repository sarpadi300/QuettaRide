using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace QuettaRide;
public record RouteEstimate(int Metres,int Seconds,string Provider,string? EncodedPath=null);
public record EstimateRequest(Place Pickup, Place? Destination, string VehicleType="Bike", string ServiceType="Ride", int RentalHours=0);
public interface IRoutes { Task<RouteEstimate> Estimate(Place pickup,Place destination,string vehicleType); }
public interface IAddresses { Task<List<Place>> Search(string query, CancellationToken cancellationToken = default); }
internal static class PlaceQuery
{
    // Only expand complete known names, never prefixes or an address with extra detail.
    // Google remains the source of live place results and their coordinates.
    static readonly Dictionary<string,string> ProviderAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["quetta railway station"] = "Quetta Railway Station",
        ["quetta rail station"] = "Quetta Railway Station",
        ["کوئٹہ ریلوے اسٹیشن"] = "Quetta Railway Station",
        ["کوئٹہ ریلوے سٹیشن"] = "Quetta Railway Station",
        ["liaqat bazar"] = "Liaquat Bazaar, Quetta",
        ["liaquat bazar"] = "Liaquat Bazaar, Quetta",
        ["liaqat bazaar"] = "Liaquat Bazaar, Quetta",
        ["liaquat bazaar"] = "Liaquat Bazaar, Quetta",
        ["لیاقت بازار"] = "Liaquat Bazaar, Quetta",
        ["uob"] = "University of Balochistan, Quetta",
        ["university of baluchistan"] = "University of Balochistan, Quetta",
        ["university of balochistan"] = "University of Balochistan, Quetta",
        ["جامعہ بلوچستان"] = "University of Balochistan, Quetta",
        ["یونیورسٹی آف بلوچستان"] = "University of Balochistan, Quetta",
        ["civil hospital quetta"] = "Civil Hospital, Quetta",
        ["سول ہسپتال کوئٹہ"] = "Civil Hospital, Quetta",
        ["سول اسپتال کوئٹہ"] = "Civil Hospital, Quetta",
        ["meezan chowk"] = "Meezan Chowk, Quetta",
        ["mizan chowk"] = "Meezan Chowk, Quetta",
        ["mizan chawk"] = "Meezan Chowk, Quetta",
        ["میزان چوک"] = "Meezan Chowk, Quetta"
    };
    public static string ForProvider(string value)
    {
        var key = string.Join(' ', LandmarkText(value).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return ProviderAliases.GetValueOrDefault(key) ?? value;
    }

    public static Place? Coordinates(string query)
    {
        var numeric = new StringBuilder(query.Length);
        foreach (var c in query)
            numeric.Append(c switch {
                >= '۰' and <= '۹' => (char)('0'+c-'۰'),
                >= '٠' and <= '٩' => (char)('0'+c-'٠'),
                '٫' => '.', '،' => ',', '−' => '-', _ => c
            });
        var parts = numeric.ToString().Split(',', StringSplitOptions.TrimEntries);
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (parts.Length != 2 ||
            !double.TryParse(parts[0],style,CultureInfo.InvariantCulture,out var lat) ||
            !double.TryParse(parts[1],style,CultureInfo.InvariantCulture,out var lng) ||
            !double.IsFinite(lat) || !double.IsFinite(lng) || Math.Abs(lat)>90 || Math.Abs(lng)>180) return null;
        return new Place(FormattableString.Invariant($"{lat:0.######}, {lng:0.######}"),lat,lng);
    }

    public static string LandmarkText(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormKC))
        {
            if (char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c == 'ـ') continue;
            text.Append(c switch { 'ي' or 'ى' => 'ی', 'ك' => 'ک', _ => char.IsLetterOrDigit(c) ? c : ' ' });
        }
        return text.ToString();
    }
}
public sealed class LocalMaps : IRoutes,IAddresses
{
    public static readonly Place[] Landmarks=[new("Quetta Railway Station",30.1943,67.0000),new("Liaquat Bazaar",30.1949,67.0125),new("University of Balochistan",30.1662,66.9901),new("Civil Hospital Quetta",30.1985,67.0098),new("Meezan Chowk",30.1927,67.0135)];
    static readonly Dictionary<string,string> Aliases = new()
    {
        ["Quetta Railway Station"] = "rail station کوئٹہ ریلوے اسٹیشن سٹیشن",
        ["Liaquat Bazaar"] = "liaqat bazar لیاقت بازار",
        ["University of Balochistan"] = "UOB University of Baluchistan جامعہ بلوچستان یونیورسٹی آف بلوچستان",
        ["Civil Hospital Quetta"] = "سول ہسپتال کوئٹہ",
        ["Meezan Chowk"] = "mizan chawk میزان چوک"
    };
    public Task<List<Place>> Search(string query, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (PlaceQuery.Coordinates(query) is { } pin) return Task.FromResult(new List<Place>{pin});
        var words = PlaceQuery.LandmarkText(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length==0 && !string.IsNullOrWhiteSpace(query)) return Task.FromResult(new List<Place>());
        var matches = Landmarks.Where(place =>
        {
            var names = PlaceQuery.LandmarkText(place.Name + " " + Aliases.GetValueOrDefault(place.Name));
            return words.All(word => names.Contains(word, StringComparison.OrdinalIgnoreCase));
        });
        return Task.FromResult(matches.ToList());
    }
    public Task<RouteEstimate> Estimate(Place pickup,Place destination,string vehicleType)
    {
        var m=(int)Math.Ceiling(Rules.Km(pickup.Lat,pickup.Lng,destination.Lat,destination.Lng)*1300);
        return Task.FromResult(new RouteEstimate(m,(int)Math.Ceiling(m/6.1),"Development simulation"));
    }
}
public sealed class GoogleMaps(IHttpClientFactory http,IConfiguration config): IRoutes,IAddresses
{
    async Task<JsonElement> Query(string url,object payload,string mask,CancellationToken cancellationToken=default)
    {
        var key=config["Maps:ServerKey"];
        if(string.IsNullOrWhiteSpace(key)) throw new RuleError("Maps are unavailable.",503);
        using var req=new HttpRequestMessage(HttpMethod.Post,url){Content=JsonContent.Create(payload)};
        req.Headers.Add("X-Goog-Api-Key",key);req.Headers.Add("X-Goog-FieldMask",mask);
        using var response=await http.CreateClient("providers").SendAsync(req,cancellationToken);
        if(!response.IsSuccessStatusCode) throw new RuleError("Maps are unavailable. Please try again.",503);
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }
    public async Task<RouteEstimate> Estimate(Place pickup,Place destination,string vehicleType)
    {
        var mode=vehicleType switch{
            "Bike"=>"TWO_WHEELER",
            "Car" or "Rickshaw"=>"DRIVE",
            _=>throw new RuleError("Unsupported routing vehicle.",400)
        };
        object Waypoint(Place p)=>new{location=new{latLng=new{latitude=p.Lat,longitude=p.Lng}}};
        var data=await Query("https://routes.googleapis.com/directions/v2:computeRoutes",new{origin=Waypoint(pickup),destination=Waypoint(destination),travelMode=mode,polylineQuality="OVERVIEW"},"routes.distanceMeters,routes.duration,routes.polyline.encodedPolyline");
        if(!data.TryGetProperty("routes",out var routes)||routes.GetArrayLength()==0)
            throw new RuleError(mode=="TWO_WHEELER"?"No motorcycle route found.":"No driving route found.",422);
        var route=routes[0];
        var provider=mode=="TWO_WHEELER"?"Google two-wheeler":"Driving route · Google Maps";
        var path=route.TryGetProperty("polyline",out var line) && line.TryGetProperty("encodedPolyline",out var encoded) ? encoded.GetString() : null;
        return new(route.GetProperty("distanceMeters").GetInt32(),(int)Math.Ceiling(double.Parse(route.GetProperty("duration").GetString()!.TrimEnd('s'),CultureInfo.InvariantCulture)),provider,path);
    }
    public async Task<List<Place>> Search(string query, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (PlaceQuery.Coordinates(query) is { } pin) return [pin];
        if (string.IsNullOrWhiteSpace(query)) return [];
        var bias = new { circle = new { center = new { latitude = 30.1943, longitude = 67.0 }, radius = 25000 } };
        var data=await Query("https://places.googleapis.com/v1/places:searchText",new{textQuery=PlaceQuery.ForProvider(query),locationBias=bias,regionCode="PK",maxResultCount=8},"places.displayName,places.location,places.formattedAddress",cancellationToken);
        if(!data.TryGetProperty("places",out var places))return [];
        return places.EnumerateArray().Select(x=>new Place(x.GetProperty("displayName").GetProperty("text").GetString()!,x.GetProperty("location").GetProperty("latitude").GetDouble(),x.GetProperty("location").GetProperty("longitude").GetDouble(),x.TryGetProperty("formattedAddress",out var address)?address.GetString():null)).ToList();
    }
}

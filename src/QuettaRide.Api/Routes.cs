using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace QuettaRide;
public record RouteEstimate(int Metres,int Seconds,string Provider,string? EncodedPath=null);
public record EstimateRequest(Place Pickup, Place? Destination, string VehicleType="Bike", string ServiceType="Ride", int RentalHours=0,string? PromoCode=null);
public interface IRoutes { Task<RouteEstimate> Estimate(Place pickup,Place destination,string vehicleType); }
public interface IAddresses { Task<List<Place>> Search(string query, CancellationToken cancellationToken = default); }
internal static class PlaceQuery
{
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
    public static readonly Place[] Landmarks=[
        new("Quetta Railway Station",30.1943,67.0000),new("Liaquat Bazaar",30.1949,67.0125),new("University of Balochistan",30.1662,66.9901),
        new("Civil Hospital Quetta",30.1985,67.0098),new("Meezan Chowk",30.1927,67.0135),new("Jinnah Road",30.1992,67.0156),
        new("Bolan Medical Complex",30.2104,67.0048),new("Quetta Airport",30.2511,66.9378),new("Sariab Road",30.1765,66.9988),
        new("Satellite Town",30.2218,67.0012),new("Brewery Road",30.2286,66.9754),new("Cantt Quetta",30.2035,67.0214),
        new("Double Road Quetta",30.2142,67.0188),new("Spinny Road",30.1868,67.0064),new("Kandahari Bazaar",30.1912,67.0102),
        new("Joint Road",30.1874,67.0210),new("Zarghoon Road",30.2058,67.0286),new("Askari Park",30.2166,67.0312),
        new("Balochistan University of IT",30.2724,66.9512),new("Quetta Press Club",30.1976,67.0172),new("Shahbaz Town",30.2334,67.0128),
        new("Killi Ismail",30.1688,67.0246),new("Nawa Killi",30.2412,67.0084),new("Hazara Town",30.1526,66.9724),
        new("Samungli Road",30.2302,66.9622),new("Airport Road",30.2388,66.9486),new("Jinnah Town",30.2184,67.0366),
        new("City Housing Quetta",30.2468,66.9842),new("Model Town Quetta",30.2096,67.0088),new("Prince Road",30.2008,67.0066),
        new("Mission Road",30.1964,67.0042),new("Fatima Jinnah Road",30.1886,66.9964),new("Quetta Club",30.2048,67.0248),
        new("Board Office",30.21366,66.99470),new("Sabzal Road",30.21751,66.97249),new("Ayub Stadium",30.2078,66.9984),
        new("Imdad Chowk",30.1978,67.0146),new("Sariab Chowk",30.1792,66.9964),new("Balochistan High Court",30.1982,67.0034),
        new("Civil Secretariat",30.2014,67.0048),new("Governor House Quetta",30.2042,67.0118),new("GPO Quetta",30.1956,67.0092),
        new("Serena Hotel Quetta",30.2054,67.0262),new("Millennium Mall",30.2116,67.0184),new("Saleem Complex",30.1972,67.0138),
        new("Patel Road",30.1994,67.0082),new("Adalat Road",30.1962,67.0114),new("CMH Quetta",30.2088,67.0316),
        new("Pashtoonabad",30.1612,67.0188),new("Marriabad",30.1744,67.0286),new("Alamdar Road",30.1684,67.0212),
        new("Kuchlak",30.3832,66.9524),new("Baleli",30.2288,66.9912),new("New Bus Adda",30.1876,67.0174),
        new("Qadri Chowk",30.1906,67.0088),new("Kirani Road",30.1758,66.9844),new("Toghi Road",30.1834,67.0044),
        new("Quarry Road",30.1896,66.9892),new("Baloch Street Phase 1",30.2212,66.9788),new("Baloch Street Phase 2",30.2186,66.9742),
        new("Sitara Market",30.2024,67.0168),new("Don Bosco School",30.2046,67.0196),new("Jamia Ashrafia",30.2092,67.0224)
    ];
    static readonly Dictionary<string,string> Aliases = new()
    {
        ["Quetta Railway Station"] = "rail station کوئٹہ ریلوے اسٹیشن سٹیشن",
        ["Liaquat Bazaar"] = "liaqat bazar لیاقت بازار",
        ["University of Balochistan"] = "UOB University of Baluchistan جامعہ بلوچستان یونیورسٹی آف بلوچستان",
        ["Civil Hospital Quetta"] = "سول ہسپتال کوئٹہ hospital",
        ["Meezan Chowk"] = "mizan chawk میزان چوک",
        ["Jinnah Road"] = "jinah jinnah جناح روڈ",
        ["Bolan Medical Complex"] = "BMC hospital بولان میڈیکل",
        ["Quetta Airport"] = "airport ائیرپورٹ ہوائی اڈہ",
        ["Sariab Road"] = "saryab سڑیاب",
        ["Satellite Town"] = "satellite سیٹلائٹ ٹاؤن",
        ["Brewery Road"] = "brewery بروری",
        ["Cantt Quetta"] = "cantonment کینٹ",
        ["Jinnah Town"] = "jinah town جناح ٹاؤن",
        ["City Housing Quetta"] = "city housing exchange road",
        ["Hazara Town"] = "hazara ہزارہ",
        ["Board Office"] = "bise bbise board بورڈ آفس examination samungli",
        ["Sabzal Road"] = "sabzal سبزہ",
        ["GPO Quetta"] = "post office gpo",
        ["Serena Hotel Quetta"] = "serena hotel سیرینہ",
        ["Sariab Chowk"] = "saryab chowk",
        ["New Bus Adda"] = "bus terminal اڈا"
    };
    public static List<Place> Match(string query)
    {
        if (PlaceQuery.Coordinates(query) is { } pin) return [pin];
        var words = PlaceQuery.LandmarkText(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length==0) return string.IsNullOrWhiteSpace(query) ? [..Landmarks] : [];
        return Landmarks.Where(place =>
        {
            var names = PlaceQuery.LandmarkText(place.Name + " " + Aliases.GetValueOrDefault(place.Name));
            return words.All(word => names.Contains(word, StringComparison.OrdinalIgnoreCase));
        }).ToList();
    }
    public static RouteEstimate Straight(Place pickup,Place destination)
    {
        var m=Math.Max(100,(int)Math.Ceiling(Rules.Km(pickup.Lat,pickup.Lng,destination.Lat,destination.Lng)*1300));
        return new RouteEstimate(m,(int)Math.Ceiling(m/6.1),"Straight-line estimate");
    }
    public Task<List<Place>> Search(string query, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Match(query));
    }
    public Task<RouteEstimate> Estimate(Place pickup,Place destination,string vehicleType) =>
        Task.FromResult(Straight(pickup,destination));
}
public sealed class GoogleMaps(IHttpClientFactory http,IConfiguration config): IRoutes,IAddresses
{
    async Task<JsonElement?> Query(string url,object payload,string mask,CancellationToken cancellationToken=default)
    {
        var key=config["Maps:ServerKey"];
        if(string.IsNullOrWhiteSpace(key)) return null;
        using var req=new HttpRequestMessage(HttpMethod.Post,url){Content=JsonContent.Create(payload)};
        req.Headers.Add("X-Goog-Api-Key",key);req.Headers.Add("X-Goog-FieldMask",mask);
        using var response=await http.CreateClient("providers").SendAsync(req,cancellationToken);
        if(!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }
    public async Task<RouteEstimate> Estimate(Place pickup,Place destination,string vehicleType)
    {
        try
        {
            var mode=vehicleType switch{
                "Bike"=>"TWO_WHEELER",
                "Car" or "CarBusiness" or "Cargo" or "Rickshaw"=>"DRIVE",
                _=>"DRIVE"
            };
            object Waypoint(Place p)=>new{location=new{latLng=new{latitude=p.Lat,longitude=p.Lng}}};
            var data=await Query("https://routes.googleapis.com/directions/v2:computeRoutes",new{origin=Waypoint(pickup),destination=Waypoint(destination),travelMode=mode,polylineQuality="OVERVIEW"},"routes.distanceMeters,routes.duration,routes.polyline.encodedPolyline");
            if(data is { } found && found.TryGetProperty("routes",out var routes)&&routes.GetArrayLength()>0)
            {
                var route=routes[0];
                var provider=mode=="TWO_WHEELER"?"Google two-wheeler":"Driving route · Google Maps";
                var path=route.TryGetProperty("polyline",out var line) && line.TryGetProperty("encodedPolyline",out var encoded) ? encoded.GetString() : null;
                return new(route.GetProperty("distanceMeters").GetInt32(),(int)Math.Ceiling(double.Parse(route.GetProperty("duration").GetString()!.TrimEnd('s'),CultureInfo.InvariantCulture)),provider,path);
            }
        }
        catch (Exception) { }
        return LocalMaps.Straight(pickup,destination);
    }
    public async Task<List<Place>> Search(string query, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var local=LocalMaps.Match(query);
        try
        {
            if (string.IsNullOrWhiteSpace(query)) return local;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(TimeSpan.FromSeconds(2));
            var bias = new { circle = new { center = new { latitude = 30.1943, longitude = 67.0 }, radius = 25000 } };
            var data=await Query("https://places.googleapis.com/v1/places:searchText",new{textQuery=query+" Quetta",locationBias=bias,regionCode="PK",maxResultCount=8},"places.displayName,places.location,places.formattedAddress",limit.Token);
            if(data is { } found && found.TryGetProperty("places",out var places))
                foreach(var x in places.EnumerateArray())
                {
                    var place=new Place(x.GetProperty("displayName").GetProperty("text").GetString()!,x.GetProperty("location").GetProperty("latitude").GetDouble(),x.GetProperty("location").GetProperty("longitude").GetDouble(),x.TryGetProperty("formattedAddress",out var address)?address.GetString():null);
                    if(!local.Any(item=>item.Name==place.Name)) local.Add(place);
                }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested) { }
        return local.Take(8).ToList();
    }
}

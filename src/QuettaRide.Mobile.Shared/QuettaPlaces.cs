using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

// Instant Quetta landmarks so the picker is tappable before the network answers.
static class QuettaPlaces
{
    static readonly (string Name, double Lat, double Lng)[] All =
    [
        ("Quetta Railway Station", 30.1943, 67.0000), ("Liaquat Bazaar", 30.1949, 67.0125),
        ("University of Balochistan", 30.1662, 66.9901), ("Civil Hospital Quetta", 30.1985, 67.0098),
        ("Meezan Chowk", 30.1927, 67.0135), ("Jinnah Road", 30.1992, 67.0156),
        ("Bolan Medical Complex", 30.2104, 67.0048), ("Quetta Airport", 30.2511, 66.9378),
        ("Sariab Road", 30.1765, 66.9988), ("Satellite Town", 30.2218, 67.0012),
        ("Brewery Road", 30.2286, 66.9754), ("Cantt Quetta", 30.2035, 67.0214),
        ("Double Road Quetta", 30.2142, 67.0188), ("Spinny Road", 30.1868, 67.0064),
        ("Kandahari Bazaar", 30.1912, 67.0102), ("Joint Road", 30.1874, 67.0210),
        ("Zarghoon Road", 30.2058, 67.0286), ("Zarghun Road", 30.2058, 67.0286), ("Askari Park", 30.2166, 67.0312),
        ("Exchange Road", 30.1988, 67.0112), ("Arbab Karam Khan Road", 30.2012, 67.0194),
        ("Balochistan University of IT", 30.2724, 66.9512), ("Quetta Press Club", 30.1976, 67.0172),
        ("Shahbaz Town", 30.2334, 67.0128), ("Killi Ismail", 30.1688, 67.0246),
        ("Nawa Killi", 30.2412, 67.0084), ("Hazara Town", 30.1526, 66.9724),
        ("Samungli Road", 30.2302, 66.9622), ("Airport Road", 30.2388, 66.9486),
        ("Jinnah Town", 30.2184, 67.0366), ("City Housing Quetta", 30.2468, 66.9842),
        ("Model Town Quetta", 30.2096, 67.0088), ("Prince Road", 30.2008, 67.0066),
        ("Mission Road", 30.1964, 67.0042), ("Fatima Jinnah Road", 30.1886, 66.9964),
        ("Quetta Club", 30.2048, 67.0248)
    ];

    public static JsonArray Match(string query)
    {
        var words = query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = new JsonArray();
        foreach (var place in All)
        {
            if (words.Length > 0 && !words.All(word => place.Name.Contains(word, StringComparison.OrdinalIgnoreCase))) continue;
            rows.Add(new JsonObject { ["name"] = place.Name, ["lat"] = place.Lat, ["lng"] = place.Lng, ["area"] = "Quetta" });
        }
        return rows;
    }
}

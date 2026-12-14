using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

// Instant Quetta landmarks so the picker is tappable before the network answers.
static class QuettaPlaces
{
    static readonly (string Name, string Extra, double Lat, double Lng)[] All =
    [
        ("Quetta Railway Station", "rail station کوئٹہ ریلوے", 30.1943, 67.0000),
        ("Liaquat Bazaar", "liaqat bazar لیاقت بازار", 30.1949, 67.0125),
        ("University of Balochistan", "uob university بلوچستان یونیورسٹی", 30.1662, 66.9901),
        ("Civil Hospital Quetta", "hospital سول ہسپتال", 30.1985, 67.0098),
        ("Meezan Chowk", "mizan chowk میزان چوک", 30.1927, 67.0135),
        ("Jinnah Road", "jinah جناح روڈ", 30.1992, 67.0156),
        ("Bolan Medical Complex", "bmc hospital بولان", 30.2104, 67.0048),
        ("Quetta Airport", "airport ائیرپورٹ", 30.2511, 66.9378),
        ("Sariab Road", "saryab سڑیاب", 30.1765, 66.9988),
        ("Satellite Town", "satellite سیٹلائٹ", 30.2218, 67.0012),
        ("Brewery Road", "brewery بروری", 30.2286, 66.9754),
        ("Cantt Quetta", "cantonment کینٹ", 30.2035, 67.0214),
        ("Double Road Quetta", "double ڈبل روڈ", 30.2142, 67.0188),
        ("Spinny Road", "spinney سپنی", 30.1868, 67.0064),
        ("Kandahari Bazaar", "kandhari قندھاری", 30.1912, 67.0102),
        ("Joint Road", "joint جوائنٹ", 30.1874, 67.0210),
        ("Zarghoon Road", "zarghun زرغون", 30.2058, 67.0286),
        ("Askari Park", "askari عسکری", 30.2166, 67.0312),
        ("Exchange Road", "exchange ایکسچینج", 30.1988, 67.0112),
        ("Arbab Karam Khan Road", "arbab ارباب", 30.2012, 67.0194),
        ("Balochistan University of IT", "buitems buet", 30.2724, 66.9512),
        ("Quetta Press Club", "press club پریس", 30.1976, 67.0172),
        ("Shahbaz Town", "shahbaz شہباز", 30.2334, 67.0128),
        ("Killi Ismail", "ismail اسماعیل", 30.1688, 67.0246),
        ("Nawa Killi", "nawa نوا", 30.2412, 67.0084),
        ("Hazara Town", "hazara ہزارہ", 30.1526, 66.9724),
        ("Samungli Road", "samungli سمنگلی", 30.2302, 66.9622),
        ("Airport Road", "airport road", 30.2388, 66.9486),
        ("Jinnah Town", "jinah town جناح ٹاؤن", 30.2184, 67.0366),
        ("City Housing Quetta", "city housing", 30.2468, 66.9842),
        ("Model Town Quetta", "model town", 30.2096, 67.0088),
        ("Prince Road", "prince پرنس", 30.2008, 67.0066),
        ("Mission Road", "mission مشن", 30.1964, 67.0042),
        ("Fatima Jinnah Road", "fatima فاطمہ جناح", 30.1886, 66.9964),
        ("Quetta Club", "club کلب", 30.2048, 67.0248),
        ("Board Office", "bise bbise board بورڈ آفس samungli examination", 30.21366, 66.99470),
        ("Sabzal Road", "sabzal سبزہ", 30.21751, 66.97249),
        ("Ayub Stadium", "ayub national stadium ایوب", 30.2078, 66.9984),
        ("Imdad Chowk", "imdad امداد چوک", 30.1978, 67.0146),
        ("Sariab Chowk", "saryab chowk سڑیاب چوک", 30.1792, 66.9964),
        ("Balochistan High Court", "high court ہائی کورٹ", 30.1982, 67.0034),
        ("Civil Secretariat", "secretariat سیکرٹریٹ", 30.2014, 67.0048),
        ("Governor House Quetta", "governor گورنر ہاؤس", 30.2042, 67.0118),
        ("GPO Quetta", "post office gpo جی پی او", 30.1956, 67.0092),
        ("Serena Hotel Quetta", "serena سیرینہ", 30.2054, 67.0262),
        ("Millennium Mall", "millennium mall شاپنگ", 30.2116, 67.0184),
        ("Saleem Complex", "saleem سلیم کمپلیکس", 30.1972, 67.0138),
        ("Patel Road", "patel پٹیل", 30.1994, 67.0082),
        ("Adalat Road", "adalat عدالت", 30.1962, 67.0114),
        ("CMH Quetta", "cmh military hospital", 30.2088, 67.0316),
        ("Pashtoonabad", "pashtunabad پختون آباد", 30.1612, 67.0188),
        ("Marriabad", "marri مری آباد", 30.1744, 67.0286),
        ("Alamdar Road", "alamdar علمدار", 30.1684, 67.0212),
        ("Kuchlak", "kuchlak کچلاک", 30.3832, 66.9524),
        ("Baleli", "baleli بالیلی", 30.2288, 66.9912),
        ("New Bus Adda", "bus adda اڈا", 30.1876, 67.0174),
        ("Qadri Chowk", "qadri قادری چوک", 30.1906, 67.0088),
        ("Liaquat Park", "liaqat park", 30.1938, 67.0142),
        ("Chiltan Housing", "chiltan چلتن", 30.2418, 66.9688),
        ("SBK Women's University", "sbk women university", 30.2688, 66.9486),
        ("Command and Staff College", "staff college", 30.2148, 67.0422),
        ("Toghi Road", "toghi توغی", 30.1834, 67.0044),
        ("Quarry Road", "quarry کواری", 30.1896, 66.9892),
        ("Kirani Road", "kirani کیرانی", 30.1758, 66.9844),
        ("Baloch Street Phase 1", "baloch street phase 1", 30.2212, 66.9788),
        ("Baloch Street Phase 2", "baloch street phase 2", 30.2186, 66.9742),
        ("Sitara Market", "sitara ستارہ مارکیٹ", 30.2024, 67.0168),
        ("Jamia Ashrafia", "jamia اشرفیہ", 30.2092, 67.0224),
        ("Don Bosco School", "don bosco school", 30.2046, 67.0196),
        ("Shahwani Stadium", "shahwani شہوانی", 30.1862, 67.0128)
    ];

    public static JsonArray Match(string query)
    {
        var words = query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = new JsonArray();
        foreach (var place in All)
        {
            string blob = place.Name + " " + place.Extra;
            if (words.Length > 0 && !words.All(word => blob.Contains(word, StringComparison.OrdinalIgnoreCase))) continue;
            rows.Add(new JsonObject { ["name"] = place.Name, ["lat"] = place.Lat, ["lng"] = place.Lng, ["area"] = "Quetta" });
            if (rows.Count == 8) break;
        }
        return rows;
    }
}

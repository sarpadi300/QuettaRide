using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class SiteBook
{
    public string Office { get; set; } = "City Ride, Quetta Balochistan";
    public string Phone { get; set; } = "";
    public string Toll { get; set; } = "";
    public string MapUrl { get; set; } = "";
    public string Header { get; set; } = "Rides and deliveries across Quetta";
    public string Footer { get; set; } = "";
    public bool EnforceAreas { get; set; }
    public List<SiteSlide> Slides { get; set; } = [];
    public List<SitePage> Pages { get; set; } = [];
    public List<HomeCard> Cards { get; set; } = [];
}

public sealed class SiteSlide
{
    public string Title { get; set; } = "";
    public string Image { get; set; } = "";
    public string Caption { get; set; } = "";
}

public sealed class HomeCard
{
    public string Title { get; set; } = "";
    public string Line { get; set; } = "";
    public string Image { get; set; } = "";
    public string Tone { get; set; } = "bike";
    public string Link { get; set; } = "services";
}
public sealed class SitePage
{
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Parent { get; set; } = "";
    public string Place { get; set; } = "";
    public bool OnMenu { get; set; } = true;
    public bool Home { get; set; }
}

public static partial class SiteDesk
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    public static string Folder { get; set; } = "";
    public static string MediaFolder { get; set; } = "";
    static bool enforce;
    static DateTime stamp = DateTime.MinValue;

    public static bool AreasEnforced()
    {
        try
        {
            var path = Path.Combine(Folder, "desk.json");
            var time = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (time != stamp)
            {
                stamp = time;
                enforce = Load().EnforceAreas;
            }
        }
        catch (Exception) { enforce = false; }
        return enforce;
    }

    public static SiteBook Load()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "desk.json");
        if (!File.Exists(path))
        {
            var book = Starter();
            File.WriteAllText(path, JsonSerializer.Serialize(book, Json));
            return book;
        }
        var loaded = JsonSerializer.Deserialize<SiteBook>(File.ReadAllText(path), Json) ?? Starter();
        if (RenameBrand(loaded))
            Save(loaded);
        return loaded;
    }

    static string BrandText(string? value) =>
        string.IsNullOrEmpty(value) ? value ?? "" : value.Replace("Quetta Ride", "City Ride", StringComparison.Ordinal).Replace("کوئٹہ رائیڈ", "سٹی رائیڈ", StringComparison.Ordinal).Replace("City Ride, Quetta, Balochistan", "City Ride, Quetta Balochistan", StringComparison.Ordinal);

    static bool RenameBrand(SiteBook book)
    {
        bool changed = false;
        string Touch(string? value)
        {
            var next = BrandText(value);
            if (!string.Equals(next, value ?? "", StringComparison.Ordinal)) changed = true;
            return next;
        }
        book.Office = Touch(book.Office);
        book.Header = Touch(book.Header);
        book.Footer = Touch(book.Footer);
        foreach (var page in book.Pages)
        {
            page.Title = Touch(page.Title);
            page.Body = Touch(page.Body);
        }
        foreach (var card in book.Cards)
        {
            card.Title = Touch(card.Title);
            card.Line = Touch(card.Line);
        }
        foreach (var slide in book.Slides)
        {
            slide.Title = Touch(slide.Title);
            slide.Caption = Touch(slide.Caption);
        }
        return changed;
    }

    public static void Save(SiteBook book)
    {
        File.WriteAllText(Path.Combine(Folder, "desk.json"), JsonSerializer.Serialize(book, Json));
        stamp = DateTime.MinValue;
    }

    static SiteBook Starter() => new()
    {
        Pages =
        [
            new() { Slug = "home", Title = "City Ride", Home = true, OnMenu = true, Body = "<p>Rides and deliveries across Quetta. Book from the app, or call the office.</p>" },
            new() { Slug = "terms", Title = "Terms and conditions", OnMenu = true, Body = "<p>Write the rider and customer terms here. They appear on the public site and on the rider agreement.</p>" },
            new() { Slug = "mission", Title = "Our mission", OnMenu = true, Body = "<p>Safe, simple rides for Quetta and, later, the rest of Balochistan.</p>" },
            new() { Slug = "services", Title = "Our service", OnMenu = true, Body = "<p>Bike, rickshaw, Car-Eco, Car-AC, cargo and delivery.</p>" },
            new() { Slug = "safety", Title = "Safety", OnMenu = true, Body = "<p>Share your trip, check the rider, and call the office if something is wrong.</p>" },
            new() { Slug = "privacy", Title = "Privacy", OnMenu = true, Body = "<p>We keep phone numbers and trip details to run the service. We do not sell them.</p>" }
        ]
    };

    public static Dictionary<string, RiderFile> Riders()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "riders.json");
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<Dictionary<string, RiderFile>>(File.ReadAllText(path), Json) ?? [];
    }

    public static void SaveRiders(Dictionary<string, RiderFile> rows) =>
        File.WriteAllText(Path.Combine(Folder, "riders.json"), JsonSerializer.Serialize(rows, Json));

    public static Dictionary<string, string> Marks()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "marks.json");
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path), Json) ?? [];
    }

    public static void SaveMarks(Dictionary<string, string> rows) =>
        File.WriteAllText(Path.Combine(Folder, "marks.json"), JsonSerializer.Serialize(rows, Json));

    public static void SaveRequired(HashSet<string> rows) =>
        File.WriteAllText(Path.Combine(Folder, "required.json"), JsonSerializer.Serialize(rows, Json));

    public static HashSet<string> RequiredFields()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "required.json");
        if (!File.Exists(path)) return ["cnic", "licence"];
        return JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(path), Json) ?? ["cnic", "licence"];
    }

    public static IResult Public(string? slug)
    {
        var book = Load();
        var page = string.IsNullOrEmpty(slug) ? book.Pages.FirstOrDefault(p => p.Home) ?? book.Pages.FirstOrDefault() : book.Pages.FirstOrDefault(p => p.Slug == slug);
        if (page == null) return Results.NotFound("That page is not published.");
        var menu = Menu(book);
        var footerLinks = string.Concat(book.Pages.Where(p => p.OnMenu && p.Place == "footer").Select(p =>
            $"<a href='{(p.Home ? "/" : "/p/" + Uri.EscapeDataString(p.Slug))}'>{System.Net.WebUtility.HtmlEncode(p.Title)}</a>"));
        var phone = string.Join(" | ", new[] { book.Phone, book.Toll }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var call = string.IsNullOrWhiteSpace(book.Phone) ? "" : $"<a class=call href='tel:{System.Net.WebUtility.HtmlEncode(book.Phone)}'>Call office: {System.Net.WebUtility.HtmlEncode(book.Phone)}</a>";
        var pdf = page.Home ? "" : $"<a class=pdf href='/p/{Uri.EscapeDataString(page.Slug)}/pdf'>Download official PDF</a>";
        string intro, pills, homeBand;
        if (page.Home)
        {
            intro = H(Plain(page.Body));
            if (intro.Length == 0) intro = H(book.Header);
            pills = "";
            homeBand = HomeCards(book);
        }
        else
        {
            var view = Present(page.Title, page.Body, page.Slug);
            intro = view.Subtitle;
            pills = view.Pills.Length == 0 ? "" : "<div class=pills>" + view.Pills + "</div>";
            homeBand = view.Html;
        }
        string stage = page.Home
            ? $"<section class=hero><h1>{H("City Ride (C-Ride) — Rides & deliveries across Quetta")}</h1><p>{intro}</p>{pills}<div class=actions><a class=get href='/downloads/QuettaRide-Customer.apk'>Download app</a>{call}{pdf}</div></section>{homeBand}"
            : homeBand;
        var html = $$"""
            <!doctype html><html lang=en><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'>
            <title>{{System.Net.WebUtility.HtmlEncode(page.Title)}} · City Ride</title>
            <style>
            body{margin:0;font:15px/1.45 system-ui,sans-serif;color:#17324a;background:#d7e4ef url('/city-day.jpg') center 42%/cover no-repeat fixed}
            .bar{display:flex;gap:.6rem;align-items:center;width:min(1100px,94vw);margin:.7rem auto;background:rgba(255,255,255,.92);border-radius:1rem;padding:.45rem .7rem;box-shadow:0 8px 24px #12345c22}
            .logo{display:flex;align-items:center;gap:.45rem;width:auto;height:auto;text-decoration:none;color:#0f172a;font-weight:800;flex:none}
            .logo:before{content:'';width:36px;height:36px;background:url('/ops-mark.svg') center/contain no-repeat;flex:none}
            .logo b{font-size:1rem;line-height:1.05}
            .logo small{display:block;color:#0b6643;font-size:.68rem;font-weight:750}
            nav{display:flex;flex-wrap:wrap;gap:.35rem;align-items:center}
            nav a,nav summary{color:#1d3c4f;text-decoration:none;font-weight:650;background:#fff;border:1px solid #e6eef3;border-radius:999px;padding:.32rem .75rem}
            .drop{position:relative}.drop summary{cursor:pointer;list-style:none}.drop summary::-webkit-details-marker{display:none}
            .drop a{display:block;margin-top:.25rem}
            .lang{margin-left:auto;background:none;border:0;font-weight:700;color:#1d3c4f;cursor:pointer}
            .hero{width:min(960px,94vw);margin:1.1rem auto 0;background:#fff;border:1px solid #e2e8f0;border-radius:16px;box-shadow:0 10px 28px #0f172a14;padding:0 28px 26px;text-align:center;overflow:hidden}
            .hero:before{content:'';display:block;height:6px;margin:0 -28px 22px;background:linear-gradient(90deg,#0b6643 65%,#d4af37 35%)}
            h1{margin:0 0 8px;font-size:1.85rem;font-weight:800;color:#0f172a}
            .hero p{color:#475569;font-size:.98rem;max-width:720px;margin:0 auto 14px;line-height:1.5}
            .pills{display:flex;flex-wrap:wrap;gap:8px;justify-content:center;margin:0 0 16px}
            .pills span{background:#f1f8f5;color:#0b6643;border:1px solid #cce3d8;border-radius:999px;padding:5px 12px;font-size:.82rem}
            .pills b{font-weight:750}
            .actions{display:flex;gap:.6rem;justify-content:center;flex-wrap:wrap}
            .actions a{color:#fff;text-decoration:none;border-radius:999px;padding:.55rem 1rem;font-weight:750}
            .get{background:#1f8a4d}.call{background:#2457c5}.pdf{background:#0b6643}
            .services{width:min(640px,94vw);margin:1rem auto;display:grid;grid-template-columns:1fr;gap:.8rem}
            .pick{position:relative;display:flex;flex-direction:column;align-items:center;text-align:center;text-decoration:none;color:#14324a;border-radius:1.25rem;padding:1.15rem 1rem 1.25rem;min-height:168px;box-shadow:0 10px 24px #12345c18;border:1px solid #ffffffcc}
            .pick img{width:min(220px,70%);height:96px;object-fit:contain;display:block}
            .pick b{display:block;margin-top:.35rem;font-size:1.35rem}
            .pick small{color:#3f6b4e;font-weight:750}
            .pick.bike{background:#f3faf4}.pick.rick{background:#fbf8e8}.pick.car{background:#fde8ea;color:#7f1d1d}.pick.car small{color:#9f1239}.pick.van{background:#f3fbf8}
            .chev{position:absolute;right:.75rem;top:46%;color:#9aa8b5;font-style:normal;font-size:1.5rem;font-weight:500}
            .tick{position:absolute;right:.7rem;top:42%;width:1.45rem;height:1.45rem;border-radius:50%;background:#ef4444;color:#fff;display:grid;place-items:center;font-style:normal;font-size:.85rem}
            .menu-btn{display:none;border:0;background:#fff;border-radius:999px;padding:.4rem .75rem;font-weight:800;color:#1d3c4f}
            .steps{width:min(980px,94vw);margin:0 auto 1rem;display:flex;gap:.5rem;justify-content:center;flex-wrap:wrap}
            .steps span{background:rgba(255,255,255,.9);border-radius:999px;padding:.45rem .8rem;font-weight:700}
            .steps i{display:inline-grid;place-items:center;width:1.4rem;height:1.4rem;border-radius:50%;background:#1f8a4d;color:#fff;font-style:normal;margin-right:.3rem}
            article.page{width:min(920px,94vw);margin:0;background:rgba(255,255,255,.96);border-radius:1rem;padding:1.2rem 1.35rem;overflow-wrap:anywhere}
            article.doc img{max-width:100%;height:auto}
            article.doc h1,article.doc h2,article.doc h3{color:#0b6643;line-height:1.3;margin:1rem 0 .45rem}
            article.doc h1{font-size:1.35rem} article.doc h2{font-size:1.12rem} article.doc h3{font-size:1.02rem}
            article.doc p{margin:.45rem 0} article.doc ul,article.doc ol{margin:.35rem 0 .7rem 1.2rem} article.doc li{margin:.2rem 0}
            article.doc table{width:100%;border-collapse:collapse;margin:.7rem 0;background:#fff}
            article.doc td,article.doc th{border:1px solid #b7cfc4;padding:.45rem .55rem;vertical-align:top}
            article.doc th{background:#0b6643;color:#fff;text-align:left}
            article.doc blockquote{margin:.6rem 0;padding:.55rem .75rem;background:#fff4f4;border-left:4px solid #b91c1c}
            article.doc [dir=rtl]{text-align:right}
            .read{width:min(960px,94vw);margin:18px auto 32px;background:#fff;border:1px solid #e2e8f0;border-radius:16px;box-shadow:0 10px 28px #0f172a14;padding:28px 34px 32px;color:#1e293b;line-height:1.7}
            .doc-shell{width:min(1100px,96vw);margin:18px auto 32px;background:#fff;border:1px solid #e2e8f0;border-radius:18px;box-shadow:0 16px 40px #0f172a18;display:grid;grid-template-columns:250px minmax(0,1fr);overflow:hidden}
            .doc-toc{background:#f8fafc;border-right:1px solid #e2e8f0;padding:18px 14px 24px}
            .doc-toc strong{display:block;color:#94a3b8;font-size:11px;letter-spacing:.08em;margin:0 0 10px}
            .doc-toc nav{position:sticky;top:12px;display:flex;flex-direction:column;gap:2px}
            .doc-toc a{display:block;color:#334155;text-decoration:none;border-radius:8px;padding:8px 10px;font-size:13px;line-height:1.35;border-left:3px solid transparent}
            .doc-toc a.is-on{background:#f0fdf4;color:#0f6b50;font-weight:750;border-left-color:#0f6b50}
            .doc-toc a.annex{margin-top:8px;border-top:1px solid #e2e8f0;padding-top:10px;color:#0f6b50;font-weight:700}
            .doc-main{padding:26px 32px 36px;color:#334155;font-size:15px;line-height:1.7}
            .doc-head{display:flex;justify-content:space-between;gap:16px;align-items:flex-start;padding-bottom:16px;border-bottom:1px solid #e2e8f0}
            .doc-badge{display:inline-flex;align-items:center;gap:6px;background:#fef3c7;color:#92400e;border-radius:999px;padding:3px 10px;font-size:12px;font-weight:750;margin-bottom:8px}
            .doc-main h1{margin:0;text-align:left;font-size:1.45rem;color:#0f172a;line-height:1.25}
            .doc-tools{display:flex;gap:8px;flex:none}
            .doc-tools a,.doc-tools button{border:1px solid #0f6b50;background:#fff;color:#0f6b50;border-radius:10px;padding:8px 12px;font-weight:750;text-decoration:none;cursor:pointer;font:inherit}
            .doc-tools button{border-color:#cbd5e1;color:#334155}
            .doc-callout{margin:16px 0 8px;background:#f0fdf4;border-left:4px solid #0f6b50;border-radius:0 12px 12px 0;padding:12px 14px}
            .doc-callout p{margin:0 0 8px;color:#334155}
            .doc-callout p:last-child{margin:0}
            .doc-callout strong{color:#064e3b}
            .doc-sec{padding-top:8px}
            .doc-sec h2{color:#0f6b50;font-size:1.12rem;margin:18px 0 8px}
            .doc-block{padding:12px 0;border-bottom:1px solid #e2e8f0}
            .doc-block h3{margin:0 0 4px;color:#0f172a;font-size:.95rem}
            .doc-block p{margin:0;color:#334155}
            .doc-table{width:100%;border-collapse:collapse;margin:8px 0 16px;font-size:13px}
            .doc-table th{background:#0f6b50;color:#fff;text-align:left;padding:8px;border:1px solid #d7ebe3}
            .doc-table td{padding:8px;border:1px solid #e2e8f0;vertical-align:top;color:#0f172a}
            .doc-table tr:nth-child(even) td{background:#f8fafc}
            .kicker{margin:0 0 14px;padding-bottom:12px;border-bottom:1px solid #e2e8f0;color:#334155;font-size:.8rem;letter-spacing:.04em;font-weight:750}
            .jumps{display:flex;flex-wrap:wrap;gap:8px;margin:0 0 16px}
            .jumps a{text-decoration:none;color:#0b6643;background:#f4fbf7;border:1px solid #d5ebe1;border-radius:999px;padding:4px 10px;font-size:.8rem;font-weight:700}
            .clause{padding:0 0 16px;margin:0 0 16px;border-bottom:1px solid #e2e8f0}
            .clause:last-child{border-bottom:0;margin:0;padding:0}
            .clause h2{color:#0b6643;font-size:1.12rem;font-weight:750;margin:0 0 8px}
            .clause p{margin:0 0 10px;font-size:.96rem}
            .clause strong,.read strong{color:#0b6643}
            footer{background:#14724a;color:#fff;padding:.8rem 5vw;display:flex;justify-content:space-between;gap:1rem;flex-wrap:wrap;align-items:center}
            footer a{color:#fff}
            .apps{display:flex;gap:.7rem}
            @media(max-width:800px){
            .menu-btn{display:inline-flex}
            .bar nav{display:none;flex-basis:100%}
            .bar nav.open{display:flex}
            .bar{flex-wrap:wrap}
            .services{grid-template-columns:1fr}
            .read{padding:18px 16px 22px}
            .doc-shell{grid-template-columns:1fr}
            .doc-toc{border-right:0;border-bottom:1px solid #e2e8f0}
            .doc-toc nav{position:static}
            .doc-main{padding:18px 16px 24px}
            .doc-head{flex-direction:column}
            .pick{min-height:132px}
            h1{font-size:1.25rem}
            }
            @media print{
            html,body{height:auto!important;overflow:visible!important;background:#fff!important;background-image:none!important}
            .bar,footer,.doc-tools,.menu-btn{display:none!important}
            .doc-shell{display:block!important;width:auto!important;margin:0!important;box-shadow:none!important;border:0!important;overflow:visible!important}
            .doc-toc{display:none!important}
            .doc-main{padding:0!important}
            .doc-table th,.doc-callout,.doc-badge{-webkit-print-color-adjust:exact;print-color-adjust:exact}
            }
            </style>
            <header class=bar><a class=logo href='/' aria-label='City Ride'><b>City Ride</b><small>C-Ride</small></a><nav id=sitenav>{{menu}}</nav>
            <button class=menu-btn type=button aria-label='Open menu' onclick="document.getElementById('sitenav').classList.toggle('open')">Menu</button>
            <button class=lang type=button onclick="document.documentElement.lang=document.documentElement.lang=='ur'?'en':'ur';document.documentElement.dir=document.documentElement.lang=='ur'?'rtl':'ltr'">اردو</button></header>
            {{stage}}
            <footer><span>{{System.Net.WebUtility.HtmlEncode(book.Office)}}{{(phone.Length==0?"":" · "+System.Net.WebUtility.HtmlEncode(phone))}}</span>
            <span class=apps><a href='/downloads/QuettaRide-Customer.apk'>Customer app</a><a href='/downloads/QuettaRide-Rider.apk'>Rider app</a>{{footerLinks}}</span></footer>
            """;
        return Results.Content(html, "text/html");
    }

    static string Plain(string? html)
    {
        var text = System.Text.RegularExpressions.Regex.Replace(html ?? "", "<[^>]+>", " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
        if (text.Length <= 180) return text;
        int cut = text.LastIndexOf(' ', 180);
        return text[..(cut < 40 ? 180 : cut)];
    }

    static string Menu(SiteBook book)
    {
        var html = new StringBuilder();
        foreach (var page in book.Pages.Where(p => p.OnMenu && p.Place != "footer" && string.IsNullOrEmpty(p.Parent)))
        {
            var kids = book.Pages.Where(p => p.OnMenu && p.Parent == page.Slug).ToList();
            var href = page.Home ? "/" : "/p/" + Uri.EscapeDataString(page.Slug);
            if (kids.Count == 0) html.Append($"<a href='{href}'>{System.Net.WebUtility.HtmlEncode(page.Title)}</a>");
            else
            {
                html.Append($"<details class=drop><summary>{System.Net.WebUtility.HtmlEncode(page.Title)}</summary><a href='{href}'>{System.Net.WebUtility.HtmlEncode(page.Title)}</a>");
                foreach (var kid in kids)
                    html.Append($"<a href='/p/{Uri.EscapeDataString(kid.Slug)}'>{System.Net.WebUtility.HtmlEncode(kid.Title)}</a>");
                html.Append("</details>");
            }
        }
        return html.ToString();
    }

    public static IResult PublicPdf(string slug)
    {
        var book = Load();
        var page = book.Pages.FirstOrDefault(p => p.Slug == slug);
        if (page == null) return Results.NotFound();
        var phone = string.Join(" | ", new[] { book.Phone, book.Toll }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var pdf = LetterPdf.Document(page.Title, book.Office, TextBlocks(page.Body), phone, "https://cityride.com");
        return Results.File(pdf, "application/pdf", "city-ride-" + page.Slug + ".pdf");
    }

    static string HomeCards(SiteBook book)
    {
        var cards = book.Cards is { Count: > 0 } ? book.Cards : DefaultCards();
        var html = new StringBuilder("<section class=services>");
        foreach (var card in cards)
        {
            if (string.IsNullOrWhiteSpace(card.Title)) continue;
            var tone = card.Tone is "rick" or "car" or "van" ? card.Tone : "bike";
            var mark = tone == "car" ? "<i class=tick>✓</i>" : "<i class=chev>›</i>";
            var image = string.IsNullOrWhiteSpace(card.Image) ? "/vehicle-bike.png" : card.Image;
            if (!image.StartsWith('/') && !image.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) image = "/vehicle-bike.png";
            html.Append($"<a class='pick {tone}' href='{System.Net.WebUtility.HtmlEncode(CardHref(card.Link))}'><img src='{System.Net.WebUtility.HtmlEncode(image)}' alt=''><b>{System.Net.WebUtility.HtmlEncode(card.Title)}</b><small>{System.Net.WebUtility.HtmlEncode(card.Line)}</small>{mark}</a>");
        }
        html.Append("</section><section class=steps><span><i>1</i> Choose ride or parcel</span><span><i>2</i> Track live in Quetta</span><span><i>3</i> Safe arrival and easy pay</span></section>");
        return html.ToString();
    }

    internal static List<HomeCard> DefaultCards() =>
    [
        new() { Title = "Bike", Line = "[fast rides & parcels]", Image = "/vehicle-bike.png", Tone = "bike", Link = "services" },
        new() { Title = "Rickshaw", Line = "[city travel & delivery]", Image = "/vehicle-rick.png", Tone = "rick", Link = "services" },
        new() { Title = "Car", Line = "[comfortable rides]", Image = "/vehicle-eco.png", Tone = "car", Link = "services" },
        new() { Title = "Cargo Van", Line = "[heavy goods]", Image = "/vehicle-van.png", Tone = "van", Link = "services" }
    ];

    static string CardHref(string? link)
    {
        link = (link ?? "").Trim();
        if (link.Equals("app", StringComparison.OrdinalIgnoreCase)) return "/downloads/QuettaRide-Customer.apk";
        if (link.Equals("rider", StringComparison.OrdinalIgnoreCase)) return "/downloads/QuettaRide-Rider.apk";
        if (link.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || link.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || link.StartsWith('/')) return link;
        if (link.Length == 0) return "/p/services";
        return "/p/" + Uri.EscapeDataString(link);
    }

    static string ShowBody(string? html)
    {
        html ??= "";
        if (!html.Contains('<'))
            return string.Concat(html.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => "<p>" + System.Net.WebUtility.HtmlEncode(line.Trim()) + "</p>"));
        return html;
    }

    public static List<string> TextBlocks(string? html)
    {
        var text = System.Text.RegularExpressions.Regex.Replace(html ?? "", @"</(p|div|h1|h2|h3|li|tr|blockquote)>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"<br\s*/?>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");
        text = System.Net.WebUtility.HtmlDecode(text).Replace('\r', '\n');
        return text.Split('\n').Select(line => System.Text.RegularExpressions.Regex.Replace(line, @"[ \t]+", " ").Trim()).Where(line => line.Length > 0).ToList();
    }

    static string H(string? value) => System.Net.WebUtility.HtmlEncode(value ?? "");

    sealed record PageView(string Subtitle, string Pills, string Html);

    static PageView Present(string title, string? body, string slug)
    {
        var raw = body ?? "";
        bool rich = raw.Contains("<h1", StringComparison.OrdinalIgnoreCase) || raw.Contains("<h2", StringComparison.OrdinalIgnoreCase) || raw.Contains("<h3", StringComparison.OrdinalIgnoreCase) || raw.Contains("<table", StringComparison.OrdinalIgnoreCase);
        if (rich)
            return new PageView("", "", DocumentShell(DisplayTitle(title), slug, "Updated Dec 2026 · Quetta City Operations", "", "<article class='doc-sec'>" + ShowBody(raw) + "</article>", []));
        var blocks = new List<string>();
        foreach (var block in TextBlocks(raw)) blocks.AddRange(LetterPdf.ClauseLines(block));
        blocks = LetterPdf.Polish(blocks);
        string badge = "Updated Dec 2026 · Quetta City Operations";
        var effective = blocks.Select(line => Grab(line, "Effective Date")).FirstOrDefault(v => v.Length > 0) ?? "";
        if (effective.Length > 0) badge = "Updated " + ShortWhen(effective) + " · Quetta City Operations";
        var scope = blocks.Where(LetterPdf.ScopeLine).ToList();
        blocks = blocks.Where(line => !LetterPdf.ScopeLine(line) && !LetterPdf.BannerLine(line) && !LetterPdf.MetaLine(line)).ToList();
        var callout = new StringBuilder();
        if (scope.Count > 0)
        {
            callout.Append("<div class=doc-callout>");
            foreach (var line in scope) callout.Append(LabelPara(line));
            callout.Append("</div>");
        }
        var toc = new List<(string Id, string Text, bool Annex)>();
        var main = new StringBuilder();
        var paras = new List<string>();
        string? head = null;
        string headId = "";
        void Flush()
        {
            if (head == null && paras.Count == 0) return;
            main.Append("<section class=doc-sec>");
            if (head != null) main.Append("<h2 id='").Append(headId).Append("'>").Append(H(LetterPdf.NiceTitle(head))).Append("</h2>");
            var rows = new List<string>();
            bool table = false;
            foreach (var para in paras)
            {
                if (para == "[table]") { table = true; rows.Clear(); continue; }
                if (para == "[end]")
                {
                    main.Append("<table class=doc-table>");
                    for (int r = 0; r < rows.Count; r++)
                    {
                        var cells = rows[r].Split(" | ");
                        main.Append(r == 0 ? "<thead><tr>" : "<tr>");
                        foreach (var cell in cells) main.Append(r == 0 ? "<th>" : "<td>").Append(H(cell)).Append(r == 0 ? "</th>" : "</td>");
                        main.Append(r == 0 ? "</tr></thead><tbody>" : "</tr>");
                    }
                    main.Append("</tbody></table>");
                    table = false;
                    continue;
                }
                if (table) { rows.Add(para); continue; }
                main.Append("<div class=doc-block>").Append(LabelPara(para)).Append("</div>");
            }
            main.Append("</section>");
        }
        foreach (var line in blocks)
        {
            if (line is "[table]" or "[end]" || line.Contains(" | ")) { paras.Add(line); continue; }
            if (LetterPdf.BigHeading(line))
            {
                Flush();
                paras.Clear();
                head = line;
                headId = "s" + toc.Count;
                bool annex = line.StartsWith("Annex", StringComparison.OrdinalIgnoreCase) || line.StartsWith("Coordinator", StringComparison.OrdinalIgnoreCase) || line.StartsWith("A.", StringComparison.Ordinal);
                toc.Add((headId, LetterPdf.NiceTitle(line), annex));
                continue;
            }
            paras.Add(line);
        }
        Flush();
        if (main.Length == 0) main.Append("<p>This page has not been written yet.</p>");
        return new PageView("", "", DocumentShell(DisplayTitle(title), slug, badge, callout.ToString(), main.ToString(), toc));
    }

    static string DisplayTitle(string title) =>
        title.Contains("term", StringComparison.OrdinalIgnoreCase) ? "City Ride (C-Ride) — Service Terms & Operational Policy" : title;

    static string ShortWhen(string value)
    {
        var match = Regex.Match(value, @"(January|February|March|April|May|June|July|August|September|October|November|December)\s+\d{4}", RegexOptions.IgnoreCase);
        return match.Success ? match.Value : (value.Length > 28 ? value[..28].Trim() : value);
    }

    static string DocumentShell(string title, string slug, string badge, string callout, string main, List<(string Id, string Text, bool Annex)> toc)
    {
        var nav = new StringBuilder();
        if (toc.Count > 0)
        {
            nav.Append("<aside class=doc-toc><strong>DOCUMENT SECTIONS</strong><nav>");
            for (int i = 0; i < toc.Count; i++)
            {
                var item = toc[i];
                nav.Append("<a class='").Append(i == 0 ? "is-on" : item.Annex ? "annex" : "").Append("' href='#").Append(item.Id).Append("'>").Append(H(item.Text)).Append("</a>");
            }
            nav.Append("</nav></aside>");
        }
        var pdf = string.IsNullOrEmpty(slug) ? "" : $"<a href='/p/{Uri.EscapeDataString(slug)}/pdf'>Download PDF</a>";
        return "<section class=doc-shell>" + nav + "<div class=doc-main><header class=doc-head><div><span class=doc-badge>⏱ " + H(badge) + "</span><h1>" + H(title) + "</h1></div><div class=doc-tools>" + pdf + "<button type=button onclick='window.print()'>Print</button></div></header>" + callout + main + "</div></section><script>document.querySelectorAll('.doc-toc a').forEach(function(a){a.addEventListener('click',function(){document.querySelectorAll('.doc-toc a').forEach(function(x){x.classList.remove('is-on')});a.classList.add('is-on')})})</script>";
    }

    static string LabelPara(string line)
    {
        var numbered = Regex.Match(line, @"^(\d+\.\d+)\s+(.+)$");
        var prefix = "";
        if (numbered.Success) { prefix = numbered.Groups[1].Value + " "; line = numbered.Groups[2].Value; }
        int colon = line.IndexOf(':');
        if (colon is > 1 and < 96)
        {
            var label = (prefix + line[..colon]).Trim();
            var rest = line[(colon + 1)..].Trim();
            if (rest.Length > 0) return "<h3>" + H(label) + "</h3><p>" + H(rest) + "</p>";
        }
        if (prefix.Length > 0) return "<h3>" + H((prefix + line).Trim()) + "</h3>";
        return "<p>" + H(line) + "</p>";
    }

    static string SoftLead(string title)
    {
        var t = title.ToLowerInvariant();
        if (t.Contains("term")) return "Legal and operational terms for rides, deliveries and safety in Quetta.";
        if (t.Contains("mission")) return "Safe, simple rides and deliveries for Quetta.";
        if (t.Contains("service")) return "Bike, rickshaw, car, cargo and delivery across Quetta.";
        if (t.Contains("safety")) return "Share your trip, check the rider, and call the office if something is wrong.";
        if (t.Contains("privacy")) return "We keep phone numbers and trip details to run the service. We do not sell them.";
        return "City Ride — rides and deliveries across Quetta.";
    }

    static string Grab(string text, string label)
    {
        var match = Regex.Match(text, Regex.Escape(label) + @"\s*:?\s*([^\n|]+)", RegexOptions.IgnoreCase);
        if (!match.Success) return "";
        return match.Groups[1].Value.Trim().Trim(' ', '|', '-', '—');
    }

    static string ShortServices(string value)
    {
        var v = value.ToLowerInvariant();
        var bits = new List<string>();
        if (v.Contains("ride")) bits.Add("Rides");
        if (v.Contains("food")) bits.Add("Food");
        if (v.Contains("grocer")) bits.Add("Grocery");
        if (v.Contains("parcel") || v.Contains("courier")) bits.Add("Parcel");
        if (bits.Count >= 2)
        {
            if (bits.Count == 2) return bits[0] + " & " + bits[1];
            return string.Join(", ", bits.Take(bits.Count - 1)) + " & " + bits[^1];
        }
        return value.Length > 48 ? value[..48].Trim() : value;
    }

    static string Dressed(List<string> blocks)
    {
        string? kicker = null;
        var body = new List<string>();
        bool intro = true;
        foreach (var line in blocks)
        {
            if (intro && LetterPdf.BannerLine(line)) { kicker ??= line; continue; }
            if (intro && LetterPdf.MetaLine(line)) continue;
            intro = false;
            body.Add(line);
        }
        var html = new StringBuilder();
        if (kicker != null) html.Append("<p class=kicker>").Append(H(kicker)).Append("</p>");
        var heads = new List<(string Id, string Text)>();
        var sections = new List<(string? Head, string Id, List<string> Paras)>();
        foreach (var line in body)
        {
            if (LetterPdf.HeadingLine(line))
            {
                var nice = LetterPdf.NiceTitle(line);
                var id = "s" + heads.Count;
                heads.Add((id, nice));
                sections.Add((nice, id, []));
            }
            else
            {
                if (sections.Count == 0) sections.Add((null, "", []));
                sections[^1].Paras.Add(Para(line));
            }
        }
        if (heads.Count >= 2)
        {
            html.Append("<nav class=jumps>");
            foreach (var (id, text) in heads)
            {
                var label = text;
                if (label.Length > 42)
                {
                    int cut = label.LastIndexOf(' ', 42);
                    label = label[..(cut < 12 ? 42 : cut)];
                }
                html.Append("<a href='#").Append(id).Append("'>").Append(H(label)).Append("</a>");
            }
            html.Append("</nav>");
        }
        foreach (var (head, id, paras) in sections)
        {
            html.Append("<section class=clause>");
            if (head != null) html.Append("<h2 id='").Append(id).Append("'>").Append(H(head)).Append("</h2>");
            foreach (var para in paras) html.Append(para);
            html.Append("</section>");
        }
        if (sections.Count == 0 && kicker == null) html.Append("<p>This page has not been written yet.</p>");
        return html.ToString();
    }

    static string Para(string line)
    {
        int colon = line.IndexOf(':');
        if (colon is > 2 and < 72)
        {
            var label = line[..(colon + 1)];
            var rest = line[(colon + 1)..].TrimStart();
            if (rest.Length > 0) return "<p><strong>" + H(label) + "</strong> " + H(rest) + "</p>";
        }
        return "<p>" + H(line) + "</p>";
    }
}

public sealed class RiderFile
{
    public string Cnic { get; set; } = "";
    public string FatherName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone2 { get; set; } = "";
    public string Phone2Kind { get; set; } = "Same";
    public string Service { get; set; } = "";
    public string Licence { get; set; } = "";
    public string LicenceFrom { get; set; } = "";
    public string LicenceTo { get; set; } = "";
    public string LicenceBy { get; set; } = "";
    public string Home { get; set; } = "";
    public bool AlsoDelivery { get; set; }
    public bool Agreed { get; set; }
    public string SignedName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Rank { get; set; } = "";
}

public static partial class AdminEndpoints
{
    static void MapSite(RouteGroupBuilder admin)
    {
        admin.MapGet("/site", SiteEditor);
        admin.MapPost("/site", (Delegate)SaveSite);
        admin.MapPost("/site/order", (Delegate)SavePageOrder);
        admin.MapPost("/site/image", (Delegate)SaveSiteImage);
        admin.MapGet("/rider-files", RiderFiles);
        admin.MapPost("/rider-files", SaveRiderFile);
        admin.MapPost("/rider-files/required", (Delegate)SaveRequiredFields);
        admin.MapPost("/rider-files/documents", SaveDocumentRules);
        admin.MapGet("/notices", NoticePage);
        admin.MapPost("/notices", SaveNotice);
        admin.MapGet("/rider-files/{id}/agreement", RiderAgreement);
        admin.MapPost("/riders/{id:guid}/remove", RemoveRider);
        admin.MapPost("/standing", SetStanding);
    }

    static string Optional(string name, string label, string value, string type = "text")
    {
        var miss = label.Contains("MISSING", StringComparison.Ordinal);
        var clean = miss ? label.Replace(" — MISSING", "") : label;
        var note = miss ? " <b class=miss>MISSING</b>" : "";
        return $"<label{(miss ? " class=missing" : "")}>{E(clean)}{note}<input type='{type}' name='{name}' value='{E(value)}'></label>";
    }

    static IResult SiteEditor(HttpContext ctx, IAntiforgery af, string? slug)
    {
        if (!StaffAccess.Has(ctx.User, "settings")) return Results.Forbid();
        var book = SiteDesk.Load();
        var creating = string.Equals(slug, "__new", StringComparison.Ordinal);
        var page = creating
            ? new SitePage { Title = "New page", OnMenu = true }
            : book.Pages.FirstOrDefault(p => p.Slug == slug) ?? book.Pages.FirstOrDefault() ?? new SitePage { Slug = "home", Title = "Home", Home = true };
        var pageList = $"<div class=wp-head><span>Pages <b>{book.Pages.Count}</b></span><a class=add-page href='/admin/site?slug=__new'>+ Add New Page</a></div>" +
            string.Concat(book.Pages.Select(p => $"<a class=page-link draggable=true data-slug='{E(p.Slug)}' href='/admin/site?slug={Uri.EscapeDataString(p.Slug)}'{(p.Slug==page.Slug?" aria-current=page":"")}><span class=grip aria-hidden=true>⋮⋮</span><span class=page-name>{E(p.Title)}{(p.Home?"<em class=home-badge>Home page</em>":"")}</span>{(p.Slug==page.Slug?"<span class=thumb aria-hidden=true></span>":"")}</a>"));
        var parents = string.Concat(book.Pages.Where(p => p.Slug != page.Slug).Select(p => $"<option value='{E(p.Slug)}'{(page.Parent==p.Slug?" selected":"")}>{E(p.Title)}</option>"));
        var place = page.Place == "footer" ? "footer" : page.Parent.Length > 0 ? "sub" : "top";
        var preview = page.Home || page.Slug.Length == 0 ? "/" : "/p/" + Uri.EscapeDataString(page.Slug);
        var fields = "<h2 class=wp-title>Edit Page: " + E(page.Title.Length==0?"New page":page.Title) + "</h2>" +
            "<div class=editor-top>" +
            Optional("title", "Page title", page.Title) +
            "<label>Page address / slug<span class=slug><b>ride.sarpadi.com/</b><input name=slug maxlength=40 value='" + E(page.Slug) + "'><button type=button class=copy-slug aria-label='Copy address' title='Copy address'></button></span></label></div>" +
            "<div class=editor-meta>" +
            $"<label>Menu parent / placement<select name=place><option value=top{(place=="top"?" selected":"")}>Top header menu</option><option value=footer{(place=="footer"?" selected":"")}>Footer links</option><option value=sub{(place=="sub"?" selected":"")}>Sub-menu under...</option></select></label>" +
            $"<label>Under / parent page<select name=parent><option value=''>Choose a parent page</option>{parents}</select></label>" +
            "<label class=ios>Show in public menu<span class=ios-row><input type=checkbox name=menu" + (page.OnMenu ? " checked" : "") + "><b></b></span></label>" +
            "<label class=ios>Set as home page<span class=ios-row><input type=checkbox name=home" + (page.Home ? " checked" : "") + "><b></b></span></label></div>" +
            "<label class=composer>Page content<textarea class=rich name=body>" + E(page.Body) + "</textarea></label>" +
            $"<div class=wp-actions><a class='action tone-ghost' href='{preview}' target=_blank rel=noopener>Preview page</a></div>";
        var editor = """
            <script src="https://cdn.jsdelivr.net/npm/tinymce@7.6.1/tinymce.min.js" referrerpolicy="origin"></script>
            <script>
            addEventListener('DOMContentLoaded',()=>{
              if(!window.tinymce) return;
              const token=document.querySelector('form.composer-form [name=__RequestVerificationToken]');
              tinymce.init({
                selector:'textarea.rich',
                license_key:'gpl',
                menubar:'file edit view insert format tools table',
                plugins:'advlist autolink lists link image media table code fullscreen preview searchreplace visualblocks wordcount directionality',
                toolbar: [
                  'undo redo | blocks fontsize | bold italic underline strikethrough | forecolor backcolor | removeformat',
                  'alignleft aligncenter alignright alignjustify | bullist numlist outdent indent | ltr rtl | link image media table | code preview fullscreen'
                ],
                toolbar_mode:'wrap',
                height:460,
                min_height:320,
                font_size_formats:'12px 14px 16px 18px 24px 32px',
                content_style:'body{font-family:Segoe UI,Noto Nastaliq Urdu,sans-serif;font-size:16px;line-height:1.5}',
                paste_preprocess:function(editor,args){ args.content=(args.content||'').replace(/<\/?o:p>/gi,'').replace(/\s*mso-[^:;\"']+:[^;\"']+;?/gi,'').replace(/<!--[\s\S]*?-->/g,''); },
                paste_webkit_styles:'color font-size font-weight font-style text-decoration background-color text-align border',
                valid_styles:{'*':'color,background-color,background,font-size,font-weight,font-style,text-decoration,text-align,border,border-color,border-width,border-style,padding,width,vertical-align'},
                statusbar:true,
                elementpath:false,
                promotion:false,
                branding:false,
                image_title:true,
                automatic_uploads:true,
                images_upload_handler:(blobInfo)=>new Promise((resolve,reject)=>{
                  const data=new FormData();
                  data.append('file',blobInfo.blob(),blobInfo.filename());
                  if(token) data.append('__RequestVerificationToken',token.value);
                  fetch('/admin/site/image',{method:'POST',body:data,credentials:'same-origin'})
                    .then(async r=>{const j=await r.json().catch(()=>({})); if(!r.ok||!j.location) throw new Error(j.error||'Upload failed'); resolve(j.location);})
                    .catch(e=>reject(e.message||'Upload failed'));
                })
              });
            });
            </script>
            """;
        string Slide(int n)
        {
            var slide = n <= book.Slides.Count ? book.Slides[n - 1] : new SiteSlide();
            return Optional("slide" + n + "title", "Slide " + n + " title", slide.Title) +
                Optional("slide" + n + "image", "Slide " + n + " image (https)", slide.Image) +
                Optional("slide" + n + "caption", "Slide " + n + " caption", slide.Caption);
        }
        var letter = Optional("office", "Office address", book.Office) + Optional("phone", "Office phone", book.Phone) +
            Optional("toll", "Toll number", book.Toll) + Optional("map", "Map link", book.MapUrl) +
            Optional("header", "Header line", book.Header) +
            "<label>Footer<textarea name=footer rows=4>" + E(book.Footer) + "</textarea></label>" +
            Check("enforce", "Block rides outside the marked service area. Leave this off while you are on trial.", book.EnforceAreas) +
            Slide(1) + Slide(2) + Slide(3);
        return ConsolePage(ctx, "Manage Public Website Pages", "Write the public site here. Paste from Word, then save. Headings, colours, tables and lists stay on the public page.",
            "<p class=crumb>Configuration / Public pages</p>" +
            "<div class=wp-desk><nav class=wp-pages aria-label=Pages>" + pageList + "</nav><div class='panel wp-editor'>" +
            Form("/admin/site", Token(ctx, af), fields, "Save and publish page", "composer-form") +
            """
            <script>
            (function(){
              var list=document.querySelector('.wp-pages');
              if(!list) return;
              var drag=null;
              list.querySelectorAll('[draggable]').forEach(function(row){
                row.addEventListener('dragstart',function(){drag=row;});
                row.addEventListener('dragover',function(e){e.preventDefault();});
                row.addEventListener('drop',function(e){
                  e.preventDefault();
                  if(!drag||drag===row) return;
                  var box=row.parentNode;
                  var items=[].slice.call(box.querySelectorAll('[draggable]'));
                  if(items.indexOf(drag)<items.indexOf(row)) box.insertBefore(drag,row.nextSibling);
                  else box.insertBefore(drag,row);
                  var order=[].map.call(box.querySelectorAll('[data-slug]'),function(a){return a.dataset.slug;}).join(',');
                  var token=document.querySelector('form.composer-form [name=__RequestVerificationToken]');
                  var data=new FormData();
                  data.append('order',order);
                  if(token) data.append('__RequestVerificationToken',token.value);
                  fetch('/admin/site/order',{method:'POST',body:data,credentials:'same-origin'});
                });
              });
              var copy=document.querySelector('.copy-slug');
              if(copy) copy.addEventListener('click',function(){
                var slug=document.querySelector('.slug input[name=slug]');
                if(slug) navigator.clipboard.writeText('https://ride.sarpadi.com/'+(slug.value==='home'?'': 'p/'+slug.value));
              });
            })();
            </script>
            """ +
            editor +
            "</div></div>" + CardEditor(ctx, af, book) + "<details class=add-box><summary>Letterhead, header and slider</summary>" +
            Form("/admin/site", Token(ctx, af), Hidden("letter", "1") + letter, "Save letterhead") + "</details>");
    }

    static string CardEditor(HttpContext ctx, IAntiforgery af, SiteBook book)
    {
        var cards = book.Cards is { Count: > 0 } ? book.Cards : SiteDesk.DefaultCards();
        var body = new StringBuilder("<p class=field-hint>These are the Bike, Rickshaw and Car cards on the home page. Opens is a page address such as services or terms. Type app only if that card should download the customer app, or rider for the rider app. Upload a new icon or keep the current picture.</p>");
        for (int i = 0; i < 4; i++)
        {
            var card = i < cards.Count ? cards[i] : new HomeCard();
            var tone = card.Tone is "rick" or "car" or "van" ? card.Tone : "bike";
            body.Append("<div class=file-grid>" +
                Optional("card" + i + "title", "Card " + (i + 1) + " title", card.Title) +
                Optional("card" + i + "line", "Card " + (i + 1) + " line", card.Line) +
                Optional("card" + i + "link", "Opens", string.IsNullOrWhiteSpace(card.Link) ? "services" : card.Link) +
                $"<label>Colour<select name=card{i}tone><option value=bike{(tone=="bike"?" selected":"")}>Green</option><option value=rick{(tone=="rick"?" selected":"")}>Cream</option><option value=car{(tone=="car"?" selected":"")}>Pink</option><option value=van{(tone=="van"?" selected":"")}>Mint</option></select></label>" +
                Optional("card" + i + "image", "Current icon address", card.Image) +
                $"<label>New icon<input type=file name=cardfile{i} accept='image/jpeg,image/png,image/webp,image/gif'></label></div>");
        }
        return "<details class=add-box open><summary>Home service cards</summary>" +
            "<form class=rider-file action='/admin/site' method=post enctype=multipart/form-data>" + Token(ctx, af) + Hidden("cards", "1") + body +
            "<button type=submit>Save home cards</button></form></details>";
    }

    static async Task<IResult> SaveHomeCards(HttpContext ctx, SiteBook book)
    {
        var form = await ctx.Request.ReadFormAsync();
        var next = new List<HomeCard>();
        for (int i = 0; i < 4; i++)
        {
            var title = form["card" + i + "title"].ToString().Trim();
            if (title.Length == 0) continue;
            if (title.Length > 40) title = title[..40];
            var line = form["card" + i + "line"].ToString().Trim();
            if (line.Length > 80) line = line[..80];
            var link = form["card" + i + "link"].ToString().Trim();
            if (link.Length > 180) link = link[..180];
            var tone = form["card" + i + "tone"].ToString();
            if (tone is not ("bike" or "rick" or "car" or "van")) tone = "bike";
            var image = form["card" + i + "image"].ToString().Trim();
            var upload = form.Files.GetFile("cardfile" + i);
            if (upload is { Length: > 0 })
            {
                if (upload.Length > 2_000_000) throw new RuleError("Use an icon under 2 MB.", 400);
                var ext = upload.ContentType switch { "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", "image/gif" => ".gif", _ => "" };
                if (ext.Length == 0) throw new RuleError("Use a JPEG, PNG, WebP or GIF icon.", 400);
                if (string.IsNullOrEmpty(SiteDesk.MediaFolder)) throw new RuleError("Image storage is not ready.", 500);
                Directory.CreateDirectory(SiteDesk.MediaFolder);
                var name = "card-" + Guid.NewGuid().ToString("N") + ext;
                await using (var stream = File.Create(Path.Combine(SiteDesk.MediaFolder, name)))
                    await upload.CopyToAsync(stream);
                image = "/site-media/" + name;
            }
            if (image.Length > 0 && !image.StartsWith('/') && !image.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                throw new RuleError("An icon address must start with / or https://.", 400);
            next.Add(new HomeCard { Title = title, Line = line, Image = image, Tone = tone, Link = link });
        }
        book.Cards = next;
        SiteDesk.Save(book);
        return Results.Redirect("/admin/site");
    }

    static async Task<IResult> SavePageOrder(HttpContext ctx)
    {
        if (!StaffAccess.Has(ctx.User, "settings")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        var order = form["order"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var book = SiteDesk.Load();
        var left = book.Pages.ToDictionary(p => p.Slug);
        var next = new List<SitePage>();
        foreach (var slug in order)
            if (left.Remove(slug, out var page)) next.Add(page);
        next.AddRange(left.Values);
        book.Pages = next;
        SiteDesk.Save(book);
        return Results.NoContent();
    }

    static async Task<IResult> SaveSiteImage(HttpContext ctx)
    {
        if (!StaffAccess.Has(ctx.User, "settings")) return Results.Json(new { error = "Not allowed." }, statusCode: 403);
        if (string.IsNullOrEmpty(SiteDesk.MediaFolder)) return Results.Json(new { error = "Image storage is not ready." }, statusCode: 500);
        var form = await ctx.Request.ReadFormAsync();
        var file = form.Files.GetFile("file");
        if (file == null || file.Length is 0 or > 2_000_000) return Results.Json(new { error = "Use an image under 2 MB." }, statusCode: 400);
        var ext = file.ContentType switch { "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", "image/gif" => ".gif", _ => "" };
        if (ext.Length == 0) return Results.Json(new { error = "Use a JPEG, PNG, WebP or GIF." }, statusCode: 400);
        Directory.CreateDirectory(SiteDesk.MediaFolder);
        var name = Guid.NewGuid().ToString("N") + ext;
        await using (var stream = File.Create(Path.Combine(SiteDesk.MediaFolder, name)))
            await file.CopyToAsync(stream);
        return Results.Json(new { location = "/site-media/" + name });
    }

    static async Task<IResult> SaveSite(HttpContext ctx)
    {
        if (!StaffAccess.Has(ctx.User, "settings")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        var book = SiteDesk.Load();
        if (form["cards"] == "1") return await SaveHomeCards(ctx, book);
        if (form["letter"] == "1")
        {
            book.Office = form["office"].ToString().Trim();
            book.Phone = form["phone"].ToString().Trim();
            book.Toll = form["toll"].ToString().Trim();
            book.MapUrl = form["map"].ToString().Trim();
            book.Header = form["header"].ToString().Trim();
            book.Footer = form["footer"].ToString();
            book.EnforceAreas = form.ContainsKey("enforce");
            book.Slides = [];
            for (int n = 1; n <= 3; n++)
            {
                var image = form["slide" + n + "image"].ToString().Trim();
                var title = form["slide" + n + "title"].ToString().Trim();
                if (image.Length == 0 && title.Length == 0) continue;
                if (image.Length > 0 && !image.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    throw new RuleError("Slide images must start with https://.", 400);
                book.Slides.Add(new SiteSlide { Title = title, Image = image, Caption = form["slide" + n + "caption"].ToString().Trim() });
            }
            SiteDesk.Save(book);
            return Results.Redirect("/admin/site");
        }
        var slug = new string(form["slug"].ToString().Trim().ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
        if (slug.Length is 0 or > 40) throw new RuleError("Use a short page address, such as terms.", 400);
        var page = book.Pages.FirstOrDefault(p => p.Slug == slug) ?? new SitePage();
        page.Slug = slug;
        page.Title = form["title"].ToString().Trim();
        if (page.Title.Length == 0) page.Title = slug;
        page.Body = CleanHtml(form["body"].ToString());
        page.Parent = form["parent"].ToString().Trim();
        if (page.Parent == page.Slug || book.Pages.All(p => p.Slug != page.Parent)) page.Parent = "";
        page.OnMenu = form.ContainsKey("menu");
        page.Home = form.ContainsKey("home");
        var place = form["place"].ToString();
        if (place == "footer") { page.Place = "footer"; page.Parent = ""; }
        else if (place == "sub" && page.Parent.Length > 0) page.Place = "sub";
        else { page.Place = "top"; page.Parent = ""; }
        if (page.Home) foreach (var other in book.Pages) other.Home = false;
        if (!book.Pages.Contains(page)) book.Pages.Add(page);
        if (!book.Pages.Any(p => p.Home) && book.Pages.Count > 0) book.Pages[0].Home = true;
        SiteDesk.Save(book);
        return Results.Redirect("/admin/site?slug=" + slug);
    }

    static async Task<IResult> RiderFiles(HttpContext ctx, RideDb db, IAntiforgery af, Guid? id, string? tab)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var riders = await db.Set<Account>().Where(a => a.Role == "Partner").OrderBy(a => a.Name).ToListAsync();
        var ids = riders.Select(a => a.Id).ToArray();
        var plates = await db.Set<Rider>().Where(r => ids.Contains(r.AccountId)).ToDictionaryAsync(r => r.AccountId);
        riders = riders.Where(a => !plates.TryGetValue(a.Id, out var closed) || closed.Review != "Closed").ToList();
        var files = SiteDesk.Riders();
        int complete = 0, missing = 0, delivery = 0;
        foreach (var rider in riders)
        {
            files.TryGetValue(rider.Id.ToString(), out var file);
            file ??= new RiderFile();
            var score = FileScore(file);
            if (score == 100) complete++;
            if (DigitsOnly(file.Cnic).Length != 13 || string.IsNullOrWhiteSpace(file.Licence)) missing++;
            if (file.AlsoDelivery) delivery++;
        }
        var view = tab is "complete" or "incomplete" or "delivery" ? tab : "all";
        var cards = $"<div class='file-stats soft'><div><span class='tile blue'>{Icon("riders")}</span><div><b>{riders.Count}</b><span>Total rider files</span></div></div><div><span class='tile mint'>{Icon("award")}</span><div><b>{complete}</b><span>Complete profiles</span></div></div><div><span class='tile amber'>{Icon("alerts")}</span><div><b>{missing}</b><span>Missing CNIC or licence</span></div></div><div><span class='tile teal'>{Icon("parcel")}</span><div><b>{delivery}</b><span>Delivery enabled</span></div></div></div>";
        var tabs = string.Concat(new[] { "all", "complete", "incomplete", "delivery" }.Select(name =>
            $"<a href='/admin/rider-files?tab={name}'{(view==name?" aria-current=page":"")}>{char.ToUpper(name[0])+name[1..]}</a>"));
        var rows = new StringBuilder();
        var n = 0;
        foreach (var rider in riders)
        {
            files.TryGetValue(rider.Id.ToString(), out var file);
            file ??= new RiderFile();
            var score = FileScore(file);
            var show = view switch
            {
                "complete" => score == 100,
                "incomplete" => score < 100,
                "delivery" => file.AlsoDelivery,
                _ => true
            };
            if (!show) continue;
            n++;
            plates.TryGetValue(rider.Id, out var ride);
            var standing = !rider.Enabled ? (SiteDesk.Marks().TryGetValue(rider.Id.ToString(), out var mark) ? mark : "Suspended") : ride?.Review ?? "Pending";
            var service = string.IsNullOrWhiteSpace(file.Service) ? ride?.VehicleType ?? "" : file.Service;
            var kind = string.IsNullOrWhiteSpace(service) ? "Bike" : service;
            var tone = kind switch { "Bike" => "bike", "Rickshaw" => "rick", "Cargo" => "cargo", "Car" or "CarBusiness" => "car", _ => "other" };
            var pill = file.AlsoDelivery
                ? $"<span class='svc {tone}'>{E(CategoryLabel(kind))} + Delivery</span>"
                : VehiclePill(kind);
            var bar = score == 100 ? "<span class=ready>100% ready</span>" : $"<span class=wait>{score}% incomplete</span>";
            var token = Token(ctx, af);
            string Act(string action, string label, string toneClass) =>
                Form("/admin/standing", token, Hidden("id", rider.Id) + Hidden("action", action) + Hidden("back", "files"), label, "row-review " + toneClass);
            rows.Append($"<tr data-find='{E((rider.Name+" "+rider.Phone+" "+file.FatherName+" "+file.Cnic+" "+standing).ToLowerInvariant())}'><td>{n:00}</td><td><b>{E(rider.Name)}</b><small>{E(rider.Phone)}</small></td><td>{E(Blank(file.FatherName))}</td><td>{E(ShowCnic(file.Cnic))}</td><td class=pills>{pill}</td><td>{bar}<br>{Badge(standing)}</td><td class=row-actions><a class='pill view' href='/admin/people/riders/{rider.Id}'>View</a><a class='pill edit' href='/admin/rider-files?id={rider.Id}'>Edit</a><a class='pill upload' href='/admin/people/riders/{rider.Id}#docs'>Upload</a><a class='pill pdf' href='/admin/rider-files/{rider.Id}/agreement'>PDF</a>" +
                Act("approve", "Approve", "approve") + Act("suspend", "Suspend", "hold") + Act("block", "Block", "block") +
                (rider.Enabled ? "" : Act("activate", "Activate", "approve")) +
                Form($"/admin/riders/{rider.Id}/remove", token, "", "Delete", "row-review kill") + "</td></tr>");
        }
        var table = rows.Length == 0 ? Empty("No rider files", "Add a rider from rider management, or a rider can sign up in the rider app.") :
            "<div class=table-scroll><table class='desk-table file-table'><thead><tr><th>S.No</th><th>Rider name and phone</th><th>Father name</th><th>CNIC</th><th>Service and delivery</th><th>File completion</th><th>Actions</th></tr></thead><tbody>" + rows + "</tbody></table></div>";
        var filter = "<div class=desk-tools><nav class=file-tabs>" + tabs + "</nav><label>Search<span><input id=filefind type=search placeholder='Name, mobile, CNIC' oninput=\"var q=this.value.toLowerCase();document.querySelectorAll('.file-table tbody tr').forEach(r=>r.hidden=!r.dataset.find.includes(q))\"></span></label><a class='action tone-teal' href='/admin/riders.pdf'>Export PDF</a></div>";
        var body = new StringBuilder();
        body.Append(DocumentRulesPanel(ctx, af, id is Guid open ? "/admin/rider-files?id=" + open : "/admin/rider-files"));
        body.Append(cards).Append(filter).Append(table);
        if (id is Guid riderId && riders.FirstOrDefault(a => a.Id == riderId) is { } chosen)
        {
            files.TryGetValue(riderId.ToString(), out var file);
            file ??= new RiderFile();
            var required = SiteDesk.RequiredFields();
            string Need(string key, string value) => required.Contains(key) && string.IsNullOrWhiteSpace(value) ? " — MISSING" : "";
            var ticks = string.Concat(new (string key, string label)[]
            {
                ("father", "Father name"), ("cnic", "CNIC"), ("address", "Address"), ("phone2", "Second phone"),
                ("service", "Service"), ("licence", "Licence"), ("from", "Licence start"), ("to", "Licence expiry"),
                ("by", "Issued by"), ("home", "Home address"), ("email", "Email")
            }.Select(item => $"<label class=req><input type=checkbox name=need value='{item.key}'{(required.Contains(item.key) ? " checked" : "")}>{item.label}</label>"));
            var docs = await db.Set<Document>().Where(d => d.RiderId == riderId && d.Status != "Replaced").OrderByDescending(d => d.Created).ToListAsync();
            string DocRow(string kind, string label)
            {
                var hit = docs.FirstOrDefault(d => d.Kind == kind);
                if (hit == null) return $"<tr class=missing><td>{label}</td><td>—</td><td class=miss>Missing — upload required</td><td></td></tr>";
                return $"<tr class=ok><td>{label}</td><td>{E(hit.Status)}</td><td class=ready>Uploaded</td><td><a href='/admin/doc/{hit.Id}'>View file</a></td></tr>";
            }
            var uploads = "<form id=docs class='upload-row' action='/admin/people/riders/" + riderId + "/upload' method=post enctype=multipart/form-data>" + Token(ctx, af) +
                Hidden("back", "/admin/rider-files?id=" + riderId) +
                "<label>Upload<select name=kind><option value=identity>CNIC</option><option value=licence>Driving licence</option><option value=bike>Vehicle book</option><option value=photo>Photo</option></select></label>" +
                "<label>File<input type=file name=file accept='image/jpeg,image/png' required></label><button type=submit>+ Upload</button></form>" +
                "<table class='desk-table file-docs'><thead><tr><th>File</th><th>Status</th><th>Check</th><th></th></tr></thead><tbody>" +
                DocRow("identity", "CNIC (front and back)") + DocRow("licence", "Driving licence") +
                DocRow("bike", "Vehicle registration book") + DocRow("photo", "Rider photo") + "</tbody></table>";
            var service = string.Concat(new (string, string)[] { ("", "Bike / Rickshaw / Car"), ("Bike", "Bike"), ("Rickshaw", "Rickshaw"), ("Car", "Car-Eco"), ("CarBusiness", "Car-AC"), ("Cargo", "Cargo") }
                .Select(o => $"<option value='{o.Item1}'{(file.Service==o.Item1?" selected":"")}>{o.Item2}</option>"));
            string Section(string title, string inner) => $"<section class=file-section><h3>{title}</h3><div class=file-grid>{inner}</div></section>";
            var fields = Hidden("id", riderId) +
                Section("Personal and contact",
                    Optional("father", "Father name" + Need("father", file.FatherName), file.FatherName) +
                    Optional("cnic", "CNIC (13 digits)" + Need("cnic", file.Cnic), file.Cnic) +
                    Optional("email", "Email" + Need("email", file.Email), file.Email) +
                    Optional("phone2", "Second phone" + Need("phone2", file.Phone2), file.Phone2) +
                    Select("phone2kind", "Second number is for", ["Same", "Call", "WhatsApp"], string.IsNullOrEmpty(file.Phone2Kind) ? "Same" : file.Phone2Kind) +
                    $"<label class=span-2{(required.Contains("address") && string.IsNullOrWhiteSpace(file.Address) ? " missing" : "")}>Mailing address{(required.Contains("address") && string.IsNullOrWhiteSpace(file.Address) ? " <b class=miss>MISSING</b>" : "")}<input name=address value='{E(file.Address)}'></label>" +
                    $"<label class=span-2{(required.Contains("home") && string.IsNullOrWhiteSpace(file.Home) ? " missing" : "")}>Home address{(required.Contains("home") && string.IsNullOrWhiteSpace(file.Home) ? " <b class=miss>MISSING</b>" : "")}<input name=home value='{E(file.Home)}'></label>") +
                Section("Service and licence",
                    $"<label{(required.Contains("service") && string.IsNullOrWhiteSpace(file.Service) ? " class=missing" : "")}>Type of service{(required.Contains("service") && string.IsNullOrWhiteSpace(file.Service) ? " <b class=miss>MISSING</b>" : "")}<select name=service>{service}</select></label>" +
                    Optional("licence", "Licence number" + Need("licence", file.Licence), file.Licence) +
                    Optional("by", "Issued by" + Need("by", file.LicenceBy), file.LicenceBy) +
                    Optional("from", "Licence start" + Need("from", file.LicenceFrom), file.LicenceFrom, "date") +
                    Optional("to", "Licence expiry" + Need("to", file.LicenceTo), file.LicenceTo, "date")) +
                Section("Agreement and password",
                    Optional("signed", "Typed signature", file.SignedName) +
                    Optional("password", "New password", "", "password") + Optional("confirm", "Confirm password", "", "password")) +
                "<div class=file-checks>" + Check("delivery", "Also does delivery", file.AlsoDelivery) + Check("agreed", "Agreed to the terms", file.Agreed) + "</div>" +
                $"<div class=form-actions><a class='action tone-navy' href='/admin/rider-files/{riderId}/agreement'>Download agreement PDF</a><button type=submit>Save rider file</button></div>";
            body.Append(Panel("Mandatory field rules",
                Form("/admin/rider-files/required", Token(ctx, af), Hidden("id", riderId) + "<p class=note-box>Tick a field to make it mandatory. An empty mandatory field stays red.</p><div class=req-grid>" + ticks + "</div>", "Save mandatory fields")));
            body.Append(Panel(chosen.Name + " · rider file",
                "<h3>Uploaded files</h3><p class=note-box>A missing file is marked until the rider or the office uploads it. App upload can be turned off in the document rules above.</p>" + uploads +
                "<p class=note-box>Leave the password blank to keep the current one. A rider signs in with this password. There is no SMS code.</p>" +
                "<form class='rider-file' action='/admin/rider-files' method=post>" + Token(ctx, af) + fields + "</form>"));
        }
        return ConsolePage(ctx, "Rider files", "Search, filter and print. The PDF uses the City Ride letterhead.", body.ToString());
    }

    static int FileScore(RiderFile file)
    {
        var filled = new[] { file.FatherName, file.Cnic, file.Address, file.Service, file.Licence, file.LicenceFrom, file.LicenceTo, file.LicenceBy, file.Home, file.Email }
            .Count(x => !string.IsNullOrWhiteSpace(x));
        return filled * 10;
    }

    static string DigitsOnly(string? value) => new((value ?? "").Where(char.IsDigit).ToArray());

    static async Task<IResult> SaveRiderFile(HttpContext ctx, RideDb db, Accounts accounts)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["id"], out var id) || await db.Set<Account>().FindAsync(id) is not { Role: "Partner" })
            throw new RuleError("Choose a rider.", 404);
        var files = SiteDesk.Riders();
        var email = form["email"].ToString().Trim();
        var cnic = form["cnic"].ToString().Trim();
        files.TryGetValue(id.ToString(), out var previous);
        previous ??= new RiderFile();
        files[id.ToString()] = new RiderFile
        {
            FatherName = form["father"].ToString().Trim(), Cnic = cnic, Address = form["address"].ToString().Trim(), Phone2 = form["phone2"].ToString().Trim(),
            Phone2Kind = form["phone2kind"].ToString().Trim(), Service = form["service"].ToString().Trim(),
            Licence = form["licence"].ToString().Trim(), LicenceFrom = form["from"].ToString().Trim(), LicenceTo = form["to"].ToString().Trim(),
            LicenceBy = form["by"].ToString().Trim(), Home = form["home"].ToString().Trim(), SignedName = form["signed"].ToString().Trim(),
            Email = email, AlsoDelivery = form.ContainsKey("delivery"), Agreed = form.ContainsKey("agreed"), Rank = previous.Rank
        };
        SiteDesk.SaveRiders(files);
        var password = form["password"].ToString();
        if (password.Length > 0)
            await accounts.SetPartnerPassword(id, password, form["confirm"].ToString(), email, cnic);
        else if (email.Length > 0 || cnic.Length > 0)
            await accounts.RememberPartnerOwner(id, email, cnic);
        return Results.Redirect("/admin/rider-files?id=" + id);
    }

    static async Task<IResult> SaveRequiredFields(HttpContext ctx)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        SiteDesk.SaveRequired(form["need"].Select(x => x ?? "").Where(x => x.Length > 0).ToHashSet());
        var back = form["id"].ToString();
        return Results.Redirect(Guid.TryParse(back, out _) ? "/admin/rider-files?id=" + back : "/admin/rider-files");
    }

    static async Task<IResult> RemoveRider(Guid id, HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var account = await db.Set<Account>().FindAsync(id);
        if (account is not { Role: "Partner" }) return Results.NotFound();
        account.Enabled = false;
        if (await db.Set<Rider>().SingleOrDefaultAsync(r => r.AccountId == id) is Rider rider)
        {
            rider.Online = false;
            rider.Approved = false;
            rider.Review = "Closed";
        }
        await db.Set<Session>().Where(s => s.AccountId == id && !s.Revoked).ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true));
        await db.Set<CustomerCredential>().Where(c => c.AccountId == id).ExecuteDeleteAsync();
        Audit(db, ctx.User, "Removed rider", id.ToString(), "Sign-in closed from rider files");
        return Results.Redirect("/admin/rider-files");
    }

    static async Task<IResult> SetStanding(HttpContext ctx, RideDb db)
    {
        if (ctx.User.Identity?.IsAuthenticated != true) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["id"], out var id)) throw new RuleError("Choose an account.", 400);
        var account = await db.Set<Account>().FindAsync(id) ?? throw new RuleError("Account not found.", 404);
        bool rider = account.Role == "Partner";
        if (account.Role is not ("Partner" or "Customer")) throw new RuleError("Account not found.", 404);
        if (rider && !StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        if (!rider && !StaffAccess.Has(ctx.User, "bookings")) return Results.Forbid();
        var row = rider ? await db.Set<Rider>().SingleOrDefaultAsync(r => r.AccountId == id) : null;
        var marks = SiteDesk.Marks();
        var key = id.ToString();
        var action = form["action"].ToString();
        switch (action)
        {
            case "approve":
                if (row == null) throw new RuleError("Only a rider can be approved.", 400);
                account.Enabled = true;
                row.Approved = true;
                row.Review = "Approved";
                marks.Remove(key);
                break;
            case "activate":
                account.Enabled = true;
                marks.Remove(key);
                if (row != null && row.Review is "Suspended" or "Blocked")
                    row.Review = row.Approved ? "Approved" : "Pending";
                break;
            case "suspend":
                account.Enabled = false;
                marks[key] = "Suspended";
                if (row != null) { row.Online = false; row.Review = "Suspended"; }
                await db.Set<Session>().Where(s => s.AccountId == id && !s.Revoked).ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true));
                break;
            case "block":
                account.Enabled = false;
                marks[key] = "Blocked";
                if (row != null) { row.Online = false; row.Approved = false; row.Review = "Blocked"; }
                await db.Set<Session>().Where(s => s.AccountId == id && !s.Revoked).ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true));
                break;
            case "close":
                account.Enabled = false;
                marks[key] = "Closed";
                if (row != null) { row.Online = false; row.Approved = false; row.Review = "Closed"; }
                await db.Set<Session>().Where(s => s.AccountId == id && !s.Revoked).ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true));
                break;
            default:
                throw new RuleError("Unknown action.", 400);
        }
        SiteDesk.SaveMarks(marks);
        Audit(db, ctx.User, action + " account", id.ToString(), account.Role);
        var back = form["back"].ToString();
        if (back.StartsWith("/admin/", StringComparison.Ordinal)) return Results.Redirect(back);
        return Results.Redirect(back == "files" ? "/admin/rider-files" : back == "customers" ? "/admin/people/customers?q=" + Uri.EscapeDataString(account.Phone) : "/admin/riders");
    }

    static async Task<IResult> RiderAgreement(Guid id, HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var rider = await db.Set<Account>().FindAsync(id);
        if (rider is not { Role: "Partner" }) return Results.NotFound();
        SiteDesk.Riders().TryGetValue(id.ToString(), out var file);
        file ??= new RiderFile();
        var book = SiteDesk.Load();
        var terms = SiteDesk.TextBlocks(book.Pages.FirstOrDefault(p => p.Slug == "terms")?.Body);
        var phone2 = string.IsNullOrWhiteSpace(file.Phone2)
            ? (file.Phone2Kind.Equals("Same", StringComparison.OrdinalIgnoreCase) || file.Phone2Kind.Length == 0 ? "Same" : file.Phone2Kind)
            : PrettyPhone(file.Phone2);
        var licenceWhen = string.Join(" · ", new[] { string.IsNullOrWhiteSpace(file.LicenceTo) ? "" : "to " + file.LicenceTo, file.LicenceBy }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var service = string.IsNullOrWhiteSpace(file.Service) ? "Bike" : file.Service;
        var facts = new (string, string)[]
        {
            ("Full Name", rider.Name), ("Primary Phone", PrettyPhone(rider.Phone)),
            ("Father's Name", file.FatherName), ("WhatsApp / Alt", phone2),
            ("CNIC No.", ShowCnic(file.Cnic)), ("Email Address", file.Email),
            ("Service Type", service), ("Also Delivery", file.AlsoDelivery ? "Yes" : "No"),
            ("Licence No.", file.Licence), ("Valid / Issuer", licenceWhen),
            ("Mailing Address", file.Address), ("Home Address", file.Home)
        };
        var pdf = LetterPdf.Agreement("Rider agreement", rider.Name, facts, terms, file.SignedName, file.Agreed ? "Yes" : "No", DateTime.UtcNow.AddHours(5).ToString("yyyy-MM-dd"), book.Office, book.Phone);
        return Results.File(pdf, "application/pdf", "city-ride-agreement.pdf");
    }

    static string PrettyPhone(string? value)
    {
        var raw = (value ?? "").Trim();
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("92", StringComparison.Ordinal) && digits.Length == 12) digits = digits[2..];
        else if (digits.StartsWith('0') && digits.Length == 11) digits = digits[1..];
        if (digits.Length == 10 && digits.StartsWith('3')) return "+92 " + digits[..3] + " " + digits[3..];
        return raw;
    }

    public static void MapDossier(RouteGroupBuilder api)
    {
        api.MapGet("/partner/dossier", (ClaimsPrincipal user) =>
        {
            if (!user.IsInRole("Partner")) throw new RuleError("Riders only.", 403);
            SiteDesk.Riders().TryGetValue(user.Id().ToString(), out var file);
            return Results.Ok(file ?? new RiderFile());
        }).RequireAuthorization("Partner");
        api.MapPost("/partner/dossier", async (RiderFile input, ClaimsPrincipal user, RideDb db) =>
        {
            if (!user.IsInRole("Partner")) throw new RuleError("Riders only.", 403);
            var rider = await db.Set<Rider>().SingleOrDefaultAsync(x => x.AccountId == user.Id());
            if (rider != null && AdminEndpoints.OfficeLocked(rider)) throw new RuleError("This account is approved. Only the office can change it.", 403);
            var files = SiteDesk.Riders();
            files[user.Id().ToString()] = input;
            SiteDesk.SaveRiders(files);
            return Results.Ok(new { saved = true });
        }).RequireAuthorization("Partner");
    }
}


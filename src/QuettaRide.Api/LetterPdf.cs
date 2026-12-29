using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace QuettaRide;

public static class LetterPdf
{
    public static string Backdrop { get; set; } = "";
    public static string Sheet { get; set; } = "";
    static bool fullPage;
    static byte[]? art;
    static int artWidth, artHeight;
    static bool artLooked;

    public static byte[] Build(string title, string subtitle, IReadOnlyList<string> headings, IReadOnlyList<string[]> rows, string office, string phone, string site)
    {
        var flat = Expand(headings, rows);
        bool banner = Art();
        var pages = new List<string>();
        int per = FullSheet() ? 22 : Art() ? 20 : 26;
        int count = Math.Max(1, (int)Math.Ceiling(flat.Count / (double)per));
        for (int page = 0; page < count; page++)
        {
            var slice = flat.Skip(page * per).Take(per).ToArray();
            pages.Add(Page(title, subtitle, headings, slice, office, phone, site, page + 1, count));
        }
        return Assemble(pages);
    }

    static List<string[]> Expand(IReadOnlyList<string> headings, IReadOnlyList<string[]> rows)
    {
        int cols = Math.Max(1, headings.Count);
        int width = cols <= 2 ? 78 : cols <= 4 ? 28 : 16;
        var expanded = new List<string[]>();
        foreach (var row in rows)
        {
            var lines = new List<string>[cols];
            int max = 1;
            for (int i = 0; i < cols; i++)
            {
                var cell = i < row.Length ? row[i] ?? "" : "";
                lines[i] = Wrap(cell, width);
                max = Math.Max(max, lines[i].Count);
            }
            for (int line = 0; line < max; line++)
            {
                var slice = new string[cols];
                for (int i = 0; i < cols; i++) slice[i] = line < lines[i].Count ? lines[i][line] : "";
                expanded.Add(slice);
            }
        }
        return expanded;
    }

    static List<string> Wrap(string value, int width)
    {
        var clean = new string(value.Select(c => c is '\n' or '\r' or '\t' ? ' ' : c).ToArray()).Trim();
        var lines = new List<string>();
        for (int i = 0; i < clean.Length; i += width)
            lines.Add(clean.Substring(i, Math.Min(width, clean.Length - i)));
        if (lines.Count == 0) lines.Add("");
        return lines;
    }

    static string Page(string title, string subtitle, IReadOnlyList<string> headings, IReadOnlyList<string[]> rows, string office, string phone, string site, int page, int pages)
    {
        if (FullSheet()) return SheetPage(title, subtitle, headings, rows, office, phone, site, page, pages);
        var b = new StringBuilder();
        bool banner = Art();
        float titleY = 760;
        b.Append("0.08 0.32 0.18 RG 1.1 w 28 28 539 786 re S\n");
        if (banner)
        {
            float natural = 523f * artHeight / Math.Max(1, artWidth);
            float band = Math.Min(168, natural);
            float skip = natural > band + 40 ? (natural - band) * 0.22f : 0;
            float top = 814 - band;
            float imageBottom = top + band + skip - natural;
            b.Append("q 36 ").Append(top.ToString("0.0", CultureInfo.InvariantCulture)).Append(" 523 ")
                .Append(band.ToString("0.0", CultureInfo.InvariantCulture)).Append(" re W n\n");
            b.Append("q 523 0 0 ").Append(natural.ToString("0.0", CultureInfo.InvariantCulture))
                .Append(" 36 ").Append(imageBottom.ToString("0.0", CultureInfo.InvariantCulture)).Append(" cm /Im0 Do Q\nQ\n");
            b.Append("0.88 0.69 0.35 RG 1.6 w 36 ").Append((top - 3).ToString("0.0", CultureInfo.InvariantCulture))
                .Append(" m 559 ").Append((top - 3).ToString("0.0", CultureInfo.InvariantCulture)).Append(" l S\n");
            titleY = top - 26;
        }
        else
        {
            b.Append("0.11 0.24 0.31 rg 28 786 539 32 re f\n");
            b.Append("0.88 0.69 0.35 rg 28 782 539 4 re f\n");
            b.Append("1 1 1 rg\n");
            Text(b, 48, 798, 14, Clean(string.IsNullOrWhiteSpace(office) ? "City Ride" : office));
        }
        b.Append("0.09 0.16 0.13 rg\n");
        Text(b, 40, titleY, 16, Clean(title));
        Text(b, 40, titleY - 18, 10, Clean(subtitle));
        Text(b, 40, titleY - 34, 9, Clean((string.IsNullOrWhiteSpace(phone) ? "" : "Tel " + phone + "  ") + site));
        float y = titleY - 54;
        int cols = Math.Max(1, headings.Count);
        float width = 515f / cols;
        b.Append("0.90 0.95 0.91 rg 36 " + (y - 4).ToString("0", CultureInfo.InvariantCulture) + " 523 16 re f\n0.09 0.16 0.13 rg\n");
        for (int i = 0; i < cols; i++) Text(b, 40 + i * width, y, 8, Clean(headings[i]));
        y -= 18;
        foreach (var row in rows)
        {
            for (int i = 0; i < cols; i++)
            {
                var cell = i < row.Length ? row[i] : "";
                Text(b, 40 + i * width, y, 8, Clean(cell));
            }
            y -= 16;
        }
        if (rows.Count == 0) Text(b, 40, y, 10, "No rows in this report.");
        Text(b, 40, 36, 8, "Generated by City Ride Admin");
        Text(b, 470, 36, 8, "Page " + page + " / " + pages);
        return b.ToString();
    }

    static bool FullSheet()
    {
        Art();
        return fullPage && art != null;
    }

    static string SheetPage(string title, string subtitle, IReadOnlyList<string> headings, IReadOnlyList<string[]> rows, string office, string phone, string site, int page, int pages)
    {
        var b = new StringBuilder();
        b.Append("q 595 0 0 842 0 0 cm /Im0 Do Q\n");
        DrawHeader(b, office, phone, site);
        b.Append("0.118 0.161 0.227 rg\n");
        WriteText(b, 40, 742, 12, Clean(title), true);
        if (!string.IsNullOrWhiteSpace(subtitle)) Text(b, 40, 726, 8, Clean(subtitle));
        float y = 706;
        int cols = Math.Max(1, headings.Count);
        float width = 515f / cols;
        b.Append("0.059 0.420 0.314 rg 36 ").Append((y - 4).ToString("0", CultureInfo.InvariantCulture)).Append(" 523 16 re f\n1 1 1 rg\n");
        for (int i = 0; i < cols; i++) Text(b, 40 + i * width, y, 8, Clean(headings[i]));
        y -= 16;
        b.Append("0.118 0.161 0.227 rg\n");
        var stripe = false;
        foreach (var row in rows)
        {
            if (y < 56) break;
            if (stripe) b.Append("0.973 0.980 0.984 rg 36 ").Append((y - 3).ToString("0", CultureInfo.InvariantCulture)).Append(" 523 14 re f\n0.118 0.161 0.227 rg\n");
            stripe = !stripe;
            for (int i = 0; i < cols; i++)
                Text(b, 40 + i * width, y, 8, Clean(i < row.Length ? row[i] : ""));
            y -= 14;
        }
        if (rows.Count == 0) Text(b, 40, y, 10, "No rows in this report.");
        DrawFoot(b, page, pages);
        return b.ToString();
    }

    static void DrawHeader(StringBuilder b, string office, string phone, string site)
    {
        b.Append("0.059 0.420 0.314 RG 1.2 w 16 16 563 810 re S\n");
        b.Append("0.773 0.627 0.349 RG 1.4 w\n");
        b.Append("40 786 8 16 re S 50 780 10 26 re S 62 788 8 14 re S\n");
        b.Append("0.059 0.420 0.314 RG 1.5 w 36 782 m 52 790 74 782 c S\n");
        b.Append("0.773 0.627 0.349 rg\n");
        WriteText(b, 86, 802, 15, "City", true);
        b.Append("0.118 0.161 0.227 rg\n");
        WriteText(b, 128, 802, 15, "Ride (C-Ride)", true);
        b.Append("0.322 0.392 0.478 rg\n");
        Text(b, 86, 786, 8, "Rides & deliveries");
        var place = string.IsNullOrWhiteSpace(office) ? "City Ride, Quetta Balochistan" : office.Trim();
        if (place.Length > 42) place = place[..42];
        var tel = string.IsNullOrWhiteSpace(phone) ? "Tel: 081-00000000 | +92 3100000000" : "Tel: " + phone.Trim();
        var web = string.IsNullOrWhiteSpace(site) || site.StartsWith("Generated", StringComparison.OrdinalIgnoreCase) ? "https://cityride.com" : site.Trim();
        void Right(string text, float y, bool bold)
        {
            float size = bold ? 4.7f : 4.15f;
            WriteText(b, Math.Max(250, 560 - text.Length * size), y, 8, Clean(text), bold);
        }
        b.Append("0.118 0.161 0.227 rg\n");
        Right(place, 808, true);
        Right(tel, 796, false);
        Right(web, 784, false);
        b.Append("0.059 0.420 0.314 rg 36 768 330 4 re f\n");
        b.Append("0.773 0.627 0.349 rg 366 768 190 4 re f\n");
    }

    static void DrawFoot(StringBuilder b, int page, int pages)
    {
        b.Append("0.059 0.420 0.314 rg 16 30 563 20 re f\n1 1 1 rg\n");
        Text(b, 28, 36, 8, "Generated by City Ride Admin");
        Text(b, 250, 36, 8, "Page " + page + " of " + pages);
        b.Append("1 1 1 RG 0.7 w 456 33 3.2 7 re S 460.2 31 4.2 10 re S 465.4 34 3.4 6 re S\n");
        b.Append("1 1 1 RG 0.9 w 454 32 m 462 35 474 32 c S\n");
        WriteText(b, 478, 36, 8, "City Ride", true);
        b.Append("0.392 0.455 0.545 rg\n");
        Text(b, 22, 18, 6, "CITY RIDE");
        Text(b, 528, 18, 6, "CITY RIDE");
    }

    static bool Art()
    {
        if (artLooked && art != null) return true;
        artLooked = true;
        art = null;
        fullPage = false;
        if (TryArt(Sheet)) { fullPage = true; return true; }
        return TryArt(Backdrop);
    }

    static bool TryArt(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 32 || bytes[0] != 0xFF || bytes[1] != 0xD8) return false;
            for (int i = 2; i < bytes.Length - 9; i++)
            {
                if (bytes[i] != 0xFF) continue;
                byte marker = bytes[i + 1];
                if (marker is 0xC0 or 0xC1)
                {
                    artHeight = (bytes[i + 5] << 8) + bytes[i + 6];
                    artWidth = (bytes[i + 7] << 8) + bytes[i + 8];
                    if (artWidth < 1 || artHeight < 1) return false;
                    art = bytes;
                    return true;
                }
                if (marker is 0xD8 or 0xD9 or 0x01 || (marker >= 0xD0 && marker <= 0xD7)) { i++; continue; }
                int length = (bytes[i + 2] << 8) + bytes[i + 3];
                if (length < 2) break;
                i += 1 + length;
            }
        }
        catch (Exception) { art = null; }
        return false;
    }

    static void Text(StringBuilder b, float x, float y, int size, string text) =>
        WriteText(b, x, y, size, text, false);

    static void WriteText(StringBuilder b, float x, float y, float size, string text, bool bold)
    {
        b.Append("BT /F").Append(bold ? '2' : '1').Append(' ').Append(size.ToString("0.0", CultureInfo.InvariantCulture)).Append(" Tf ")
            .Append(x.ToString("0.0", CultureInfo.InvariantCulture)).Append(' ')
            .Append(y.ToString("0.0", CultureInfo.InvariantCulture)).Append(" Td (")
            .Append(text).Append(") Tj ET\n");
    }

    static string Clean(string value)
    {
        var b = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (c is '(' or ')' or '\\') b.Append('\\').Append(c);
            else if (c is >= ' ' and <= '~') b.Append(c);
            else if (c is '\n' or '\r' or '\t') b.Append(' ');
            else if (c is '—' or '–' or '−') b.Append('-');
            else if (c is '“' or '”') b.Append('"');
            else if (c is '‘' or '’') b.Append('\'');
        }
        return b.ToString();
    }

    public static byte[] Document(string title, string subtitle, IReadOnlyList<string> paragraphs, string phone, string site)
    {
        var lines = paragraphs.SelectMany(ClauseLines).ToList();
        var office = string.IsNullOrWhiteSpace(subtitle) ? "City Ride, Quetta Balochistan" : subtitle;
        return Flow(title, "", phone, string.IsNullOrWhiteSpace(site) ? "https://cityride.com" : site, null, lines, null, null, null, office);
    }

    public static byte[] Agreement(string title, string who, IReadOnlyList<(string Label, string Value)> facts, IReadOnlyList<string> clauses, string signed, string agreed, string date, string office, string phone)
    {
        var lines = clauses.SelectMany(ClauseLines).ToList();
        return Flow(title, who, string.IsNullOrWhiteSpace(phone) ? "" : phone, "https://cityride.com", facts, lines, signed, agreed, date, office);
    }

    internal static List<string> ClauseLines(string? value)
    {
        var clean = Regex.Replace(value ?? "", @"\s+", " ").Trim();
        if (clean.Length == 0) return [];
        var parts = Regex.Split(clean, @"(?<=\s)(?=(?:\d{1,2}\.\s+\S|Application\s*:|Effective Date\s*:|Jurisdiction\s*:|Applicable Services\s*:|Operational Schedule\s*:))");
        return parts.Select(part => part.Trim()).Where(part => part.Length > 0).ToList();
    }

    internal static bool BannerLine(string line)
    {
        var s = line.Trim();
        if (s.Length == 0 || char.IsDigit(s[0])) return false;
        int letters = 0, upper = 0;
        foreach (var c in s)
            if (char.IsLetter(c)) { letters++; if (char.IsUpper(c)) upper++; }
        return letters >= 10 && upper * 100 >= letters * 72 && s.Length <= 120;
    }

    internal static bool MetaLine(string line)
    {
        var s = line.Trim();
        if (s.StartsWith("Application", StringComparison.OrdinalIgnoreCase)) return true;
        if (s.StartsWith("Effective", StringComparison.OrdinalIgnoreCase)) return true;
        if (s.StartsWith("Jurisdiction", StringComparison.OrdinalIgnoreCase)) return true;
        if (s.Contains("Effective Date", StringComparison.OrdinalIgnoreCase) && s.Contains('|')) return true;
        if (s.Contains("Islamic Republic of Pakistan", StringComparison.OrdinalIgnoreCase) && s.Length < 160 && !s.Contains(':')) return true;
        return false;
    }

    internal static bool HeadingLine(string line)
    {
        var s = line.Trim();
        if (s.Length is < 6 or > 92) return false;
        int colon = s.IndexOf(':');
        if (colon > 0 && colon < s.Length - 1 && s[(colon + 1)..].Count(char.IsLower) > 8) return false;
        int letters = 0, upper = 0;
        foreach (var c in s)
            if (char.IsLetter(c)) { letters++; if (char.IsUpper(c)) upper++; }
        return letters >= 6 && upper * 100 >= letters * 65;
    }

    internal static string NiceTitle(string line)
    {
        var s = Regex.Replace(line.Trim(), @"\s+", " ");
        var chars = s.ToCharArray();
        bool cap = true;
        for (int i = 0; i < chars.Length; i++)
        {
            if (char.IsLetter(chars[i]))
            {
                chars[i] = cap ? char.ToUpperInvariant(chars[i]) : char.ToLowerInvariant(chars[i]);
                cap = false;
            }
            else cap = chars[i] is ' ' or '-' or '/' or '(' or '[' or '|';
        }
        var t = new string(chars);
        foreach (var word in new[] { "Of", "And", "The", "For", "A", "To", "In", "On" })
            t = Regex.Replace(t, $@"\b{word}\b", word.ToLowerInvariant());
        if (t.Length > 0 && char.IsLetter(t[0])) t = char.ToUpperInvariant(t[0]) + t[1..];
        return t.Replace("Q-Ride", "C-Ride", StringComparison.Ordinal);
    }

    static byte[] Flow(string title, string subtitle, string phone, string site, IReadOnlyList<(string Label, string Value)>? facts, List<string> clauses, string? signed, string? agreed, string? date, string office = "")
    {
        var intro = new List<string>();
        var body = new List<string>();
        bool introOpen = true;
        foreach (var line in clauses)
        {
            if (introOpen && (BannerLine(line) || MetaLine(line))) { intro.Add(line); continue; }
            introOpen = false;
            body.Add(line);
        }
        if (body.Count == 0 && intro.Count == 0) body.Add("The office has not published this page yet.");
        body = Reflow(body);
        var introText = IntroText(intro);
        var pages = new List<string>();
        var page = new StringBuilder();
        Open(page, title, subtitle, phone, site, office);
        float top = FullSheet() ? 710f : 770f;
        void Fit(float h)
        {
            if (top - h >= 54) return;
            pages.Add(page.ToString());
            page.Clear();
            Open(page, title.Contains("continued", StringComparison.OrdinalIgnoreCase) ? title : title + " (continued)", subtitle, phone, site, office);
            top = FullSheet() ? 710f : 770f;
        }
        if (facts is { Count: > 0 })
        {
            Fit(18);
            top = Band(page, top, "RIDER AND SERVICE DETAILS");
            top = CompanyStrip(page, top, office, phone, site, Fit);
            bool mint = false;
            for (int i = 0; i < facts.Count; i++)
            {
                var next = i + 1 < facts.Count ? facts[i + 1] : default;
                bool pair = next.Label is { Length: > 0 } && Shown(facts[i].Value).Length <= 36 && Shown(next.Value).Length <= 36;
                if (pair)
                {
                    FactRow(page, ref top, facts[i].Label, facts[i].Value, next.Label, next.Value, mint, Fit);
                    i++;
                }
                else WideFact(page, ref top, facts[i].Label, facts[i].Value, mint, Fit);
                mint = !mint;
            }
        }
        bool showTerms = facts != null || intro.Count > 0;
        if (showTerms)
        {
            float creamH = introText.Length == 0 ? 0 : 8 + LinesOf(introText, 108).Count * 11f;
            if (top - (26 + creamH) < 54) Fit(26 + creamH);
            else if (facts != null) top -= 10;
            top = Band(page, top, "TERMS AND CONDITIONS");
        }
        if (introText.Length > 0)
        {
            float h = 8 + LinesOf(introText, 108).Count * 11f;
            Fit(h);
            top = Cream(page, top, introText);
        }
        foreach (var line in body) Prose(page, ref top, line, Fit);
        if (signed != null || agreed != null || date != null)
        {
            var person = Shown(signed);
            if (person == "-") person = Shown(subtitle);
            if (string.Equals(agreed, "Yes", StringComparison.OrdinalIgnoreCase) && person != "-") person += " (Digitally Signed)";
            if (top - 34 < 54) Fit(34);
            top -= 10;
            top = SignRow(page, top, person, string.IsNullOrWhiteSpace(agreed) ? "-" : agreed.Trim(), Shown(date));
        }
        pages.Add(page.ToString());
        bool sheet = FullSheet();
        for (int i = 0; i < pages.Count; i++)
        {
            var foot = new StringBuilder(pages[i]);
            if (!sheet)
            {
                foot.Append("0.043 0.400 0.263 rg 200 16 195 18 re f\n1 1 1 rg\n");
                Text(foot, 236, 21, 8, "Page " + (i + 1) + " of " + pages.Count);
            }
            else DrawFoot(foot, i + 1, pages.Count);
            pages[i] = foot.ToString();
        }
        return Assemble(pages);
    }

    static string IntroText(List<string> intro)
    {
        var banners = string.Join(" ", intro.Where(BannerLine)).Trim();
        var meta = string.Join(" | ", intro.Where(line => !BannerLine(line)).Select(CleanMeta).Where(line => line.Length > 0));
        var text = banners;
        if (meta.Length > 0) text = text.Length == 0 ? meta : text + " | " + meta;
        text = Regex.Replace(text, @"\s*\|\s*(\|\s*)+", " | ");
        return Regex.Replace(text, @"\s+", " ").Trim(' ', '|');
    }

    static string CleanMeta(string line) => Regex.Replace(line, @"\s*\|\s*", " | ").Trim().Trim('|', ' ');

    static float Band(StringBuilder b, float top, string title)
    {
        float bottom = top - 16;
        Fill(b, "0.043 0.400 0.263", 36, bottom, 523, 16);
        b.Append("1 1 1 rg\n");
        WriteText(b, 44, bottom + 4.5f, 9, Clean(title), true);
        return bottom;
    }

    static float CompanyStrip(StringBuilder b, float top, string office, string phone, string site, Action<float> fit)
    {
        var place = string.IsNullOrWhiteSpace(office) ? "City Ride, Quetta Balochistan" : office.Trim();
        var tel = string.IsNullOrWhiteSpace(phone) ? "081-00000000 | +92 3100000000" : phone.Trim();
        var web = string.IsNullOrWhiteSpace(site) || site.StartsWith("Generated", StringComparison.OrdinalIgnoreCase) ? "https://cityride.com" : site.Trim();
        string[] lines = ["City Ride (C-Ride)   ·   Rides & deliveries", "Office: " + place, "Phone: " + tel + "     Website: " + web];
        float h = 10 + lines.Length * 13f;
        fit(h);
        float bottom = top - h;
        Fill(b, "0.996 0.973 0.902", 36, bottom, 523, h);
        b.Append("0.773 0.627 0.349 rg 36 ").Append(N(bottom)).Append(" 4 ").Append(N(h)).Append(" re f\n");
        Ink(b, "0.478 0.329 0.075");
        float y = bottom + h - 14;
        WriteText(b, 48, y, 11, Clean(lines[0]), true);
        Ink(b, "0.067 0.094 0.153");
        y -= 13;
        WriteText(b, 48, y, 9, Clean(lines[1]), false);
        y -= 13;
        WriteText(b, 48, y, 9, Clean(lines[2]), false);
        return bottom;
    }

    static void WideFact(StringBuilder b, ref float top, string label, string value, bool mint, Action<float> fit)
    {
        label = WithColon(label);
        var lines = LinesOf(Shown(value), 72);
        if (lines.Count == 0) lines.Add("-");
        float h = Math.Max(20f, 8f + lines.Count * 13f);
        fit(h);
        float bottom = top - h;
        Fill(b, mint ? "0.941 0.980 0.965" : "1 1 1", 36, bottom, 523, h);
        Fill(b, mint ? "0.886 0.949 0.922" : "0.945 0.976 0.965", 36, bottom, 156, h);
        b.Append("0.043 0.400 0.263 rg 36 ").Append(N(bottom)).Append(" 3.5 ").Append(N(h)).Append(" re f\n");
        Ink(b, "0.043 0.400 0.263");
        WriteText(b, 46, bottom + h - 14, 9, Clean(label), true);
        Ink(b, "0.067 0.094 0.153");
        float y = bottom + h - 14;
        foreach (var line in lines)
        {
            WriteText(b, 200, y, 10, Clean(line), false);
            y -= 13;
        }
        top = bottom;
    }

    static void FactRow(StringBuilder b, ref float top, string l1, string v1, string l2, string v2, bool mint, Action<float> fit)
    {
        l1 = WithColon(l1);
        l2 = WithColon(l2);
        var left = LinesOf(Shown(v1), 32);
        var right = LinesOf(Shown(v2), 32);
        if (left.Count == 0) left.Add("-");
        if (l2.Length > 0 && right.Count == 0) right.Add("-");
        int n = Math.Max(1, Math.Max(left.Count, right.Count));
        float h = Math.Max(18f, 8f + n * 12f);
        fit(h);
        float bottom = top - h;
        Fill(b, mint ? "0.941 0.980 0.965" : "1 1 1", 36, bottom, 523, h);
        Fill(b, mint ? "0.886 0.949 0.922" : "0.945 0.976 0.965", 36, bottom, 118, h);
        Fill(b, mint ? "0.886 0.949 0.922" : "0.945 0.976 0.965", 297, bottom, 118, h);
        b.Append("0.043 0.400 0.263 rg 36 ").Append(N(bottom)).Append(" 3.5 ").Append(N(h)).Append(" re f\n");
        float baseline = bottom + h - 13f;
        Ink(b, "0.043 0.400 0.263");
        if (l1.Length > 0) WriteText(b, 44, baseline, 8, Clean(l1), true);
        if (l2.Length > 0) WriteText(b, 305, baseline, 8, Clean(l2), true);
        Ink(b, "0.067 0.094 0.153");
        float y = baseline;
        foreach (var line in left) { WriteText(b, 158, y, 9, Clean(line), false); y -= 12; }
        y = baseline;
        foreach (var line in right) { WriteText(b, 419, y, 9, Clean(line), false); y -= 12; }
        top = bottom;
    }

    static float Cream(StringBuilder b, float top, string text)
    {
        var lines = LinesOf(text, 108);
        float h = 10 + lines.Count * 11f;
        float bottom = top - h;
        Fill(b, "0.984 0.961 0.878", 36, bottom, 523, h);
        Ink(b, "0.239 0.188 0.043");
        float y = bottom + h - 12;
        foreach (var line in lines)
        {
            WriteText(b, 44, y, 8, Clean(line), true);
            y -= 11f;
        }
        return bottom;
    }

    static void Prose(StringBuilder b, ref float top, string line, Action<float> fit)
    {
        if (SectionTitle(line))
        {
            var lines = LinesOf(line.Trim(), 92);
            float h = 6 + lines.Count * 15f;
            fit(h);
            float bottom = top - h;
            Ink(b, "0.043 0.400 0.263");
            float y = bottom + h - 14;
            foreach (var ln in lines) { WriteText(b, 40, y, 12, Clean(ln), true); y -= 15; }
            top = bottom;
            return;
        }
        int colon = line.IndexOf(':');
        string label = "", rest = line;
        if (colon is > 1 and < 96 && LabelLead(line[..colon]))
        {
            label = line[..(colon + 1)].Trim();
            rest = line[(colon + 1)..].Trim();
        }
        var wrapped = WrapClause(label, rest);
        float ph = 3 + wrapped.Count * 12.5f;
        fit(ph);
        float pb = top - ph;
        float by = pb + ph - 11;
        foreach (var row in wrapped)
        {
            foreach (var run in row)
            {
                Ink(b, run.Green ? "0.043 0.400 0.263" : "0.067 0.094 0.153");
                WriteText(b, run.X, by, run.Green ? 10 : 9.5f, Clean(run.Text), run.Green);
            }
            by -= 12.5f;
        }
        top = pb;
    }

    static bool SectionTitle(string line)
    {
        var s = line.Trim();
        if (HeadingLine(s) && s.IndexOf(':') < 0) return true;
        if (Regex.IsMatch(s, @"^(Annex|Article|Chapter)\b", RegexOptions.IgnoreCase) && s.Length <= 120 && !s.EndsWith('.')) return true;
        if (!Regex.IsMatch(s, @"^\d{1,3}[\.\)]\s+\S")) return false;
        int colon = s.IndexOf(':');
        if (colon < 0) return s.Length <= 120;
        return s[(colon + 1)..].Trim().Length < 8;
    }

    static bool LabelLead(string lead)
    {
        var s = lead.Trim();
        if (s.Length is < 2 or > 90) return false;
        int words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        return words <= 16;
    }

    static List<string> Reflow(List<string> lines)
    {
        var merged = new List<string>();
        foreach (var raw in lines)
        {
            var line = Regex.Replace(raw ?? "", @"\s+", " ").Trim();
            if (line.Length == 0) continue;
            if (merged.Count == 0 || StartsClause(line) || !Continues(merged[^1], line))
                merged.Add(line);
            else
                merged[^1] = merged[^1] + " " + line;
        }
        return merged;
    }

    static bool StartsClause(string line) =>
        SectionTitle(line) || HeadingLine(line) || BannerLine(line) || MetaLine(line) ||
        Regex.IsMatch(line, @"^\d{1,3}[\.\)]\s+\S");

    static bool Continues(string previous, string line)
    {
        if (line.Length == 0 || StartsClause(line)) return false;
        if (previous.EndsWith(':')) return true;
        if (StartsClause(previous) && previous.IndexOf(':') < 0) return false;
        if (char.IsLower(line[0])) return true;
        char last = previous[^1];
        return last is not '.' and not '?' and not '!';
    }

    static float SignRow(StringBuilder b, float top, string person, string agreed, string date)
    {
        float h = 20;
        float bottom = top - h;
        Fill(b, "0.949 0.973 0.961", 36, bottom, 523, h);
        float[] widths = [245f, 158f, 120f];
        string[] labels = ["Rider Signature:", "Agreed to Terms:", "Date:"];
        string[] values = [person, agreed, date];
        b.Append("0.812 0.886 0.855 RG 0.6 w\n");
        float x = 36;
        for (int i = 0; i < 3; i++)
        {
            b.Append(N(x)).Append(' ').Append(N(bottom)).Append(' ').Append(N(widths[i])).Append(' ').Append(N(h)).Append(" re S\n");
            Ink(b, "0.043 0.400 0.263");
            WriteText(b, x + 6, bottom + 6, 8, Clean(labels[i]), true);
            Ink(b, "0.102 0.102 0.102");
            WriteText(b, x + 8 + labels[i].Length * 4.55f, bottom + 6, 8, Clean(values[i]), false);
            x += widths[i];
        }
        return bottom;
    }

    readonly record struct Piece(string Text, bool Green, float X);

    static List<List<Piece>> WrapClause(string label, string rest)
    {
        var lines = new List<List<Piece>>();
        var body = (rest ?? "").Trim();
        const float left = 40f;
        if (label.Length == 0)
        {
            foreach (var ln in LinesOrDash(body, 104)) lines.Add([new Piece(ln, false, left)]);
            return lines;
        }
        var labelLines = LinesOf(label, 96);
        if (labelLines.Count > 1 || body.Length == 0)
        {
            foreach (var ln in labelLines) lines.Add([new Piece(ln, true, left)]);
            foreach (var ln in LinesOf(body, 104)) lines.Add([new Piece(ln, false, left)]);
            return lines;
        }
        float labelWidth = label.Length * 5.15f;
        int room = Math.Max(18, (int)((500f - labelWidth) / 4.7f));
        var words = body.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = new StringBuilder();
        int used = 0;
        while (used < words.Length)
        {
            var word = words[used];
            int next = first.Length == 0 ? word.Length : first.Length + 1 + word.Length;
            if (next > room && first.Length > 0) break;
            if (first.Length > 0) first.Append(' ');
            first.Append(word);
            used++;
            if (word.Length > room) break;
        }
        var row = new List<Piece> { new(label, true, left) };
        if (first.Length > 0) row.Add(new(" " + first, false, left + labelWidth));
        lines.Add(row);
        var tail = string.Join(' ', words.Skip(used));
        foreach (var ln in LinesOf(tail, 104)) lines.Add([new Piece(ln, false, left)]);
        return lines;
    }

    static List<string> LinesOrDash(string body, int width)
    {
        var plain = LinesOf(body.Length == 0 ? "-" : body, width);
        if (plain.Count == 0) plain.Add("-");
        return plain;
    }

    static void Fill(StringBuilder b, string rgb, float x, float y, float w, float h) =>
        b.Append(rgb).Append(" rg ").Append(N(x)).Append(' ').Append(N(y)).Append(' ').Append(N(w)).Append(' ').Append(N(h)).Append(" re f\n");

    static void Ink(StringBuilder b, string rgb) => b.Append(rgb).Append(" rg\n");

    static string N(float n) => n.ToString("0.0", CultureInfo.InvariantCulture);
    static string WithColon(string label) => string.IsNullOrWhiteSpace(label) ? "" : label.TrimEnd().EndsWith(':') ? label.Trim() : label.Trim() + ":";
    static string Shown(string? value)
    {
        var t = (value ?? "").Trim();
        return t.Length == 0 || t is "—" or "–" or "−" ? "-" : t;
    }

    static List<string> LinesOf(string? value, int width) => WrapWords(value ?? "", Math.Max(8, width)).Select(row => row.Text).ToList();

    static string Blank(string? value) => string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();

    static IEnumerable<(string Text, bool Head)> WrapWords(string value, int width)
    {
        var clean = new string((value ?? "").Select(c => c is '\n' or '\r' or '\t' ? ' ' : c).ToArray()).Trim();
        if (clean.Length == 0) yield break;
        var line = "";
        var first = true;
        foreach (var word in clean.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var piece = word;
            while (piece.Length > width)
            {
                if (line.Length > 0) { yield return (line, first); first = false; line = ""; }
                yield return (piece[..width], first);
                first = false;
                piece = piece[width..];
            }
            if (piece.Length == 0) continue;
            if (line.Length == 0) line = piece;
            else if (line.Length + 1 + piece.Length <= width) line += " " + piece;
            else { yield return (line, first); first = false; line = piece; }
        }
        if (line.Length > 0) yield return (line, first);
    }

    static float Open(StringBuilder b, string title, string subtitle, string phone, string site, string office = "")
    {
        if (FullSheet())
        {
            b.Append("q 595 0 0 842 0 0 cm /Im0 Do Q\n");
            DrawHeader(b, string.IsNullOrWhiteSpace(office) ? "City Ride, Quetta Balochistan" : office, phone, site);
            b.Append("0.118 0.161 0.227 rg\n");
            WriteText(b, 40, 746, 12, Clean(title), true);
            if (!string.IsNullOrWhiteSpace(subtitle)) Text(b, 40, 730, 8, Clean(subtitle));
            return 712;
        }
        b.Append("0.059 0.420 0.314 rg 28 800 539 26 re f\n1 1 1 rg\n");
        Text(b, 40, 808, 13, Clean(string.IsNullOrWhiteSpace(title) ? "City Ride (C-Ride)" : title));
        b.Append("0.118 0.161 0.227 rg\n");
        Text(b, 40, 784, 9, Clean(subtitle + (string.IsNullOrWhiteSpace(phone) ? "" : "   Tel " + phone) + "   " + (string.IsNullOrWhiteSpace(site) ? "https://cityride.com" : site)));
        return 760;
    }

    static byte[] Assemble(List<string> pages)
    {
        var objects = new List<byte[]>();
        void Add(string text) => objects.Add(Encoding.ASCII.GetBytes(text));
        Add("<< /Type /Catalog /Pages 2 0 R >>");
        var kids = string.Join(' ', Enumerable.Range(0, pages.Count).Select(i => (3 + i * 2) + " 0 R"));
        Add($"<< /Type /Pages /Count {pages.Count} /Kids [{kids}] >>");
        int fontId = 3 + pages.Count * 2;
        int boldId = fontId + 1;
        int imageId = boldId + 1;
        bool banner = Art();
        for (int i = 0; i < pages.Count; i++)
        {
            var contentId = 4 + i * 2;
            var image = banner ? $" /XObject << /Im0 {imageId} 0 R >>" : "";
            Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents {contentId} 0 R /Resources << /Font << /F1 {fontId} 0 R /F2 {boldId} 0 R >>{image} >> >>");
            var stream = Encoding.ASCII.GetBytes(pages[i]);
            Add($"<< /Length {stream.Length} >>\nstream\n{pages[i]}endstream");
        }
        Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>");
        if (banner && art != null)
        {
            var head = Encoding.ASCII.GetBytes($"<< /Type /XObject /Subtype /Image /Width {artWidth} /Height {artHeight} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {art.Length + 1} >>\nstream\n");
            var tail = Encoding.ASCII.GetBytes("\nendstream");
            var blob = new byte[head.Length + art.Length + tail.Length];
            Buffer.BlockCopy(head, 0, blob, 0, head.Length);
            Buffer.BlockCopy(art, 0, blob, head.Length, art.Length);
            Buffer.BlockCopy(tail, 0, blob, head.Length + art.Length, tail.Length);
            objects.Add(blob);
        }
        using var doc = new MemoryStream();
        void Write(string s) => doc.Write(Encoding.ASCII.GetBytes(s));
        Write("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(doc.Position);
            Write((i + 1) + " 0 obj\n");
            doc.Write(objects[i]);
            Write("\nendobj\n");
        }
        long xref = doc.Position;
        Write("xref\n0 " + (objects.Count + 1) + "\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("0000000000") + " 00000 n \n");
        Write("trailer << /Size " + (objects.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF");
        return doc.ToArray();
    }
}

using System.Globalization;
using System.Text;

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
        int per = FullSheet() ? 12 : Art() ? 20 : 26;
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
        if (FullSheet()) return SheetPage(title, subtitle, headings, rows, site, page, pages);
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
            Text(b, 48, 798, 14, Clean(string.IsNullOrWhiteSpace(office) ? "Quetta Ride" : office));
        }
        b.Append("0.93 0.95 0.93 rg\n");
        Text(b, 150, banner ? 300 : 430, 46, "QUETTA RIDE");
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
        Text(b, 40, 36, 8, "Generated by Quetta Ride Admin");
        Text(b, 470, 36, 8, "Page " + page + " / " + pages);
        return b.ToString();
    }

    static bool FullSheet()
    {
        Art();
        return fullPage && art != null;
    }

    static string SheetPage(string title, string subtitle, IReadOnlyList<string> headings, IReadOnlyList<string[]> rows, string site, int page, int pages)
    {
        var b = new StringBuilder();
        b.Append("q 595 0 0 842 0 0 cm /Im0 Do Q\n");
        b.Append("1 1 1 rg 118 688 360 46 re f\n");
        b.Append("0.10 0.45 0.32 RG 1.2 w 118 688 360 46 re S\n");
        b.Append("0.07 0.16 0.14 rg\n");
        Text(b, 132, 712, 13, Clean(title.ToUpperInvariant()));
        Text(b, 132, 696, 8, Clean(subtitle));
        float y = 668;
        int cols = Math.Max(1, headings.Count);
        float width = 515f / cols;
        b.Append("0.05 0.40 0.28 rg 36 ").Append((y - 4).ToString("0", CultureInfo.InvariantCulture)).Append(" 523 16 re f\n1 1 1 rg\n");
        for (int i = 0; i < cols; i++) Text(b, 40 + i * width, y, 8, Clean(headings[i]));
        y -= 16;
        b.Append("0.08 0.16 0.14 rg\n");
        var stripe = false;
        foreach (var row in rows)
        {
            if (stripe) b.Append("0.93 0.97 0.94 rg 36 ").Append((y - 3).ToString("0", CultureInfo.InvariantCulture)).Append(" 523 14 re f\n0.08 0.16 0.14 rg\n");
            stripe = !stripe;
            for (int i = 0; i < cols; i++)
                Text(b, 40 + i * width, y, 8, Clean(i < row.Length ? row[i] : ""));
            y -= 14;
        }
        if (rows.Count == 0) Text(b, 40, y, 10, "No rows in this report.");
        b.Append("0.04 0.42 0.27 rg 200 16 195 22 re f\n1 1 1 rg\n");
        Text(b, 248, 22, 8, "Page " + page + " of " + pages);
        return b.ToString();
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

    static void Text(StringBuilder b, float x, float y, int size, string text)
    {
        b.Append("BT /F1 ").Append(size).Append(" Tf ")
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
        }
        return b.ToString();
    }

    public static byte[] Document(string title, string subtitle, IReadOnlyList<string> paragraphs, string phone, string site)
    {
        var lines = new List<(string Text, bool Head)>();
        foreach (var paragraph in paragraphs)
            foreach (var (text, head) in WrapWords(paragraph, 92))
                lines.Add((text, head));
        return Story(title, subtitle, lines, phone, site);
    }

    public static byte[] Agreement(string title, string who, IReadOnlyList<(string Label, string Value)> facts, IReadOnlyList<string> clauses, string signed, string agreed, string date, string office, string phone)
    {
        var lines = new List<(string Text, bool Head)>();
        lines.Add(("RIDER AND SERVICE DETAILS", true));
        for (int i = 0; i < facts.Count; i += 2)
        {
            var left = Fact(facts[i]);
            var right = i + 1 < facts.Count ? Fact(facts[i + 1]) : "";
            if (left.Length > 52 || right.Length > 52)
            {
                lines.Add((left, false));
                if (right.Length > 0) lines.Add((right, false));
            }
            else lines.Add((left.PadRight(54) + right, false));
        }
        lines.Add(("TERMS AND CONDITIONS", true));
        if (clauses.Count == 0) lines.Add(("The office has not published the terms page yet.", false));
        foreach (var clause in clauses)
            foreach (var (text, head) in WrapWords(clause, 92))
                lines.Add((text, head));
        lines.Add(("ACCEPTANCE", true));
        lines.Add(($"Signed by {Blank(signed)}    Agreed: {agreed}    Date: {date}", false));
        lines.Add((string.IsNullOrWhiteSpace(office) ? "Quetta Ride" : office, false));
        return Story(title, who, lines, phone, "www.quettaride.com");
    }

    static string Fact((string Label, string Value) row) => row.Label + ": " + Blank(row.Value);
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

    static byte[] Story(string title, string subtitle, List<(string Text, bool Head)> lines, string phone, string site)
    {
        var pages = new List<string>();
        var page = new StringBuilder();
        float y = Open(page, title, subtitle, phone, site);
        foreach (var line in lines)
        {
            float need = line.Head ? 22 : 13;
            if (y - need < 64)
            {
                pages.Add(page.ToString());
                page.Clear();
                y = Open(page, title + " (continued)", subtitle, phone, site);
            }
            if (line.Head)
            {
                y -= 8;
                page.Append("0.04 0.40 0.26 rg 36 ").Append((y - 4).ToString("0", CultureInfo.InvariantCulture)).Append(" 523 15 re f\n1 1 1 rg\n");
                Text(page, 44, y, 9, Clean(line.Text));
                page.Append("0.08 0.16 0.14 rg\n");
                y -= 16;
            }
            else
            {
                Text(page, 40, y, 9, Clean(line.Text));
                y -= 12;
            }
        }
        pages.Add(page.ToString());
        for (int i = 0; i < pages.Count; i++)
        {
            var foot = new StringBuilder(pages[i]);
            foot.Append("0.04 0.42 0.27 rg 200 16 195 18 re f\n1 1 1 rg\n");
            Text(foot, 236, 21, 8, "Page " + (i + 1) + " of " + pages.Count);
            pages[i] = foot.ToString();
        }
        return Assemble(pages);
    }

    static float Open(StringBuilder b, string title, string subtitle, string phone, string site)
    {
        if (FullSheet())
        {
            b.Append("q 595 0 0 842 0 0 cm /Im0 Do Q\n");
            b.Append("1 1 1 rg 118 688 360 46 re f\n");
            b.Append("0.10 0.45 0.32 RG 1.2 w 118 688 360 46 re S\n");
            b.Append("0.07 0.16 0.14 rg\n");
            Text(b, 132, 712, 12, Clean(title.ToUpperInvariant()));
            Text(b, 132, 696, 8, Clean(subtitle));
            return 656;
        }
        b.Append("0.04 0.40 0.26 rg 28 800 539 26 re f\n1 1 1 rg\n");
        Text(b, 40, 808, 13, Clean(title));
        b.Append("0.08 0.16 0.14 rg\n");
        Text(b, 40, 784, 9, Clean(subtitle + (string.IsNullOrWhiteSpace(phone) ? "" : "   Tel " + phone) + "   " + site));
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
        int imageId = fontId + 1;
        bool banner = Art();
        for (int i = 0; i < pages.Count; i++)
        {
            var contentId = 4 + i * 2;
            var image = banner ? $" /XObject << /Im0 {imageId} 0 R >>" : "";
            Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents {contentId} 0 R /Resources << /Font << /F1 {fontId} 0 R >>{image} >> >>");
            var stream = Encoding.ASCII.GetBytes(pages[i]);
            Add($"<< /Length {stream.Length} >>\nstream\n{pages[i]}endstream");
        }
        Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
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

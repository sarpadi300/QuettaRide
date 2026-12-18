using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class DocRule
{
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public bool AppUpload { get; set; } = true;
    public bool Required { get; set; } = true;
    public bool Custom { get; set; }
}

public sealed class OfficeNote
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public bool Live { get; set; } = true;
    public DateTime At { get; set; }
}

public sealed class CustomerDesk
{
    public string Zone { get; set; } = "";
    public string Rank { get; set; } = "";
}

public static partial class SiteDesk
{
    public static List<DocRule> DocumentRules()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "documents.json");
        var rows = File.Exists(path) ? JsonSerializer.Deserialize<List<DocRule>>(File.ReadAllText(path), Json) ?? [] : [];
        foreach (var stock in new (string Kind, string Title, bool Required)[]
        {
            ("identity", "CNIC (front and back)", true),
            ("licence", "Driving licence", true),
            ("bike", "Vehicle registration book", true),
            ("photo", "Rider photo", false)
        })
        {
            if (rows.Any(r => r.Kind == stock.Kind)) continue;
            rows.Add(new DocRule { Kind = stock.Kind, Title = stock.Title, AppUpload = true, Required = stock.Required });
        }
        return rows;
    }

    public static void SaveDocumentRules(List<DocRule> rows) =>
        File.WriteAllText(Path.Combine(Folder, "documents.json"), JsonSerializer.Serialize(rows, Json));

    public static bool UploadInApp(string kind)
    {
        var rule = DocumentRules().FirstOrDefault(r => r.Kind == kind);
        return rule is { AppUpload: true, Custom: false };
    }

    public static List<OfficeNote> Notes()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "notices.json");
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<List<OfficeNote>>(File.ReadAllText(path), Json) ?? [];
    }

    public static void SaveNotes(List<OfficeNote> rows) =>
        File.WriteAllText(Path.Combine(Folder, "notices.json"), JsonSerializer.Serialize(rows, Json));

    public static Dictionary<string, CustomerDesk> CustomerDesks()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "customers.json");
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<Dictionary<string, CustomerDesk>>(File.ReadAllText(path), Json) ?? [];
    }

    public static void SaveCustomerDesks(Dictionary<string, CustomerDesk> rows) =>
        File.WriteAllText(Path.Combine(Folder, "customers.json"), JsonSerializer.Serialize(rows, Json));
}

public static partial class AdminEndpoints
{
    // Seeded development and device-test riders stay editable until the office sets Review to Approved.
    internal static bool OfficeLocked(Rider rider) =>
        rider.Review is "Approved" or "Suspended" or "Blocked" or "Closed"
        || (rider.Approved && rider.Review is not ("Approved (development)" or "Testing"));

    static string RevealCustomer(HttpContext ctx, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        if (!value.StartsWith("CfDJ8", StringComparison.Ordinal)) return value;
        try
        {
            return ctx.RequestServices.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("customer-account-details-v1").Unprotect(value);
        }
        catch (Exception) { return ""; }
    }

    static string PrettyCnic(string? value)
    {
        var digits = new string((value ?? "").Where(char.IsDigit).ToArray());
        return digits.Length == 13 ? $"{digits[..5]}-{digits[5..12]}-{digits[12]}" : value ?? "";
    }

    static string CleanHtml(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        if (html.Length > 200_000) html = html[..200_000];
        html = PromoteStyles(html);
        html = Regex.Replace(html, @"<!--\[if[\s\S]*?<!\[endif\]-->", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"<\s*(script|iframe|object|embed|form|meta|link|style)\b[^>]*>[\s\S]*?<\s*/\s*\1\s*>", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"<\s*(script|iframe|object|embed|form|meta|link)\b[^>]*\/?\s*>", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"\s+on[a-z]+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"javascript\s*:", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"\s*mso-[^:;""']+\s*:[^;""']*;?", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"style\s*=\s*(""[^""]*""|'[^']*')", m =>
        {
            var body = m.Groups[1].Value;
            var safe = SafeCss(body[1..^1]);
            return safe.Length == 0 ? "" : "style=\"" + safe + "\"";
        }, RegexOptions.IgnoreCase);
        return html;
    }

    static string PromoteStyles(string html)
    {
        var classRules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var tagRules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match block in Regex.Matches(html, @"<style[^>]*>([\s\S]*?)</style>", RegexOptions.IgnoreCase))
        {
            var css = Regex.Replace(block.Groups[1].Value, @"/\*[\s\S]*?\*/", "");
            foreach (Match rule in Regex.Matches(css, @"([^{}]+)\{([^{}]+)\}"))
            {
                var decl = SafeCss(rule.Groups[2].Value);
                if (decl.Length == 0) continue;
                foreach (var raw in rule.Groups[1].Value.Split(','))
                {
                    var sel = raw.Trim();
                    if (sel.Length == 0 || sel.Contains(' ') || sel.Contains('>') || sel.Contains(':') || sel.Contains('#')) continue;
                    if (sel.StartsWith('.')) classRules[sel[1..]] = MergeCss(classRules.GetValueOrDefault(sel[1..]), decl);
                    else if (sel.All(char.IsLetter)) tagRules[sel] = MergeCss(tagRules.GetValueOrDefault(sel), decl);
                }
            }
        }
        if (classRules.Count == 0 && tagRules.Count == 0) return html;
        return Regex.Replace(html, @"<([a-z0-9]+)(\s[^>]*)?>", m =>
        {
            var tag = m.Groups[1].Value;
            var attrs = m.Groups[2].Value ?? "";
            var extra = tagRules.GetValueOrDefault(tag) ?? "";
            var cls = Regex.Match(attrs, @"class\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
            if (cls.Success)
                foreach (var name in cls.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    if (classRules.TryGetValue(name, out var decl)) extra = MergeCss(extra, decl);
            if (extra.Length == 0) return m.Value;
            var own = Regex.Match(attrs, @"style\s*=\s*([""'])([\s\S]*?)\1", RegexOptions.IgnoreCase);
            var style = own.Success ? MergeCss(extra, SafeCss(own.Groups[2].Value)) : extra;
            attrs = Regex.Replace(attrs, @"\sstyle\s*=\s*([""'])[\s\S]*?\1", "", RegexOptions.IgnoreCase);
            return $"<{tag}{attrs} style=\"{style}\">";
        }, RegexOptions.IgnoreCase);
    }

    static string MergeCss(string? left, string? right) => (left ?? "") + (right ?? "");

    static string SafeCss(string body)
    {
        var keep = new StringBuilder();
        foreach (var part in body.Split(';'))
        {
            var cut = part.IndexOf(':');
            if (cut < 1) continue;
            var prop = part[..cut].Trim().ToLowerInvariant();
            var val = part[(cut + 1)..].Trim();
            if (val.Length is 0 or > 80) continue;
            if (val.Contains("url", StringComparison.OrdinalIgnoreCase) || val.Contains("expression", StringComparison.OrdinalIgnoreCase) || val.Contains("javascript", StringComparison.OrdinalIgnoreCase)) continue;
            if (prop is "color" or "background-color" or "background" or "font-weight" or "font-style" or "text-decoration" or "text-align" or "font-size" or "border" or "border-color" or "border-width" or "border-style" or "padding" or "width" or "vertical-align")
                keep.Append(prop).Append(':').Append(val).Append(';');
        }
        return keep.ToString();
    }

    static async Task<IResult> SaveCustomerProfile(Guid id, HttpContext ctx, RideDb db, IDataProtectionProvider protection)
    {
        if (!CanSeePerson(ctx, "customers")) return Results.Forbid();
        var person = await db.Set<Account>().FindAsync(id);
        if (person is not { Role: "Customer" }) throw new RuleError("Customer not found.", 404);
        var form = await ctx.Request.ReadFormAsync();
        person.Name = Rules.Required(form["name"], 80);
        var cred = await db.Set<CustomerCredential>().FindAsync(id);
        if (cred != null)
        {
            var protector = protection.CreateProtector("customer-account-details-v1");
            var email = form["email"].ToString().Trim();
            if (email.Length > 0)
            {
                if (email.Length > 120 || email.Contains(' ') || !email.Contains('@')) throw new RuleError("Enter a valid email.", 400);
                cred.Email = protector.Protect(email);
            }
            var cnic = new string(form["cnic"].ToString().Where(char.IsDigit).ToArray());
            if (cnic.Length > 0)
            {
                if (cnic.Length != 13) throw new RuleError("CNIC must be 13 digits.", 400);
                cred.Cnic = protector.Protect(cnic);
            }
        }
        var zone = form["zone"].ToString().Trim();
        if (zone.Length > 80) zone = zone[..80];
        var rank = form["rank"].ToString().Trim();
        var desks = SiteDesk.CustomerDesks();
        desks[id.ToString()] = new CustomerDesk { Zone = zone, Rank = rank is "Regular" or "Silver" or "Gold" ? rank : "" };
        SiteDesk.SaveCustomerDesks(desks);
        Audit(db, ctx.User, "Updated customer profile", id.ToString(), person.Name);
        return Results.Redirect("/admin/people/customers/" + id);
    }

    static async Task<IResult> SaveDocumentRules(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "riders")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        var apps = form["app"].Select(x => x ?? "").ToHashSet(StringComparer.Ordinal);
        var required = form["req"].Select(x => x ?? "").ToHashSet(StringComparer.Ordinal);
        var drops = form["drop"].Select(x => x ?? "").ToHashSet(StringComparer.Ordinal);
        var next = new List<DocRule>();
        foreach (var rule in SiteDesk.DocumentRules())
        {
            if (drops.Contains(rule.Kind)) continue;
            if (rule.Custom) { rule.AppUpload = false; rule.Required = required.Contains(rule.Kind); }
            else { rule.AppUpload = apps.Contains(rule.Kind); rule.Required = required.Contains(rule.Kind); }
            next.Add(rule);
        }
        var extra = form["extra"].ToString().Trim();
        if (extra.Length > 80) extra = extra[..80];
        if (extra.Length > 0)
            next.Add(new DocRule { Kind = "note-" + Guid.NewGuid().ToString("N")[..8], Title = extra, AppUpload = false, Required = true, Custom = true });
        SiteDesk.SaveDocumentRules(next);
        Audit(db, ctx.User, "Updated document rules", "documents", extra);
        return Results.Redirect(form["back"].ToString().StartsWith("/admin/rider-files", StringComparison.Ordinal) ? form["back"].ToString() : "/admin/rider-files");
    }

    static string DocumentRulesPanel(HttpContext ctx, IAntiforgery af, string back)
    {
        var rows = string.Concat(SiteDesk.DocumentRules().Select(rule =>
        {
            var mode = rule.AppUpload && !rule.Custom ? "<span class='badge green'>App upload</span>" : "<span class='badge amber'>Office only</span>";
            var app = rule.Custom ? "" : $"<label class=req><input type=checkbox name=app value='{E(rule.Kind)}'{(rule.AppUpload ? " checked" : "")}> Allow app upload</label>";
            var need = $"<label class=req><input type=checkbox name=req value='{E(rule.Kind)}'{(rule.Required ? " checked" : "")}> Required</label>";
            var drop = rule.Custom ? $"<label class=req><input type=checkbox name=drop value='{E(rule.Kind)}'> Remove</label>" : "";
            return $"<tr><td>{E(rule.Title)}</td><td>{mode}</td><td class=doc-rules>{app}{need}{drop}</td></tr>";
        }));
        return Panel("Required documents and app sync",
            "<p class=field-hint>Turn app upload off when the rider must bring the original to the office. Extra documents stay office-only so photos are not stored on the server.</p>" +
            Form("/admin/rider-files/documents", Token(ctx, af),
                Hidden("back", back) +
                "<div class=table-scroll><table class=desk-table><thead><tr><th>Document</th><th>Collection</th><th>Rule</th></tr></thead><tbody>" + rows + "</tbody></table></div>" +
                "<label>Add an office-only requirement<input name=extra maxlength=80 placeholder='Police character certificate'></label>",
                "Save document rules"));
    }

    static async Task<IResult> NoticePage(HttpContext ctx, IAntiforgery af)
    {
        if (!StaffAccess.Has(ctx.User, "settings")) return Results.Forbid();
        var token = Token(ctx, af);
        var rows = new StringBuilder();
        foreach (var note in SiteDesk.Notes().OrderByDescending(n => n.At))
        {
            rows.Append("<tr><td>" + Form("/admin/notices", token,
                Hidden("id", note.Id) + Hidden("op", "save") +
                $"<label>Message<input name=text maxlength=180 value='{E(note.Text)}'></label>" +
                $"<label class=req><input type=checkbox name=live{(note.Live ? " checked" : "")}> Show on rider and customer screens</label>",
                "Update") + "</td><td>" + (note.Live ? Badge("Live") : Badge("Hidden")) + "<br><small>" + E(note.At.AddHours(5).ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture)) + "</small></td><td>" +
                Form("/admin/notices", token, Hidden("id", note.Id) + Hidden("op", "delete"), "Delete", "danger") + "</td></tr>");
        }
        var table = rows.Length == 0 ? Empty("No screen messages", "Post a short note for fuel prices, maintenance or office hours.") :
            "<div class=table-scroll><table class=desk-table><thead><tr><th>Message</th><th>Status</th><th></th></tr></thead><tbody>" + rows + "</tbody></table></div>";
        var create = Panel("New screen message", Form("/admin/notices", token,
            Hidden("op", "save") + "<label>Short message<textarea name=text maxlength=180 rows=3 placeholder='Fuel prices changed. Fares are a little higher today.'></textarea></label>" +
            "<label class=req><input type=checkbox name=live checked> Show on rider and customer screens and send a phone alert</label>",
            "Post message"));
        return ConsolePage(ctx, "Screen messages", "A short note appears at the top of the rider and customer apps. Edit, hide or delete it here.",
            "<p class=crumb>Configuration / Screen messages</p>" + create + Panel("Posted messages", table));
    }

    static async Task<IResult> SaveNotice(HttpContext ctx, RideDb db, Push push)
    {
        if (!StaffAccess.Has(ctx.User, "settings")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        var notes = SiteDesk.Notes();
        var id = form["id"].ToString().Trim();
        var op = form["op"].ToString();
        if (op == "delete")
        {
            notes.RemoveAll(n => n.Id == id);
            SiteDesk.SaveNotes(notes);
            Audit(db, ctx.User, "Deleted screen message", id, "");
            return Results.Redirect("/admin/notices");
        }
        var text = form["text"].ToString().Trim().Replace("\r", " ").Replace("\n", " ");
        if (text.Length is 0 or > 180) throw new RuleError("Write a message of 1 to 180 characters.", 400);
        var live = form.ContainsKey("live");
        var row = notes.FirstOrDefault(n => n.Id == id);
        var changed = row == null || row.Text != text || row.Live != live;
        if (row == null)
        {
            row = new OfficeNote { Id = Guid.NewGuid().ToString("N") };
            notes.Add(row);
        }
        row.Text = text;
        row.Live = live;
        row.At = DateTime.UtcNow;
        SiteDesk.SaveNotes(notes);
        Audit(db, ctx.User, "Saved screen message", row.Id, text);
        if (live && changed)
        {
            try
            {
                var since = DateTime.UtcNow.AddDays(-120);
                var tokens = await db.Set<Device>().AsNoTracking().Where(d => d.Updated >= since).OrderByDescending(d => d.Updated).Select(d => d.Token).Take(40).ToListAsync();
                using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                foreach (var token in tokens.Distinct())
                {
                    try { await push.SendText(token, "Quetta Ride", text, budget.Token); }
                    catch (Exception) { break; }
                }
            }
            catch (Exception) { /* The note is saved even when phone alerts are not configured. */ }
        }
        return Results.Redirect("/admin/notices");
    }

    static async Task<IResult> AlertFeed(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "support") && !StaffAccess.Has(ctx.User, "bookings"))
            return Results.Json(new { count = 0, items = Array.Empty<object>() });
        var open = db.Set<Ticket>().AsNoTracking().Where(t => t.Status == "Open");
        var rows = await open.OrderByDescending(t => t.Created).Take(6)
            .Select(t => new { t.Message, t.Created }).ToListAsync();
        return Results.Json(new
        {
            count = await open.CountAsync(),
            items = rows.Select(t => new
            {
                title = t.Message.Length > 110 ? t.Message[..110] : t.Message,
                when = t.Created.AddHours(5).ToString("dd MMM HH:mm", CultureInfo.InvariantCulture),
                href = "/admin/support"
            })
        });
    }

    static async Task<IResult> LivePositions(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "bookings")) return Results.Forbid();
        var rows = await (from t in db.Set<Trip>().AsNoTracking()
                          join q in db.Set<Quote>().AsNoTracking() on t.QuoteId equals q.Id
                          join c in db.Set<Account>().AsNoTracking() on t.CustomerId equals c.Id
                          join rider in db.Set<Account>().AsNoTracking() on t.RiderId equals (Guid?)rider.Id into riders
                          from rider in riders.DefaultIfEmpty()
                          where t.State == "Searching" || t.State == "Assigned" || t.State == "Arrived" || t.State == "InProgress"
                          select new
                          {
                              t.Id, t.State, t.RiderId, q.Pickup, q.Destination, q.Fare, q.VehicleType,
                              q.PickLat, q.PickLng, q.DropLat, q.DropLng,
                              Customer = c.Name, CustomerId = c.Id, Rider = rider == null ? "" : rider.Name
                          }).ToListAsync();
        var ids = rows.Where(x => x.RiderId != null).Select(x => x.RiderId!.Value).Distinct().ToArray();
        var fixes = new Dictionary<Guid, Position>();
        if (ids.Length > 0)
        {
            foreach (var point in await db.Set<Position>().AsNoTracking().Where(p => ids.Contains(p.RiderId) && !p.Suspect).ToListAsync())
                if (!fixes.TryGetValue(point.RiderId, out var older) || point.Received > older.Received)
                    fixes[point.RiderId] = point;
        }
        return Results.Json(rows.Select(x =>
        {
            fixes.TryGetValue(x.RiderId ?? Guid.Empty, out var fix);
            return new
            {
                id = x.Id, code = x.Id.ToString("N")[..6].ToUpperInvariant(), state = x.State, vehicle = x.VehicleType, fare = x.Fare,
                customer = x.Customer, customerId = x.CustomerId, rider = x.Rider, riderId = x.RiderId,
                pickup = x.Pickup, drop = x.Destination,
                pickLat = x.PickLat, pickLng = x.PickLng, dropLat = x.DropLat, dropLng = x.DropLng,
                lat = fix?.Lat, lng = fix?.Lng, seen = fix?.Received
            };
        }));
    }
}

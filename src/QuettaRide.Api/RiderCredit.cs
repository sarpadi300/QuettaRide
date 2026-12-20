using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class CreditPolicy
{
    public int Id { get; set; } = 1;
    public long Limit { get; set; } = 10_000;
    public bool Enforce { get; set; }
}

public sealed class RiderCredit
{
    public Guid RiderId { get; set; }
    public long Balance { get; set; }
    public long Limit { get; set; }
    public DateTime? TrialEnd { get; set; }
}

public sealed class CreditEntry : Row
{
    public Guid RiderId { get; set; }
    public Guid? TripId { get; set; }
    public string Kind { get; set; } = "";
    public long Amount { get; set; }
    public long BalanceAfter { get; set; }
    public string Method { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Note { get; set; } = "";
    public string Admin { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.UtcNow;
}

public sealed class CompanyLedger : Row
{
    public Guid? RiderId { get; set; }
    public Guid? TripId { get; set; }
    public long Amount { get; set; }
    public string Note { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.UtcNow;
}

public sealed class TopUpRequest : Row
{
    public Guid RiderId { get; set; }
    public long Amount { get; set; }
    public string Method { get; set; } = "";
    public string Reference { get; set; } = "";
    public string State { get; set; } = "Pending";
    public string Note { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.UtcNow;
}

public static class RiderCredits
{
    public const string PostgresSchema = """
        CREATE TABLE IF NOT EXISTS "CreditPolicy" (
            "Id" integer PRIMARY KEY, "Limit" bigint NOT NULL, "Enforce" boolean NOT NULL);
        CREATE TABLE IF NOT EXISTS "RiderCredit" (
            "RiderId" uuid PRIMARY KEY REFERENCES "Account"("Id") ON DELETE RESTRICT,
            "Balance" bigint NOT NULL, "Limit" bigint NOT NULL, "TrialEnd" timestamp with time zone NULL);
        CREATE TABLE IF NOT EXISTS "CreditEntry" (
            "Id" uuid PRIMARY KEY, "RiderId" uuid NOT NULL REFERENCES "Account"("Id") ON DELETE RESTRICT,
            "TripId" uuid NULL, "Kind" text NOT NULL, "Amount" bigint NOT NULL, "BalanceAfter" bigint NOT NULL,
            "Method" text NOT NULL, "Reference" text NOT NULL, "Note" text NOT NULL, "Admin" text NOT NULL,
            "Created" timestamp with time zone NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CreditEntry_Trip_Kind" ON "CreditEntry" ("TripId","Kind") WHERE "TripId" IS NOT NULL;
        CREATE TABLE IF NOT EXISTS "CompanyLedger" (
            "Id" uuid PRIMARY KEY, "RiderId" uuid NULL, "TripId" uuid NULL, "Amount" bigint NOT NULL,
            "Note" text NOT NULL, "Created" timestamp with time zone NOT NULL);
        CREATE TABLE IF NOT EXISTS "TopUpRequest" (
            "Id" uuid PRIMARY KEY, "RiderId" uuid NOT NULL REFERENCES "Account"("Id") ON DELETE RESTRICT,
            "Amount" bigint NOT NULL, "Method" text NOT NULL, "Reference" text NOT NULL, "State" text NOT NULL,
            "Note" text NOT NULL, "Created" timestamp with time zone NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_TopUpRequest_Rider_Reference" ON "TopUpRequest" ("RiderId","Reference") WHERE "State" <> 'Rejected';
        """;

    public static string SqliteSchema => PostgresSchema
        .Replace("uuid", "TEXT", StringComparison.Ordinal)
        .Replace("bigint", "INTEGER", StringComparison.Ordinal)
        .Replace("boolean", "INTEGER", StringComparison.Ordinal)
        .Replace("timestamp with time zone", "TEXT", StringComparison.Ordinal);

    public static void Configure(ModelBuilder model)
    {
        model.Entity<CreditPolicy>().ToTable("CreditPolicy").HasKey(x => x.Id);
        model.Entity<CreditPolicy>().Property(x => x.Id).ValueGeneratedNever();
        var credit = model.Entity<RiderCredit>().ToTable("RiderCredit");
        credit.HasKey(x => x.RiderId);
        credit.HasOne<Account>().WithOne().HasForeignKey<RiderCredit>(x => x.RiderId).OnDelete(DeleteBehavior.Restrict);
        var entry = model.Entity<CreditEntry>().ToTable("CreditEntry");
        entry.HasOne<Account>().WithMany().HasForeignKey(x => x.RiderId).OnDelete(DeleteBehavior.Restrict);
        entry.HasIndex(x => new { x.TripId, x.Kind }).IsUnique().HasFilter("\"TripId\" IS NOT NULL");
        model.Entity<CompanyLedger>().ToTable("CompanyLedger");
        var top = model.Entity<TopUpRequest>().ToTable("TopUpRequest");
        top.HasOne<Account>().WithMany().HasForeignKey(x => x.RiderId).OnDelete(DeleteBehavior.Restrict);
        top.HasIndex(x => new { x.RiderId, x.Reference }).IsUnique().HasFilter("\"State\" <> 'Rejected'");
    }

    public static async Task<CreditPolicy> Policy(RideDb db)
    {
        var row = await db.Set<CreditPolicy>().FindAsync(1);
        if (row != null) return row;
        row = new CreditPolicy { Id = 1 };
        db.Add(row);
        return row;
    }

    static async Task<CreditPolicy> ReadPolicy(RideDb db) =>
        await db.Set<CreditPolicy>().FindAsync(1) ?? new CreditPolicy();

    public static async Task<RiderCredit> Account(RideDb db, Guid riderId)
    {
        var row = await db.Set<RiderCredit>().FindAsync(riderId);
        if (row != null) return row;
        row = new RiderCredit { RiderId = riderId };
        db.Add(row);
        return row;
    }

    public static bool OnTrial(RiderCredit row) => row.TrialEnd is DateTime end && end > DateTime.UtcNow;

    public static long Grace(RiderCredit row, CreditPolicy policy) => row.Limit > 0 ? row.Limit : policy.Limit;

    public static bool Exhausted(RiderCredit row, CreditPolicy policy) =>
        !OnTrial(row) && row.Balance <= -Grace(row, policy);

    public static async Task<string?> BlockMessage(RideDb db, Guid riderId)
    {
        var policy = await ReadPolicy(db);
        if (!policy.Enforce) return null;
        var row = await db.Set<RiderCredit>().FindAsync(riderId);
        if (row == null || !Exhausted(row, policy)) return null;
        return "Credit finished (" + Rules.Pkr(row.Balance) + "). Send money to take rides. This is not your ride money.";
    }

    public static async Task<HashSet<Guid>> BlockedIds(RideDb db, IReadOnlyCollection<Guid> riders)
    {
        var policy = await ReadPolicy(db);
        if (!policy.Enforce || riders.Count == 0) return [];
        var rows = await db.Set<RiderCredit>().Where(x => riders.Contains(x.RiderId)).ToListAsync();
        return rows.Where(x => Exhausted(x, policy)).Select(x => x.RiderId).ToHashSet();
    }

    public static async Task Charge(RideDb db, Guid riderId, Guid tripId, long commissionPaisa)
    {
        if (commissionPaisa <= 0) return;
        if (await db.Set<CreditEntry>().AnyAsync(x => x.TripId == tripId && (x.Kind == "Commission" || x.Kind == "Trial"))) return;
        var wallet = await Account(db, riderId);
        if (OnTrial(wallet))
        {
            db.Add(new CreditEntry
            {
                RiderId = riderId, TripId = tripId, Kind = "Trial", Amount = 0, BalanceAfter = wallet.Balance,
                Method = "Trial", Note = "Commission waived during free trial. Rider earnings are unchanged.",
                Created = DateTime.UtcNow
            });
            return;
        }
        wallet.Balance -= commissionPaisa;
        db.Add(new CreditEntry
        {
            RiderId = riderId, TripId = tripId, Kind = "Commission", Amount = -commissionPaisa, BalanceAfter = wallet.Balance,
            Method = "Auto", Note = "Company commission taken from rider credit. Not rider earnings.",
            Created = DateTime.UtcNow
        });
        db.Add(new CompanyLedger
        {
            RiderId = riderId, TripId = tripId, Amount = commissionPaisa,
            Note = "Commission earned from a completed ride", Created = DateTime.UtcNow
        });
    }

    public static async Task Restore(RideDb db, Guid riderId, long amount, string admin, string note)
    {
        if (amount == 0) return;
        var wallet = await Account(db, riderId);
        wallet.Balance += amount;
        db.Add(new CreditEntry
        {
            RiderId = riderId, Kind = "Settle", Amount = amount, BalanceAfter = wallet.Balance,
            Method = "Cash book", Note = note, Admin = admin, Created = DateTime.UtcNow
        });
    }

    public static void Map(RouteGroupBuilder partners)
    {
        partners.MapGet("/credit", async (ClaimsPrincipal user, RideDb db) =>
        {
            var policy = await ReadPolicy(db);
            var wallet = await db.Set<RiderCredit>().FindAsync(user.Id()) ?? new RiderCredit { RiderId = user.Id() };
            var settings = await ManualPayments.Settings(db);
            var channels = await db.Set<RideChannels>().FindAsync(1);
            var pending = await db.Set<TopUpRequest>().Where(x => x.RiderId == user.Id())
                .OrderByDescending(x => x.Created).Take(8)
                .Select(x => new { x.Amount, x.Method, x.Reference, x.State, x.Created }).ToListAsync();
            bool trial = OnTrial(wallet);
            long limit = Grace(wallet, policy);
            bool blocked = policy.Enforce && Exhausted(wallet, policy);
            return new
            {
                balance = wallet.Balance, limit, trial, trialEnd = wallet.TrialEnd, blocked,
                message = blocked ? "Credit finished. Send money, then write the transaction number. This is not your ride money." : trial ? "Free trial. You can take rides." : "",
                jazzCash = settings.JazzCash.Length > 0 ? settings.JazzCash : channels?.JazzCash ?? "",
                easypaisa = settings.Easypaisa.Length > 0 ? settings.Easypaisa : channels?.Easypaisa ?? "",
                bank = channels?.Bank ?? "",
                pending
            };
        });
        partners.MapPost("/credit/topup", async (TopUpInput input, ClaimsPrincipal user, RideDb db) =>
        {
            if (input.Amount is <= 0 or > 10_000_000) throw new RuleError("Enter an amount up to PKR 100,000.", 400);
            var method = input.Method is "Easypaisa" or "Bank" or "JazzCash" ? input.Method : throw new RuleError("Choose EasyPaisa, JazzCash or Bank.", 400);
            var reference = Rules.Required(input.Reference, 80).ToUpperInvariant();
            var existing = await db.Set<TopUpRequest>().SingleOrDefaultAsync(x => x.RiderId == user.Id() && x.Reference == reference && x.State != "Rejected");
            if (existing != null)
            {
                if (existing.Amount != input.Amount || existing.Method != method) throw new RuleError("That transaction ID was already used.");
                return Results.Ok(new { existing.Id, existing.State });
            }
            var row = new TopUpRequest { RiderId = user.Id(), Amount = input.Amount, Method = method, Reference = reference };
            db.Add(row);
            return Results.Ok(new { row.Id, row.State });
        });
    }

    public static async Task<string> AdminBody(RideDb db, string token, IReadOnlyList<(Guid Id, string Name, long Collected, long Due)> collections)
    {
        var policy = await ReadPolicy(db);
        long pool = await db.Set<CompanyLedger>().SumAsync(x => (long?)x.Amount) ?? 0;
        var credits = await db.Set<RiderCredit>().ToListAsync();
        var pending = await db.Set<TopUpRequest>().Where(x => x.State == "Pending").OrderBy(x => x.Created).Take(40)
            .Select(x => new { x.Id, x.RiderId, x.Amount, x.Method, x.Reference }).ToListAsync();
        var waiting = pending.Select(x => new TopRow(x.Id, x.RiderId, x.Amount, x.Method, x.Reference)).ToList();
        var ids = collections.Select(x => x.Id).Concat(credits.Select(x => x.RiderId)).Concat(waiting.Select(x => x.RiderId)).Distinct().ToList();
        var names = await db.Set<Account>().Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, a.Name, a.Phone }).ToListAsync();
        var rides = await db.Set<Rider>().Where(r => ids.Contains(r.AccountId)).Select(r => new { r.AccountId, r.VehicleType, r.Plate }).ToListAsync();
        string Title(Guid id, string fallback)
        {
            var person = names.FirstOrDefault(x => x.Id == id);
            var ride = rides.FirstOrDefault(x => x.AccountId == id);
            string name = person?.Name is { Length: > 0 } known ? known : fallback;
            string plate = string.IsNullOrWhiteSpace(ride?.Plate) ? id.ToString()[..8] : ride!.Plate;
            string vehicle = string.IsNullOrWhiteSpace(ride?.VehicleType) ? "Bike" : ride!.VehicleType;
            return name + " (ID: " + plate + " · " + vehicle + ")";
        }
        var html = new StringBuilder();
        html.Append("<div class=cash-desk>");
        html.Append("<p class=cash-note>Do not add these numbers. The green card is company commission. Credit is the rider's prepaid account. Collected cash is the customer's money.</p>");
        html.Append("<div class=cash-kpis>");
        html.Append("<article class=cash-pool><span class=cash-ico>" + Mark("wallet") + "</span><div><p>Company earned commission pool</p><strong>" + H(Rules.Pkr(pool)) + "</strong><small>Available to withdraw or re-issue as rider credit</small></div></article>");
        html.Append("<article class=cash-kpi><span class='cash-ico amber'>" + Mark("clock") + "</span><div><p>Pending top-up requests</p><strong>" + waiting.Count + (waiting.Count == 1 ? " request" : " requests") + "</strong><small>EasyPaisa and bank receipts waiting</small></div></article>");
        html.Append("<article class=cash-kpi><span class='cash-ico blue'>" + Mark("card") + "</span><div><p>Global negative credit threshold</p><strong>" + H(Rules.Pkr(policy.Limit)) + "</strong><small>Maximum overdraft allowed</small>");
        html.Append("<details class=limit-edit><summary>Edit limit</summary>");
        html.Append("<form action='/admin/finance/policy' method=post class=cash-form>" + token);
        html.Append("<label>Default grace (PKR)<input required type=number name=limit min=0 max=100000 step=1 value='" + (policy.Limit / 100) + "'></label>");
        html.Append("<label class=check><input type=checkbox name=enforce" + (policy.Enforce ? " checked" : "") + "> Block riders when credit is used up</label>");
        html.Append("<button type=submit>Save limit</button></form></details></div></article></div>");

        var debit = credits.Where(x => Exhausted(x, policy)).OrderBy(x => x.Balance).ToList();
        html.Append("<article class=settle-card><h2>Riders who used up credit</h2>");
        if (debit.Count == 0) html.Append("<p class=cash-help>No rider has used up the credit.</p>");
        else
        {
            html.Append("<table class=cash-table><thead><tr><th>Rider</th><th>Credit left</th><th>Limit</th><th>Trial</th><th>Status</th></tr></thead><tbody>");
            foreach (var row in debit)
            {
                bool locked = policy.Enforce;
                html.Append("<tr><td>" + H(Title(row.RiderId, row.RiderId.ToString()[..8])) + "</td><td>" + H(Money(row.Balance)) + "</td><td>" + H(Rules.Pkr(Grace(row, policy))) + "</td><td>" + (OnTrial(row) ? "Active" : "No") + "</td><td><span class='pill bad'>" + (locked ? "Locked" : "Debit") + "</span></td></tr>");
            }
            html.Append("</tbody></table>");
            if (!policy.Enforce) html.Append("<p class=cash-help>Blocking is off. These riders are listed, but they can still take rides until you turn blocking on.</p>");
        }
        html.Append("</article>");

        var seen = new HashSet<Guid>();
        foreach (var row in collections)
        {
            seen.Add(row.Id);
            html.Append(RiderCard(token, row.Id, Title(row.Id, row.Name), row.Collected, row.Due, credits.FirstOrDefault(x => x.RiderId == row.Id), policy, true, waiting.Where(x => x.RiderId == row.Id).ToList()));
        }
        foreach (var id in ids.Where(x => !seen.Contains(x)))
            html.Append(RiderCard(token, id, Title(id, id.ToString()[..8]), 0, 0, credits.FirstOrDefault(x => x.RiderId == id), policy, false, waiting.Where(x => x.RiderId == id).ToList()));
        if (ids.Count == 0)
            html.Append("<article class=settle-card><p class=cash-help>No fare collections yet. Completed rides will appear here by rider.</p></article>");
        html.Append("</div>");
        return html.ToString();
    }

    static string RiderCard(string token, Guid id, string title, long collected, long due, RiderCredit? credit, CreditPolicy policy, bool includeSettle, IReadOnlyList<TopRow> tops)
    {
        long balance = credit?.Balance ?? 0;
        bool trial = credit != null && OnTrial(credit);
        bool exhausted = credit != null && Exhausted(credit, policy);
        bool locked = policy.Enforce && exhausted;
        string safe = id.ToString("N");
        var html = new StringBuilder();
        html.Append("<article class=settle-card><h2>Rider settlement — " + H(title) + "</h2><div class=settle-grid>");
        html.Append("<div><p class=live-label>Live metrics</p><dl class=live-metrics>");
        html.Append("<div><dt>Collected cash</dt><dd>" + H(Rules.Pkr(collected)) + "</dd></div>");
        html.Append("<div><dt>Credit left</dt><dd>" + H(Money(balance)));
        if (exhausted) html.Append(" <span class='pill bad'>Credit limit exceeded</span>");
        html.Append("</dd></div>");
        html.Append("<div><dt>Grace limit</dt><dd>" + H(Rules.Pkr(credit == null ? policy.Limit : Grace(credit, policy))) + "</dd></div>");
        html.Append("<div><dt>Trial</dt><dd><span class='pill " + (trial ? "ok" : "muted") + "'>" + (trial ? "Active until " + credit!.TrialEnd!.Value.AddHours(5).ToString("yyyy-MM-dd") : "No active trial") + "</span></dd></div>");
        html.Append("<div><dt>Status</dt><dd><span class='pill " + (locked || exhausted ? "bad" : "ok") + "'>" + (locked ? "Locked" : exhausted ? "Debit" : "Open") + "</span></dd></div>");
        html.Append("</dl>");
        html.Append("<form action='/admin/finance/grace' method=post class='cash-form slim'>" + token + "<input type=hidden name=rider value='" + id + "'>");
        html.Append("<label>This rider's limit (PKR, 0 uses the global limit)<input required type=number name=limit min=0 max=100000 step=1 value='" + ((credit?.Limit ?? 0) / 100) + "'></label>");
        html.Append("<button type=submit>Save limit</button></form></div>");

        html.Append("<div class=cash-tabs>");
        html.Append("<input class=t-pay type=radio name='view-" + safe + "' id='pay-" + safe + "' checked>");
        html.Append("<input class=t-top type=radio name='view-" + safe + "' id='top-" + safe + "'>");
        html.Append("<div class=cash-tabbar><label class=for-pay for='pay-" + safe + "'>Add credit and settle</label><label class=for-top for='top-" + safe + "'>Top-up requests (" + tops.Count + ")</label></div>");
        html.Append("<div class=t-pay-panel>");
        if (includeSettle)
        {
            html.Append("<form action='/admin/settle' method=post class='cash-form settle-book'>" + token);
            html.Append("<input type=hidden name=rider value='" + id + "'><input type=hidden name=operation value='" + Guid.NewGuid() + "'>");
            html.Append("<p class=cash-help>Cash the rider handed the office. Type the amount in paisa (100 paisa = PKR 1). Due now: <b>" + H(Rules.Pkr(due)) + "</b>. This puts the same amount back on credit. Do not also add credit for this cash.</p>");
            html.Append("<div class=pay-grid>");
            html.Append("<label>Amount (paisa)<input required type=number name=amount" + (due > 0 ? " value='" + due + "'" : "") + "></label>");
            html.Append("<label>Receipt note<input required name=reason maxlength=160 placeholder='Cash receipt'></label>");
            html.Append("<button type=submit>Record cash settlement</button></div></form>");
        }
        html.Append("<form action='/admin/finance/credit' method=post class=cash-form>" + token + "<input type=hidden name=rider value='" + id + "'>");
        html.Append("<div class=pay-grid>");
        html.Append("<label>Amount (PKR)<input required type=number name=amount min=1 max=100000 step=0.01 placeholder='Enter amount'></label>");
        html.Append("<label>Payment source<select name=method><option>Easypaisa</option><option>JazzCash</option><option>Bank</option><option>Company pool</option></select></label>");
        html.Append("<label class=span-2>Transaction ID / reference<input required name=reference maxlength=80 placeholder='e.g. EP-1029481 or cash receipt'></label>");
        html.Append("<button class=navy type=submit>Add credit</button></div></form></div>");
        html.Append("<div class=t-top-panel>");
        if (tops.Count == 0) html.Append("<p class=cash-help>No top-up is waiting for this rider.</p>");
        foreach (var row in tops)
        {
            html.Append("<div class=top-row><div><b>" + H(Rules.Pkr(row.Amount)) + "</b><span>" + H(row.Method) + " · " + H(row.Reference) + "</span></div>");
            html.Append("<form action='/admin/finance/topup/" + row.Id + "' method=post>" + token + "<input type=hidden name=decision value=Approve><button class=ok type=submit>Approve</button></form>");
            html.Append("<form action='/admin/finance/topup/" + row.Id + "' method=post>" + token + "<input type=hidden name=decision value=Reject><button class=ghost type=submit>Reject</button></form></div>");
        }
        html.Append("</div></div></div>");
        html.Append("<div class=trial-strip><h3>Grant free trial</h3>");
        html.Append("<form action='/admin/finance/trial' method=post class='cash-form trial-form'>" + token + "<input type=hidden name=rider value='" + id + "'>");
        html.Append("<label>Unit<select name=unit><option>Days</option><option>Weeks</option><option selected>Months</option></select></label>");
        html.Append("<label>Duration<input required type=number name=duration min=1 max=36 step=1 value=1></label>");
        html.Append("<label>Notes<input name=notes maxlength=160 placeholder='Special promotion trial'></label>");
        html.Append("<button class=ok type=submit>Activate free trial</button></form></div></article>");
        return html.ToString();
    }

    static string Money(long paisa) => paisa < 0 ? "-" + Rules.Pkr(-paisa) : Rules.Pkr(paisa);

    static string Mark(string name) => name switch
    {
        "clock" => "<svg aria-hidden='true' width='20' height='20' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8'><circle cx='12' cy='12' r='8'/><path d='M12 7v5l3 2'/></svg>",
        "card" => "<svg aria-hidden='true' width='20' height='20' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8'><rect x='3' y='5' width='18' height='14' rx='2'/><path d='M3 10h18'/></svg>",
        _ => "<svg aria-hidden='true' width='20' height='20' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8'><path d='M20 8H5a2 2 0 0 1 0-4l11-2v6M4 8v10a2 2 0 0 0 2 2h14V8zM20 12h-5v4h5'/></svg>"
    };

    static string H(string? value) => System.Net.WebUtility.HtmlEncode(value ?? "");

    public static async Task SavePolicy(RideDb db, long limitPaisa, bool enforce)
    {
        if (limitPaisa is < 0 or > 10_000_000) throw new RuleError("Enter a grace limit up to PKR 100,000.", 400);
        var policy = await Policy(db);
        policy.Limit = limitPaisa;
        policy.Enforce = enforce;
    }

    public static async Task AddCredit(RideDb db, Guid riderId, long amount, string method, string reference, string admin)
    {
        if (amount is <= 0 or > 10_000_000) throw new RuleError("Enter an amount up to PKR 100,000.", 400);
        reference = Rules.Required(reference, 80);
        var wallet = await Account(db, riderId);
        bool pool = method.Equals("Company pool", StringComparison.OrdinalIgnoreCase);
        if (pool)
        {
            long have = await db.Set<CompanyLedger>().SumAsync(x => (long?)x.Amount) ?? 0;
            if (have < amount) throw new RuleError("The company commission pool does not have that much.", 409);
            db.Add(new CompanyLedger { RiderId = riderId, Amount = -amount, Note = "Issued as rider credit " + reference, Created = DateTime.UtcNow });
        }
        wallet.Balance += amount;
        db.Add(new CreditEntry
        {
            RiderId = riderId, Kind = pool ? "Pool" : "TopUp", Amount = amount, BalanceAfter = wallet.Balance,
            Method = method, Reference = reference, Note = "Credit added by " + admin, Admin = admin, Created = DateTime.UtcNow
        });
    }

    public static async Task GrantTrial(RideDb db, Guid riderId, string unit, int duration, string admin, string? notes = null)
    {
        if (duration is < 1 or > 36) throw new RuleError("Enter a trial length from 1 to 36.", 400);
        notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (notes is { Length: > 160 }) notes = notes[..160];
        var start = DateTime.UtcNow;
        DateTime end = unit.ToLowerInvariant() switch
        {
            "days" => start.AddDays(duration),
            "weeks" => start.AddDays(duration * 7),
            "months" => start.AddMonths(duration),
            _ => throw new RuleError("Choose days, weeks or months.", 400)
        };
        var wallet = await Account(db, riderId);
        wallet.TrialEnd = end;
        db.Add(new CreditEntry
        {
            RiderId = riderId, Kind = "Trial", Amount = 0, BalanceAfter = wallet.Balance, Method = "Trial",
            Note = "Granted " + duration + " " + unit + " by " + admin + (string.IsNullOrWhiteSpace(notes) ? "" : " · " + notes.Trim()), Admin = admin, Created = start
        });
    }

    public static async Task SetGrace(RideDb db, Guid riderId, long limitPaisa)
    {
        if (limitPaisa is < 0 or > 10_000_000) throw new RuleError("Enter a grace limit up to PKR 100,000.", 400);
        var wallet = await Account(db, riderId);
        wallet.Limit = limitPaisa;
    }

    public static async Task DecideTopUp(RideDb db, Guid id, string decision, string admin)
    {
        var row = await db.Set<TopUpRequest>().FindAsync(id) ?? throw new RuleError("Top-up request not found.", 404);
        if (row.State != "Pending") return;
        if (decision == "Approve")
        {
            await AddCredit(db, row.RiderId, row.Amount, row.Method, row.Reference, admin);
            row.State = "Approved";
            row.Note = "Approved by " + admin;
        }
        else if (decision == "Reject")
        {
            row.State = "Rejected";
            row.Note = "Rejected by " + admin;
        }
        else throw new RuleError("Choose approve or reject.", 400);
    }
}

public sealed record TopUpInput(long Amount, string Method, string Reference);
record TopRow(Guid Id, Guid RiderId, long Amount, string Method, string Reference);

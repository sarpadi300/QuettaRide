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
        return "Credit limit reached (" + Rules.Pkr(row.Balance) + "). Add credits via Bank or EasyPaisa to take rides. This is commission credit, not your ride earnings.";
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
                message = blocked ? "Credit limit reached. Send payment, then submit the transaction ID. This is not your ride earnings." : trial ? "Free trial is active. Commission is not taken from credit." : "",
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
        int pendingCount = await db.Set<TopUpRequest>().CountAsync(x => x.State == "Pending");
        var credits = await db.Set<RiderCredit>().ToListAsync();
        var ids = credits.Select(x => x.RiderId).ToList();
        var names = await db.Set<Account>().Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, a.Name, a.Phone }).ToListAsync();
        string Who(Guid id)
        {
            var row = names.FirstOrDefault(x => x.Id == id);
            return row == null ? id.ToString()[..8] : row.Name + " · " + row.Phone;
        }
        var html = new StringBuilder();
        html.Append("<p class=field-hint><b>Three different numbers. Do not add them together.</b> Rider earnings (fare minus commission) stay on the rider earnings screen and are not company money. Credit balance is the prepaid account company commission is taken from. Cash-book commission due is the older settlement book for the same rides. The green pool is company commission already taken from credit, not rider earnings.</p>");
        html.Append("<dl class=metrics>");
        html.Append("<div class='metric mint'><dt><span class=metric-label>Company earned commission</span></dt><dd>" + H(Rules.Pkr(pool)) + "</dd><p class=field-hint>Taken from rider credit. Not rider earnings.</p></div>");
        html.Append("<div class='metric amber'><dt><span class=metric-label>Pending top-ups</span></dt><dd>" + pendingCount + "</dd><p class=field-hint>EasyPaisa or bank receipts waiting for a match.</p></div>");
        html.Append("<div class='metric blue'><dt><span class=metric-label>Grace limit</span></dt><dd>" + H(Rules.Pkr(policy.Limit)) + "</dd><p class=field-hint>" + (policy.Enforce ? "Riders are blocked at this debit." : "Blocking is off. Debit riders are listed below.") + "</p></div>");
        html.Append("</dl>");
        html.Append("<section class=panel><h2>Credit limit</h2>");
        html.Append("<form action='/admin/finance/policy' method=post class=fields>" + token);
        html.Append("<label>Default grace (PKR)<input required type=number name=limit min=0 max=100000 step=1 value='" + (policy.Limit / 100) + "'></label>");
        html.Append("<label class=check><input type=checkbox name=enforce" + (policy.Enforce ? " checked" : "") + ">Block riders when credit is used up</label>");
        html.Append("<button type=submit>Save credit rule</button></form></section>");

        var debit = credits.Where(x => Exhausted(x, policy)).OrderBy(x => x.Balance).ToList();
        html.Append("<section class=panel><h2>Riders in debit</h2>");
        if (debit.Count == 0) html.Append("<p>No rider has used up the credit limit.</p>");
        else
        {
            html.Append("<table class=data><thead><tr><th>Rider</th><th>Credit balance</th><th>Limit</th><th>Trial</th></tr></thead><tbody>");
            foreach (var row in debit)
                html.Append("<tr><td>" + H(Who(row.RiderId)) + "</td><td>" + H(Rules.Pkr(row.Balance)) + "</td><td>" + H(Rules.Pkr(Grace(row, policy))) + "</td><td>" + (OnTrial(row) ? "Active" : "No") + "</td></tr>");
            html.Append("</tbody></table>");
        }
        html.Append("</section>");

        var waiting = await (from top in db.Set<TopUpRequest>()
                             join account in db.Set<Account>() on top.RiderId equals account.Id
                             where top.State == "Pending"
                             orderby top.Created
                             select new { top.Id, account.Name, account.Phone, top.Amount, top.Method, top.Reference }).Take(40).ToListAsync();
        if (waiting.Count > 0)
        {
            html.Append("<section class=panel><h2>Top-up requests</h2>");
            foreach (var row in waiting)
            {
                html.Append("<p><b>" + H(row.Name) + "</b> " + H(row.Phone) + " · " + H(Rules.Pkr(row.Amount)) + " · " + H(row.Method) + " · " + H(row.Reference) + "</p>");
                html.Append("<form action='/admin/finance/topup/" + row.Id + "' method=post class=fields>" + token);
                html.Append("<input type=hidden name=decision value=Approve><button type=submit>Approve and add credit</button></form>");
                html.Append("<form action='/admin/finance/topup/" + row.Id + "' method=post class=fields>" + token);
                html.Append("<input type=hidden name=decision value=Reject><button type=submit>Reject</button></form>");
            }
            html.Append("</section>");
        }

        html.Append("<section class=panel><h2>Rider collections and credit</h2><p class=field-hint>Collected cash is what the customer paid the rider. It is not company income. Commission due is the cash book. Credit balance is the prepaid commission account. A cash settlement restores that same amount of credit. Do not also add credit for the same cash.</p>");
        var seen = new HashSet<Guid>();
        foreach (var row in collections)
        {
            seen.Add(row.Id);
            var credit = credits.FirstOrDefault(x => x.RiderId == row.Id);
            html.Append(RiderCard(token, row.Id, row.Name, row.Collected, row.Due, credit, policy, includeSettle: true));
        }
        foreach (var credit in credits.Where(x => !seen.Contains(x.RiderId)))
            html.Append(RiderCard(token, credit.RiderId, Who(credit.RiderId), 0, 0, credit, policy, includeSettle: false));
        if (collections.Count == 0 && credits.Count == 0)
            html.Append("<p>No fare collections yet. Completed rides will appear here by rider.</p>");
        html.Append("</section>");
        return html.ToString();
    }

    static string RiderCard(string token, Guid id, string name, long collected, long due, RiderCredit? credit, CreditPolicy policy, bool includeSettle)
    {
        long balance = credit?.Balance ?? 0;
        bool trial = credit != null && OnTrial(credit);
        var html = new StringBuilder();
        html.Append("<article class=panel><h2>" + H(name) + "</h2><dl class=facts>");
        html.Append("<div><dt>Customer cash collected</dt><dd>" + H(Rules.Pkr(collected)) + "</dd></div>");
        html.Append("<div><dt>Cash-book commission due</dt><dd>" + H(Rules.Pkr(due)) + "</dd></div>");
        html.Append("<div><dt>Credit balance</dt><dd>" + H(Rules.Pkr(balance)) + "</dd></div>");
        html.Append("<div><dt>Trial</dt><dd>" + (trial ? "Active until " + credit!.TrialEnd!.Value.AddHours(5).ToString("yyyy-MM-dd") : "No active trial") + "</dd></div>");
        html.Append("</dl>");
        if (includeSettle)
        {
            html.Append("<form action='/admin/settle' method=post class=fields>" + token);
            html.Append("<input type=hidden name=rider value='" + id + "'><input type=hidden name=operation value='" + Guid.NewGuid() + "'>");
            html.Append("<label>Settle cash-book commission (paisa)<input required type=number name=amount></label>");
            html.Append("<label>Reference<input required name=reason maxlength=160></label>");
            html.Append("<button type=submit>Record settlement and restore credit</button></form>");
        }
        html.Append("<form action='/admin/finance/credit' method=post class=fields>" + token + "<input type=hidden name=rider value='" + id + "'>");
        html.Append("<label>Add credit (PKR)<input required type=number name=amount min=1 max=100000 step=1></label>");
        html.Append("<label>Source<select name=method><option>Easypaisa</option><option>Bank</option><option>JazzCash</option><option>Company pool</option></select></label>");
        html.Append("<label>Transaction ID<input required name=reference maxlength=80></label>");
        html.Append("<button type=submit>Add credit</button></form>");
        html.Append("<form action='/admin/finance/trial' method=post class=fields>" + token + "<input type=hidden name=rider value='" + id + "'>");
        html.Append("<label>Trial unit<select name=unit><option>Days</option><option>Weeks</option><option>Months</option></select></label>");
        html.Append("<label>Duration<input required type=number name=duration min=1 max=36 step=1 value=1></label>");
        html.Append("<button type=submit>Activate free trial</button></form>");
        html.Append("<form action='/admin/finance/grace' method=post class=fields>" + token + "<input type=hidden name=rider value='" + id + "'>");
        html.Append("<label>This rider's grace (PKR, 0 uses the default)<input required type=number name=limit min=0 max=100000 step=1 value='" + ((credit?.Limit ?? 0) / 100) + "'></label>");
        html.Append("<button type=submit>Save rider grace</button></form></article>");
        return html.ToString();
    }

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

    public static async Task GrantTrial(RideDb db, Guid riderId, string unit, int duration, string admin)
    {
        if (duration is < 1 or > 36) throw new RuleError("Enter a trial length from 1 to 36.", 400);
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
            Note = "Granted " + duration + " " + unit + " by " + admin, Admin = admin, Created = start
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

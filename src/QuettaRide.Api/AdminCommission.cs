using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static void MapCommission(RouteGroupBuilder admin)
    {
        var finance = admin.MapGroup("/commission")
            .RequireAuthorization(p => p.RequireAssertion(c => StaffAccess.Has(c.User,"finance")));
        finance.MapGet("", async (HttpContext ctx, IAntiforgery af, RideDb db, int? page) =>
        {
            var settings = await ManualPayments.Settings(db);
            var token = Token(ctx,af);
            var body = new StringBuilder();
            if (StaffAccess.Has(ctx.User,"settings"))
            {
                string Option(string value,string label) =>
                    $"<option value='{value}'{(settings.Mode==value?" selected":"")}>{label}</option>";
                body.Append(Panel("Commission policy",Form("/admin/commission/settings",token,
                    "<label>Commission mode<select name=mode>"+Option("Legacy","Trial — commission is off, no balance required")+
                    Option("Before","Commission starts — collect before the ride")+Option("After","Commission starts — collect after the ride")+"</select></label>"+
                    Input("limit","Block new rides at dues (PKR)","number",(settings.Limit/100m).ToString(CultureInfo.InvariantCulture),"min=1 max=100000 step=0.01")+
                    Input("jazzcash","City Ride JazzCash number",value:settings.JazzCash,attributes:"maxlength=20")+
                    Input("easypaisa","City Ride Easypaisa number",value:settings.Easypaisa,attributes:"maxlength=20")+
                    Check("riderJazzCash","Allow customers to pay riders via JazzCash",settings.RiderJazzCashEnabled)+
                    Check("riderEasypaisa","Allow customers to pay riders via Easypaisa",settings.RiderEasypaisaEnabled),
                    "Save commission policy")));
            }
            var index = Math.Clamp(page ?? 0,0,10000);
            var rows = await (from t in db.Set<CommissionTransfer>() join a in db.Set<Account>() on t.RiderId equals a.Id
                orderby t.State=="Pending" descending,t.Created descending,t.Id
                select new {t.Id,t.Mode,t.Method,t.Receiver,t.Amount,t.Reference,t.State,t.Reason,t.Created,a.Name})
                .Skip(index*30).Take(31).ToListAsync();
            foreach (var row in rows.Take(30))
            {
                var detail = $"<p>{E(row.Name)} · {E(Time(row.Created))} · {E(row.State)}</p>"+
                    $"<p>{E(row.Method)} · To {E(row.Receiver)} · Ref {E(row.Reference)} · Charge {E(row.Mode)}</p>"+
                    $"<p><a href='/admin/commission/slip/{row.Id}'>View payment slip</a></p>";
                if (row.State == "Pending")
                    detail += Form("/admin/commission/review/"+row.Id,token,
                        Hidden("decision","Approved")+Check("verified","I matched the amount and reference in the receiving account",false),
                        "Approve payment")+
                        Form("/admin/commission/review/"+row.Id,token,Hidden("decision","Rejected")+
                            Input("reason","Rejection reason",attributes:"maxlength=160 required"),"Reject slip");
                else if (row.Reason.Length > 0) detail += $"<p>{E(row.Reason)}</p>";
                body.Append(Panel(Rules.Pkr(row.Amount),detail));
            }
            if (rows.Count==0) body.Append(Empty("No payment slips","Rider submissions appear here for review."));
            if (index>0) body.Append($"<a href='/admin/commission?page={index-1}'>Previous</a> ");
            if (rows.Count>30) body.Append($"<a href='/admin/commission?page={index+1}'>Next</a>");
            return ConsolePage(ctx,"Rider commission","Manage manual transfers and verify rider payments.",body.ToString());
        });
        finance.MapPost("/settings", async (HttpContext ctx, RideDb db) =>
        {
            if (!StaffAccess.Has(ctx.User,"settings")) return Results.Forbid();
            var form = await ctx.Request.ReadFormAsync();
            string mode = form["mode"].ToString();
            if (mode is not ("Legacy" or "Before" or "After") ||
                !decimal.TryParse(form["limit"],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var limit) ||
                limit is < 1 or > 100_000 || decimal.Round(limit,2)!=limit)
                throw new RuleError("Select a commission mode and enter a valid dues limit in PKR.",400);
            var jazzCash = ManualPayments.Number(form["jazzcash"]);
            var easypaisa = ManualPayments.Number(form["easypaisa"]);
            if (mode != "Legacy" && jazzCash.Length==0 && easypaisa.Length==0)
                throw new RuleError("Enter at least one receiving number before enabling manual commission.",400);
            var settings = await db.Set<CommissionSettings>().FindAsync(1);
            if (settings==null) db.Add(settings=new());
            settings.Mode=mode;
            settings.Limit=(long)(limit*100);
            settings.JazzCash=jazzCash;
            settings.Easypaisa=easypaisa;
            settings.RiderJazzCashEnabled=form.ContainsKey("riderJazzCash");
            settings.RiderEasypaisaEnabled=form.ContainsKey("riderEasypaisa");
            Audit(db,ctx.User,"Commission policy updated","Commission",mode);
            return Results.Redirect("/admin/commission");
        });
        finance.MapGet("/slip/{id:guid}",async (Guid id,HttpContext ctx,RideDb db) =>
        {
            var slip = await db.Set<CommissionTransfer>().Where(t=>t.Id==id).Select(t=>t.Slip).SingleOrDefaultAsync();
            ctx.Response.Headers.CacheControl="no-store";
            return slip==null ? Results.NotFound() : Results.File(slip,"image/jpeg");
        });
        finance.MapPost("/review/{id:guid}", async (Guid id,HttpContext ctx,RideDb db) =>
        {
            var form = await ctx.Request.ReadFormAsync();
            var decision = form["decision"].ToString();
            if (decision is not ("Approved" or "Rejected")) throw new RuleError("Choose a review decision.",400);
            var transfer = await db.Set<CommissionTransfer>().FindAsync(id) ?? throw new RuleError("Slip unavailable.",404);
            if (transfer.State==decision) return Results.Redirect("/admin/commission");
            if (transfer.State!="Pending") throw new RuleError("This slip has already been reviewed.");
            if (decision=="Approved")
            {
                if (!form.ContainsKey("verified")) throw new RuleError("Match the transfer in the receiving account first.",400);
                if (transfer.Mode=="After")
                {
                    if (transfer.Amount > await ManualPayments.Due(db,transfer.RiderId))
                        throw new RuleError("This transfer exceeds the current dues. Resolve the difference before approving.");
                    db.Add(new Settlement { RiderId=transfer.RiderId, Amount=transfer.Amount, Operation="commission:"+id.ToString("N"),
                        Admin=ctx.User.Identity!.Name!, Reason=transfer.Method+" transfer "+transfer.Reference, Created=DateTime.UtcNow });
                }
            }
            else transfer.Reason=Rules.Required(form["reason"],160);
            transfer.State=decision;
            Audit(db,ctx.User,"Commission slip "+decision,id.ToString(),transfer.Reason.Length>0?transfer.Reason:transfer.Reference);
            return Results.Redirect("/admin/commission");
        });
    }
}

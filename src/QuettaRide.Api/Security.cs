using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace QuettaRide;

public sealed class RideAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, RideDb db)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options,logger,encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header=Request.Headers.Authorization.ToString();
        if(!header.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        var hash=Accounts.Hash(header[7..]);
        var account=await (from s in db.Set<Session>() join a in db.Set<Account>() on s.AccountId equals a.Id
            where s.AccessHash==hash && !s.Revoked && s.AccessUntil>DateTime.UtcNow && a.Enabled select new {a.Id,a.Role,s.AccessUntil}).SingleOrDefaultAsync();
        if(account==null) return AuthenticateResult.Fail("Session expired.");
        var identity=new ClaimsIdentity([new(ClaimTypes.NameIdentifier,account.Id.ToString()),new(ClaimTypes.Role,account.Role)],Scheme.Name);
        return AuthenticateResult.Success(new(new ClaimsPrincipal(identity),new AuthenticationProperties{ExpiresUtc=DateTime.SpecifyKind(account.AccessUntil,DateTimeKind.Utc)},Scheme.Name));
    }
}
public record TestSignIn(string Role, string Secret, string? Invite);
public record PhoneRequest(string Phone,string Role);
public record CodeRequest(Guid Challenge,string Code);
public record RefreshRequest(string Token);
public record SignInResult(string AccessToken,string RefreshToken,DateTime AccessUntil,Guid AccountId);
public sealed partial class Accounts(RideDb db, IConfiguration config, IHttpClientFactory http, IDataProtectionProvider protection)
{
    public const string CustomerPhone="+923000000001", PartnerPhone="+923000000002", OtherPartner="+923000000003", OtherCustomer="+923000000004";
    public static bool Synthetic(string phone)=>phone is CustomerPhone or OtherCustomer or PartnerPhone or OtherPartner;
    public static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    readonly IDataProtector codes=protection.CreateProtector("phone-challenge-v1");

    public async Task<IResult> TestSignIn(TestSignIn req)
    {
        if (req.Role is not ("Customer" or "Partner") || req.Secret is not { Length: 64 } || !req.Secret.All(Uri.IsHexDigit))
            throw new RuleError("Invalid test device.", 400);
        var expected = PilotGuest.BindingKey(config, req.Role, req.Invite);
        var device = TestDevice.Identify(req.Role, req.Secret);
        // WriteFilter wraps enrollment and session issuance in one SQLite transaction.
        var deviceId = device.Id.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO PilotInviteUse (InviteHash, DeviceId) VALUES ({expected}, {deviceId}) ON CONFLICT(InviteHash) DO NOTHING");
        var boundDevice = await db.Database.SqlQuery<string>($"SELECT DeviceId AS Value FROM PilotInviteUse WHERE InviteHash = {expected}").SingleAsync();
        if (boundDevice != deviceId)
            throw new RuleError("This invitation is already linked to another test phone.", 403);
        var account = await db.Set<Account>().FindAsync(device.Id);
        if (account == null)
        {
            account = new Account { Id = device.Id, Phone = device.Number, Role = req.Role, Name = (req.Role == "Partner" ? "Test rider " : "Test customer ") + device.Number[^4..] };
            db.Add(account);
            if (req.Role == "Partner") db.Add(new Rider { AccountId = device.Id, Approved = true, Review = "Testing", Plate = "TEST-" + device.Number[^4..] });
        }
        if (!account.Enabled) throw new RuleError("Account disabled.", 403);
        return await ReplaceSession(device.Id);
    }

    public async Task<IResult> Request(PhoneRequest req)
    {
        if (config.GetValue<bool>("Testing:Devices")) throw new RuleError("Use your device test sign-in.", 400);
        var phone=Rules.Phone(req.Phone);
        if(req.Role is not ("Customer" or "Partner")) throw new RuleError("Unknown account type.",400);
        var demo=config.GetValue<bool>("Development:Simulation");
        if(demo && (!Synthetic(phone) || (req.Role=="Customer")!=(phone is CustomerPhone or OtherCustomer))) throw new RuleError("Choose a listed development account.",400);
        if(!demo && Synthetic(phone)) throw new RuleError("This number is reserved.",400);
        var now=DateTime.UtcNow;
        if(await db.Set<Challenge>().AnyAsync(x=>x.Phone==phone && x.Issued>now.AddSeconds(-45)) ||
           await db.Set<Challenge>().CountAsync(x=>x.Phone==phone && x.Issued>now.AddHours(-1))>=8)
            throw new RuleError("Please wait before requesting another code.",429);
        var code=RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        var row=new Challenge{Phone=phone,Role=req.Role,Issued=now,Expires=now.AddMinutes(4),Secret=codes.Protect(code)};
        await db.Set<Challenge>().Where(x=>x.Phone==phone && x.Role==req.Role && !x.Used).ExecuteUpdateAsync(p=>p.SetProperty(x=>x.Used,true));
        if(!demo)
        {
            var sid=config["Sms:AccountSid"];var token=config["Sms:AuthToken"];var from=config["Sms:From"];
            if(string.IsNullOrWhiteSpace(sid)||string.IsNullOrWhiteSpace(token)||string.IsNullOrWhiteSpace(from)) throw new RuleError("SMS delivery is unavailable.",503);
            using var msg=new HttpRequestMessage(HttpMethod.Post,$"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(sid)}/Messages.json");
            msg.Headers.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(Encoding.ASCII.GetBytes(sid+":"+token)));
            msg.Content=new FormUrlEncodedContent(new Dictionary<string,string>{{"To",phone},{"From",from},{"Body",$"Your City Ride code is {code}. Valid for 4 minutes."}});
            using var response=await http.CreateClient("providers").SendAsync(msg);
            if(!response.IsSuccessStatusCode) throw new RuleError("SMS delivery failed. Try again later.",503);
        }
        db.Add(row);return Results.Ok(new{challenge=row.Id,developmentCode=demo?code:null,expires=row.Expires});
    }
    public async Task<IResult> Verify(CodeRequest req)
    {
        var c=await db.Set<Challenge>().FindAsync(req.Challenge);
        if(CheckCode(c,req.Code) is IResult error)return error;
        return await SignIn(c!);
    }
    private IResult? CheckCode(Challenge? c,string code)
    {
        if(c==null||c.Used||c.Expires<=DateTime.UtcNow||c.Attempts>=5) return Results.Json(new{error="Request a new code."},statusCode:400);
        c.Attempts++;
        if(!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(codes.Unprotect(c.Secret)),Encoding.UTF8.GetBytes(code??"")))
            return Results.Json(new{error="Incorrect code."},statusCode:400);
        c.Used=true;return null;
    }
    private async Task<IResult> SignIn(Challenge c)
    {
        if(c.Role=="Partner" && !config.GetValue<bool>("Development:Simulation"))
            throw new RuleError("Sign in with your password. Use Sign up in the rider app, or ask the office to set one.",400);
        var a=await db.Set<Account>().SingleOrDefaultAsync(x=>x.Phone==c.Phone && x.Role==c.Role);
        if(a==null)
        {
            if(c.Role=="Customer" && !config.GetValue<bool>("Development:Simulation"))
                throw new RuleError("Use Sign up in the customer app to create an account.",400);
            await ServiceControls.Require(db,c.Role=="Partner"?"PartnerSignup":"CustomerSignup");
            a=new Account{Phone=c.Phone,Role=c.Role,Name=c.Role};db.Add(a);
            if(a.Role=="Partner") db.Add(new Rider{AccountId=a.Id});
        }
        if(!a.Enabled) throw new RuleError("Account disabled.",403);
        if(await db.Set<CustomerCredential>().AnyAsync(x=>x.AccountId==a.Id))
            throw new RuleError("Sign in with your password or use Forgot password.",400);
        return await ReplaceSession(a.Id);
    }
    async Task<IResult> ReplaceSession(Guid id)
    {
        await db.Set<Session>().Where(x => x.AccountId == id && !x.Revoked)
            .ExecuteUpdateAsync(p => p.SetProperty(x => x.Revoked, true));
        return Results.Ok(Issue(id));
    }
    public async Task<IResult> Close(Guid id,CodeRequest input,Rides rides){
        var account=(await db.Set<Account>().FindAsync(id))!;
        var challenge=await db.Set<Challenge>().FindAsync(input.Challenge);
        if(challenge?.Phone!=account.Phone||challenge.Role!=account.Role)throw new RuleError("Verify the account number first.",400);
        if(await rides.Current(id)!=null)throw new RuleError("Finish or cancel the active trip first.");
        if(await db.Set<CommuteDeparture>().AnyAsync(d=>d.State=="Scheduled"&&d.EndUtc>DateTime.UtcNow&&
            (d.RiderId==id||db.Set<CommuteSeat>().Any(s=>s.DepartureId==d.Id&&s.CustomerId==id&&s.Reserved))))
            throw new RuleError("Cancel your upcoming commute reservations or assigned departures before closing the account.");
        if(await Wallet.Available(db,id)!=0 || await db.Set<WalletEntry>().AnyAsync(x=>x.AccountId==id && x.State=="Pending"))
            throw new RuleError("Settle your wallet balance and pending transfers before closing this account.");
        if(CheckCode(challenge,input.Code) is IResult error)return error;
        await db.Set<Challenge>().Where(c=>c.Phone==account.Phone&&c.Role==account.Role&&c.Id!=challenge.Id).ExecuteDeleteAsync();
        challenge.Phone="closed-"+id.ToString("N");
        account.Enabled=false;account.Name="Closed account";account.Phone=challenge.Phone;
        await db.Set<CustomerCredential>().Where(x=>x.AccountId==id).ExecuteDeleteAsync();
        await db.Set<DeliveryBatch>().Where(b=>b.CustomerId==id).ExecuteDeleteAsync();
        await db.Set<Parcel>().Where(p=>db.Set<Trip>().Any(t=>t.Id==p.TripId&&t.CustomerId==id))
            .ExecuteUpdateAsync(p=>p.SetProperty(x=>x.RecipientName,"").SetProperty(x=>x.RecipientPhone,"")
                .SetProperty(x=>x.Description,"").SetProperty(x=>x.CodeCipher,(string?)null));
        await db.Set<Session>().Where(s=>s.AccountId==id).ExecuteDeleteAsync();
        await db.Set<Device>().Where(s=>s.AccountId==id).ExecuteDeleteAsync();
        await db.Set<Position>().Where(s=>s.RiderId==id).ExecuteDeleteAsync();
        await db.Set<Document>().Where(s=>s.RiderId==id).ExecuteDeleteAsync();
        if(await db.Set<Rider>().SingleOrDefaultAsync(r=>r.AccountId==id) is Rider rider){
            rider.Online=false;rider.Approved=false;rider.Plate="";rider.Reason="";rider.Review="Closed";
        }
        return Results.NoContent();
    }
    SignInResult Issue(Guid id)
    {
        var access=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var refresh=Convert.ToHexString(RandomNumberGenerator.GetBytes(48));
        var row=new Session{AccountId=id,AccessHash=Hash(access),RefreshHash=Hash(refresh),AccessUntil=DateTime.UtcNow.AddMinutes(15),RefreshUntil=DateTime.UtcNow.AddDays(14)};
        db.Add(row);return new(access,refresh,row.AccessUntil,id);
    }
    public async Task<IResult> Refresh(RefreshRequest req)
    {
        var hash=Hash(req.Token??"");
        var s=await db.Set<Session>().SingleOrDefaultAsync(x=>x.RefreshHash==hash);
        if(s==null||s.Revoked||s.RefreshUntil<=DateTime.UtcNow||!await db.Set<Account>().AnyAsync(x=>x.Id==s.AccountId&&x.Enabled)) return Results.Unauthorized();
        s.Revoked=true;return Results.Ok(Issue(s.AccountId));
    }
}

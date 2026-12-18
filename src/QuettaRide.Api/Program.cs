using System.Data;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using QuettaRide;

var builder=WebApplication.CreateBuilder(args);
var cfg=builder.Configuration;
var proxyAddress = cfg["ReverseProxy:TrustedAddress"];
if (!string.IsNullOrWhiteSpace(proxyAddress))
{
    var trustedProxy = System.Net.IPAddress.Parse(proxyAddress);
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
            | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
        options.KnownProxies.Add(trustedProxy);
    });
}
bool demo=cfg.GetValue<bool>("Development:Simulation");
bool localVpsAdmin=builder.Environment.IsDevelopment() && cfg.GetValue<bool>("Development:VpsAdmin");
if(localVpsAdmin && demo)throw new InvalidOperationException("The VPS admin profile requires simulation to be off.");
if(demo&&!builder.Environment.IsDevelopment())throw new InvalidOperationException("Simulation requires Development.");
var root=Path.GetFullPath(cfg["DataDirectory"]??Path.Combine(builder.Environment.ContentRootPath,".local"));
Directory.CreateDirectory(root);
builder.Services.AddDataProtection().SetApplicationName("QuettaRide").PersistKeysToFileSystem(Directory.CreateDirectory(Path.Combine(root,"keys")));
string? postgres=cfg.GetConnectionString("QRDB");
bool sqlite=demo&&!cfg.GetValue<bool>("Development:UsePostgres");
if(!sqlite&&new NpgsqlConnectionStringBuilder(postgres).Database!="QRDB")throw new InvalidOperationException("Expected database QRDB.");
builder.Services.AddDbContext<RideDb>(options=>{if(sqlite)options.UseSqlite($"Data Source={Path.Combine(root,"development.db")};Default Timeout=20;Foreign Keys=True");else options.UseNpgsql(postgres);});
builder.Services.AddIdentity<IdentityUser,IdentityRole>(o=>{o.Password.RequiredLength=12;o.Lockout.MaxFailedAccessAttempts=5;}).AddEntityFrameworkStores<RideDb>().AddDefaultTokenProviders();
builder.Services.AddScoped<IUserClaimsPrincipalFactory<IdentityUser>,StaffPrincipal>();
builder.Services.ConfigureApplicationCookie(o=>{
    o.LoginPath="/admin/login";
    o.AccessDeniedPath="/admin/access-denied";
    o.Cookie.Name="qr.ops";
    o.Cookie.SecurePolicy=demo?CookieSecurePolicy.SameAsRequest:CookieSecurePolicy.Always;
    o.ExpireTimeSpan=TimeSpan.FromHours(4);
    o.Cookie.SameSite=SameSiteMode.Strict;
});
builder.Services.Configure<SecurityStampValidatorOptions>(o=>o.ValidationInterval=TimeSpan.Zero);
builder.Services.AddAuthentication().AddScheme<AuthenticationSchemeOptions,RideAuth>("Ride",null);
builder.Services.AddAuthorization(o=>{foreach(var role in new[]{"Customer","Partner"})o.AddPolicy(role,p=>{p.AddAuthenticationSchemes("Ride");p.RequireRole(role);});o.AddPolicy("mobile",p=>{p.AddAuthenticationSchemes("Ride");p.RequireAuthenticatedUser();});});
builder.Services.AddAntiforgery();builder.Services.AddSignalR();
builder.Services.AddRateLimiter(o=>{o.RejectionStatusCode=429;o.AddPolicy("phone",ctx=>RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString()??"local",_=>new FixedWindowRateLimiterOptions{PermitLimit=30,Window=TimeSpan.FromMinutes(1)}));});
builder.Services.AddHttpClient("providers",o=>o.Timeout=TimeSpan.FromSeconds(12)).RemoveAllLoggers();
builder.Services.AddScoped<Rides>();builder.Services.AddScoped<Accounts>();
builder.Services.AddRateLimiter(o=>o.AddPolicy("shared-location",ctx=>RateLimitPartition.GetFixedWindowLimiter(
    ctx.Connection.RemoteIpAddress?.ToString()??"local",_=>new FixedWindowRateLimiterOptions{PermitLimit=120,Window=TimeSpan.FromMinutes(1)})));
builder.Services.AddRateLimiter(o=>o.AddFixedWindowLimiter("guest-codes", options=>
{
    options.PermitLimit = 120;
    options.Window = TimeSpan.FromMinutes(1);
}));
builder.Services.AddMemoryCache();builder.Services.AddScoped<PickupRoute>();
if(demo){builder.Services.AddScoped<IRoutes,LocalMaps>();builder.Services.AddScoped<IAddresses,LocalMaps>();}
else{builder.Services.AddScoped<IRoutes,GoogleMaps>();builder.Services.AddScoped<IAddresses,GoogleMaps>();}
if(!localVpsAdmin)builder.Services.AddHostedService<DispatchWorker>();
builder.Services.AddSingleton<Push>();
builder.WebHost.ConfigureKestrel(o=>o.Limits.MaxRequestBodySize=6_000_000);
var testingGateway = cfg.GetValue<bool>("Testing:Gateway");
var deviceTesting = demo && sqlite && cfg.GetValue<bool>("Testing:Devices");
if (testingGateway && !demo) TestingGateway.Configure(builder.Services);
var app=builder.Build();
if (deviceTesting)
{
    var invitationHashes = new[] { cfg["Testing:CustomerInviteHash"], cfg["Testing:RiderInviteHash"] };
    if (invitationHashes.Any(hash => hash is not { Length: 64 } || !hash.All(Uri.IsHexDigit)) ||
        string.Equals(invitationHashes[0], invitationHashes[1], StringComparison.OrdinalIgnoreCase) ||
        !DateTimeOffset.TryParse(cfg["Testing:EndsAt"], out var endsAt) || endsAt > DateTimeOffset.UtcNow.AddDays(7).AddMinutes(1))
        throw new InvalidOperationException("Device testing requires an expiring seven-day invitation.");
    app.Use(async (context, next) =>
    {
        if (DateTimeOffset.UtcNow >= endsAt) { context.Response.StatusCode = 410; return; }
        await next();
    });
}
if(args.Contains("--prepare")||args.Contains("--bootstrap")||args.Contains("--enroll-mfa")||args.Contains("--reset-staff-password")||demo){
    using var scope=app.Services.CreateScope();var db=scope.ServiceProvider.GetRequiredService<RideDb>();
    if(sqlite)await Setup.PrepareSimulation(db);
    else if(args.Contains("--prepare"))await db.Database.MigrateAsync();
    if(args.Contains("--prepare")||demo)await Setup.Seed(db,demo);
    if (deviceTesting)
        await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS PilotInviteUse (InviteHash TEXT PRIMARY KEY, DeviceId TEXT NOT NULL)");
    if(args.Contains("--bootstrap")){await Setup.Bootstrap(scope.ServiceProvider,cfg);return;}
    if(args.Contains("--reset-staff-password")){await Setup.ResetStaffPassword(scope.ServiceProvider,cfg);return;}
    if(args.Contains("--enroll-mfa")){await Setup.EnrollAuthenticator(scope.ServiceProvider,cfg);return;}
    if(args.Contains("--prepare"))return;
}
if (!string.IsNullOrWhiteSpace(proxyAddress)) app.UseForwardedHeaders();
app.Use(async(ctx,next)=>{
    ctx.Response.Headers["X-Request-Id"]=ctx.TraceIdentifier;
    ctx.Response.Headers.CacheControl="no-store";ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
    try{await next();}
    catch(RuleError e){ctx.Response.StatusCode=e.Status;await ctx.Response.WriteAsJsonAsync(new{error=e.Message});}
    catch(Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException){ctx.Response.StatusCode=400;await ctx.Response.WriteAsync("The form expired. Reload the page and try again.");}
    catch(DbUpdateException e) when(e.InnerException is PostgresException{SqlState:"23505"} or Microsoft.Data.Sqlite.SqliteException{SqliteErrorCode:19}){ctx.Response.StatusCode=409;await ctx.Response.WriteAsJsonAsync(new{error="Record changed. Reload and try again."});}
    catch(Exception e){app.Logger.LogError("Request {Trace} failed ({Type})",ctx.TraceIdentifier,e.GetType().Name);if(!ctx.Response.HasStarted){ctx.Response.StatusCode=500;await ctx.Response.WriteAsJsonAsync(new{error="Request failed. Please refresh.",reference=ctx.TraceIdentifier});}}
});
if(!app.Environment.IsDevelopment()){app.UseHsts();app.UseHttpsRedirection();}
if (testingGateway && !demo) app.MapReverseProxy();
else app.Map("/testing/{**rest}", () => Results.Json(new
{
    error = "The private test server is closed. Delete the Test app, install the live customer app from https://ride.sarpadi.com/downloads/QuettaRide-Customer.apk and sign in with your mobile number."
}, statusCode: 404));
app.UseStaticFiles();
if(localVpsAdmin)app.Use(async(ctx,next)=>{
    var path=ctx.Request.Path;
    if(path=="/" || path.StartsWithSegments("/admin") || path.StartsWithSegments("/p") || path=="/map" || path=="/api/map-restrictions" || path=="/health/ready")await next();
    else ctx.Response.StatusCode=404;
});
app.UseAuthentication();app.UseAuthorization();app.UseRateLimiter();
SiteDesk.Folder=Path.Combine(root,"site");
SiteDesk.MediaFolder=Path.Combine(app.Environment.WebRootPath,"site-media");
LetterPdf.Backdrop=Path.Combine(app.Environment.WebRootPath,"quetta-day.jpg");
LetterPdf.Sheet=Path.Combine(app.Environment.WebRootPath,"letterhead.jpg");
app.MapGet("/",()=>SiteDesk.Public(null));
app.MapGet("/p/{slug}/pdf",(string slug)=>SiteDesk.PublicPdf(slug));
app.MapGet("/p/{slug}",(string slug)=>SiteDesk.Public(slug));
app.MapGet("/map",MapPage.Render);
app.MapGet("/test", TestPage.Render);
// Serve only explicitly named installation packages.
foreach (var package in new[] { "QuettaRide-Customer.apk", "QuettaRide-Rider.apk", "QuettaRide-Customer-Test.apk", "QuettaRide-Rider-Test.apk" })
{
    app.MapMethods("/downloads/" + package, new[] { "GET", "HEAD" }, () =>
    {
        var directory = package.EndsWith("-Test.apk", StringComparison.Ordinal) ? "mobile-test-releases" : "mobile-releases";
        var path = Path.Combine(root, directory, "current", package);
        return File.Exists(path)
            ? Results.File(path, "application/vnd.android.package-archive", package, enableRangeProcessing: true)
            : Results.NotFound();
    });
}
app.MapGet("/health/live",()=>Results.Ok(new{service="Quetta Ride"}));
app.MapGet("/health/ready",async(RideDb db)=>await db.Database.CanConnectAsync()&&await db.Set<Policy>().AnyAsync()?Results.Ok():Results.StatusCode(503));
app.MapHub<RideHub>("/live", options=>options.CloseOnAuthenticationExpiration=true).RequireAuthorization("mobile");
var api=app.MapGroup("/api").AddEndpointFilter<WriteFilter>();
api.MapGet("/map-restrictions",async(RideDb db)=>(await MapZones.Active(db)).Where(z=>!z.Territory).Select(z=>new {z.Id,z.Name,z.Kind,z.Radius,z.Points}));
api.MapGet("/info",async(RideDb db)=>{
    var prefs=await db.Set<OperationsPreferences>().FindAsync(1);
    var switches=await db.Set<ServiceSwitch>().ToDictionaryAsync(x=>x.Code,x=>x.Enabled);
    var rates=await ServicePricing.Catalog(cfg,db);
    var channels=await db.Set<RideChannels>().FindAsync(1)??new RideChannels();
    var commission=await ManualPayments.Settings(db);
    var notices=SiteDesk.Notes().Where(n=>n.Live && n.Text.Length>0).OrderByDescending(n=>n.At).Take(3).Select(n=>new{n.Id,n.Text,n.At}).ToArray();
    return new{manualRidePayments=commission.Mode!="Legacy",manualRideMethods=ManualPayments.RideMethods(commission),supportWhatsApp=channels.WhatsApp,paymentChannels=new{channels.JazzCash,channels.Easypaisa,channels.Bank},development=demo,features=switches,vehicleRates=rates.Where(rate=>switches.GetValueOrDefault(rate.VehicleType,true)).ToArray(),counterSteps=Rides.CounterRupees(prefs?.CounterSteps),parcelCapRupees=prefs?.ParcelCapRupees is >=1000 and <=100000?prefs.ParcelCapRupees:10000,serverTime=DateTime.UtcNow,supportPhone=prefs?.SupportPhone??cfg["Support:Phone"],supportHours=prefs?.SupportHours??cfg["Support:Hours"],notices};
});
api.MapPost("/auth/request",(PhoneRequest r,Accounts a)=>a.Request(r)).RequireRateLimiting("phone");
api.MapPost("/auth/verify",(CodeRequest r,Accounts a)=>a.Verify(r)).RequireRateLimiting("phone");
api.MapPost("/auth/refresh",(RefreshRequest r,Accounts a)=>a.Refresh(r)).RequireRateLimiting("phone");
if (!deviceTesting) Accounts.MapCustomerAuth(api, app);
if (deviceTesting)
{
    app.MapPost("/api/testing/guest", PilotGuest.Issue).RequireRateLimiting("guest-codes");
    api.MapPost("/testing/device", (TestSignIn request, Accounts accounts) => accounts.TestSignIn(request)).RequireRateLimiting("phone");
}
MobileEndpoints.Map(api,root);
AdminEndpoints.MapDossier(api);
Commutes.Map(api);
Shops.Map(api);
TripSharing.Map(app,api);
Wallet.Map(api);
AdminEndpoints.Map(app,root);
await app.RunAsync();
public partial class Program { }
namespace QuettaRide {
public sealed class WriteFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext c,EndpointFilterDelegate next)
    {
        if(HttpMethods.IsGet(c.HttpContext.Request.Method))return await next(c);
        var db=c.HttpContext.RequestServices.GetRequiredService<RideDb>();
        await using var tx=await db.Database.BeginTransactionAsync();
        await Lock(db);var result=await next(c);
        var updates=db.ChangeTracker.Entries<Notice>().Where(e=>e.State==EntityState.Added && e.Entity.Kind!="Location").Select(e=>e.Entity).ToArray();
        await db.SaveChangesAsync();await tx.CommitAsync();
        if(updates.Length>0){
            var hub=c.HttpContext.RequestServices.GetRequiredService<IHubContext<RideHub>>();
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(1));
            try {await Task.WhenAll(updates.Select(n=>hub.Clients.User(n.AccountId.ToString()).SendAsync("refresh",new{eventId=n.Id,kind=n.Kind,tripId=n.TripId},timeout.Token)));}
            catch(Exception e) when(e is not OutOfMemoryException){c.HttpContext.RequestServices.GetRequiredService<ILogger<WriteFilter>>().LogDebug("Live update deferred to dispatch.");}
        }
        return result;
    }
    // All dispatch/booking writers share a PostgreSQL transaction lock in the initial deployment.
    public static async Task Lock(RideDb db){if(db.Database.IsNpgsql())await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(81882100)");}
}
public sealed class RideHub : Hub {}
public static class Actor {public static Guid Id(this ClaimsPrincipal p)=>Guid.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!);}
}

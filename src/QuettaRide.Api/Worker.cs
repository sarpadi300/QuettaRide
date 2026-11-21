using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;
public sealed class DispatchWorker(IServiceScopeFactory scopes,IHubContext<RideHub> hub,Push push,ILogger<DispatchWorker> log,IConfiguration cfg,IHostEnvironment environment):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var lastCleanup=DateTime.MinValue;
        while(!stop.IsCancellationRequested){
            try{
                using var scope=scopes.CreateScope();var db=scope.ServiceProvider.GetRequiredService<RideDb>();var rides=scope.ServiceProvider.GetRequiredService<Rides>();
                bool cleanup=lastCleanup<DateTime.UtcNow.AddHours(-1);
                var documentsBefore=DateTime.UtcNow.AddDays(-Math.Max(1,cfg.GetValue("Retention:DocumentDays",90)));
                await using(var tx=await db.Database.BeginTransactionAsync(stop)){
                    await WriteFilter.Lock(db);
                    var trips=await db.Set<Trip>().Where(x=>x.State=="Searching"||x.State=="Arrived"||x.State=="Assigned").ToListAsync(stop);
                    foreach(var t in trips)await rides.Dispatch(t);
                    if(cleanup){
                        var cutoff=DateTime.UtcNow.AddDays(-Math.Max(1,cfg.GetValue("Retention:LocationDays",30)));
                        await db.Set<TrackPoint>().Where(x=>x.Received<cutoff).ExecuteDeleteAsync(stop);
                        await db.Set<Position>().Where(x=>x.Received<cutoff).ExecuteDeleteAsync(stop);
                        await db.Set<Challenge>().Where(x=>x.Expires<DateTime.UtcNow.AddDays(-1)).ExecuteDeleteAsync(stop);
                        await db.Set<Session>().Where(x=>x.RefreshUntil<DateTime.UtcNow).ExecuteDeleteAsync(stop);
                        await db.Set<Notice>().Where(x=>x.Delivered&&x.Due<cutoff).ExecuteDeleteAsync(stop);
                        await PrivateImages.Retire(db,documentsBefore,stop);
                    }
                    await db.SaveChangesAsync(stop);await tx.CommitAsync(stop);
                }
                if(cleanup){
                    await PrivateImages.CollectOrphans(db,cfg["DataDirectory"]??Path.Combine(environment.ContentRootPath,".local"),documentsBefore,stop);
                    lastCleanup=DateTime.UtcNow;
                }
                var notices=await db.Set<Notice>().Where(x=>!x.Delivered&&x.Due<=DateTime.UtcNow).OrderBy(x=>x.Due).Take(50).ToListAsync(stop);
                var pushEnabled=notices.Count>0&&(await db.Set<OperationsPreferences>().FindAsync([1],stop))?.PushEnabled!=false;
                foreach(var n in notices){
                    try{
                        bool actionable=OfferAlert.IsActionableKind(n.Kind);
                        var expiry=actionable ? await OfferAlert.Expiry(db,n,DateTime.UtcNow,stop) : null;
                        // Stale and pre-upgrade notices may invalidate the screen without announcing an offer.
                        var kind=actionable && expiry==null ? "" : n.Kind;
                        await hub.Clients.User(n.AccountId.ToString()).SendAsync("refresh",new{eventId=n.Id,kind,tripId=n.TripId},stop);
                        if(pushEnabled&&n.Kind!="Location"&&(!actionable||expiry!=null))
                            foreach(var device in await db.Set<Device>().Where(x=>x.AccountId==n.AccountId).ToListAsync(stop)){
                                if(actionable){
                                    expiry=await OfferAlert.Expiry(db,n,DateTime.UtcNow,stop);
                                    if(expiry==null)break;
                                }
                                await push.Send(device.Token,n,stop,expiry);
                            }
                        n.Delivered=true;
                    }catch(HttpRequestException){n.Attempts++;n.Due=DateTime.UtcNow.AddSeconds(Math.Min(900,Math.Pow(2,Math.Min(n.Attempts,10))));}
                }
                await db.SaveChangesAsync(stop);
            }catch(OperationCanceledException) when(stop.IsCancellationRequested){break;}
            catch(Exception e){log.LogWarning("Dispatch cycle deferred ({ErrorType})",e.GetType().Name);}
            await Task.Delay(TimeSpan.FromSeconds(2),stop);
        }
    }
}
public static class OfferAlert
{
    public static bool IsActionableKind(string kind)=>kind is "Offer" or "FareChanged";

    public static Task<DateTime?> Expiry(RideDb db,Notice notice,DateTime now,CancellationToken ct=default) =>
        (from offer in db.Set<Offer>().AsNoTracking()
         join trip in db.Set<Trip>().AsNoTracking() on offer.TripId equals trip.Id
         where offer.Id==notice.Id && trip.Id==notice.TripId && offer.RiderId==notice.AccountId
            && offer.State=="Pending" && offer.Expires>now && trip.State=="Searching" && trip.Deadline>now
            && (trip.SearchRestarted==null || offer.Created>=trip.SearchRestarted.Value)
         select (DateTime?)(offer.Expires<trip.Deadline ? offer.Expires : trip.Deadline)).SingleOrDefaultAsync(ct);

    public static int RemainingSeconds(DateTime expiry,DateTime now)=>(int)Math.Clamp(Math.Floor((expiry-now).TotalSeconds),0,2_419_200);
}

public sealed class Push(IHttpClientFactory http,IConfiguration cfg)
{
    string? access;DateTime until;
    static string B64(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    public async Task Send(string device,Notice notice,CancellationToken ct,DateTime? expiry=null)
    {
        if(cfg.GetValue<bool>("Development:Simulation"))return;
        var file=cfg["Push:ServiceAccountFile"];if(string.IsNullOrWhiteSpace(file)||!File.Exists(file))throw new HttpRequestException("Push configuration required.");
        using var json=JsonDocument.Parse(await File.ReadAllTextAsync(file,ct));var svc=json.RootElement;
        var client=http.CreateClient("providers");
        if(access==null||until<=DateTime.UtcNow){
            var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var payload=new{iss=svc.GetProperty("client_email").GetString(),scope="https://www.googleapis.com/auth/firebase.messaging",aud="https://oauth2.googleapis.com/token",iat=now,exp=now+3600};
            string input=B64("{\"alg\":\"RS256\",\"typ\":\"JWT\"}"u8.ToArray())+"."+B64(JsonSerializer.SerializeToUtf8Bytes(payload));
            using var key=RSA.Create();key.ImportFromPem(svc.GetProperty("private_key").GetString());
            var jwt=input+"."+B64(key.SignData(Encoding.ASCII.GetBytes(input),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
            using var token=await client.PostAsync("https://oauth2.googleapis.com/token",new FormUrlEncodedContent(new Dictionary<string,string>{{"grant_type","urn:ietf:params:oauth:grant-type:jwt-bearer"},{"assertion",jwt}}),ct);
            token.EnsureSuccessStatusCode();var result=await token.Content.ReadFromJsonAsync<JsonElement>(ct);access=result.GetProperty("access_token").GetString();until=DateTime.UtcNow.AddMinutes(50);
        }
        using var msg=new HttpRequestMessage(HttpMethod.Post,"https://fcm.googleapis.com/v1/projects/"+svc.GetProperty("project_id").GetString()+"/messages:send");
        msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",access);
        // Only time-sensitive, user-visible ride updates should wake a sleeping phone.
        var priority=OfferAlert.IsActionableKind(notice.Kind)||notice.Kind=="Assigned" ? "HIGH" : "NORMAL";
        var android=new Dictionary<string,object>{{"priority",priority}};
        if(expiry is DateTime deadline){
            int seconds=OfferAlert.RemainingSeconds(deadline,DateTime.UtcNow);
            if(seconds==0)return;
            android["ttl"]=FormattableString.Invariant($"{seconds}s");
            android["notification"]=new{tag=notice.TripId?.ToString()};
        }
        msg.Content=JsonContent.Create(new{message=new{token=device,android,notification=new{title="Quetta Ride",body=notice.Kind switch {"Offer"=>"New ride request. Open to see the pickup and destination.","FareChanged"=>"The customer changed the fare offer.","Assigned"=>"Your ride has been matched.","OfferDeclined" or "ProposalWithdrawn"=>"A rider declined the offer.","ProposalReceived"=>"A rider accepted your offer.","RideMessage"=>"New message in your ride chat.",_=>"Open the app for a ride update."}},data=new{eventId=notice.Id.ToString(),kind=notice.Kind}}});
        using var response=await client.SendAsync(msg,ct);response.EnsureSuccessStatusCode();
    }
}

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
                    try{await hub.Clients.User(n.AccountId.ToString()).SendAsync("refresh",new{eventId=n.Id,kind=n.Kind,tripId=n.TripId},stop);
                        bool parcel=false;
                        if(n.TripId is Guid tripId)
                        {
                            var service=await (from t in db.Set<Trip>() join q in db.Set<Quote>() on t.QuoteId equals q.Id where t.Id==tripId select q.ServiceType).FirstOrDefaultAsync(stop);
                            parcel=service is "Parcel" or "Shop";
                        }
                        if(pushEnabled&&n.Kind!="Location")foreach(var device in await db.Set<Device>().Where(x=>x.AccountId==n.AccountId).ToListAsync(stop))await push.Send(device.Token,n,parcel,stop);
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
public sealed class Push(IHttpClientFactory http,IConfiguration cfg)
{
    string? access;DateTime until;
    static string B64(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    public async Task Send(string device,Notice notice,bool parcel,CancellationToken ct)
    {
        string body=notice.Kind switch
        {
            "Offer"=>parcel?"New parcel request. Open to accept or bid.":"New ride request. Open to accept or bid.",
            "FareChanged"=>parcel?"The customer changed the parcel fare.":"The customer changed the fare offer.",
            "Searching"=>parcel?"Parcel booked. Finding a rider.":"Ride booked. Finding a rider.",
            "Assigned"=>parcel?"Rider is coming to collect the parcel.":"Your rider is coming.",
            "Arrived"=>parcel?"Rider has arrived for the parcel.":"Your rider has arrived.",
            "InProgress"=>parcel?"Parcel picked up and on the way.":"The ride has started.",
            "Completed" or "CashRecorded" or "WalletPayment" or "DirectPaymentRecorded"=>parcel?"Parcel delivered. Open the app to confirm.":"The ride has ended. Please rate the trip.",
            "DeliveryCodeReset"=>"A new parcel delivery code is ready.",
            "CounterReceived"=>parcel?"A parcel fare offer is waiting.":"A counter offer is waiting.",
            "CounterDeclined"=>"The counter offer was declined.",
            "OfferDeclined" or "ProposalWithdrawn"=>"A rider declined the offer.",
            "ProposalReceived"=>"A rider accepted your offer.",
            "RideMessage"=>"New message in your trip chat.",
            "DeceptionWarning"=>"City Ride warning: do not ask the customer to cancel and take the ride offline.",
            _=>parcel?"Open the app for a parcel update.":"Open the app for a ride update."
        };
        var title=parcel?"City Ride parcel":"City Ride";
        await Deliver(device,title,body,new Dictionary<string,string>{{"eventId",notice.Id.ToString()},{"kind",notice.Kind},{"parcel",parcel?"1":"0"},{"title",title},{"body",body}},ct,true);
    }
    public Task SendText(string device,string title,string body,CancellationToken ct)=>
        Deliver(device,title,body,new Dictionary<string,string>{{"kind","Office"},{"title",title},{"body",body}},ct,false);
    async Task Deliver(string device,string title,string body,Dictionary<string,string> data,CancellationToken ct,bool required)
    {
        if(cfg.GetValue<bool>("Development:Simulation"))return;
        var file=cfg["Push:ServiceAccountFile"];
        if(string.IsNullOrWhiteSpace(file)||!File.Exists(file)){
            if(required)throw new HttpRequestException("Push configuration required.");
            return;
        }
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
        msg.Content=JsonContent.Create(new{message=new{token=device,notification=new{title,body},data,android=new{priority="HIGH",notification=new{channel_id="rides",notification_priority="PRIORITY_MAX",visibility="PUBLIC",default_sound=true}}}});
        using var response=await client.SendAsync(msg,ct);response.EnsureSuccessStatusCode();
    }
}

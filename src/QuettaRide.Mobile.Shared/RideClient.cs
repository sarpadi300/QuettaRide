using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace QuettaRide.Mobile;
public sealed class RideClient
{
#if PARTNER
    public const bool Partner=true;
#else
    public const bool Partner=false;
#endif
#if DEBUG
    public const string DefaultAddress="http://127.0.0.1:5288";
#else
    public const string DefaultAddress="https://ride.sarpadi.com";
#endif
    public static readonly RideClient Shared=new();
    readonly HttpClient http=new(){Timeout=TimeSpan.FromSeconds(30)};
    readonly SemaphoreSlim rotate=new(1);
#if QR_TESTING
    public static bool TestingBuild => true;
    public string Address => "https://ride.sarpadi.com/testing";
    internal const string AccessKey = "qr.testing.access", RefreshKey = "qr.testing.refresh";
#else
    public static bool TestingBuild => false;
    public string Address => Preferences.Get("server", DefaultAddress);
    internal const string AccessKey = "qr.access", RefreshKey = "qr.refresh";
#endif
    public string TestSecret { get; private set; } = "";
    public string TestInvite { get; private set; } = "";
    public async Task RememberTestInvite(string invite)
    {
        await SecureStorage.SetAsync("qr.testing.invite", invite);
        TestInvite = invite;
    }
    public bool LoggedIn{get;private set;}
    public void SetAddress(string value)
    {
        if(!Uri.TryCreate(value.Trim(),UriKind.Absolute,out var uri)||uri.UserInfo.Length>0||uri.AbsolutePath!="/"||uri.Query.Length>0||uri.Fragment.Length>0)throw new Exception("Enter the server address.");
        bool allowed=uri.Scheme=="https";
#if DEBUG
        allowed|=uri.Scheme=="http" && uri.Host is "127.0.0.1" or "localhost" or "10.0.2.2";
#endif
        if(!allowed)throw new Exception("Use a trusted HTTPS address.");
        Preferences.Set("server",uri.GetLeftPart(UriPartial.Authority));
    }
    public async Task Init()
    {
        if (TestingBuild)
        {
            TestInvite = await SecureStorage.GetAsync("qr.testing.invite") ?? "";
            TestSecret = await SecureStorage.GetAsync("qr.testing.device") ?? "";
            if (TestSecret.Length == 0)
            {
                TestSecret = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
                await SecureStorage.SetAsync("qr.testing.device", TestSecret);
            }
        }
        LoggedIn = !string.IsNullOrEmpty(await SecureStorage.GetAsync(RefreshKey));
    }
    public async Task Save(JsonNode n)
    {
        await SecureStorage.SetAsync(AccessKey,n.Str("accessToken"));await SecureStorage.SetAsync(RefreshKey,n.Str("refreshToken"));LoggedIn=true;
    }
    public void Clear(){SecureStorage.Remove(AccessKey);SecureStorage.Remove(RefreshKey);PushRegistration.Clear();LoggedIn=false;}
    public async Task<JsonNode> Call(string route,object? data=null,byte[]? file=null,CancellationToken cancellationToken=default)
    {
        var auth=LoggedIn&&!route.StartsWith("auth/request")&&!route.StartsWith("auth/verify");var token=auth?await SecureStorage.GetAsync(AccessKey):null;
        HttpRequestMessage Request(string path,object? body,byte[]? bytes,string? bearer){
            var request=new HttpRequestMessage(body!=null||bytes!=null?HttpMethod.Post:HttpMethod.Get,Address+"/api/"+path);
            if(bearer!=null)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
            if(bytes!=null)request.Content=new ByteArrayContent(bytes);else if(body!=null)request.Content=JsonContent.Create(body);
            return request;
        }
        async Task<HttpResponseMessage> Send(string? bearer){using var request=Request(route,data,file,bearer);return await http.SendAsync(request,cancellationToken);}
        var response=await Send(token);
        if(response.StatusCode==HttpStatusCode.Unauthorized&&auth){
            response.Dispose();await rotate.WaitAsync(cancellationToken);
            try{
                if(token==await SecureStorage.GetAsync(AccessKey)){
                    using var req=Request("auth/refresh",new{token=await SecureStorage.GetAsync(RefreshKey)},null,null);
                    using var fresh=await http.SendAsync(req);
                    if(!fresh.IsSuccessStatusCode){if(fresh.StatusCode==HttpStatusCode.Unauthorized)Clear();throw new Exception("Sign in again.");}
                    await Save(JsonNode.Parse(await fresh.Content.ReadAsStringAsync())!);
                }
            }finally{rotate.Release();}
            response=await Send(await SecureStorage.GetAsync(AccessKey));
        }
        using(response){
            var raw=await response.Content.ReadAsStringAsync();
            if(!response.IsSuccessStatusCode){string? error=null;try{error=JsonNode.Parse(raw)?["error"]?.ToString();}catch(JsonException){}throw new HttpRequestException(error??"Request failed ("+(int)response.StatusCode+") · "+route,null,response.StatusCode);}
            return string.IsNullOrEmpty(raw)?new JsonObject():JsonNode.Parse(raw)??new JsonObject();
        }
    }
}
public static class Fields
{
    public static string Str(this JsonNode? n,string key)=>n?[key]?.ToString()??"";
    public static double Num(this JsonNode? n,string key)=>double.TryParse(n.Str(key),System.Globalization.CultureInfo.InvariantCulture,out var v)?v:0;
    public static string Money(this JsonNode? n,string key)=>"PKR "+(n.Num(key)/100).ToString("0.##");
}

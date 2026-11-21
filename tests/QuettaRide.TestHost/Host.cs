using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;

// Expose TestServer to the same journey suite that exercises a listening Kestrel process.
// Multiple requests may run concurrently, including booking and assignment races.
namespace QuettaRide.Tests;

internal static class Host
{
    private sealed record Request(int Id, string Method, string Path, Dictionary<string,string> Headers, string? Body,bool Binary=false);

    public static async Task Main(string[] args)
    {
        if(args is ["--verify-offer-alerts"]){ await OfferAlertChecks.Verify(); return; }
        if(args is ["--verify-place-search"]){ await PlaceSearchChecks.Verify(); return; }
        if(args is ["--verify-road-warnings"]){
            var site=new ClosedZone(Guid.NewGuid(),"Test road","Road",25,[new(30.19,67),new(30.19,67.01)]);
            var outside=ZoneGeometry.RiderWarning([site],30.192,67.005,null);
            var near=ZoneGeometry.RiderWarning([site],30.191,67.005,null);
            var inside=ZoneGeometry.RiderWarning([site],30.1901,67.005,site.Id);
            var buffer=ZoneGeometry.RiderWarning([site],30.19125,67.005,site.Id);
            var clear=ZoneGeometry.RiderWarning([site],30.192,67.005,site.Id);
            if(outside.Zone!=null || near.Zone!=site || near.Inside || !inside.Inside || buffer.Zone!=site || clear.Zone!=null)
                throw new Exception("Unexpected rider warning transition.");
            Console.WriteLine("PASS rider warning approach, entry, exit buffer and clearance.");
            return;
        }
        if(args is ["--verify-vehicle-routing"]){
            await VehicleRouting.Verify();
            return;
        }
        var output = Console.Out;
        Console.SetOut(Console.Error);
        await using var baseFactory = new WebApplicationFactory<global::Program>();
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.UseContentRoot(Path.GetFullPath("src/QuettaRide.Api")));
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = false });
        using var write = new SemaphoreSlim(1);
        var requests = new List<Task>();
        string? line;
        while ((line = await Console.In.ReadLineAsync()) != null)
        {
            var input = JsonSerializer.Deserialize<Request>(line)!;
            requests.RemoveAll(task => task.IsCompletedSuccessfully);
            requests.Add(Serve(input));
        }
        await Task.WhenAll(requests);

        async Task Serve(Request input)
        {
            object result;
            try
            {
                using var message = new HttpRequestMessage(new HttpMethod(input.Method), input.Path);
                if (input.Body != null)
                    message.Content = input.Binary?new ByteArrayContent(Convert.FromBase64String(input.Body)):
                        new StringContent(input.Body, Encoding.UTF8, input.Headers.GetValueOrDefault("Content-Type", "application/json"));
                foreach (var header in input.Headers)
                    if (header.Key != "Content-Type") message.Headers.TryAddWithoutValidation(header.Key, header.Value);
                using var response = await client.SendAsync(message);
                result = new { input.Id, Status = (int)response.StatusCode, Body = await response.Content.ReadAsStringAsync(),
                    Cookies = response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies.ToArray() : Array.Empty<string>() };
            }
            catch (Exception error)
            {
                result = new { input.Id, Status = 599, Body = error.Message, Cookies = Array.Empty<string>() };
            }
            await write.WaitAsync();
            try { await output.WriteLineAsync(JsonSerializer.Serialize(result)); await output.FlushAsync(); }
            finally { write.Release(); }
        }
    }
}

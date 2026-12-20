using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    static async Task<IResult> DispatchPage(HttpContext ctx,RideDb db,string? q,int? page)
    {
        var index=Math.Clamp(page??0,0,10000);
        var search=q?.Trim()??"";
        var query=from t in db.Set<Trip>()
                  join j in db.Set<Quote>() on t.QuoteId equals j.Id
                  join a in db.Set<Account>() on t.CustomerId equals a.Id
                  join rider in db.Set<Account>() on t.RiderId equals (Guid?)rider.Id into riders
                  from rider in riders.DefaultIfEmpty()
                  where search==""||a.Name.Contains(search)||j.Pickup.Contains(search)||j.Destination.Contains(search)||t.State==search
                  orderby t.Created descending,t.Id
                  select new{t.Id,t.State,t.Created,t.RiderId,j.Pickup,j.Destination,j.Fare,j.VehicleType,Customer=a.Name,CustomerId=a.Id,CustomerPhone=a.Phone,RiderName=rider==null?"":rider.Name,RiderPhone=rider==null?"":rider.Phone};
        var scope=ctx.Request.Path.Value!.Split('/').Last();
        var filtered=query.AsQueryable();
        if(scope=="live")filtered=filtered.Where(x=>x.State=="Searching" || x.State=="Assigned" || x.State=="Arrived" || x.State=="InProgress");
        if(scope=="requests")filtered=filtered.Where(x=>x.State=="Searching");
        if(scope=="completed")filtered=filtered.Where(x=>x.State=="Completed");
        if(scope=="cancelled")filtered=filtered.Where(x=>x.State=="Cancelled" || x.State=="NoRiderFound");
        var rows=await filtered.Skip(index*40).Take(41).ToListAsync();
        var fresh=DateTime.UtcNow.AddSeconds(-90);
        var online=await (from r in db.Set<Rider>() join p in db.Set<Position>() on r.AccountId equals p.RiderId
                          where r.Online&&r.Approved&&p.Observed>=fresh select r.Id).CountAsync();
        var searching=await db.Set<Trip>().CountAsync(t=>t.State=="Searching");
        var open=await db.Set<Ticket>().CountAsync(t=>t.Status=="Open");
        var activeCount=await filtered.CountAsync();
        static string Stat(string label,int value,string icon,string accent) =>
            $"<div class='metric {accent}'><dt><span class=metric-icon>{Icon(icon)}</span><span class=metric-label>{E(label)}</span></dt><dd>{value:N0}</dd></div>";
        var stats="<div class='stat-board three'><dl class=metrics>"+Stat("Searching for a rider",searching,"dispatch","amber")+
            Stat("Available GPS signals",online,"signal","mint")+(StaffAccess.Has(ctx.User,"support")?Stat("Open support cases",open,"support","blue"):"")+"</dl></div>";
        var list=rows.Count==0
            ? Empty(search==""?"No bookings yet":"No matching bookings",search==""?"Bookings appear here when customers request a ride.":"Try a different customer, route or status.")
            : "<div class=table-scroll role=region aria-label=Bookings tabindex=0><table><caption class=sr-only>Bookings, newest first</caption><thead><tr><th scope=col>Route</th><th scope=col>Customer</th><th scope=col>Rider</th><th scope=col>Status</th><th scope=col>Fare</th><th scope=col>Quetta time</th></tr></thead><tbody>"+
              string.Concat(rows.Take(40).Select(x=>$"<tr><td><a class=route href='/admin/trip/{x.Id}'><span>{E(x.Pickup)}</span><span>{E(x.Destination)}</span></a></td><td><a href='/admin/people/customers/{x.CustomerId}' data-peek data-kind=Customer data-name='{E(x.Customer)}' data-phone='{E(x.CustomerPhone)}' data-status='{E(x.State)}' data-code='#{x.CustomerId.ToString()[..8].ToUpperInvariant()}' data-extra='{E(x.VehicleType)} · {Rules.Pkr(x.Fare)}'>{E(x.Customer)}</a></td><td>{(x.RiderId==null?"Unassigned":$"<a href='/admin/people/riders/{x.RiderId}' data-peek data-kind=Rider data-name='{E(x.RiderName)}' data-phone='{E(x.RiderPhone)}' data-status='{E(x.State)}' data-code='#{x.RiderId.Value.ToString()[..8].ToUpperInvariant()}' data-extra='{E(x.VehicleType)}'>{E(string.IsNullOrEmpty(x.RiderName)?"Open rider":x.RiderName)}</a>")}</td><td>{Badge(x.State)}</td><td class=amount>{Rules.Pkr(x.Fare)}</td><td>{Time(x.Created)}{(scope=="live"?$" <button type=button class='pill track' data-track='{x.Id}'>Track</button>":"")}</td></tr>"))+"</tbody></table></div>";
        var peek="""
            <aside id=peek hidden><button type=button class=peek-x aria-label=Close>×</button><p class=peek-k></p><div class=peek-who><div class=peek-avatar></div><div><h2></h2><p class=peek-code></p></div></div><dl></dl><p class=peek-links></p></aside>
            <script>
            (function(){
              var box=document.getElementById('peek');
              function row(dl,k,v){
                var d=document.createElement('div'),dt=document.createElement('dt'),dd=document.createElement('dd');
                dt.textContent=k; dd.textContent=v||'—'; d.append(dt,dd); dl.append(d);
              }
              function fill(a){
                box.hidden=false;
                var name=a.dataset.name||'';
                box.querySelector('.peek-k').textContent=(a.dataset.kind||'Profile')+' details';
                box.querySelector('h2').textContent=name;
                box.querySelector('.peek-code').textContent=a.dataset.code||'';
                var bits=(name.match(/\b\w/g)||['Q']).slice(0,2).join('').toUpperCase();
                box.querySelector('.peek-avatar').textContent=bits;
                var dl=box.querySelector('dl'); dl.replaceChildren();
                row(dl,'Mobile',a.dataset.phone); row(dl,'Status',a.dataset.status); row(dl,'This ride',a.dataset.extra);
                var links=box.querySelector('.peek-links'); links.replaceChildren();
                var link=document.createElement('a'); link.className='action tone-navy'; link.href=a.getAttribute('href'); link.textContent='View full history';
                var edit=document.createElement('a'); edit.className='pill edit'; edit.href=a.getAttribute('href'); edit.textContent='Edit details';
                links.append(link, edit);
              }
              document.addEventListener('click',function(e){
                var a=e.target.closest('[data-peek]');
                if(a){e.preventDefault();fill(a);return;}
                if(e.target.closest('.peek-x')) box.hidden=true;
              });
            })();
            </script>
            """;
        var bookings="<section class=panel><div class=panel-head><h2>Bookings</h2><span class=count-pill>"+activeCount.ToString("N0")+"</span></div>"+
            Search("Search bookings",search,"Customer, rider, route or status")+list+Pager(index,rows.Count>40,search)+"</section>";
        var map=scope=="live"?"""
            <section class=panel><h2>Quetta live map</h2><div id=live-map></div><p id=live-hud class=field-hint>Click Track on a ride. The pin follows the rider when a fresh GPS point is stored.</p></section>
            <link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/leaflet.css">
            <script src="https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/leaflet.js"></script>
            <script>
            (function(){
              if(!window.L) return;
              var map=L.map('live-map').setView([30.194,67.009],12);
              L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png',{maxZoom:18,attribution:'© OpenStreetMap'}).addTo(map);
              var pins=[], line=null, rows=[], focus=null;
              function draw(id){
                focus=id||focus;
                pins.forEach(function(p){ map.removeLayer(p); }); pins=[];
                if(line){ map.removeLayer(line); line=null; }
                rows.forEach(function(r){
                  var lat=r.lat||r.pickLat, lng=r.lng||r.pickLng;
                  if(!isFinite(lat)||!isFinite(lng)) return;
                  var pin=L.circleMarker([lat,lng],{radius:8,color:r.state==='Searching'?'#c2410c':'#047857',fillOpacity:.9}).addTo(map);
                  pin.bindPopup('#'+r.code+' · '+r.state+'<br>'+(r.pickup||'')+' → '+(r.drop||''));
                  pins.push(pin);
                });
                var ride=rows.find(function(r){ return String(r.id).toLowerCase()===String(focus||'').toLowerCase(); });
                var hud=document.getElementById('live-hud');
                if(!ride){ if(pins.length) map.fitBounds(L.featureGroup(pins).getBounds().pad(.2)); return; }
                line=L.polyline([[ride.pickLat,ride.pickLng],[ride.lat||ride.pickLat,ride.lng||ride.pickLng],[ride.dropLat,ride.dropLng]],{color:'#1d4ed8',weight:4}).addTo(map);
                map.fitBounds(line.getBounds().pad(.3));
                if(hud) hud.textContent='#'+ride.code+' · '+(ride.rider||'Searching')+' · '+ride.vehicle+' · '+ride.state+(ride.seen?' · GPS '+ride.seen:'');
              }
              function load(){
                fetch('/admin/dispatch/positions',{credentials:'same-origin'}).then(function(r){ return r.ok?r.json():[]; }).then(function(data){ rows=data||[]; draw(); }).catch(function(){});
              }
              document.addEventListener('click', function(e){
                var b=e.target.closest('[data-track]');
                if(!b) return;
                e.preventDefault();
                document.querySelectorAll('[data-track]').forEach(function(x){ var row=x.closest('tr'); if(row) row.classList.toggle('is-focus', x===b); });
                draw(b.getAttribute('data-track'));
              });
              load(); setInterval(load, 8000);
            })();
            </script>
            """:"";
        return ConsolePage(ctx,"Ride operations","Monitor dispatch, view bookings, and click Track to follow a live ride.",
            "<p class=crumb>Operations / "+(scope=="dispatch"?"Dispatch board":E(scope))+"</p>"+stats+
            (scope=="live"?"<div class=live-split>"+bookings+map+"</div>":bookings)+peek);
    }

    static async Task<IResult> TripPage(Guid id,HttpContext ctx,IAntiforgery af,RideDb db,Rides rides)
    {
        var trip=await db.Set<Trip>().FindAsync(id)??throw new RuleError("Trip missing.",404);
        var quote=(await db.Set<Quote>().FindAsync(trip.QuoteId))!;
        var events=await db.Set<TripEvent>().Where(x=>x.TripId==id).OrderBy(x=>x.At).ToListAsync();
        var assigned=trip.RiderId is Guid rider?await db.Set<Account>().FindAsync(rider):null;
        Position? fix=null;
        if(trip.RiderId is Guid riderId && trip.State is "Assigned" or "Arrived" or "InProgress")
            fix=await db.Set<Position>().AsNoTracking().FirstOrDefaultAsync(p=>p.RiderId==riderId && !p.Suspect);
        var inv=CultureInfo.InvariantCulture;
        var hash=$"pickLat={quote.PickLat.ToString(inv)}&pickLng={quote.PickLng.ToString(inv)}&dropLat={quote.DropLat.ToString(inv)}&dropLng={quote.DropLng.ToString(inv)}";
        if(fix!=null) hash+=$"&riderLat={fix.Lat.ToString(inv)}&riderLng={fix.Lng.ToString(inv)}";
        var maps=$"https://www.google.com/maps/dir/?api=1&origin={quote.PickLat.ToString(inv)},{quote.PickLng.ToString(inv)}&destination={quote.DropLat.ToString(inv)},{quote.DropLng.ToString(inv)}&travelmode={(quote.VehicleType=="Bike"?"two-wheeler":"driving")}";
        var minutes=Math.Max(1,(int)Math.Ceiling(quote.Seconds/60d));
        var km=(quote.Metres/1000d).ToString("0.0",inv);
        var live=trip.State is "Assigned" or "Arrived" or "InProgress";
        var token=Token(ctx,af);
        var customer=await db.Set<Account>().FindAsync(trip.CustomerId);
        var shortId=trip.Id.ToString("N")[..8].ToUpperInvariant();
        var riderPhone=assigned?.Phone??"";
        var call=riderPhone.Length==0?"":$"<a class='action tone-ghost' href='tel:{E(riderPhone)}'>Call rider</a>";
        var riderLine=assigned==null?"Unassigned":$"<a href='/admin/people/riders/{assigned.Id}'>#{assigned.Id.ToString("N")[..6].ToUpperInvariant()} · {E(assigned.Name)}</a>";
        var summary=$"<section class=trip-summary><div class=trip-id><strong>Trip ID: #QT-{shortId}</strong><p>Customer: <a href='/admin/people/customers/{trip.CustomerId}'>#{trip.CustomerId.ToString("N")[..6].ToUpperInvariant()} · {E(customer?.Name??"Customer")}</a></p><p>Rider: {riderLine}</p></div><p class=trip-route><span>{E(quote.Pickup)}</span><span class=arrow>→</span><span>{E(quote.Destination)}</span></p><dl class=trip-facts><div><dt>Service</dt><dd>{E(quote.ServiceType)}</dd></div><div><dt>Vehicle</dt><dd>{E(quote.VehicleType)}</dd></div><div><dt>Assigned rider</dt><dd>{E(assigned?.Name??"Unassigned")}</dd></div><div><dt>Quoted fare</dt><dd>{Rules.Pkr(quote.Fare)}</dd></div><div><dt>Routing</dt><dd>{E(quote.Provider)}</dd></div><div><dt>Requested</dt><dd>{Time(trip.Created)}</dd></div></dl><div class=trip-actions>{call}<a class='action tone-alert' href='/admin/support'>Emergency / SOS</a></div></section>";
        var mapCard=$"<div class=trip-map-card><iframe class=trip-map title='Live ride map' src='/map#{hash}'></iframe><p class=map-foot>ETA about {minutes} min · {km} km · {E(quote.Provider)} · <a href='{maps}' target=_blank rel=noopener>Open in Google Maps</a></p></div>";
        var timeline=events.Count==0?Empty("No events yet","Ride updates will appear here."):
            "<ol class=timeline>"+string.Concat(events.Select(x=>$"<li><small>{Time(x.At)}</small><strong>{E(x.Kind)}</strong><p>{E(x.Detail)}</p></li>"))+"</ol>";
        var body=new StringBuilder($"<p class=crumb>Trip details / #QT-{shortId} {Badge(trip.State)} {(live?"<span class='badge green'>Live tracking active</span>":"")}</p>"+summary+"<section class=trip-split>"+mapCard+$"<aside class=trip-side><h2>Activity timeline {(live?"<span class='badge green'>Live</span>":"")}</h2>"+timeline+"</aside></section>");
        if(StaffAccess.Has(ctx.User,"dispatch")&&trip.State is "Searching" or "Assigned" or "Arrived")
        {
            var choices=await rides.DispatchChoices(trip);
            if(choices.Count>0)
            {
                var select="<label>Available rider<select name=rider>"+string.Concat(choices.Select(r=>$"<option value='{r.Id}'>{E(r.Name)}</option>"))+"</select></label>";
                var label=trip.RiderId.HasValue?"Release current rider and send offer":"Send ride offer";
                body.Append(Panel("Dispatch",Form($"/admin/trip/{id}/offer",token,select+Input("reason","Dispatch reason",attributes:"maxlength=200"),label)));
            }
            else body.Append(Panel("Dispatch",Empty("No riders available for an offer","Check again when another eligible rider is available.")));
            body.Append(Panel("Cancellation",Form($"/admin/trip/{id}/cancel",token,Input("reason","Cancellation reason"),"Cancel ride","danger")));
        }
        if(StaffAccess.Has(ctx.User,"dispatch")&&trip.State=="InProgress")
        {
            var parcel=await db.Set<Parcel>().FindAsync(id);
            var waiting=parcel==null
                ? "<p>This ride is still open, so the customer and the rider cannot take another one.</p>"
                : "<p>The rider is waiting for the customer's 6-digit delivery code"
                  +(string.IsNullOrWhiteSpace(parcel.Description)?"":$" for {E(parcel.Description)}")
                  +". If that code is missing, close the trip here. Both people can then take a new ride.</p>";
            body.Append(Panel("Close a stuck trip",waiting+
                Form($"/admin/trip/{id}/cancel",token,Input("reason","Why the office is closing it",attributes:"maxlength=200"),"Cancel and free both","danger")+
                Form($"/admin/trip/{id}/finish",token,Input("reason","Why it should be marked finished",attributes:"maxlength=200"),"Mark finished without the code")));
        }
        if(StaffAccess.Has(ctx.User,"finance")&&trip.CompanyId is Guid companyId)
        {
            var company=await FindCompany(db,companyId);
            var charge=await db.Set<CompanyCharge>().FindAsync(trip.Id);
            body.Append(Panel("Company billing",$"<p><a href='/admin/companies/{companyId}'>{E(company.Name)}</a></p>"+
                (charge==null?"<p>No posted fare.</p>":"<dl class=facts>"+Fact("Fare invoiced",Rules.Pkr(charge.Amount))+Fact("Partner earnings",Rules.Pkr(charge.Amount-charge.Commission))+"</dl>")));
        }
        if(StaffAccess.Has(ctx.User,"finance")&&trip.State=="Completed"&&await db.Set<Cash>().SingleOrDefaultAsync(c=>c.TripId==id) is Cash cash)
        {
            var current=cash.Corrected??cash.Collected;
            body.Append(Panel("Cash collection","<dl class=facts>"+Fact("Reported",Rules.Pkr(cash.Collected))+Fact("Current",Rules.Pkr(current))+"</dl>"+
                Form($"/admin/trip/{id}/correct",token,Hidden("before",current)+Hidden("operation",Guid.NewGuid())+
                    Input("after","Corrected collection (paisa)","number",attributes:"min=0 max=10000000")+Input("reason","Reason for correction",attributes:"maxlength=240"),"Record correction")));
        }
        return ConsolePage(ctx,"Trip details","Pickup, drop-off, rider position and the ride timeline.",body.ToString(),"<a class=action href='/admin/dispatch'>Back to all bookings</a>");
    }

    static string Fact(string name,string value) => $"<div><dt>{E(name)}</dt><dd>{E(value)}</dd></div>";

    static async Task<IResult> RidersPage(HttpContext ctx,IAntiforgery af,RideDb db,string? q,int? page,string? status,string? vehicle)
    {
        if(!StaffAccess.Has(ctx.User,"riders")) return Results.Forbid();
        var index=Math.Clamp(page??0,0,10000);
        var query=q?.Trim()??"";
        status = status is "Pending" or "Approved" or "Rejected" or "Suspended" ? status : "";
        vehicle = vehicle != null && ServicePricing.Vehicles.Contains(vehicle) ? vehicle : "";
        var riders=await (from r in db.Set<Rider>() join a in db.Set<Account>() on r.AccountId equals a.Id
                          where (query==""||a.Name.Contains(query)||r.Plate.Contains(query)||a.Phone.Contains(query))
                             && (status==""||r.Review==status) && (vehicle==""||r.VehicleType==vehicle)
                          orderby a.Name,r.AccountId select new{r,a.Name,a.Phone,a.Enabled}).Skip(index*30).Take(31).ToListAsync();
        var token=Token(ctx,af);
        var files=SiteDesk.Riders();
        var export=$"/admin/riders.pdf?q={Uri.EscapeDataString(query)}&status={Uri.EscapeDataString(status)}&vehicle={Uri.EscapeDataString(vehicle)}";
        var vehicleOptions="<option value=''>Service type</option>"+string.Concat(ServicePricing.Vehicles.Select(v=>$"<option value='{E(v)}'{(vehicle==v?" selected":"")}>{E(CategoryLabel(v))}</option>"));
        var statusOptions="<option value=''>Status</option>"+string.Concat(new[]{"Pending","Approved","Rejected","Suspended"}.Select(s=>$"<option{(status==s?" selected":"")}>{E(s)}</option>"));
        var body=new StringBuilder("<div class='stat-board soft'>"+await DeskStats(ctx,db)+"</div>");
        body.Append($"<div class=desk-bar><form class='search desk-filters' method=get><label>Search<span>{Icon("search")}<input type=search name=q value='{E(query)}' placeholder='Name, mobile or plate'></span></label><label>Service<select name=vehicle>{vehicleOptions}</select></label><label>Status<select name=status>{statusOptions}</select></label><button type=submit>Filter</button></form><div class=desk-actions><details class=add-pop><summary>+ Add new rider</summary><div class=add-card>"+
            Form("/admin/riders/add",token,
            Input("name","Rider name",attributes:"required maxlength=80")+Input("phone","Mobile number","tel",attributes:"required placeholder='03XX XXXXXXX'")+
            Select("vehicle","Vehicle",ServicePricing.Vehicles)+Input("plate","Vehicle registration",attributes:"maxlength=24")+
            Input("email","Email",attributes:"maxlength=254")+Input("cnic","CNIC",attributes:"maxlength=15 placeholder='XXXXX-XXXXXXX-X'")+
            Input("password","Password","password",attributes:"required minlength=8 maxlength=128")+
            Input("confirm","Confirm password","password",attributes:"required minlength=8 maxlength=128"),"Add rider")+
            "<p class=muted>The rider signs in with this password. No SMS code is sent.</p></div></details><a class='action tone-navy' href='"+export+"'>"+Icon("download")+"Export PDF</a></div></div>");
        var riderIds = riders.Take(30).Select(row => row.r.AccountId).ToArray();
        var training = (await db.Set<TrainingCompletion>().Where(row => riderIds.Contains(row.RiderId))
            .OrderByDescending(row => row.Version).ToListAsync()).ToLookup(row => row.RiderId);
        var rows=new StringBuilder();
        foreach(var x in riders.Take(30))
        {
            files.TryGetValue(x.r.AccountId.ToString(), out var file);
            file ??= new RiderFile();
            var docs=await db.Set<Document>().Where(d=>d.RiderId==x.r.AccountId && d.Status!="Replaced").OrderByDescending(d=>d.Created).ToListAsync();
            var missing = MissingApprovalItems(x.r, docs);
            var decision = "<label class=sr-only>Review decision<select name=decision required><option value='' selected disabled>Choose</option>" +
                (missing.Count == 0 ? "<option>Approve</option>" : "<option disabled>Approve (requirements pending)</option>") +
                "<option>Reject</option><option>Suspend</option></select></label>";
            var tone = x.r.VehicleType switch { "Bike"=>"bike", "Rickshaw"=>"rick", "Cargo"=>"cargo", "Car" or "CarBusiness"=>"car", _=>"other" };
            var services = file.AlsoDelivery
                ? $"<span class='svc {tone}'>{E(CategoryLabel(x.r.VehicleType))} + Delivery</span>"
                : VehiclePill(x.r.VehicleType);
            var docsHtml = docs.Count==0 ? "" : "<div class=doc-links>"+string.Concat(docs.DistinctBy(d=>d.Kind).Take(4).Select(d=>$"<a href='/admin/doc/{d.Id}'>{E(d.Kind)}</a>"))+"</div>";
            var warn = missing.Count==0 ? "" : $"<p class=mini-warn>{E(string.Join(", ", missing))}</p>";
            var train = PartnerTraining.Review(training[x.r.AccountId].FirstOrDefault());
            var shortId = x.r.AccountId.ToString("N")[..6].ToUpperInvariant();
            rows.Append($"<tr><td class=mono>{shortId}</td><td><b>{E(x.Name)}</b><small>{E(x.Phone)}</small>{docsHtml}</td><td>{E(Blank(file.FatherName))}</td><td class=amount>{E(ShowCnic(file.Cnic))}</td><td class=amount>{E(string.IsNullOrEmpty(x.r.Plate)?"—":x.r.Plate)}</td><td>{LicenceCell(file.LicenceTo)}</td><td class=pills>{services}</td><td>{Badge(x.r.Review)}{(x.Enabled?"":" <span class='badge red'>Blocked</span>")}<small class=train>{E(train)}</small></td><td class=row-actions><a class='pill view' href='/admin/people/riders/{x.r.AccountId}'>View</a><a class='pill edit' href='/admin/rider-files?id={x.r.AccountId}'>Edit</a>"+
                Form("/admin/standing",token,Hidden("id",x.r.AccountId)+Hidden("action","approve")+Hidden("back","riders"),"Approve","row-review approve")+
                Form("/admin/standing",token,Hidden("id",x.r.AccountId)+Hidden("action","suspend")+Hidden("back","riders"),"Suspend","row-review hold")+
                Form("/admin/standing",token,Hidden("id",x.r.AccountId)+Hidden("action","block")+Hidden("back","riders"),"Block","row-review block")+
                Form($"/admin/riders/{x.r.AccountId}/remove",token,"","Delete","row-review kill")+
                "<details class=review-reason><summary>Reason</summary>"+
                Form("/admin/review",token,Hidden("id",x.r.AccountId)+decision+"<label class=sr-only>Reason<input name=reason required maxlength=240 placeholder=Reason></label>","Save","row-review")+
                "</details>"+warn+"</td></tr>");
        }
        if(rows.Length>0)
            body.Append("<div class=table-scroll><table class=desk-table><thead><tr><th>ID</th><th>Rider name</th><th>Father name</th><th>CNIC</th><th>Vehicle reg.</th><th>Licence expiry</th><th>Service</th><th>Status</th><th>Actions</th></tr></thead><tbody>"+rows+"</tbody></table></div>");
        else body.Append(Empty("No riders found",query==""?"Registered riders appear here.":"Try a different name, mobile number or plate."));
        return ConsolePage(ctx,"Rider management","Approve, suspend or open a rider. The PDF uses the filters on this page.",body+Pager(index,riders.Count>30,query,(status==""?"":"&status="+E(status))+(vehicle==""?"":"&vehicle="+E(Uri.EscapeDataString(vehicle)))),
            "");
    }

    static async Task<IResult> RidersPdf(HttpContext ctx,RideDb db,string? q,string? status,string? vehicle)
    {
        if(!StaffAccess.Has(ctx.User,"riders")) return Results.Forbid();
        var query=q?.Trim()??"";
        status = status is "Pending" or "Approved" or "Rejected" or "Suspended" ? status : "";
        vehicle = vehicle != null && ServicePricing.Vehicles.Contains(vehicle) ? vehicle : "";
        var riders=await (from r in db.Set<Rider>() join a in db.Set<Account>() on r.AccountId equals a.Id
                          where (query==""||a.Name.Contains(query)||r.Plate.Contains(query)||a.Phone.Contains(query))
                             && (status==""||r.Review==status) && (vehicle==""||r.VehicleType==vehicle)
                          orderby a.Name,r.AccountId select new{r,a.Name,a.Phone}).Take(500).ToListAsync();
        var files=SiteDesk.Riders();
        var book=SiteDesk.Load();
        var rows=riders.Select(x=>{
            files.TryGetValue(x.r.AccountId.ToString(), out var file);
            file ??= new RiderFile();
            return new[]{x.Name,x.Phone,Blank(file.FatherName),ShowCnic(file.Cnic),string.IsNullOrEmpty(x.r.Plate)?"—":x.r.Plate,CategoryLabel(x.r.VehicleType)+(file.AlsoDelivery?" + Delivery":""),string.IsNullOrEmpty(file.LicenceTo)?"—":file.LicenceTo,x.r.Review};
        }).ToList();
        var phone=string.Join(" | ",new[]{book.Phone,book.Toll}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        var when=DateTime.UtcNow.AddHours(5).ToString("yyyy-MM-dd HH:mm")+" PKT";
        var pdf=LetterPdf.Build("Rider management",book.Office+" · "+when,["Name","Mobile","Father","CNIC","Reg.","Service","Licence","Status"],rows,book.Office,phone,"Generated by Quetta Ride Admin");
        return Results.File(pdf,"application/pdf","quetta-ride-riders.pdf");
    }

    static string Blank(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
    static string ShowCnic(string value)
    {
        var digits=new string((value??"").Where(char.IsDigit).ToArray());
        return digits.Length==13 ? digits[..5]+"-"+digits[5..12]+"-"+digits[12] : Blank(value);
    }
    static string VehiclePill(string type)
    {
        var tone = type switch { "Bike"=>"bike", "Rickshaw"=>"rick", "Cargo"=>"cargo", "Car" or "CarBusiness"=>"car", _=>"other" };
        return $"<span class='svc {tone}'>{E(CategoryLabel(type))}</span>";
    }
    static string LicenceCell(string expiry)
    {
        if(string.IsNullOrWhiteSpace(expiry)) return "—";
        var note="";
        if(DateTime.TryParse(expiry,out var date))
        {
            var today=DateTime.UtcNow.AddHours(5).Date;
            if(date.Date<today) note=" <span class='badge red'>Expired</span>";
            else if(date.Date<today.AddDays(30)) note=" <span class='badge gold'>Near expiry</span>";
        }
        return E(expiry)+note;
    }

    static List<string> MissingApprovalItems(Rider rider, IEnumerable<Document> documents)
    {
        var current = documents.Where(d => d.Status != "Replaced").Select(d => d.Kind).ToHashSet();
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(rider.Plate)) missing.Add("vehicle registration number");
        if (!current.Contains("identity")) missing.Add("identity document");
        if (!current.Contains("licence")) missing.Add("driving licence");
        if (!current.Contains("bike")) missing.Add("vehicle document");
        return missing;
    }

    static async Task<IResult> SupportPage(HttpContext ctx,IAntiforgery af,RideDb db,string? q,int? page)
    {
        if(!StaffAccess.Has(ctx.User,"support")) return Results.Forbid();
        const int pageSize=30;
        int index=Math.Clamp(page??0,0,int.MaxValue/pageSize);
        string search=q?.Trim()??"";
        var query=db.Set<Ticket>().AsNoTracking();
        if(Guid.TryParse(search,out var id))
            query=query.Where(t=>t.Id==id || t.TripId==id);
        else if(search.Length>0)
            query=query.Where(t=>t.Message.Contains(search) || t.AssignedTo.Contains(search) || t.Status==search);
        var cases=await query.OrderByDescending(t=>t.Status=="Open").ThenByDescending(t=>t.Created)
            .ThenBy(t=>t.Id).Skip(index*pageSize).Take(pageSize+1).ToListAsync();
        bool hasMore=cases.Count>pageSize;
        if(hasMore) cases.RemoveAt(pageSize);
        var ids=cases.Select(x=>x.Id).ToList();
        var notes=(await db.Set<TicketNote>().Where(n=>ids.Contains(n.TicketId)).OrderBy(n=>n.Created).ToListAsync()).ToLookup(n=>n.TicketId);
        var incidents=await db.Set<IncidentDetail>().Where(i=>ids.Contains(i.TicketId)).ToDictionaryAsync(i=>i.TicketId);
        var token=Token(ctx,af);
        var body=new StringBuilder(Search("Find a case",search,"Case ID, booking ID, message, staff or status"));
        foreach(var ticket in cases)
        {
            body.Append($"<article class=panel><div class=record-heading><h2>Case {ticket.Id.ToString("N")[..8]}</h2>{Badge(ticket.Status)}</div><p class=meta>Case ID {ticket.Id}</p>"+
                $"<p class=case-message>{E(ticket.Message)}</p><p class=meta>{Time(ticket.Created)}{(StaffAccess.Has(ctx.User,"bookings")?$" · <a href='/admin/trip/{ticket.TripId}'>Trip timeline</a>":"")}</p>");
            if(incidents.TryGetValue(ticket.Id,out var incident))body.Append(IncidentReview(incident,token));
            if(notes.Contains(ticket.Id))
            {
                body.Append("<details class=notes><summary>Case notes ("+notes[ticket.Id].Count()+")</summary><ol class=timeline>");
                foreach(var note in notes[ticket.Id]) body.Append($"<li><small>{Time(note.Created)}</small><strong>{E(note.Actor)}</strong><p>{E(note.Message)}</p></li>");
                body.Append("</ol></details>");
            }
            body.Append(Form("/admin/support",token,Hidden("id",ticket.Id)+"<label>Reply or resolution<textarea name=note rows=2 required maxlength=1200></textarea></label>"+
                Select("status","Case status",["Open","Resolved"],ticket.Status),"Save case"));
            if(StaffAccess.Has(ctx.User,"finance"))
                body.Append(Form("/admin/support/credit",token,Hidden("id",ticket.Id)+"<label>Extra charge to move (PKR)<input name=amount inputmode=decimal required></label>","Credit the customer"));
            body.Append("</article>");
        }
        if(cases.Count==0) body.Append(search.Length==0?Empty("No support cases","Customer and rider cases appear here when submitted."):Empty("No matching cases","Try the full case ID or booking ID."));
        body.Append(Pager(index,hasMore,search));
        return ConsolePage(ctx,"Support cases","Open cases appear first. Search the full case history, record a reply or resolve an issue.",body.ToString());
    }

    static async Task<IResult> SaveCreditPolicy(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "finance")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!long.TryParse(form["limit"], out var rupees)) throw new RuleError("Enter the grace limit in PKR.", 400);
        await RiderCredits.SavePolicy(db, rupees * 100, form.ContainsKey("enforce"));
        Audit(db, ctx.User, "Credit policy", "credit", Rules.Pkr(rupees * 100));
        return Results.Redirect("/admin/finance");
    }

    static async Task<IResult> SaveRiderCredit(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "finance")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["rider"], out var rider)) throw new RuleError("Choose a rider.", 400);
        if (!decimal.TryParse(form["amount"], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var rupees) || rupees <= 0)
            throw new RuleError("Enter the credit amount in PKR.", 400);
        long paisa = (long)decimal.Round(rupees * 100m);
        await RiderCredits.AddCredit(db, rider, paisa, form["method"].ToString(), form["reference"].ToString(), ctx.User.Identity!.Name!);
        Audit(db, ctx.User, "Rider credit", rider.ToString(), Rules.Pkr(paisa));
        return Results.Redirect("/admin/finance");
    }

    static async Task<IResult> SaveRiderTrial(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "finance")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["rider"], out var rider)) throw new RuleError("Choose a rider.", 400);
        if (!int.TryParse(form["duration"], out var duration)) throw new RuleError("Enter the trial length.", 400);
        await RiderCredits.GrantTrial(db, rider, form["unit"].ToString(), duration, ctx.User.Identity!.Name!, form["notes"].ToString());
        Audit(db, ctx.User, "Rider trial", rider.ToString(), form["unit"].ToString());
        return Results.Redirect("/admin/finance");
    }

    static async Task<IResult> SaveRiderGrace(HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "finance")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        if (!Guid.TryParse(form["rider"], out var rider)) throw new RuleError("Choose a rider.", 400);
        if (!long.TryParse(form["limit"], out var rupees)) throw new RuleError("Enter this rider's grace in PKR.", 400);
        await RiderCredits.SetGrace(db, rider, rupees * 100);
        Audit(db, ctx.User, "Rider grace", rider.ToString(), Rules.Pkr(rupees * 100));
        return Results.Redirect("/admin/finance");
    }

    static async Task<IResult> DecideTopUp(Guid id, HttpContext ctx, RideDb db)
    {
        if (!StaffAccess.Has(ctx.User, "finance")) return Results.Forbid();
        var form = await ctx.Request.ReadFormAsync();
        await RiderCredits.DecideTopUp(db, id, form["decision"].ToString(), ctx.User.Identity!.Name!);
        Audit(db, ctx.User, "Top-up " + form["decision"], id.ToString(), "");
        return Results.Redirect("/admin/finance");
    }

    static async Task<IResult> FinancePage(HttpContext ctx,IAntiforgery af,RideDb db)
    {
        if(!StaffAccess.Has(ctx.User,"finance")) return Results.Forbid();
        var rows=await (from cash in db.Set<Cash>() join rider in db.Set<Account>() on cash.RiderId equals rider.Id
                        group cash by new{rider.Id,rider.Name} into g orderby g.Key.Name,g.Key.Id
                        select new{g.Key.Id,g.Key.Name,Held=g.Sum(x=>x.Corrected??x.Collected)}).ToListAsync();
        var token=Token(ctx,af);
        var collections = new List<(Guid Id, string Name, long Collected, long Due)>();
        foreach (var row in rows)
            collections.Add((row.Id, row.Name, row.Held, await ManualPayments.Due(db, row.Id)));
        var body=new StringBuilder(await RiderCredits.AdminBody(db, token, collections));
        var goods=await (from parcel in db.Set<Parcel>() join t in db.Set<Trip>() on parcel.TripId equals t.Id
                         join rider in db.Set<Account>() on t.RiderId equals (Guid?)rider.Id
                         where parcel.CollectedPaisa>0
                         group parcel by new{rider.Id,rider.Name} into g orderby g.Key.Name,g.Key.Id
                         select new{g.Key.Name,Collected=g.Sum(x=>x.CollectedPaisa)??0}).ToListAsync();
        if(goods.Count>0)
            body.Append("<article class=settle-card><h2>Goods cash on delivery</h2><p class=cash-help>Goods money for the sender. Not rider earnings. Not company commission.</p><ul class=goods-list>"+
                string.Concat(goods.Select(g=>"<li><span>"+E(g.Name)+"</span><b>"+E(Rules.Pkr(g.Collected))+"</b><span class='pill muted'>Collected</span></li>"))+"</ul></article>");
        return ConsolePage(ctx,"Cash & settlement","Reconcile rider collections, prepaid credits, trials, and company earned commission.",body.ToString(),
            $"<a class=action href=/admin/finance.csv>{Icon("download")}Download collection report</a>");
    }

    static async Task<IResult> SettingsPage(HttpContext ctx,IAntiforgery af,RideDb db,IConfiguration cfg,string? saved)
    {
        if(!StaffAccess.Has(ctx.User,"settings")) return Results.Forbid();
        var token=Token(ctx,af);
        var area=await db.Set<Area>().FirstAsync();
        var current=await db.Set<Policy>().OrderByDescending(p=>p.Created).FirstAsync();
        static string N(object n) => Convert.ToString(n,CultureInfo.InvariantCulture)??"";
        var fare=Panel("Fare policy","<a href='/admin/pricing'>Configure vehicle fares and preview estimates</a>");
        var boundary=Panel("Quetta service boundary","<div id=coverage-map></div><p class=field-hint>The circle follows the centre and radius. OpenStreetMap is used here so the server map key stays off this page.</p>"+Form("/admin/area",token,Input("lat","Centre latitude","number",N(area.Lat),"min=-90 max=90 step=any")+
            Input("lng","Centre longitude","number",N(area.Lng),"min=-180 max=180 step=any")+
            Input("radius","Radius (km)","number",N(area.RadiusKm),"max=100 step=any")+
            Check("enabled","Service area enabled",area.Enabled),"Save boundary"));
        var staff=Panel("Create staff account",Form("/admin/staff",token,Input("name","Username",attributes:"autocomplete=off maxlength=80")+
            Input("password","Initial password","password",attributes:"autocomplete=new-password minlength=12")+
            Select("role","Staff role",["Support","Finance","Dispatcher"]),"Create account"));
        var vehicleRates=await VehicleRatePanel(db,cfg,token);
        var notice=ServicePricing.Vehicles.Contains(saved)
            ? $"<p class=feedback role=status>{E(saved)} rates published. New quotes use these rates.</p>" : "";
        var mapScript="""
            <link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/leaflet.css">
            <script src="https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/leaflet.js"></script>
            <script>
            addEventListener('DOMContentLoaded',function(){
              if(!window.L||!document.getElementById('coverage-map')) return;
              var latEl=document.querySelector('[name=lat]'), lngEl=document.querySelector('[name=lng]'), kmEl=document.querySelector('[name=radius]');
              var lat=parseFloat(latEl&&latEl.value)||30.194, lng=parseFloat(lngEl&&lngEl.value)||67.009, km=parseFloat(kmEl&&kmEl.value)||14;
              var map=L.map('coverage-map').setView([lat,lng],12);
              L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png',{maxZoom:18,attribution:'© OpenStreetMap'}).addTo(map);
              var circle=L.circle([lat,lng],{radius:km*1000,color:'#1d4ed8',fillColor:'#1d4ed8',fillOpacity:.15}).addTo(map);
              map.fitBounds(circle.getBounds().pad(.2));
              function sync(){
                var a=parseFloat(latEl.value), b=parseFloat(lngEl.value), k=parseFloat(kmEl.value);
                if(!isFinite(a)||!isFinite(b)||!isFinite(k)||k<=0) return;
                circle.setLatLng([a,b]); circle.setRadius(k*1000); map.fitBounds(circle.getBounds().pad(.2));
              }
              [latEl,lngEl,kmEl].forEach(function(el){ if(el) el.addEventListener('input', sync); });
            });
            </script>
            """;
        return ConsolePage(ctx,"Fares and coverage","Set prices for new bookings and manage the Quetta service area.",notice+fare+"<div class=fare-split><div>"+vehicleRates+"</div><div>"+boundary+"</div></div>"+(ctx.User.IsInRole(StaffAccess.Owner)?staff:"")+mapScript);
    }

    static async Task<IResult> StaffPage(HttpContext ctx,IAntiforgery af,RideDb db,UserManager<IdentityUser> users,IConfiguration cfg,int? page)
    {
        if(!ctx.User.IsInRole("Administrator")) return Results.Forbid();
        var token=Token(ctx,af);
        var prefs=await db.Set<OperationsPreferences>().FindAsync(1);
        var channels=await db.Set<RideChannels>().FindAsync(1);
        string Channel(string label,string key,string? value)=>$"<label>{label}<input name='{key}' maxlength='400' value='{E(value??"")}'></label>";
        var body=new StringBuilder(Panel("Support contact & alerts",Form("/admin/operations",token,
            "<label>Verified support phone<input type=tel name=phone value='"+E(prefs?.SupportPhone??cfg["Support:Phone"])+"' placeholder='+92…'></label>"+
            "<label>Staffed hours (Quetta)<input name=hours maxlength=160 value='"+E(prefs?.SupportHours??cfg["Support:Hours"])+"'></label>"+
            Channel("WhatsApp support number","whatsapp",channels?.WhatsApp)+Channel("JazzCash wallet top-up instructions","jazzcash",channels?.JazzCash)+Channel("Easypaisa wallet top-up instructions","easypaisa",channels?.Easypaisa)+Channel("Bank transfer wallet top-up instructions","bank",channels?.Bank)+Check("push","Send Android push alerts",prefs?.PushEnabled!=false)+Input("counters","Rider counter steps, rupees (one time)","text",string.IsNullOrWhiteSpace(prefs?.CounterSteps)?"10,20":prefs!.CounterSteps,"maxlength=40 placeholder=10,20")+Input("parcelcap","Maximum declared parcel value (PKR)","number",(prefs?.ParcelCapRupees is >=1000 and <=100000?prefs.ParcelCapRupees:10000).ToString(),"min=1000 max=100000"),"Save contact and alerts")));
        var index=Math.Clamp(page??0,0,10000);
        var admins=(await users.GetUsersInRoleAsync("Administrator")).Select(u=>u.Id).ToList();
        admins.AddRange((await users.GetUsersInRoleAsync(StaffAccess.Scoped)).Select(u=>u.Id));
        var staff=await users.Users.Where(u=>!admins.Contains(u.Id)).OrderBy(u=>u.UserName).ThenBy(u=>u.Id).Skip(index*30).Take(31).ToListAsync();
        foreach(var user in staff.Take(30))
        {
            var roles=await users.GetRolesAsync(user);
            var enabled=!await users.IsLockedOutAsync(user);
            body.Append(Panel(user.UserName??"Staff",Form("/admin/staff/access",token,Hidden("id",user.Id)+
                Select("role","Role",Setup.Roles.Where(r=>r!="Administrator" && r!=StaffAccess.Scoped),roles.FirstOrDefault())+Check("enabled","Account enabled",enabled)+
                Input("reason","Change reason",attributes:"maxlength=180"),"Update access")));
        }
        if(staff.Count==0) body.Append(Empty("No staff accounts on this page","Manage non-administrator accounts here after creating them in Settings."));
        return ConsolePage(ctx,"Staff access & notifications","Manage support availability, push alerts and staff access.",body+Pager(index,staff.Count>30,null));
    }
}

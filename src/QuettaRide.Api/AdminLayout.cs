using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;

namespace QuettaRide;

public static partial class AdminEndpoints
{
    const string Brand = "<span class=brand><img src=/ops-mark.svg width=44 height=44 alt=''><span>City Ride<small>C-Ride</small></span></span>";

    static IResult DocumentPage(string title, string page, int status = 200) =>
        Results.Content($"""
            <!doctype html><html lang="en"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1"><meta name="theme-color" content="#101f3b">
            <title>{E(title)} · City Ride</title><link rel="icon" type="image/svg+xml" href="/ops-mark.svg">
            <link rel="stylesheet" href="/ops.css"><link rel="stylesheet" href="/look.css"></head><body><a class="skip" href="#content">Skip to content</a>{page}</body></html>
            """, "text/html; charset=utf-8", statusCode: status);

    static IResult LoginPage(HttpContext ctx, IAntiforgery af, bool requiresCode, string user = "", string error = "")
    {
        var form = Input("user","Username",value:user,attributes:"autocomplete=username autocapitalize=none spellcheck=false") +
            Input("password","Password","password",attributes:"autocomplete=current-password");
        if (requiresCode)
            form += "<label>Authenticator code<input name=code inputmode=numeric autocomplete=one-time-code aria-describedby=code-help required></label>" +
                    "<p class=field-hint id=code-help>Enter the code from your authenticator app.</p>";
        var alert = error == "" ? "" : $"<p class=notice role=alert>{E(error)}</p>";
        return DocumentPage("Sign in",$"""
            <main id="content" class="login">
              <div class="login-card">
                <aside class="login-art" aria-label="City Ride operations">
                  {Brand}
                </aside>
                <section class="login-panel">
                  <div><h1>Staff sign in</h1><p class="lead">Sign in to manage rides and fleet operations.</p></div>
                  {alert}{Form("/admin/login",Token(ctx,af),form,"Sign in")}
                </section>
              </div>
            </main>
            """);
    }

    static IResult ConsolePage(HttpContext ctx, string title, string description, string body, string action = "", int status = 200)
    {
        string path = ctx.Request.Path.Value ?? "/admin";
        var nav = new StringBuilder();
        void Link(string href,string label,string symbol)
        {
            var selected = path.Equals(href,StringComparison.OrdinalIgnoreCase) || (href!="/admin" && path.StartsWith(href+"/",StringComparison.OrdinalIgnoreCase)) || (href == "/admin/dispatch" && path.StartsWith("/admin/trip/",StringComparison.Ordinal));
            nav.Append($"<a href='{href}'{(selected ? " aria-current=page" : "")}>{Icon(symbol)}<span>{E(label)}</span></a>");
        }
        Link("/admin","Dashboard","signal");
        void Group(string name,Action links)
        {
            int start=nav.Length;
            links();
            if(start==nav.Length)return;
            bool open=nav.ToString(start,nav.Length-start).Contains("aria-current=page");
            nav.Insert(start,$"<details class=nav-section {(open?"open":"")}><summary>{E(name)}</summary>");
            nav.Append("</details>");
        }
        void Module(string code,string? label=null,string? url=null)
        {
            if(!StaffAccess.Has(ctx.User,code))return;
            var m=StaffAccess.Modules.First(x=>x.Code==code);
            Link(url??m.Url,label??m.Label,m.Icon);
        }
        Group("Operations",()=>{
            Module("bookings","Live rides","/admin/dispatch/live");
            Module("bookings","Completed rides","/admin/dispatch/completed");
            Module("bookings","Cancelled rides","/admin/dispatch/cancelled");
            Module("bookings","Ride requests","/admin/dispatch/requests");
            Module("bookings","Dispatch board");Module("merchants");Module("orders");Module("commutes");Module("support");
        });
        Group("Fleet & Users",()=>{
            Module("riders","Riders & Drivers");Module("bookings","Customers","/admin/people/customers");
            Module("riders","Rider ranks & profiles","/admin/people/riders");
        });
        Group("Finance & Pricing",()=>{
            Module("settings","Fare policy","/admin/pricing");Module("finance","Promos & discounts","/admin/promos");
            Module("bonuses","Rider targets & rewards","/admin/targets");Module("bonuses");Module("finance");
            Module("finance","Rider commission","/admin/commission");Module("wallet");Module("companies");Module("instalments");
        });
        Group("Analytics & Logs",()=>{
            if(StaffAccess.Has(ctx.User,"bookings")||StaffAccess.Has(ctx.User,"finance")||StaffAccess.Has(ctx.User,"riders"))
                Link("/admin/reports","Reports & exports","chart");
            if(ctx.User.IsInRole(StaffAccess.Owner))Link("/admin/activity","Audit logs","clock");
        });
        Group("Configuration",()=>{
            Module("settings");Module("zones");Module("features");
            if(StaffAccess.Has(ctx.User,"settings"))Link("/admin/site","Public pages","pages");
            if(StaffAccess.Has(ctx.User,"settings"))Link("/admin/notices","Screen messages","alerts");
            if(StaffAccess.Has(ctx.User,"riders"))Link("/admin/rider-files","Rider files","riders");
            if(ctx.User.IsInRole(StaffAccess.Owner)){
                Link("/admin/access","Administrators","riders");Link("/admin/operations","Staff & alerts","alerts");
            }
        });
        var token = Token(ctx,ctx.RequestServices.GetRequiredService<IAntiforgery>());
        var user = ctx.User.Identity?.Name ?? "Staff";
        var role = StaffRole(ctx);
        return DocumentPage(title,$"""
            <header class="ops-bar">
              <button type="button" id="rail-toggle" aria-controls="ops-rail" aria-expanded="true" aria-label="Toggle navigation" title="Toggle navigation"><svg width="20" height="20" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><path d="M3 5h14M3 10h14M3 15h14"/></svg></button>
              <a class="ops-brand" href="/admin">{Brand}</a>
              <form class="global-search" method="get" action="/admin/find" role="search">
                <label><span class="sr-only">Global search</span><span>{Icon("search")}<input type="search" name="q" placeholder="Global Search (Name, CNIC, Phone, Reg No.)" aria-label="Search customers, riders and rides"></span></label>
              </form>
              <div class="ops-tools">
                <div class="alert-bell">
                  <button type="button" id="bell" aria-expanded="false" aria-controls="bell-panel" title="Complaints">
                    <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><path d="M5 17h14l-2-4V9a5 5 0 0 0-10 0v4zM10 20a2.5 2.5 0 0 0 4 0"/></svg>
                    <span id="bell-count" hidden>0</span>
                  </button>
                  <div id="bell-panel" hidden>
                    <strong>Open complaints</strong>
                    <div id="bell-list"></div>
                    <a href="/admin/support">Open complaints</a>
                  </div>
                </div>
                <div class="account-menu">
                  <button type="button" id="account-toggle" aria-expanded="false" aria-controls="account-panel" aria-label="Account menu" title="Account menu">
                    <svg width="20" height="20" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><path d="M3 5h14M3 10h14M3 15h14"/></svg>
                    <span class="account-role">{E(role)}</span>
                    <span class="account-name">{E(user)}</span>
                  </button>
                  <div id="account-panel" class="account-panel" hidden>
                    <p class="account-id"><strong>{E(user)}</strong><small>{E(role)}</small></p>
                    <a href="/admin/profile">{Icon("user")}<span>Profile</span></a>
                    <a href="/admin/profile#password">{Icon("settings")}<span>Edit password</span></a>
                    <div class="ops-themes" role="group" aria-label="Appearance"><button type="button" data-choice="white" aria-pressed="true">Light</button><button type="button" data-choice="dark" aria-pressed="false">Dark</button></div>
                    <div class="ops-themes" role="group" aria-label="Text size"><button type="button" data-size="s">S</button><button type="button" data-size="m">M</button><button type="button" data-size="l">L</button></div>
                    <a href="/admin/login">{Icon("login")}<span>Sign in</span></a>
                    <form method="post" action="/admin/logout">{token}<button class="ops-exit" aria-label="Sign out" title="Sign out">{Icon("signout")}<span>Sign out</span></button></form>
                  </div>
                </div>
              </div>
            </header>
            <div class="shell">
              <aside class="rail" id="ops-rail">
                <nav class="navigation" aria-label="Operations">{nav}</nav>
              </aside>
              <script src="/admin-shell.js"></script>
              {ComplaintBell()}
              <main class="workspace" id="content"><header class="page-heading"><div><h1>{E(title)}</h1><p class="lead">{E(description)}</p></div><div class="heading-tools">{action}{(action.Contains("window.print", StringComparison.Ordinal) ? "" : "<button type=\"button\" class=\"tone-ghost\" onclick=\"window.print()\">Print report</button>")}</div></header>{body}</main>
            </div>
            <script src="/fast-table.js"></script>
            """,status);
    }

    static string ComplaintBell() => """
        <script>
        (function(){
          var btn=document.getElementById('bell'), panel=document.getElementById('bell-panel'), badge=document.getElementById('bell-count'), list=document.getElementById('bell-list');
          if(!btn||!panel) return;
          var last=Number(sessionStorage.getItem('qr-complaints')||'-1');
          function beep(){ try { var ctx=new (window.AudioContext||window.webkitAudioContext)(); var o=ctx.createOscillator(), g=ctx.createGain(); o.frequency.value=880; o.connect(g); g.connect(ctx.destination); g.gain.value=.05; o.start(); o.stop(ctx.currentTime+.16); } catch(e) {} }
          function paint(data){
            var n=data.count||0; badge.hidden=n<1; badge.textContent=n>9?'9+':String(n);
            list.replaceChildren();
            (data.items||[]).forEach(function(item){ var a=document.createElement('a'); a.href=item.href||'/admin/support'; a.textContent=(item.when?item.when+' · ':'')+(item.title||'Complaint'); list.appendChild(a); });
            if(!data.items||!data.items.length){ var p=document.createElement('p'); p.textContent='No open complaints.'; list.appendChild(p); }
            if(last>=0 && n>last) beep();
            last=n; sessionStorage.setItem('qr-complaints', String(n));
          }
          btn.addEventListener('click', function(e){ e.stopPropagation(); panel.hidden=!panel.hidden; btn.setAttribute('aria-expanded', String(!panel.hidden)); });
          document.addEventListener('click', function(e){ if(!e.target.closest('.alert-bell')) panel.hidden=true; });
          function pull(){ fetch('/admin/alerts.json',{credentials:'same-origin'}).then(function(r){ return r.ok?r.json():null; }).then(function(d){ if(d) paint(d); }).catch(function(){}); }
          pull(); setInterval(pull, 20000);
        })();
        </script>
        """;

    static string StaffRole(HttpContext ctx)
    {
        var role = Setup.Roles.FirstOrDefault(ctx.User.IsInRole) ?? "Staff";
        return role switch { StaffAccess.Owner => "Super admin", StaffAccess.Scoped => "Delegated admin", _ => role };
    }

    static string Icon(string name)
    {
        var strokes = name switch {
            "dispatch" => "<path d='M3 12 12 3l9 9-9 9z'/><path d='M8 13v-2h7m-3-3 3 3-3 3'/>",
            "riders" => "<circle cx='9' cy='8' r='3'/><path d='M3 20v-2a6 6 0 0 1 12 0v2M16 5a3 3 0 0 1 0 6m1 3a5 5 0 0 1 4 5'/>",
            "support" => "<path d='M21 12a8 8 0 0 1-8 8H9l-5 2 1-5a8 8 0 1 1 16-5z'/><path d='M8.5 10.5h7m-7 4h4'/>",
            "finance" => "<path d='M5 3h14v18l-3-2-4 2-4-2-3 2z'/><path d='M8.5 8H15m-6.5 4H15'/>",
            "settings" => "<path d='M3 7h8m5 0h5M3 17h3m5 0h10'/><circle cx='13.5' cy='7' r='2.5'/><circle cx='8.5' cy='17' r='2.5'/>",
            "shield" => "<path d='M12 3 5 6v6c0 4.2 2.8 7.2 7 9 4.2-1.8 7-4.8 7-9V6z'/><path d='M9 12l2 2 4-4'/>",
            "alerts" => "<path d='M5 17h14l-2-4V9a5 5 0 0 0-10 0v4zM10 20a2.5 2.5 0 0 0 4 0'/>",
            "signout" => "<path d='M9 4H4v16h5m5-13 5 5-5 5m-6-5h11'/>",
            "login" => "<path d='M14 4h6v16h-6M10 12H3m0 0 4-4m-4 4 4 4'/>",
            "user" => "<circle cx='12' cy='8' r='3.2'/><path d='M5.5 19a6.5 6.5 0 0 1 13 0'/>",
            "signal" => "<circle cx='12' cy='12' r='1.5'/><path d='M8.5 8.5a5 5 0 0 0 0 7m7-7a5 5 0 0 1 0 7M5.5 5.5a9 9 0 0 0 0 13m13-13a9 9 0 0 1 0 13'/>",
            "shop" => "<path d='M3 10l2-6h14l2 6M3 10q2 4 5 0 2 4 4 0 2 4 4 0 3 4 5 0M5 13v7h14v-7M9 20v-5h4v5'/>",
            "parcel" => "<path d='M3 7l9-5 9 5v10l-9 5-9-5zM3 7l9 5 9-5M12 12v10M7.5 4.5l9 5v3'/>",
            "calendar" => "<path d='M4 6h16v15H4zM8 3v6m8-6v6M4 11h16M8 15h3'/>",
            "wallet" => "<path d='M20 8H5a2 2 0 0 1 0-4l11-2v6M4 8v10a2 2 0 0 0 2 2h14V8zM20 12h-5v4h5'/>",
            "company" => "<path d='M4 21V5h10v16M14 10h6v11M2 21h20M7 9h4m-4 4h4m-3 8v-4h3v4'/>",
            "award" => "<path d='M6 9a6 6 0 1 0 12 0 6 6 0 1 0-12 0M8 14l-2 8 5-3 2 2 2-6m0 0 3 6 2-1-3-7'/>",
            "instalments" => "<path d='M3 5h18v14H3zM3 9h18M7 15h4m3 0h3'/>",
            "zones" => "<path d='M2 6l7-3 6 3 7-3v15l-7 3-6-3-7 3zM9 3v15m6-12v15'/>",
            "switches" => "<path d='M8 6h8a6 6 0 0 1 0 12H8A6 6 0 0 1 8 6zM13 12a3 3 0 1 0 6 0 3 3 0 1 0-6 0'/>",
            "search" => "<circle cx='10.5' cy='10.5' r='6.5'/><path d='m16 16 4.5 4.5'/>",
            "download" => "<path d='M12 3v12m-5-5 5 5 5-5M4 15v5h16v-5'/>",
            "print" => "<path d='M6 9V3h12v6M6 17H4a2 2 0 0 1-2-2v-4a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v4a2 2 0 0 1-2 2h-2'/><path d='M6 13h12v8H6z'/>",
            "chart" => "<path d='M4 19V5M4 19h16'/><path d='M8 16v-5M12 16V8M16 16v-3'/>",
            "pages" => "<path d='M6 3h9l4 4v14H6zM14 3v5h5M8 12h8M8 16h6'/>",
            "clock" => "<circle cx='12' cy='12' r='8'/><path d='M12 7v5l3 2'/>",
            _ => ""
        };
        return $"<svg aria-hidden='true' focusable='false' width='20' height='20' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'>{strokes}</svg>";
    }

    static string Form(string action,string token,string body,string button,string style = "") =>
        $"<form action='{action}' method=post class='fields {style}'>{token}{body}<button type=submit>{E(button)}</button></form>";
    static string Input(string name,string label,string type="text",string value="",string attributes="") =>
        $"<label>{E(label)}<input required type='{type}' name='{name}' value='{E(value)}' {attributes}></label>";
    static string Select(string name,string label,IEnumerable<string> options,string? current=null) =>
        $"<label>{E(label)}<select name='{name}'>"+string.Concat(options.Select(o=>$"<option{(current==o?" selected":"")}>{E(o)}</option>"))+"</select></label>";
    static string Check(string name,string label,bool enabled) =>
        $"<label class=check><input type=checkbox name='{name}' {(enabled?"checked":"")}>{E(label)}</label>";
    static string Panel(string heading,string content) =>
        $"<section class=panel><h2>{E(heading)}</h2>{content}</section>";
    static string Empty(string title,string detail) =>
        $"<div class=empty><strong>{E(title)}</strong><p>{E(detail)}</p></div>";
    static string Badge(string state)
    {
        var tone = state switch {
            "Searching" or "Open" or "Pending" => "gold",
            "Approved" or "Approved (development)" or "Completed" or "Online" or "Resolved" or "Active" or "Gold" or "Verified" => "green",
            "Assigned" or "Arrived" or "InProgress" or "Silver" => "blue",
            "Cancelled" or "Suspended" or "Rejected" or "Blocked" => "red",
            _ => "gray"
        };
        return $"<span class='badge {tone}'>{E(state)}</span>";
    }
    static string Search(string label,string? query,string hint) =>
        $"<form class=search method=get><label>{E(label)}<span>{Icon("search")}<input type=search name=q value='{E(query)}' placeholder='{E(hint)}'></span></label><button type=submit>Search</button></form>";
    static string Pager(int page,bool hasMore,string? query,string extra="")
    {
        if(page==0&&!hasMore) return "";
        var filter=(string.IsNullOrEmpty(query)?"":"&amp;q="+E(WebUtility.UrlEncode(query)))+extra;
        var prev=page>0?$"<a rel=prev href='?page={page-1}{filter}'>Previous</a>":"";
        var next=hasMore?$"<a rel=next href='?page={page+1}{filter}'>Next</a>":"";
        return $"<nav class=pager aria-label=Pagination>{prev}<span>Page {page+1}</span>{next}</nav>";
    }
    static bool WantsHtml(HttpContext ctx) =>
        ctx.Request.GetTypedHeaders().Accept?.Any(a=>string.Equals(a.MediaType.Value,"text/html",StringComparison.OrdinalIgnoreCase)&&a.Quality!=0)==true;
    static IResult ErrorPage(HttpContext ctx,int status,string message)
    {
        var path=ctx.Request.Path.Value??"";
        var href=path switch {
            _ when path.StartsWith("/admin/settings/rates/",StringComparison.Ordinal) => "/admin/settings#vehicle-rates",
            _ when path.StartsWith("/admin/features/",StringComparison.Ordinal) => "/admin/features",
            _ when path.StartsWith("/admin/access/",StringComparison.Ordinal) => "/admin/access",
            "/admin/review" => "/admin/riders", "/admin/settle" => "/admin/finance", "/admin/support" => "/admin/support",
            "/admin/area" or "/admin/fare" or "/admin/staff" => "/admin/settings",
            "/admin/operations" or "/admin/staff/access" => "/admin/operations",
            _ when path.StartsWith("/admin/trip/") && Guid.TryParse(path.Split('/').ElementAtOrDefault(3),out var id) && status!=404 => $"/admin/trip/{id}",
            _ => "/admin"
        };
        return ConsolePage(ctx,"Request unavailable",message,$"<a class=action href='{href}'>Return to workspace</a>",status:status);
    }
}

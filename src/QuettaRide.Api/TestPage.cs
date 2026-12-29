namespace QuettaRide;

internal static class TestPage
{
    public static IResult Render(HttpContext context)
    {
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Results.Content(Html, "text/html; charset=utf-8");
    }

    private const string Html = """
<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Test a ride · City Ride</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#f5f6ef;color:#152236;font:1rem/1.55 "Segoe UI",Roboto,sans-serif}
header{background:#12233d;color:#fff;border-bottom:4px solid #edb34f}header div,main{max-width:54rem;margin:auto;padding:1rem 1.25rem}
header div{display:flex;align-items:center;gap:.6rem;font-size:1.18rem;font-weight:720}header span{color:#ffc971}
main{padding-block:2rem 3rem}h1,h2,p{margin:0 0 .65rem}h1{font-size:clamp(2.1rem,6vw,3.4rem);letter-spacing:-.045em;line-height:1.1}
h2{font-size:1.35rem;line-height:1.25}section{margin-top:1.6rem}.apps{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,17rem),1fr));gap:1rem}
article,.guide{background:#fff;border:1px solid #cad1db;border-radius:16px;padding:1.25rem}
article{display:flex;flex-direction:column}article p{flex:1}a,button,input{font:inherit}a,button{font-weight:650}
a{display:block;text-align:center;background:#0a2b5c;color:white;text-decoration:none;border-radius:9px;padding:.7rem}
a:hover{background:#082044}button{background:#e2e8f0;border:1px solid #9fabbd;color:#13243e;border-radius:8px;cursor:pointer;padding:.55rem .8rem}
label{display:block;font-size:.91rem;font-weight:650;margin:.9rem 0 .35rem}.field{display:flex;gap:.4rem}input{min-width:0;width:100%;border:1px solid #9fabbd;border-radius:8px;padding:.45rem;font-family:monospace}
.guide ol{padding-left:1.4rem;margin-bottom:0}.guide li+li{margin-top:.55rem}#status{min-height:1.6em;color:#384559;margin-top:1rem}
:focus-visible{outline:3px solid #a45707;outline-offset:3px}[hidden]{display:none!important}
</style></head><body><header><div><span aria-hidden="true">◆</span> City Ride</div></header>
<main><h1>Test a ride together</h1><p>Choose a role on each Android phone. You can test from different cities using the simulated pickup in Quetta.</p>
<p id="status" role="status">Open the full invitation link to load your sign-in codes.</p>
<section class="apps" aria-label="Test apps">
<article><h2>Live customer app</h2><p>Use this when the private test server is closed. Sign in with your own mobile number.</p>
<a href="/downloads/QuettaRide-Customer.apk" download>Download live customer app</a></article>
<article><h2>Live rider app</h2><p>Install this on the rider’s phone. Go online, accept a request, and complete the ride. Sign in with the rider’s own mobile number.</p>
<a href="/downloads/QuettaRide-Rider.apk" download>Download live rider app</a></article>
<article><h2>Customer test</h2><p>Request a ride, choose your rider and check the fare. Only works while a test session is open.</p>
<a href="/downloads/QuettaRide-Customer-Test.apk" download>Download customer APK</a>
<div class="credentials" hidden><label for="customer">Customer testing code</label><div class="field"><input id="customer" readonly spellcheck="false"><button data-copy="customer" aria-label="Copy customer code">Copy</button></div></div></article>
<article><h2>Rider</h2><p>Go online, make an offer and complete the trip.</p>
<a href="/downloads/QuettaRide-Rider-Test.apk" download>Download rider APK</a>
<div class="credentials" hidden><label for="rider">Rider testing code</label><div class="field"><input id="rider" readonly spellcheck="false"><button data-copy="rider" aria-label="Copy rider code">Copy</button></div></div></article>
</section>
<section class="guide"><h2>Your first test ride</h2><ol>
<li>Install your APK and copy its code on this phone. Open the app, paste it into <strong>Private testing code</strong> and tap <strong>Sign in</strong>. If you are already signed in, continue with that account.</li>
<li><strong>Rider</strong> — Go online at the simulated Quetta Railway Station pickup.</li>
<li><strong>Customer</strong> — Choose <strong>Quetta Railway Station</strong> to <strong>Liaquat Bazaar</strong>, review the quote and request a ride.</li>
<li>The rider responds to the request. The customer selects their friend’s offer and gives them the trip PIN after arrival.</li>
<li>The rider enters the PIN, starts and completes the trip, then records the simulated cash fare. Compare the customer receipt with the rider’s earnings.</li>
</ol></section><noscript>Enable JavaScript to display the sign-in codes.</noscript></main>
<script>
const statusLine=document.getElementById('status');
async function loadCodes(){
  const share=location.hash.slice(1);
  if(!/^[a-f0-9]{64}$/i.test(share)) return;
  statusLine.textContent='Loading your testing codes…';
  try{
    let browser;
    try{browser=localStorage.getItem('qr-test-browser-v1')}catch{}
    if(!/^[a-f0-9]{24}$/.test(browser||'')){
      browser=Array.from(crypto.getRandomValues(new Uint8Array(12)),b=>b.toString(16).padStart(2,'0')).join('');
      try{localStorage.setItem('qr-test-browser-v1',browser)}catch{}
    }
    const response=await fetch('/testing/api/testing/guest',{method:'POST',credentials:'omit',cache:'no-store',
      headers:{'Content-Type':'application/json'},body:JSON.stringify({share,browser})});
    if(!response.ok){
      const message=response.status===403?'This invitation has changed. Ask your host for the current test link.':
        [404,410].includes(response.status)?'This test session is closed. Ask your host for the next session.':
        response.status===429?'Please wait a minute, then reload for your codes.':'Codes are temporarily unavailable. Reload to try again.';
      throw new Error(message);
    }
    const result=await response.json();
    for(const role of ['customer','rider']) document.getElementById(role).value=result[role];
    document.querySelectorAll('.credentials').forEach(el=>el.hidden=false);
    statusLine.textContent='Codes ready on this phone. Testing closes '+new Date(result.endsAt).toLocaleString()+'.';
  }catch(error){statusLine.textContent=error instanceof TypeError?'Connection failed. Check your internet and reload.':error.message;}
}
document.querySelectorAll('[data-copy]').forEach(button=>button.addEventListener('click',async()=>{
  const input=document.getElementById(button.dataset.copy);
  try{await navigator.clipboard.writeText(input.value);button.textContent='Copied';setTimeout(()=>button.textContent='Copy',1800);}
  catch{input.focus();input.select();statusLine.textContent='Code selected. Use your phone’s Copy command.';}
}));
loadCodes();
</script></body></html>
""";
}

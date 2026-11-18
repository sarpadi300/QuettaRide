"""Run against a disposable, independently started API. Python 3.10+, no packages."""
import concurrent.futures
import base64
import csv
import datetime as dt
import re
import struct
import zlib
import json
import os
import pathlib
import socket
import statistics
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
import uuid
import sys
import transport
from operations import Forms, Operator
from batches import check_batches
from corporate import check_corporate

ROOT = pathlib.Path(__file__).resolve().parents[1]
CONFIGURATION = os.environ.get("QR_TEST_CONFIGURATION", "Debug")
DLL = ROOT / "src/QuettaRide.Api/bin" / CONFIGURATION / "net10.0/QuettaRide.Api.dll"
PORT = 0
timings = {}
host = None
in_process = "--in-process" in sys.argv
challenge_times = {}

def send(path, body=None, headers=None, method=None):
    if host:
        return host.send(path, body, headers or {}, method)
    return transport.network(f"http://127.0.0.1:{PORT}", path, body, headers or {}, method)


class LiveUpdates:
    """A SignalR JSON client over HTTP long polling, usable with TestServer and Kestrel."""
    def __init__(self, token):
        self.headers = {"Authorization": "Bearer " + token, "Content-Type": "text/plain"}
        status, response, _ = send("/live/negotiate?negotiateVersion=1", "", self.headers)
        assert status == 200, status
        negotiation = json.loads(response)
        assert any(t["transport"] == "LongPolling" for t in negotiation["availableTransports"])
        self.path = "/live?id=" + negotiation["connectionToken"]
        assert send(self.path, headers=self.headers)[:2] == (200, "")
        status, _, _ = send(self.path, '{"protocol":"json","version":1}\x1e', self.headers)
        assert status == 200
        frames = self.read()
        assert {} in frames, frames
        self.events = self.notifications(frames)

    def read(self):
        status, raw, _ = send(self.path, headers=self.headers)
        assert status == 200, status
        return [json.loads(frame) for frame in raw.split("\x1e") if frame]

    @staticmethod
    def notifications(frames):
        return [frame["arguments"][0] for frame in frames if frame.get("target") == "refresh"]

    def wait_for(self, kind):
        deadline = time.monotonic() + 20
        while not any(event["kind"] == kind for event in self.events):
            assert time.monotonic() < deadline, (kind, self.events)
            self.events.extend(self.notifications(self.read()))
        return next(event for event in self.events if event["kind"] == kind)

    def close(self):
        assert send(self.path, headers=self.headers, method="DELETE")[0] in (200, 202)


def api(path, data=None, token=None, ok=(200, 204)):
    body = json.dumps(data) if data is not None else None
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    start = time.perf_counter()
    status, raw, _ = send("/api/"+path, body, headers)
    label="offer acceptance" if path.startswith("partner/offers/") and data and data.get("accept") else "/".join(path.split("/")[:2])
    timings.setdefault(label, []).append((time.perf_counter()-start)*1000)
    if status not in ok:
        raise AssertionError(f"{path}: {status} {raw[:350]!r}")
    return status, json.loads(raw) if raw else None


def session(phone, role):
    _, c = api("auth/request", {"phone": phone, "role": role})
    challenge_times[phone] = time.monotonic()
    api("auth/verify", {"challenge": c["challenge"], "code": "invalid"}, ok=(400,))
    _, s = api("auth/verify", {"challenge": c["challenge"], "code": c["developmentCode"]})
    api("auth/verify", {"challenge": c["challenge"], "code": c["developmentCode"]}, ok=(400,))
    if role=="Customer":
        _,fresh=api("auth/refresh",{"token":s["refreshToken"]})
        api("auth/refresh",{"token":s["refreshToken"]},ok=(401,))
        api("history",token=s["accessToken"],ok=(401,))
        return fresh["accessToken"]
    return s["accessToken"]


def parallel(calls):
    with concurrent.futures.ThreadPoolExecutor(max_workers=len(calls)) as ex:
        results = [ex.submit(fn) for fn in calls]
        return [r.result() for r in results]


def poll(fn, seconds=12):
    until = time.monotonic()+seconds
    while time.monotonic() < until:
        result = fn()
        if result:
            return result
        time.sleep(.25)
    raise AssertionError("Timed out waiting for worker")


def journey(folder):
    global PORT
    if not in_process:
        with socket.socket() as s:
            s.bind(("127.0.0.1", 0))
            PORT = s.getsockname()[1]
    env = transport.local_environment(ASPNETCORE_ENVIRONMENT="Development", Development__Simulation="true", DataDirectory=folder, Diagnostics__MeasureSearch="true",
               Dispatch__OfferSeconds="90", Dispatch__PickupSeconds="120", Dispatch__SearchSeconds="150", ASPNETCORE_URLS=f"http://127.0.0.1:{PORT}")
    # Optional PG integration run. Its disposable database must be named QRDB.
    if os.environ.get("QR_TEST_POSTGRES"):
        env["Development__UsePostgres"]="true"
        env["ConnectionStrings__QRDB"]=os.environ["QR_TEST_POSTGRES"]
    else:
        env["Development__UsePostgres"]="false"
    password="Qr!"+uuid.uuid4().hex
    proc = None
    def start():
        global host
        if in_process:
            dll = ROOT/"tests/QuettaRide.TestHost/bin"/CONFIGURATION/"net10.0/QuettaRide.TestHost.dll"
            p = subprocess.Popen([transport.apphost(dll)], cwd=ROOT, env=env, stdin=subprocess.PIPE,
                                 stdout=subprocess.PIPE, stderr=log, text=True, encoding="utf-8")
            host = transport.TestHost(p)
        else:
            p = subprocess.Popen([transport.apphost(DLL)], cwd=ROOT/"src/QuettaRide.Api", env=env, stdout=log, stderr=log)
        for _ in range(80):
            if p.poll() is not None:
                raise AssertionError("API exited")
            try:
                if api("info")[1]["development"]:
                    return p
            except OSError:
                pass
            time.sleep(.25)
        p.terminate()
        raise AssertionError("API did not start")
    def stop(process):
        if in_process:
            process.stdin.close()
        else:
            process.terminate()
        try:
            process.wait(timeout=15)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait(timeout=15)

    def restart(**windows):
        nonlocal proc
        stop(proc)
        env.update(windows)
        proc=start()
    with open(pathlib.Path(folder)/"server.log", "ab") as log:
        try:
            subprocess.run([transport.apphost(DLL),"--bootstrap"], cwd=ROOT/"src/QuettaRide.Api",
                           env=dict(env,Bootstrap__User="journey-admin",Bootstrap__Password=password),
                           stdout=log,stderr=log,check=True,timeout=40)
            proc = start()
            customer = session("03000000001", "Customer")
            admin = Operator(send)
            assert Forms(admin.login("journey-admin",password)).fields("/admin/logout")
            admin.page("/admin/settings")
            admin.page("/admin/staff",{"name":"journey-support","password":password,"role":"Support"},302)
            support=Operator(send)
            support.login("journey-support",password)
            assert support.page("/admin/finance",expected=302)==""
            riders = [session("03000000002", "Partner"),session("03000000003","Partner")]
            api("me", {"name":"Journey customer"}, customer)
            assert api("me", token=customer)[1]["name"] == "Journey customer"
            api("device", {"token":"test-notification-recipient"}, customer)
            api("device", {"token":"test-notification-recipient"}, customer)
            assert send("/live/negotiate?negotiateVersion=1", "", {})[0] == 401
            headers={"Authorization":"Bearer "+riders[0],"Content-Type":"application/octet-stream"}
            assert send("/api/partner/documents/photo",b"this is not a photo",headers)[0]==400
            def chunk(kind,data):
                return struct.pack(">I",len(data))+kind+data+struct.pack(">I",zlib.crc32(kind+data))
            image=b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",1,1,8,2,0,0,0))+chunk(b"IDAT",zlib.compress(b"\x00\x10\x20\x30"))+chunk(b"IEND",b"")
            for kind in ["photo","identity","licence","bike"]:
                status,raw,_=send("/api/partner/documents/"+kind,image,headers)
                assert status==200,(status,raw)
                if kind=="photo":photo_id=json.loads(raw)["id"]
            riders_page=admin.page("/admin/riders?q=Demo%20Rider%20A")
            rider_id=Forms(riders_page).fields("/admin/review")["id"]
            assert send("/admin/doc/"+photo_id)[0]==302
            support.page("/admin/doc/"+photo_id,expected=302)
            def location(i, seconds=0, accuracy=8, expected=(204,)):
                observed = dt.datetime.now(dt.timezone.utc) + dt.timedelta(seconds=seconds)
                return api("partner/location", {"lat":30.194+i*.001, "lng":67.002, "accuracy":accuracy,
                                                 "observed":observed.isoformat()}, riders[i], ok=expected)
            location(0, seconds=-180, expected=(422,))
            location(0, accuracy=120, expected=(422,))
            location(0)
            location(0, seconds=-2, expected=(409,))
            api("partner/online",{"online":True},riders[0],ok=(409,))
            admin.page("/admin/review",{"id":rider_id,"decision":"Approve","reason":"Verified test submissions"},302)
            for i, r in enumerate(riders):
                if i==1:
                    api("partner/online", {"online": True}, r, ok=(409,))
                    location(i, seconds=-100)
                    api("partner/online", {"online": True}, r, ok=(409,))
                location(i)
                api("partner/online", {"online":True},r)
            api("partner/offers",token=customer,ok=(403,))
            _, places=api("places?q=",token=customer)
            route={"pickup":places[0],"destination":places[1]}
            api("customer/quotes",dict(route,destination={"lat":0,"lng":0,"name":"Outside"}),customer,ok=(422,))
            def book():
                _, q=api("customer/quotes",route,customer)
                b={"quoteId":q["id"],"operation":str(uuid.uuid4()),"note":"Station gate"}
                results=parallel([lambda:api("customer/book",b,customer)[1] for _ in range(2)])
                assert results[0]["id"]==results[1]["id"]
                return results[0]["id"],q
            def offers():
                o=[api("partner/offers",token=r)[1] for r in riders]
                return o if all(o) else None
            def accept(r, o):
                return api("partner/offers/"+o["id"],{"accept":True},r,ok=(200,409))
            trip,q=book()
            os1=poll(offers)
            admin.page("/admin/settings")
            admin.page("/admin/fare",{"base":25000,"km":5500,"min":25000,"bps":1800},302)
            assert api("trips/"+trip,token=customer)[1]["quote"]["fare"]==q["fare"]
            # Outstanding offers must survive a process restart with their persisted expiry.
            restart()
            got=parallel([lambda i=i:accept(riders[i],os1[i][0]) for i in range(2)])
            assert sorted(x[0] for x in got)==[200,409], got
            idx=next(i for i,x in enumerate(got) if x[0]==200)
            rider=riders[idx]; loser=riders[1-idx]; path="trips/"+trip
            assert api("active",token=rider)[1]["trip"]["id"]==trip
            assert api(path,token=rider)[1]["pin"] is None
            api(path,token=loser,ok=(404,))
            api(path,{"action":"arrive"},rider)
            api(path,{"action":"start","pin":"bad"},rider,ok=(400,))
            api(path,{"action":"start","pin":"bad"},rider,ok=(429,))
            api(path,{"action":"reset-pin"},customer)
            pin=api(path,token=customer)[1]["pin"]
            for _ in range(2):api(path,{"action":"start","pin":pin},rider)
            api(path,{"action":"cancel","reason":"late"},customer,ok=(409,))
            for _ in range(2):api(path,{"action":"complete"},rider)
            def cash():return api(path,{"action":"cash","amount":q["fare"],"operation":"same"},rider)
            parallel([cash,cash])
            receipt=api(path,token=customer)[1]
            assert receipt["cash"]["collected"]==q["fare"]
            assert api("partner/earnings",token=rider)[1]["due"]==q["commission"]
            _, ticket=api(path+"/support",{"message":"Please check this receipt"},customer)
            api("customer/"+path+"/rating",{"stars":5,"message":"Good"},customer)
            assert "CashRecorded" in admin.page("/admin/trip/"+trip)
            assert trip in admin.page("/admin/finance.csv")
            finance=admin.page("/admin/finance")
            form=Forms(finance).fields("/admin/settle")
            for _ in range(2):
                admin.page("/admin/settle",dict(form,amount=q["commission"],reason="Test settlement"),302)
            assert api("partner/earnings",token=rider)[1]["due"]==0
            timeline=admin.page("/admin/trip/"+trip)
            correction=dict(Forms(timeline).fields("/admin/trip/"+trip+"/correct"), after=q["fare"]-100, reason="Recounted cash")
            for _ in range(2):admin.page("/admin/trip/"+trip+"/correct",correction,302)
            revised=api(path,token=customer)[1]["cash"]
            assert revised["reported"]==q["fare"] and revised["collected"]==q["fare"]-100
            row, = csv.DictReader(admin.page("/admin/finance.csv").splitlines())
            assert row["Trip"]==trip and int(row["ExpectedPaisa"])==q["fare"]
            assert int(row["ReportedPaisa"])==q["fare"] and int(row["CollectedPaisa"])==q["fare"]-100
            assert int(row["CommissionPaisa"])==q["commission"]
            assert not list(csv.DictReader(admin.page("/admin/finance.csv?to=2000-01-01").splitlines()))
            assert "Please check this receipt" in support.page("/admin/support")
            note="The corrected receipt is available in your trip history."
            support.page("/admin/support", {"id":ticket["id"],"note":note,"status":"Resolved"},302)
            case, = api("support", token=customer)[1]
            assert (case["id"], case["status"], case["notes"]) == (ticket["id"], "Resolved", [note])
            assert api("support", token=rider)[1] == []
            trip,_=book(); os2=poll(offers);path="trips/"+trip
            raced=parallel([lambda:api(path,{"action":"cancel","reason":"Changed plans"},customer),lambda:accept(riders[0],os2[0][0])])
            assert api(path,token=customer)[1]["state"]=="Cancelled"
            assert api("active",token=riders[0])[1]["trip"] is None
            # Only the timeout scenario needs accelerated deadlines. Refresh GPS after process startup.
            restart(Dispatch__OfferSeconds="9", Dispatch__PickupSeconds="15", Dispatch__SearchSeconds="12")
            for i in range(2):
                location(i)
            trip,_=book();os3=poll(offers);accept(riders[0],os3[0][0]);path="trips/"+trip
            poll(lambda:api(path,token=customer)[1]["state"]=="Searching",24)
            assert api("active",token=riders[0])[1]["trip"] is None
            reoffer=poll(lambda:api("partner/offers",token=riders[1])[1])[0]
            assert reoffer["id"]!=os3[1][0]["id"]
            assert accept(riders[1],os3[1][0])[0]==409
            poll(lambda:api(path,token=customer)[1]["state"]=="NoRiderFound",20)
            assert accept(riders[1],reoffer)[0]==409
            restart(Dispatch__OfferSeconds="90", Dispatch__PickupSeconds="120", Dispatch__SearchSeconds="150")

            api("auth/request",{"role":"Customer","phone":"03000000005"},ok=(400,))
            api("auth/request",{"role":"Partner","phone":"03000000004"},ok=(400,))
            stranger=session("03000000004","Customer")
            check_batches(api,customer,stranger,riders,route,location,poll,parallel)
            check_corporate(api,admin,customer,riders,route,location,poll)
            operations=admin.page("/admin/operations")
            staff=Forms(operations).fields("/admin/staff/access")["id"]
            access={"id":staff,"role":"Dispatcher","enabled":"on","reason":"Dispatch coverage"}
            admin.page("/admin/staff/access",access,302)
            support.page("/admin",expected=302)
            dispatcher=Operator(send)
            dispatcher.login("journey-support",password)
            dispatcher.page("/admin/support",expected=302)
            dispatcher.page("/admin/riders")
            admin.page("/admin/operations",{"phone":"+92810000000","hours":"09:00–17:00","push":"on"},302)
            public=api("info")[1]
            assert (public["supportPhone"],public["supportHours"])==("+92810000000","09:00–17:00")

            # Wait for the regular OTP cooldown before starting the timed dispatch.
            phone="03000000002"
            time.sleep(max(0, 45.2 - (time.monotonic() - challenge_times[phone])))
            _,challenge=api("auth/request",{"phone":phone,"role":"Partner"})
            proof={"challenge":challenge["challenge"],"code":challenge["developmentCode"]}
            api("account/close",proof,riders[1],ok=(400,))
            for i in range(2):
                location(i)
            api("partner/online", {"online": False}, riders[1])
            trip,_=book()
            path="trips/"+trip
            dispatch_path="/admin/trip/"+trip
            assert Forms(dispatcher.page(dispatch_path)).fields(dispatch_path+"/offer")
            dispatcher.page(dispatch_path+"/offer",{"rider":rider_id,"reason":"Nearest reviewed rider"},302)
            offered=poll(lambda:api("partner/offers",token=riders[0])[1])[0]
            assert accept(riders[0],offered)[0]==200
            api("account/close",proof,riders[0],ok=(409,))
            assigned=api(path,token=customer)[1]
            assert assigned["photo"]==photo_id and assigned["position"]["stale"] is False
            photo_path="customer/"+path+"/photo/"+photo_id
            photo=api(photo_path,token=customer)[1]
            assert base64.b64decode(photo["image"],validate=True).startswith(b"\xff\xd8")
            api(photo_path,token=riders[1],ok=(403,))
            customer_live=LiveUpdates(customer)
            observer_live=LiveUpdates(riders[1])
            try:
                location(0)
                notice=customer_live.wait_for("Location")
                assert uuid.UUID(notice["eventId"])
                dispatcher.page(dispatch_path+"/cancel",{"reason":"Operations cancellation"},302)
                assert "DispatchOffer" in dispatcher.page(dispatch_path)
                assert api(path,token=customer)[1]["state"]=="Cancelled"
                api(photo_path,token=customer,ok=(404,))
                # A subsequent offer gives the observer a positive delivery after the private update.
                api("partner/online", {"online": True}, riders[1])
                following,_=book()
                observer_live.wait_for("Offer")
                assert all(event["kind"]!="Location" for event in observer_live.events)
                api("trips/"+following,{"action":"cancel","reason":"End of notification test"},customer)
            finally:
                customer_live.close()
                observer_live.close()
            api("account/close",dict(proof,code="invalid"),riders[0],ok=(400,))
            api("account/close",proof,riders[0])
            api("me",token=riders[0],ok=(401,))
            admin.page("/admin/doc/"+photo_id,expected=404)
            assert {item["id"] for item in api("history",token=customer)[1]}.issuperset({trip,following})
            area=Forms(admin.page("/admin/settings")).fields("/admin/area")
            area.pop("enabled",None)
            admin.page("/admin/area",area,302)
            api("customer/quotes",route,customer,ok=(422,))
            admin.page("/admin/area",dict(area,enabled="on"),302)
            api("customer/quotes",route,customer)
            admin.page("/admin/operations")
            access.pop("enabled")
            admin.page("/admin/staff/access",access,302)
            dispatcher.page("/admin/riders",expected=302)
            disabled=Operator(send)
            disabled.page("/admin/login")
            disabled.page("/admin/login",{"user":"journey-support","password":password})
            disabled.page("/admin",expected=302)
            admin.page("/admin")
            admin.page("/admin/logout",{},302)
            admin.page("/admin",expected=302)
            api("auth/logout",{},customer);api("history",token=customer,ok=(401,))
            print("PASS: OTP, session rotation, profile, mobile/staff roles and revocation, private photos, rider review, GPS validation, service area changes, booking and assignment races, restart, fare version, PIN, cash and settlement retries, reconciled CSV, support resolution, rating, dispatch cancellation and pickup timeout, manual dispatch, live update delivery and isolation, account closure and logout")
            for key, v in timings.items():
                if "quotes" in key or "offer" in key:
                    print(key, "count",len(v),"median ms",round(statistics.median(v),1),"max ms",round(max(v),1))
            log.flush()
            measurements=[float(s) for s in re.findall(r"Nearby rider search ([0-9.]+) ms",(pathlib.Path(folder)/"server.log").read_text(errors="replace"))]
            assert measurements
            print("nearby search count",len(measurements),"median ms",round(statistics.median(measurements),1),"max ms",round(max(measurements),1))
        except Exception:
            log.flush()
            print((pathlib.Path(folder)/"server.log").read_text(errors="replace")[-2400:])
            raise
        finally:
            if proc and proc.poll() is None:
                stop(proc)

if __name__=="__main__":
    with tempfile.TemporaryDirectory(prefix="qr-journey-") as store:
        journey(store)

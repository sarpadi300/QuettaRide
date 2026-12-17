"""Verify customer-selected ride offers over real HTTP against a disposable development database."""
import base64
import datetime as dt
import tempfile
import uuid

import journey as j
from local_api import restartable_api
from operations import Forms


def check(admin, restart):
    buyer = j.session("03000000001","Customer")
    other = j.session("03000000004","Customer")
    riders = [j.session("03000000002","Partner"), j.session("03000000003","Partner")]
    profiles = [j.api("me",token=r)[1] for r in riders]
    assert all(p["approved"] and p["vehicleType"]=="Bike" for p in profiles)
    near = {"name":"Station entrance","lat":30.194,"lng":67.002}
    far = {"name":"Northern entrance","lat":30.208,"lng":67.002}
    dest = {"name":"Destination gate","lat":30.201,"lng":67.018}
    points = [(30.1942,67.002),(30.2082,67.002)]

    def gps(i):
        lat,lng = points[i]
        j.api("partner/location",{"lat":lat,"lng":lng,"accuracy":6,"observed":dt.datetime.now(dt.timezone.utc).isoformat()},riders[i])

    def online(i):
        gps(i)
        j.api("partner/online",{"online":True},riders[i])

    def begin(customer, pickup=near, vehicle="Bike", choose=True, adjustment=0):
        quote = j.api("customer/quotes",{"pickup":pickup,"destination":dest,"vehicleType":vehicle,"serviceType":"Ride"},customer)[1]
        body = {"quoteId":quote["id"],"operation":str(uuid.uuid4()),"note":"Customer selection QA"}
        route = "customer/ride-searches" if choose else "customer/book"
        if adjustment:
            assert quote["offerStepPaisa"] == 500
            for invalid in (quote["fare"]+1, quote["fareDetails"]["minimumOfferPaisa"]-500, quote["maximumOfferPaisa"]+500):
                j.api(route,dict(body,offeredFarePaisa=invalid),customer,ok=(400,))
            body["offeredFarePaisa"] = quote["fare"] + adjustment
        booked = j.api(route,body,customer)[1]
        assert booked["state"]=="Searching" and j.api(route,body,customer)[1]["id"]==booked["id"]
        if adjustment:
            j.api(route,dict(body,offeredFarePaisa=quote["fare"]),customer,ok=(409,))
            j.api(route,{k:v for k,v in body.items() if k!="offeredFarePaisa"},customer,ok=(409,))
            agreed = j.api("trips/"+booked["id"],token=customer)[1]["quote"]
            assert agreed["fare"] == quote["fare"]+adjustment
            assert agreed["commission"] == (agreed["fare"]*1200+5000)//10000
            assert agreed["fareDetails"]["customerAdjustmentPaisa"] == adjustment
            quote = agreed
        return booked["id"],quote

    def invites(i):
        return j.api("partner/offers",token=riders[i])[1]

    def invitation(i, pickup):
        return j.poll(lambda:next((o for o in invites(i) if o["pickup"]==pickup["name"]),None),20)

    def answer(i, invite, take=True, ok=(200,)):
        return j.api("partner/offers/"+invite["id"],{"accept":take},riders[i],ok=ok)

    def listed(trip,customer=buyer,sort="recommended"):
        return j.api(f"customer/ride-searches/{trip}/offers?sort={sort}",token=customer)[1]

    def select(trip,offer,customer=buyer,ok=(200,)):
        return j.api(f"customer/ride-searches/{trip}/select",{"offerId":offer["id"]},customer,ok=ok)

    def cancel(trip,customer):
        return j.api("trips/"+trip,{"action":"cancel","reason":"End of test scenario"},customer)

    def finish(trip,customer,i,q,rating=None):
        path = "trips/"+trip
        rider = riders[i]
        assert j.api(path,token=rider)[1]["pin"] is None
        j.api(path,{"action":"arrive"},rider)
        pin=j.api(path,token=customer)[1]["pin"]
        assert len(pin)==4
        j.api(path,{"action":"start","pin":pin},rider)
        j.api(path,{"action":"complete"},rider)
        receipt={"action":"cash","amount":q["fare"],"operation":str(uuid.uuid4())}
        if j.api(path,token=customer)[1]["customerChooses"] or q["fareDetails"]["customerAdjustmentPaisa"]:
            for wrong in (q["fare"]-100,q["fare"]+100):
                j.api(path,dict(receipt,amount=wrong),rider,ok=(400,))
        j.api(path,receipt,rider)
        j.api(path,receipt,rider)
        paid=j.api(path,token=customer)[1]
        assert paid["state"]=="Completed" and paid["cash"]["collected"]==q["fare"]
        assert paid["cash"]["commission"]==q["commission"] and paid["quote"]["fare"]==q["fare"]
        if rating is not None:
            j.api("customer/"+path+"/rating",{"stars":rating,"message":"Actual completed fixture ride"},customer)

    # The experienced rider earns actual trip and rating history through the normal APIs.
    online(0)
    for stars in (4,5,None):
        trip,q=begin(buyer,choose=False,adjustment=-500 if stars==4 else 0)
        offer=invitation(0,near)
        assert answer(0,offer)[1]["state"]=="Assigned"
        finish(trip,buyer,0,q,stars)
    print("Prepared three completed rides and two customer ratings through the normal endpoints.",flush=True)
    online(0)
    online(1)
    trip,locked=begin(buyer,adjustment=1000)
    assert j.api("trips/"+trip,token=buyer)[1]["customerChooses"] is True
    assert listed(trip)["offers"]==[]
    for token,status in [(other,404),(riders[1],403)]:
        j.api("customer/ride-searches/"+trip+"/offers",token=token,ok=(status,))
    a,b = j.parallel([lambda:invitation(0,near),lambda:invitation(1,near)])
    assert a["customerChooses"] and b["customerChooses"]
    assert a["fare"]==b["fare"]==locked["fare"]
    assert answer(1,b)[1]["state"]=="Searching"
    assert [o["offerId"] for o in listed(trip)["offers"]]==[b["id"]]
    # A rider who already proposed must see and accept the customer's revised price.
    fare_path = f"customer/trips/{trip}/fare"
    new_fare = locked["fare"] + 500
    changed = j.api(fare_path,{"version":0,"fare":new_fare},buyer)[1]
    assert changed["fare"] == new_fare and changed["version"] == 1
    assert listed(trip)["offers"] == []
    select(trip,b,ok=(404,409))
    revised = j.api("trips/"+trip,token=buyer)[1]["quote"]
    assert revised["fare"] == new_fare
    assert revised["fareDetails"]["customerAdjustmentPaisa"] == locked["fareDetails"]["customerAdjustmentPaisa"]+500
    assert revised["commission"] == (new_fare*1200+5000)//10000
    a,b = j.parallel([lambda:invitation(0,near),lambda:invitation(1,near)])
    assert a["fare"] == b["fare"] == new_fare
    answer(1,b)
    locked = revised
    assert answer(0,a)[1]["state"]=="Searching"
    answer(1,a,False,ok=(404,))
    proposal=next(o for o in invites(0) if o["id"]==a["id"])
    assert proposal["state"]=="Proposed"
    j.api("trips/"+trip,token=riders[0],ok=(404,))
    select(trip,a,other,(404,))
    before=listed(trip)
    assert before["fare"]==locked["fare"] and before["state"]=="Searching"
    rows=before["offers"]
    assert [o["offerId"] for o in rows]==[a["id"],b["id"]], rows
    assert [o["rank"] for o in rows]==[1,2]
    assert [(o["name"],o["plate"],o["vehicleType"]) for o in rows]==[(p["name"],"••• "+p["plate"][-3:],"Bike") for p in profiles]
    assert (rows[0]["stars"],rows[0]["ratingCount"],rows[0]["completedTrips"])==(4.5,2,3)
    assert (rows[1]["stars"],rows[1]["ratingCount"],rows[1]["completedTrips"])==(None,0,0)
    assert 0 < rows[0]["etaSeconds"] < rows[1]["etaSeconds"]
    assert 0 < rows[0]["pickupMetres"] < rows[1]["pickupMetres"]
    for row in rows:
        assert row["fare"]==locked["fare"]
        assert not set(row).intersection({"phone","contact","pin","lat","lng","position","riderId","customerId"})
        assert all(p["phone"] not in str(row) for p in profiles)
    assert not j.api("active",token=riders[0])[1]["trip"]
    admin.page("/admin/settings")
    admin.page("/admin/fare",{"base":60000,"km":9000,"min":60000,"bps":1700},302)
    restart()
    gps(0)
    gps(1)
    restored=listed(trip)
    assert restored["fare"]==locked["fare"] and [o["offerId"] for o in restored["offers"]]==[a["id"],b["id"]]
    assert j.api("trips/"+trip,token=buyer)[1]["quote"]["fareDetails"]==locked["fareDetails"]
    assert select(trip,a)[1]["state"]=="Assigned"
    assert select(trip,a)[1]["id"]==trip
    select(trip,b,ok=(409,))
    assert j.api("active",token=riders[0])[1]["trip"]["id"]==trip
    assert j.api("trips/"+trip,token=buyer)[1]["plate"]==profiles[0]["plate"]
    assert not j.api("active",token=riders[1])[1]["trip"]
    j.api("trips/"+trip,token=riders[1],ok=(404,))
    earnings=j.api("partner/earnings",token=riders[0])[1]
    finish(trip,buyer,0,locked)
    settled=j.api("trips/"+trip,token=buyer)[1]
    assert settled["quote"]["fareDetails"]==locked["fareDetails"] and settled["pin"] is None
    history=next(row for row in j.api("history",token=buyer)[1] if row["id"]==trip)
    assert history["state"]=="Completed" and history["fare"]==locked["fare"]
    after=j.api("partner/earnings",token=riders[0])[1]
    assert after["held"]-earnings["held"]==locked["fare"]
    assert after["due"]-earnings["due"]==locked["commission"]
    assert after["net"]-earnings["net"]==locked["fare"]-locked["commission"]
    print(f"Example: experienced rider {rows[0]['stars']}/5 from {rows[0]['ratingCount']} ratings, "
          f"{rows[0]['completedTrips']} previous trips, ETA {rows[0]['etaSeconds']}s; "
          f"new rider {rows[1]['ratingCount']} ratings, {rows[1]['completedTrips']} trips, ETA {rows[1]['etaSeconds']}s. "
          f"Quoted and collected PKR {settled['cash']['collected']/100:.2f}, commission PKR {locked['commission']/100:.2f}, "
          f"rider net PKR {(after['net']-earnings['net'])/100:.2f}.",flush=True)
    print("PASS persisted real rider proposals, recommendation independent of response time, genuine ratings and history, protected disclosure, selection, locked fare and commission")

    # The new rider is slightly closer. Both real pickup estimates land in the same two-minute band.
    same_band = {"name":"Midway pickup","lat":30.2015,"lng":67.002}
    for i in range(2): online(i)
    near_tie,_=begin(buyer,same_band)
    a,b=j.parallel([lambda:invitation(0,same_band),lambda:invitation(1,same_band)])
    answer(1,b); answer(0,a)
    recommended=listed(near_tie)["offers"]
    soonest=listed(near_tie,sort="eta")["offers"]
    assert [o["offerId"] for o in recommended]==[a["id"],b["id"]]
    assert [o["offerId"] for o in soonest]==[b["id"],a["id"]]
    experienced_eta,new_eta=(o["etaSeconds"] for o in recommended)
    assert new_eta<experienced_eta and new_eta//120==experienced_eta//120
    print(f"PASS same two-minute ETA band: Recommended ranked the 4.5-star rider ({experienced_eta}s) first; "
          f"Soonest pickup ranked the nearer new rider ({new_eta}s) first.",flush=True)
    cancel(near_tie,buyer)

    # A different pickup gives the new rider the shorter ETA while the experienced rider remains top-rated.
    for i in range(2): online(i)
    trip,q=begin(buyer,far)
    assert q["fare"]!=locked["fare"]
    a,b=j.parallel([lambda:invitation(0,far),lambda:invitation(1,far)])
    answer(0,a); answer(1,b)
    assert [r["offerId"] for r in listed(trip,sort="eta")["offers"]]==[b["id"],a["id"]]
    assert [r["offerId"] for r in listed(trip,sort="rating")["offers"]]==[a["id"],b["id"]]
    raced=j.parallel([lambda:select(trip,a,ok=(200,409)),lambda:select(trip,b,ok=(200,409))])
    assert sorted(s for s,_ in raced)==[200,409],raced
    selected=next(i for i,(s,_) in enumerate(raced) if s==200)
    assert j.api("active",token=riders[selected])[1]["trip"]["id"]==trip
    assert j.api("active",token=riders[1-selected])[1]["trip"] is None
    cancel(trip,buyer)
    for viewer in (buyer,riders[selected]):
        assert j.api("trips/"+trip,token=viewer)[1]["state"]=="Cancelled"
        history=j.api("history",token=viewer)[1]
        assert all(row["id"]!=trip and row["state"]=="Completed" for row in history)

    # One rider proposes on two customers' trips. Only one customer's selection can commit.
    trip,_=begin(buyer,near)
    second,_=begin(other,far)
    a,b=j.parallel([lambda:invitation(0,near),lambda:invitation(0,far)])
    answer(0,a); answer(0,b)
    outcomes=j.parallel([lambda:select(trip,a,buyer,(200,409)),lambda:select(second,b,other,(200,409))])
    assert sorted(s for s,_ in outcomes)==[200,409],outcomes
    winner=0 if outcomes[0][0]==200 else 1
    assert j.api("active",token=riders[0])[1]["trip"]["id"]==[trip,second][winner]
    for search,customer in [(trip,buyer),(second,other)]: cancel(search,customer)
    print("PASS independent ETA and rating sorts and concurrent selection across candidates and customers")

    # Withdrawing a proposal immediately removes the option and makes a stale selection fail.
    trip,_=begin(buyer)
    a=invitation(0,near)
    answer(0,a); answer(0,a,False)
    assert listed(trip)["offers"]==[]
    select(trip,a,ok=(409,))
    cancel(trip,buyer)

    # Check fresh location and short-lived proposals independently, against actual wall clock.
    for setting in ("Dispatch__FreshSeconds","Dispatch__ProposalSeconds"):
        restart(**{"Dispatch__FreshSeconds":"120","Dispatch__ProposalSeconds":"90",setting:"6"})
        online(0)
        trip,_=begin(buyer)
        a=invitation(0,near)
        answer(0,a)
        assert listed(trip)["offers"]
        j.poll(lambda:not listed(trip)["offers"],18)
        select(trip,a,ok=(409,))
        cancel(trip,buyer)

    # An approved car and an approved bike receive only the matching invitations.
    restart(Dispatch__FreshSeconds="120",Dispatch__ProposalSeconds="90")
    online(1)
    changing,_=begin(buyer,far)
    prior=invitation(1,far)
    answer(1,prior)
    page = admin.page("/admin/riders?q=Demo%20Rider%20B")
    rider_id = Forms(page).fields("/admin/review")["id"]
    admin.page("/admin/people/riders/"+rider_id+"/desk", {"name":"Ranked test car","plate":"QA-CAR","vehicle":"Car","rank":"Bronze"}, 302)
    assert listed(changing)["offers"]==[]
    select(changing,prior,ok=(409,))
    cancel(changing,buyer)
    gps(1)
    j.api("partner/online",{"online":True},riders[1],ok=(409,))
    png=base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGMQUDAAAACkAGE0Zn1yAAAAAElFTkSuQmCC")
    headers={"Authorization":"Bearer "+riders[1],"Content-Type":"application/octet-stream"}
    for kind in ("identity","licence","bike"):
        assert j.send("/api/partner/documents/"+kind,png,headers)[0]==200
    admin.page("/admin/riders?q=Ranked")
    rider_id=Forms(admin.page("/admin/riders?q=Ranked")).fields("/admin/review")["id"]
    admin.page("/admin/review",{"id":rider_id,"decision":"Approve","reason":"Reviewed test car documents"},302)
    online(0); online(1)
    bike,_=begin(buyer,near)
    car,_=begin(other,far,"Car")
    bike_offer=invitation(0,near); car_offer=invitation(1,far)
    assert not any(o["pickup"]==far["name"] for o in invites(0))
    assert not any(o["pickup"]==near["name"] for o in invites(1))
    answer(0,bike_offer); answer(1,car_offer)
    assert [o["vehicleType"] for o in listed(bike)["offers"]]==["Bike"]
    assert [o["vehicleType"] for o in listed(car,other)["offers"]]==["Car"]
    select(car,car_offer,other)
    cancel(bike,buyer); cancel(car,other)
    restart(Dispatch__SearchSeconds="8",Dispatch__OfferSeconds="5",Dispatch__ProposalSeconds="5")
    trip,_=begin(buyer,near)
    j.poll(lambda:j.api("trips/"+trip,token=buyer)[1]["state"]=="NoRiderFound",24)
    assert listed(trip)["offers"]==[]
    retry="customer/ride-searches/"+trip+"/retry"
    j.api(retry,{},other,ok=(404,))
    reopened=j.api(retry,{},buyer)[1]
    assert reopened["id"]==trip and reopened["state"]=="Searching"
    assert j.api(retry,{},buyer)[1]["deadline"]==reopened["deadline"]
    assert listed(trip)["offers"]==[]
    cancel(trip,buyer)
    print("PASS withdrawal, stale GPS, expired proposals, vehicle approval and filtering, no-rider timeout and idempotent retry")


if __name__=="__main__":
    with tempfile.TemporaryDirectory(prefix="qr-ranked-") as folder:
        with restartable_api(folder,Dispatch__OfferSeconds="120",Dispatch__ProposalSeconds="120",
                             Dispatch__SearchSeconds="180",Dispatch__PickupSeconds="120",
                             Dispatch__FreshSeconds="120") as (operator,restart):
            check(operator,restart)

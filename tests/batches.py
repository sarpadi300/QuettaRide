"""Verify private batch creation, per-drop fare confirmation, dispatch and delivery."""
import uuid


def check_batches(api, customer, stranger, riders, route, location, poll, parallel):
    base = "customer/batches"
    parcel = {"recipientName":"Test recipient A", "recipientPhone":"03150000001",
              "description":"Books", "codPaisa":7500}
    first = {"destination":route["destination"], "parcel":parcel}
    second = {"destination":dict(route["destination"], name="Second entrance"),
              "parcel":dict(parcel, recipientName="Test recipient B", recipientPhone="03150000002", codPaisa=0)}
    data = {"operation":str(uuid.uuid4()), "pickup":route["pickup"], "drops":[first, second]}
    for invalid in ([], [first]*21, [first, dict(second, parcel=dict(parcel, recipientPhone="invalid"))]):
        api(base, dict(data,drops=invalid), customer, ok=(400,))
    api(base, dict(data,drops=[dict(first, destination={"lat":0,"lng":0,"name":"Outside"})]), customer, ok=(422,))
    assert api(base,token=customer)[1] == []
    # Two submissions that race must return the same batch and preserve both rows exactly once.
    result = parallel([lambda: api(base,data,customer)[1]["id"] for _ in range(2)])
    assert result[0] == result[1]
    api(base, dict(data,drops=[first]), customer, ok=(409,))
    path = base+"/"+result[0]
    api(path,token=riders[0],ok=(403,))
    assert api(base,token=stranger)[1] == []
    api(path,token=stranger,ok=(404,))
    assert api(base,token=customer)[1][0]["count"] == 2
    drops = api(path,token=customer)[1]["drops"]
    assert [d["status"] for d in drops] == ["Pending","Pending"]
    assert [d["parcel"]["recipientPhone"] for d in drops] == ["+923150000001","+923150000002"]
    items = [path+"/drops/"+d["id"] for d in drops]
    api(items[0]+"/quote",{},stranger,ok=(404,))
    quotes = [api(i+"/quote",{},customer)[1] for i in items]
    assert api(items[0]+"/quote",{},customer)[1]["id"] == quotes[0]["id"]
    assert all(q["serviceType"]=="Parcel" and q["fare"]>0 for q in quotes)
    assert all(d["status"]=="Quoted" for d in api(path,token=customer)[1]["drops"])
    api("customer/book", {"quoteId":quotes[0]["id"],"note":"","operation":"outside-batch","parcel":parcel}, customer,ok=(409,))
    api(items[0]+"/dispatch",{"quoteId":quotes[1]["id"]},customer,ok=(409,))
    api(items[0]+"/dispatch",{"quoteId":quotes[0]["id"]},stranger,ok=(404,))
    location(0)
    def dispatch(n, expected=(200,)):
        return api(items[n]+"/dispatch",{"quoteId":quotes[n]["id"]},customer,ok=expected)[1]
    booked, again = parallel([lambda:dispatch(0),lambda:dispatch(0)])
    assert booked == again and booked["state"] == "Searching"
    dispatch(1,(409,))
    trip = "trips/"+booked["id"]
    offer = poll(lambda:api("partner/offers",token=riders[0])[1])[0]
    assert parcel["recipientName"] not in str(offer) and "recipientPhone" not in offer
    api("partner/offers/"+offer["id"],{"accept":True},riders[0])
    rider_view = api(trip,token=riders[0])[1]
    assert rider_view["parcel"]["recipientPhone"] == "+923150000001" and not rider_view["parcel"]["deliveryCode"]
    api(trip,token=riders[1],ok=(404,))
    customer_view = api(trip,token=customer)[1]
    assert not customer_view["parcel"]["deliveryCode"]
    api(trip,{"action":"arrive"},riders[0])
    api(trip,{"action":"start","pin":customer_view["pin"]},riders[0])
    delivery_code = api(trip,token=customer)[1]["parcel"]["deliveryCode"]
    api(trip,{"action":"complete","deliveryCode":delivery_code,"codCollectedPaisa":7500},riders[0])
    api(trip,{"action":"cash","amount":quotes[0]["fare"],"operation":str(uuid.uuid4())},riders[0])
    assert api(trip,token=riders[0])[1]["parcel"]["recipientPhone"] is None
    booked2 = dispatch(1)
    api("trips/"+booked2["id"],{"action":"cancel","reason":"Second recipient requested another day"},customer)
    final = api(path,token=customer)[1]["drops"]
    assert [(d["tripId"],d["status"]) for d in final] == [(booked["id"],"Completed"), (booked2["id"],"Cancelled")]
    print("PASS private bulk recipients, atomic validation, quote and dispatch retries, one active parcel, recipient confirmation, COD, fare and status per drop")

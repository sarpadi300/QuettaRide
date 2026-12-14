"""Exercise a shop checkout and wallet settlement with a disposable API."""
import datetime as dt
import json
import urllib.parse
import tempfile
import uuid

import journey as j
from local_api import local_api


def check(folder):
    with local_api(folder) as admin:
        buyer = j.session("03000000001", "Customer")
        stranger = j.session("03000000004", "Customer")
        rider = j.session("03000000002", "Partner")
        catalog = j.api("customer/shops", token=buyer)[1]
        store = next(s for s in catalog if s["id"] == "station-demo")
        item = store["items"][0]
        dest = {"name": "Delivery entrance", "lat": 30.201, "lng": 67.014}
        cart = {"storeId": store["id"], "destination": dest, "items": [{"sku": item["sku"], "quantity": 2, "unitPaisa": 1}]}
        for invalid in ([], [{"sku": item["sku"], "quantity": 0}], cart["items"] * 2):
            j.api("customer/shops/estimate", dict(cart, items=invalid), buyer, ok=(400,))
        j.api("customer/shops/estimate", dict(cart, items=[{"sku":"missing", "quantity":1}]), buyer, ok=(422,))
        j.api("customer/shops", token=rider, ok=(403,))
        preview = j.api("customer/shops/estimate", cart, buyer)[1]
        q = preview["quote"]
        assert q["serviceType"] == "Shop" and q["vehicleType"] == "Bike"
        assert preview["goodsPaisa"] == 2 * item["unitPaisa"] and preview["totalPaisa"] == preview["goodsPaisa"] + q["fare"]
        op = str(uuid.uuid4())
        order = {"quoteId": q["id"], "operation": op, "recipientName": "Test recipient", "recipientPhone": "03151111111", "codPaisa": 1}
        j.api("customer/book", {"quoteId":q["id"], "operation":op, "note":""}, buyer, ok=(409,))
        j.api("customer/shops/checkout", order, stranger, ok=(404,))
        now = dt.datetime.now(dt.timezone.utc).isoformat()
        j.api("partner/location", {"lat":30.1944, "lng":67.0002, "observed":now, "accuracy":8}, rider)
        j.api("partner/online", {"online": True}, rider)
        trip = j.api("customer/shops/checkout", order, buyer)[1]
        assert trip == j.api("customer/shops/checkout", order, buyer)[1]
        path = "trips/" + trip["id"]
        assert j.api(path+"/basket", token=buyer)[1]["goodsPaisa"] == preview["goodsPaisa"]
        j.api(path+"/basket", token=stranger, ok=(404,))
        j.api(path+"/basket", token=rider, ok=(404,))
        offer = j.poll(lambda: j.api("partner/offers", token=rider)[1])[0]
        j.api("partner/offers/"+offer["id"], {"accept":True}, rider)
        assert j.api(path+"/basket", token=rider)[1]["items"] == preview["items"]
        assert j.api(path, token=buyer)[1]["parcel"]["codPaisa"] == preview["goodsPaisa"]
        j.api(path, {"action":"arrive"}, rider)
        active = j.api(path, token=buyer)[1]
        sharing = "customer/" + path + "/sharing"
        def share():
            url = j.api(sharing, {}, buyer)[1]["url"]
            token = urllib.parse.urlsplit(url).fragment
            assert token and j.send("/shared-trip.html")[0]==200
            return token
        def shared(token):
            return j.send("/shared-trip/status", json.dumps({"token":token}), {"Content-Type":"application/json"})
        first = share()
        assert shared(first)[0]==200
        location = json.loads(shared(first)[1])
        assert set(location)=={"state","location"} and set(location["location"])=={"lat","lng","observed"}
        j.api(sharing+"/stop", {}, stranger, ok=(404,))
        j.api(sharing+"/stop", {}, buyer)
        assert shared(first)[0]==404
        second = share()
        third = share()
        assert shared(second)[0]==404 and shared(third)[0]==200
        j.api(path, {"action":"start","pin":active["pin"]}, rider)
        delivery_code = j.api(path, token=buyer)[1]["parcel"]["deliveryCode"]
        j.api(path, {"action":"complete","deliveryCode":delivery_code,"codCollectedPaisa":preview["goodsPaisa"]}, rider)
        assert shared(third)[0]==404
        due = q["fare"]
        pay = "wallet/trips/" + trip["id"] + "/pay"
        j.api(pay, {}, stranger, ok=(404,))
        j.api(pay, {}, buyer, ok=(409,))
        deposit = {"amount":due+10000, "operation":str(uuid.uuid4()), "reference":"Demo-transfer-00001"}
        transfer = j.api("wallet/deposit", deposit, buyer)[1]
        assert transfer == j.api("wallet/deposit", deposit, buyer)[1]
        assert j.api("wallet", token=buyer)[1]["available"] == 0
        assert "DEMO-TRANSFER-00001" in admin.page("/admin/wallet")
        review = "/admin/wallet/" + transfer["id"]
        admin.page(review, {"decision":"post","reference":"DEMO-TRANSFER-00001"},302)
        admin.page(review, {"decision":"post","reference":"DEMO-TRANSFER-00001"},302)
        assert j.api("wallet", token=buyer)[1]["available"] == due+10000
        assert j.api(pay, {}, buyer)[1] == j.api(pay, {}, buyer)[1] == {"paidPaisa":due}
        j.api(path, {"action":"cash","amount":due,"operation":"cash-again"}, rider, ok=(409,))
        assert j.api(path, token=buyer)[1]["walletPaid"] is True
        assert j.api("wallet", token=rider)[1]["available"] == due-q["commission"]
        assert j.api("wallet", token=buyer)[1]["available"] == 10000
        withdrawal = {"amount":10000,"operation":str(uuid.uuid4())}
        payout = j.api("wallet/withdraw", withdrawal, buyer)[1]
        assert payout == j.api("wallet/withdraw", withdrawal, buyer)[1]
        assert j.api("wallet", token=buyer)[1]["available"] == 0
        j.api("wallet/withdraw", dict(withdrawal, operation=str(uuid.uuid4())), buyer, ok=(409,))
        admin.page("/admin/wallet/" + payout["id"], {"decision":"reject","reason":"Test reversal"},302)
        assert j.api("wallet", token=buyer)[1]["available"] == 10000
        payout = j.api("wallet/withdraw", dict(withdrawal, operation=str(uuid.uuid4())), buyer)[1]
        admin.page("/admin/wallet/" + payout["id"], {"decision":"post","reference":"DEMO-PAYOUT-00002"},302)
        assert j.api("wallet", token=buyer)[1]["balance"] == 0
        print("PASS shop cart, checkout, privacy, dispatched handover, goods COD, wallet deposit, fare payment, partner credit, cash guard, payout reservation, rejection and settlement")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="qr-shops-") as path:
        check(path)

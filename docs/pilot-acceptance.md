# Quetta Ride cash pilot

## Before inviting riders

- Start with Bike and Rickshaw in a single staffed service area. Offer Cash for the pilot; do not advertise wallet funding, automatic settlement, or JazzCash as a live gateway. Keep Parcel off until its handover PIN and receipts pass a separate trial.
- In the VPS's private `api.env`, configure restricted `Maps__ServerKey` (Places and Routes) and `Maps__BrowserKey` (Google Maps JavaScript on the app's origin). The OpenStreetMap fallback is not proof that Google search or route quotes work.
- Put the Firebase service-account file in private storage readable inside the API container and set `Push__ServiceAccountFile` to its container path. Android production builds need corresponding Customer and Partner Firebase clients through the production release workflow. Credentials do not belong in the repository or chat.
- In Admin → Operations, set the verified public support number and staffed hours. WhatsApp is optional. Review zone boundaries, rates and approved riders. Use approved devices and test accounts, never real passenger or payment data in screenshots.
- Confirm the exact main commit passed both production workflows (API verify/deploy and Android APK build/sign/publish). Compare installed build versions with the published release before testing. Signed simulation APKs can rehearse the flow, but do not verify production GPS, maps or push.

## Two Android phones on mobile data

| Check | Pass condition |
| --- | --- |
| Landmark and exact pickup | Search an approved landmark in English, Urdu and Roman Urdu. Move the pickup pin from the landmark to a real entrance, confirm it, and enter a short pickup note. The assigned rider sees that exact confirmed pin and note. |
| Offer with rider screen locked | Verified rider goes online and locks the device. The notification arrives with the app in the background and opens the current offer. Repeat with Android battery saving enabled and record delivery time. |
| Expiry while locked/offline | Lock the rider phone, disconnect until the offer expires, then reconnect. No delayed new-offer alert should arrive. Repeat with a PKR 5 revision before expiry and verify that opening the notification shows current server state, not the old fare. Also check that a notification already displayed before expiry cannot open an actionable expired offer. |
| Fare revision | Change the offer by PKR 5 while searching. A rider cannot accept the superseded offer. The new fare appears when the rider reloads, and it locks on assignment. |
| Weak or lost connection | Turn one phone's mobile data off and back on during search and during the trip. Both devices recover the same trip, fare and latest phase; no duplicate booking. Stale GPS is labelled. |
| Contact and tracking | Test trip chat, staffed Call support and the copied trip ID. Book for someone else with their consent; the assigned rider can call them and the booker can track the trip. |
| Pickup and cash completion | Incorrect PIN is refused; correct PIN starts the trip. Complete and record cash once. Customer receipt, rider earnings and admin settlement agree on the final fare, commission and net. |
| Cancellation | Cancel a separate ride. Customer and rider see nothing due and do not see it in completed history; admin retains the record. |

Record release commit, app versions, handsets, time, trip ID, expected/actual result, and any issue. Do not start the broader pilot until the mandatory checks pass. Check real SMS sign-in separately before enrolling public users. Test JazzCash only in the provider sandbox after the cash flow is ready.

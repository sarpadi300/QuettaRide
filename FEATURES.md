# City Ride feature coverage

City Ride runs a customer Android app, a partner Android app and a staff web console backed by one API. This comparison uses Bykea's published customer and partner descriptions. Prices, promotions, merchants, credit providers and insurance policies belong to the City Ride operator.

| Service | Customer and partner workflow | Operator workflow or dependency |
| --- | --- | --- |
| On-demand rides | Choose a bike, rickshaw or car, review the fixed fare and compare offers from responding riders. Confirm one rider, track pickup, start with a PIN and view the final receipt. Customers can call the assigned partner, rate a completed trip and open support cases. | Vehicle review, service areas, pricing, manual dispatch, cancellation and ride history. The embedded street map supports pin selection and an expanded view. Road directions open in Google Maps. |
| Hourly rental | Select a vehicle and a duration of 2–10 hours. The quote keeps the hourly rate and booked hours. | Set rates for each vehicle class. Local development includes example prices. |
| Scheduled commutes | Reserve or cancel one seat or a series. The app enforces departure capacity. Drivers see their own passenger manifests. | Schedule dates, Pakistan local time, driver, seat fare and capacity. A departure can be limited to one approved company. |
| Parcel delivery and COD | Provide a recipient, acquire a delivery quote and share a separate drop-off code. The partner confirms handover and records the goods amount independently from the delivery fare. | Staff review delivery receipts and goods collections. A recorded collection does not send money to the merchant's bank. |
| Multiple deliveries | Prepare a private batch of up to 20 recipients. Confirm the price and dispatch each drop separately, with its own trip and receipt. | One customer can have one active on-demand trip. Several drops are not a simultaneous, route-optimized courier tour. |
| Local shopping | Browse shops and products, choose quantities and a delivery address, then review the goods subtotal and delivery fee. The locked basket is visible to the customer and assigned partner. | Staff manage merchants, prices and listed availability and can see the booked order. The development catalogue contains a clearly labeled sample shop. Listed availability is an operator setting. |
| Company billing | A linked employee can charge an eligible trip to an approved company. The completed charge appears in the receipt and the partner's earnings. | Finance manages memberships, pauses new billing and exports itemized monthly invoices. |
| Wallet and partner payouts | View balances and receipts, submit a transfer reference, pay a completed fare from available credit and request a payout. Goods collected for a sender stay outside the fare. | Finance verifies each external deposit or payout before posting it. Requests reserve available funds and repeated submissions cannot pay a fare twice. Automatic bank or mobile-money settlement needs a merchant integration. |
| Partner onboarding | Submit identity, licence, vehicle and photo records, complete bilingual training, go online and accept or decline offers. | Staff review submissions and training status. A weekly bonus requires explicit program terms and a qualifying paid trip count before Finance credits the partner wallet. |
| Safety and support | Share a revocable, time-limited trip link during an assigned trip. The recipient can see status and approximate recent location. Submit a private incident report tied to a booking. | Set an externally reachable HTTPS origin in `Sharing:PublicBaseUrl`. Insurance referral requires the operator's own policy and insurer details. A support case can be opened without an insurer. |
| Instalment applications | At an eligible shop, review the configured provider's terms and consent to apply. The app keeps the application separate from the COD purchase. | Configure an authorized provider and eligible stores under `Shopping:Instalments`. Finance can record a provider outcome. Credit decisions, disbursements and goods release require the lender and merchant. |

## Maps on Android

The Customer and Partner apps show OpenStreetMap streets in development. The booking screen supports searching landmarks, using Android GPS, or tapping a point for pickup or destination. The map can be panned, zoomed and expanded. The availability map groups nearby vehicles by area. During an assigned trip the app can show the rider's last reported position and labels stale positions.

The fare preview and active trip provide a road directions link to Google Maps. Street tiles and road directions require connectivity. Development fare estimates continue to use the local distance model. In production the existing Maps browser key enables the Google basemap and the server key enables Google Routes estimates. With no browser key the map page serves the OpenStreetMap basemap.

## Local acceptance tests

### From ride search to receipt

A new customer ride request opens a search at a fixed PKR fare. The app displays a rider only after that rider responds. Each public profile shows the approved vehicle class, recent pickup ETA when available, count of completed trips, and the average and count of ratings earned on completed trips. Unrated riders remain eligible. The customer can switch between the recommended order, soonest pickup and highest rating.

The recommended order groups similar ETAs in two-minute bands. Within a band it considers the rider's rating and completed trips. The server checks eligibility again when the customer confirms their selection. An expired or withdrawn offer cannot book a rider. The chosen partner can then mark arrival, verify the customer's pickup PIN and complete the trip. The receipt keeps the agreed fare and its pricing inputs even if staff subsequently change the rates.

The automated ride test includes a 4.5-star rider with a pickup estimate of 174 seconds and an unrated rider at 159 seconds. Recommended puts the rated rider first in that band. Soonest pickup puts the nearer rider first. A separate cash trip verifies a PKR 105.00 quote, PKR 12.60 commission and PKR 92.40 in rider earnings. Both PKR 104.00 and PKR 106.00 cash entries are rejected, and PKR 105.00 closes the payment. These examples use test accounts and local route estimates.

For pickup estimates and fare quotes, the Google Routes adapter requests motorcycle routes for bikes and driving routes for cars and rickshaws. Provider tests inspect the outbound request and return controlled distances and durations for each mode. Live road estimates require a configured Google Maps key.

Bykea describes nearby partners, assignment confirmation and trip tracking. Its public customer description does not give the algorithm used to rank drivers. City Ride's comparison screen uses the profile information documented for customer choice by inDrive Pakistan, with a locally defined order and fixed pricing. [Bykea customer app](https://play.google.com/store/apps/details?id=com.bykea.pk) · [inDrive Pakistan city rides](https://indrive.com/en-pk/city-rides)

### Automated coverage

The tests start disposable databases and test accounts. The ride journey runs against both ASP.NET TestServer and a real Kestrel listener. Individual suites cover vehicle matching, rental pricing, parcel handover, delivery batches, shopping, wallet accounting, company invoices, recurring seats, partner training and bonuses, and safety and instalment intake.

The normal local service uses the `Local` launch profile at `http://127.0.0.1:5288`. The Android installer supports USB targeting with `tools/Install-Android.ps1 -UsbOnly`. Use the physical device to check permission prompts, background GPS, push delivery, Urdu layouts, and the customer-to-partner handover. Local test providers exercise the application without a real SMS, bank transfer or purchase.

## Public comparison sources

- Bykea lists its customer service categories, payment methods and company billing in its Android listing. [Customer app](https://play.google.com/store/apps/details?id=com.bykea.pk)
- Bykea describes registration, partner training, work availability and payouts in its partner listing. [Partner app](https://play.google.com/store/apps/details?id=com.bykea.pk.partner)
- Bykea describes its parcel, COD and shop services on its website. [Delivery and shopping](https://app.bykea.com/index.php)
- Bykea describes monthly shared commutes and booking-related insurance intake on its service pages. [Corporate carpooling](https://bykea.com/corporate-carpooling-solution/) · [Insurance](https://bykea.com/insurance/)

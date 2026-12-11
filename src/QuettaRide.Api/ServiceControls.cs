using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public static class ServiceControls
{
    public sealed record Feature(string Code,string Name,string Scope,string Group);
    public static readonly Feature[] Features = [
        new("CustomerSignup","Customer registration","New customer accounts. Existing customers can still sign in.","Accounts"),
        new("PartnerSignup","Partner registration","New partner accounts. Existing partners can still sign in.","Accounts"),
        new("RiderChoice","Customer rider selection","New searches where the customer chooses among rider offers.","Bookings"),
        new("Ratings","Trip ratings","New ratings on completed trips.","Services"),
        new("Bonus","Partner bonus programs","Publication of new programs. Existing bonus awards remain payable.","Payments"),
        new("Ride","On-demand rides","New ride quotes and bookings.","Bookings"),
        new("Rental","Hourly rentals","New hourly rental quotes and bookings.","Bookings"),
        new("Parcel","Parcel","New parcel quotes. A small parcel uses a bike. A larger one, such as two boxes, uses a rickshaw.","Bookings"),
        new("Shop","Local shopping","New shopping estimates and checkouts.","Bookings"),
        new("Bike","Bike","New bookings using bikes, including deliveries.","Vehicles"),
        new("Rickshaw","Rickshaw","New bookings using rickshaws and short urban trips.","Vehicles"),
        new("Car","Car-Eco","Budget rides using compact economy cars.","Vehicles"),
        new("CarBusiness","Car-AC","Premium air-conditioned rides.","Vehicles"),
        new("Cargo","Cargo","New heavy cargo and logistics bookings.","Vehicles"),
        new("Batch","Bulk deliveries","New batches and dispatch of remaining drops.","Services"),
        new("Commute","Scheduled commutes","New seat reservations. Existing seats can be cancelled.","Services"),
        new("Sharing","Trip sharing","Creation of new public sharing links.","Services"),
        new("COD","Parcel cash on delivery","New parcel bookings that collect money for the sender.","Payments"),
        new("Company","Company billing","New rides charged to a company.","Payments"),
        new("Deposit","Wallet deposits","New deposit requests.","Payments"),
        new("Withdrawal","Partner payouts","New withdrawal requests.","Payments"),
        new("WalletPay","Wallet payments","New fare payments from a wallet.","Payments"),
        new("Instalment","Instalment referrals","New applications for shop purchases.","Payments")
    ];
    public static async Task Require(RideDb db,params string[] codes)
    {
        var disabled = await db.Set<ServiceSwitch>().Where(x => codes.Contains(x.Code) && !x.Enabled)
            .Select(x => x.Code).FirstOrDefaultAsync();
        if(disabled != null)
            throw new RuleError(Features.First(x => x.Code == disabled).Name + " is currently paused.",409);
    }
}

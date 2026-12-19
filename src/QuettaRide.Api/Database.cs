using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;
public abstract class Row { public Guid Id { get; set; } = Guid.NewGuid(); }
public sealed class OperationsPreferences
{
    public int Id { get; set; }
    public string SupportPhone { get; set; } = "";
    public string SupportHours { get; set; } = "";
    public bool PushEnabled { get; set; } = true;
    public string CounterSteps { get; set; } = "10,20";
    public int ParcelCapRupees { get; set; } = 10000;
}
public sealed class Account : Row
{
    public string Phone { get; set; } = "";
    public string Role { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
}
public sealed class Rider : Row
{
    public string VehicleType { get; set; } = "Bike";
    public Guid AccountId { get; set; }
    public bool Approved { get; set; }
    public bool Online { get; set; }
    public string Plate { get; set; } = "";
    public string Review { get; set; } = "Pending";
    public string Reason { get; set; } = "";
}
public sealed class Document : Row
{
    public Guid RiderId { get; set; }
    public string Kind { get; set; } = "";
    public string FileKey { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public DateTime Created { get; set; }
    public DateTime? Reviewed { get; set; }
}
public sealed class Position : Row
{
    public Guid RiderId { get; set; }
    public double Lat { get; set; }
    public double Lng { get; set; }
    public double Accuracy { get; set; }
    public DateTime Observed { get; set; }
    public DateTime Received { get; set; }
    public bool Suspect { get; set; }
}
public sealed class TrackPoint : Row
{
    public Guid TripId { get; set; }
    public double Lat { get; set; }
    public double Lng { get; set; }
    public double Accuracy { get; set; }
    public DateTime Observed { get; set; }
    public DateTime Received { get; set; }
}
public sealed class Area : Row
{
    public string Name { get; set; } = "Quetta demo zone";
    public double Lat { get; set; } = 30.194;
    public double Lng { get; set; } = 67.009;
    public double RadiusKm { get; set; } = 14;
    public bool Enabled { get; set; } = true;
}
public sealed class Policy : Row
{
    public DateTime Created { get; set; }
    public long Base { get; set; } = 5000;
    public long PerKm { get; set; } = 2400;
    public long PerMinute { get; set; }
    public long Minimum { get; set; } = 8000;
    public long RoundTo { get; set; } = 500;
    public int CommissionBps { get; set; } = 1200;
}
public sealed class Quote : Row
{
    public string? FareBasisJson { get; set; }
    public string VehicleType { get; set; } = "Bike";
    public string ServiceType { get; set; } = "Ride";
    public int RentalHours { get; set; }
    public long HourlyRatePaisa { get; set; }
    public Guid CustomerId { get; set; }
    public Guid PolicyId { get; set; }
    public Guid AreaId { get; set; }
    public string Pickup { get; set; } = "";
    public double PickLat { get; set; }
    public double PickLng { get; set; }
    public string Destination { get; set; } = "";
    public double DropLat { get; set; }
    public double DropLng { get; set; }
    public int Metres { get; set; }
    public int Seconds { get; set; }
    public long Fare { get; set; }
    public long Commission { get; set; }
    public string Provider { get; set; } = "";
    public DateTime Expires { get; set; }
}
public sealed class Trip : Row
{
    public bool CustomerChooses { get; set; }
    public DateTime? SearchRestarted { get; set; }
    public Guid? CompanyId { get; set; }
    public Guid QuoteId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? RiderId { get; set; }
    public string BookingKey { get; set; } = "";
    public string Note { get; set; } = "";
    public string State { get; set; } = "Searching";
    public DateTime Created { get; set; }
    public DateTime Deadline { get; set; }
    public DateTime? PickupDeadline { get; set; }
    public DateTime? Reminded { get; set; }
    public DateTime? Completed { get; set; }
    public string? PinCipher { get; set; }
    public DateTime? PinExpiry { get; set; }
    public int PinAttempts { get; set; }
    public DateTime? LastPinAttempt { get; set; }
}
public sealed class Offer : Row
{
    public Guid TripId { get; set; }
    public Guid RiderId { get; set; }
    public string State { get; set; } = "Pending";
    public double PickupKm { get; set; }
    public long? CounterFare { get; set; }
    public DateTime Created { get; set; }
    public DateTime Expires { get; set; }
}
public sealed class TripEvent : Row
{
    public Guid TripId { get; set; }
    public string Kind { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime At { get; set; }
    public Guid? Actor { get; set; }
}
public sealed class Cash : Row
{
    public Guid TripId { get; set; }
    public Guid RiderId { get; set; }
    public long Expected { get; set; }
    public long Collected { get; set; }
    public long? Corrected { get; set; }
    public long Commission { get; set; }
    public DateTime Created { get; set; }
    public string Operation { get; set; } = "";
}
public sealed class Settlement : Row
{
    public Guid RiderId { get; set; }
    public long Amount { get; set; }
    public string Operation { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Admin { get; set; } = "";
    public DateTime Created { get; set; }
}
public sealed class CashCorrection : Row
{
    public Guid CashId { get; set; }
    public long Before { get; set; }
    public long After { get; set; }
    public string Reason { get; set; } = "";
    public string Operator { get; set; } = "";
    public string Operation { get; set; } = "";
    public DateTime Created { get; set; }
}
public sealed class Ticket : Row
{
    public Guid AccountId { get; set; }
    public Guid TripId { get; set; }
    public string Message { get; set; } = "";
    public string Status { get; set; } = "Open";
    public string AssignedTo { get; set; } = "";
    public DateTime Created { get; set; }
}
public sealed class TicketNote : Row
{
    public Guid TicketId { get; set; }
    public string Message { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTime Created { get; set; }
}
public sealed class Rating : Row
{
    public Guid TripId { get; set; }
    public int Stars { get; set; }
    public string Comment { get; set; } = "";
}
public sealed class Audit : Row
{
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime At { get; set; }
}
public sealed class Challenge : Row
{
    public string Phone { get; set; } = "";
    public string Role { get; set; } = "";
    public string Secret { get; set; } = "";
    public DateTime Expires { get; set; }
    public DateTime Issued { get; set; }
    public int Attempts { get; set; }
    public bool Used { get; set; }
}
public sealed class Session : Row
{
    public Guid AccountId { get; set; }
    public string AccessHash { get; set; } = "";
    public string RefreshHash { get; set; } = "";
    public DateTime AccessUntil { get; set; }
    public DateTime RefreshUntil { get; set; }
    public bool Revoked { get; set; }
}
public sealed class Device : Row
{
    public Guid AccountId { get; set; }
    public string Token { get; set; } = "";
    public DateTime Updated { get; set; }
}
public sealed class Notice : Row
{
    public Guid AccountId { get; set; }
    public string Kind { get; set; } = "";
    public Guid? TripId { get; set; }
    public DateTime Due { get; set; }
    public int Attempts { get; set; }
    public bool Delivered { get; set; }
}
public sealed class RideDb(DbContextOptions<RideDb> options) : IdentityDbContext<IdentityUser>(options)
{
    protected override void OnModelCreating(ModelBuilder m)
    {
        base.OnModelCreating(m);
        Rides.ConfigureBooking(m);
        Commerce.Configure(m);
        ManualPayments.Configure(m);
        var credentials=m.Entity<CustomerCredential>().ToTable("CustomerCredential");
        credentials.HasKey(x=>x.AccountId);
        credentials.HasOne<Account>().WithOne().HasForeignKey<CustomerCredential>(x=>x.AccountId);
        StaffAccess.Configure(m);
        m.Entity<MapZone>().HasIndex(z=>z.Enabled);
        m.Entity<PublishedVehicleRate>().HasKey(r => r.VehicleType);
        Commutes.Configure(m);
        CompanyBilling.Configure(m);
        PartnerBonuses.Configure(m);
        DeliveryBatches.Configure(m);
        PartnerTraining.Configure(m);
        ParcelFlow.Configure(m);
        TripIncidents.Configure(m);
        Shops.Configure(m);
        TripSharing.Configure(m);
        Instalments.Configure(m);
        Wallet.Configure(m);
        RiderCredits.Configure(m);
        m.Entity<OperationsPreferences>().ToTable("OperationsPreferences").HasKey(x=>x.Id);
        m.Entity<OperationsPreferences>().Property(x=>x.CounterSteps).HasDefaultValue("10,20");
        m.Entity<OperationsPreferences>().Property(x=>x.ParcelCapRupees).HasDefaultValue(10000);
        m.Entity<Account>().ToTable("Account");
        m.Entity<Rider>().ToTable("Rider");
        m.Entity<Rider>().Property(x=>x.VehicleType).HasDefaultValue("Bike");
        m.Entity<Document>().ToTable("Document");
        m.Entity<Position>().ToTable("Position");
        m.Entity<TrackPoint>().ToTable("TrackPoint");
        m.Entity<Area>().ToTable("Area");
        m.Entity<Policy>().ToTable("Policy");
        m.Entity<Quote>().ToTable("Quote");
        m.Entity<Quote>().Property(x=>x.VehicleType).HasDefaultValue("Bike");
        m.Entity<Quote>().Property(x=>x.ServiceType).HasDefaultValue("Ride");
        m.Entity<Quote>().Property(x=>x.RentalHours).HasDefaultValue(0);
        m.Entity<Quote>().Property(x=>x.HourlyRatePaisa).HasDefaultValue(0L);
        m.Entity<Trip>().ToTable("Trip");
        m.Entity<Trip>().Property(t=>t.CustomerChooses).HasDefaultValue(false);
        m.Entity<Offer>().ToTable("Offer");
        m.Entity<TripEvent>().ToTable("TripEvent");
        m.Entity<Cash>().ToTable("Cash");
        m.Entity<CashCorrection>().ToTable("CashCorrection");
        m.Entity<CashCorrection>().HasOne<Cash>().WithMany().HasForeignKey(x=>x.CashId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<CashCorrection>().HasIndex(x=>x.Operation).IsUnique();
        m.Entity<Settlement>().ToTable("Settlement");
        m.Entity<Ticket>().ToTable("Ticket");
        m.Entity<TicketNote>().ToTable("TicketNote");
        m.Entity<Rating>().ToTable("Rating");
        m.Entity<Audit>().ToTable("Audit");
        m.Entity<Challenge>().ToTable("Challenge");
        m.Entity<Session>().ToTable("Session");
        m.Entity<Device>().ToTable("Device");
        m.Entity<Notice>().ToTable("Notice");
        m.Entity<Rider>().HasOne<Account>().WithMany().HasForeignKey(x=>x.AccountId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Document>().HasOne<Account>().WithMany().HasForeignKey(x=>x.RiderId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Position>().HasOne<Account>().WithMany().HasForeignKey(x=>x.RiderId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<TrackPoint>().HasOne<Trip>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Quote>().HasOne<Account>().WithMany().HasForeignKey(x=>x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Quote>().HasOne<Policy>().WithMany().HasForeignKey(x=>x.PolicyId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Quote>().HasOne<Area>().WithMany().HasForeignKey(x=>x.AreaId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Trip>().HasOne<Quote>().WithMany().HasForeignKey(x=>x.QuoteId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Trip>().HasOne<Account>().WithMany().HasForeignKey(x=>x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Trip>().HasOne<Account>().WithMany().HasForeignKey(x=>x.RiderId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Offer>().HasOne<Trip>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Offer>().HasOne<Account>().WithMany().HasForeignKey(x=>x.RiderId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<TripEvent>().HasOne<Trip>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Cash>().HasOne<Trip>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Cash>().HasOne<Account>().WithMany().HasForeignKey(x=>x.RiderId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Settlement>().HasOne<Account>().WithMany().HasForeignKey(x=>x.RiderId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Ticket>().HasOne<Account>().WithMany().HasForeignKey(x=>x.AccountId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Ticket>().HasOne<Trip>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<TicketNote>().HasOne<Ticket>().WithMany().HasForeignKey(x=>x.TicketId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Rating>().HasOne<Trip>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Session>().HasOne<Account>().WithMany().HasForeignKey(x=>x.AccountId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Device>().HasOne<Account>().WithMany().HasForeignKey(x=>x.AccountId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Notice>().HasOne<Account>().WithMany().HasForeignKey(x=>x.AccountId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Notice>().HasOne<Trip>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Account>().HasIndex(x=>new{x.Phone,x.Role}).IsUnique();
        m.Entity<Rider>().HasIndex(x=>x.AccountId).IsUnique();
        m.Entity<Position>().HasIndex(x=>x.RiderId).IsUnique();
        m.Entity<Trip>().HasIndex(x=>new{x.CustomerId,x.BookingKey}).IsUnique();
        m.Entity<Trip>().HasIndex(x=>x.QuoteId).IsUnique();
        m.Entity<Trip>().HasIndex(x=>x.CustomerId).IsUnique().HasFilter("\"State\" IN ('Searching','Assigned','Arrived','InProgress')");
        m.Entity<Trip>().HasIndex(x=>x.RiderId).IsUnique().HasFilter("\"State\" IN ('Assigned','Arrived','InProgress')");
        m.Entity<Offer>().HasIndex(x=>new{x.TripId,x.RiderId}).IsUnique().HasFilter("\"State\" = 'Pending'");
        m.Entity<Offer>().HasIndex(x=>new{x.RiderId,x.State,x.Expires});
        m.Entity<Cash>().HasIndex(x=>x.TripId).IsUnique();
        m.Entity<Rating>().HasIndex(x=>x.TripId).IsUnique();
        m.Entity<Settlement>().HasIndex(x=>x.Operation).IsUnique();
        m.Entity<Notice>().HasIndex(x=>new{x.Delivered,x.Due});
        m.Entity<Device>().HasIndex(x=>x.Token).IsUnique();
        m.Entity<TripEvent>().HasIndex(x=>new{x.TripId,x.At});
        m.Entity<TrackPoint>().HasIndex(x=>new{x.TripId,x.Observed});
        m.Entity<Challenge>().HasIndex(x=>new{x.Phone,x.Issued});
        m.Entity<Session>().HasIndex(x=>x.AccessHash).IsUnique();
        m.Entity<Session>().HasIndex(x=>x.RefreshHash).IsUnique();
        if(Database.IsSqlite()){
            var utc=new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime,DateTime>(
                value=>value,value=>DateTime.SpecifyKind(value,DateTimeKind.Utc));
            foreach(var prop in m.Model.GetEntityTypes().SelectMany(t=>t.GetProperties())
                .Where(p=>(Nullable.GetUnderlyingType(p.ClrType)??p.ClrType)==typeof(DateTime)))
                prop.SetValueConverter(utc);
        }
    }
}

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed record ParcelInput(string RecipientName, string RecipientPhone, string Description, long CodPaisa = 0);

public sealed class Parcel
{
    public Guid TripId { get; set; }
    public string RecipientName { get; set; } = "";
    public string RecipientPhone { get; set; } = "";
    public string Description { get; set; } = "";
    public long CodPaisa { get; set; }
    public long? CollectedPaisa { get; set; }
    public string? CodeCipher { get; set; }
    public int Attempts { get; set; }
    public DateTime? DeliveredAt { get; set; }
}

public static class ParcelFlow
{
    public const long MaxCodPaisa = 10_000_000;
    public static void Configure(ModelBuilder model)
    {
        var parcel = model.Entity<Parcel>();
        parcel.ToTable("Parcel");
        parcel.HasKey(p => p.TripId);
        parcel.HasOne<Trip>().WithOne().HasForeignKey<Parcel>(p => p.TripId).OnDelete(DeleteBehavior.Restrict);
    }

    public static Task PrepareSqlite(RideDb db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "Parcel" (
            "TripId" TEXT NOT NULL PRIMARY KEY REFERENCES "Trip" ("Id") ON DELETE RESTRICT,
            "RecipientName" TEXT NOT NULL, "RecipientPhone" TEXT NOT NULL, "Description" TEXT NOT NULL,
            "CodPaisa" INTEGER NOT NULL, "CollectedPaisa" INTEGER, "CodeCipher" TEXT, "Attempts" INTEGER NOT NULL,
            "DeliveredAt" TEXT
        );
        """);

    public static void Add(RideDb db, Trip trip, string service, ParcelInput? input, IDataProtector codes)
    {
        if (service is not ("Parcel" or "Shop"))
        {
            if (input != null) throw new RuleError("Choose parcel delivery for these details.", 400);
            return;
        }
        input = Normalize(input);
        var parcel = new Parcel
        {
            TripId = trip.Id,
            RecipientName = input.RecipientName,
            RecipientPhone = input.RecipientPhone,
            Description = input.Description,
            CodPaisa = input.CodPaisa
        };
        ResetCode(parcel, codes);
        db.Add(parcel);
    }

    public static ParcelInput Normalize(ParcelInput? input)
    {
        if (input == null) throw new RuleError("Enter the recipient and parcel details.", 400);
        if (input.CodPaisa is < 0 or > MaxCodPaisa)
            throw new RuleError("Goods cash on delivery must be between PKR 0 and 100,000.", 400);
        return new(Rules.Required(input.RecipientName, 80), Rules.Phone(input.RecipientPhone),
            Rules.Required(input.Description, 240), input.CodPaisa);
    }

    public static async Task CheckRetry(RideDb db, Guid tripId, ParcelInput? input)
    {
        var saved = await db.Set<Parcel>().FindAsync(tripId);
        if (saved == null && input == null) return;
        if (saved != null && input != null &&
            new ParcelInput(saved.RecipientName, saved.RecipientPhone, saved.Description, saved.CodPaisa) == Normalize(input)) return;
        throw new RuleError("This booking key belongs to different parcel details.");
    }

    public static void ResetCode(Parcel parcel, IDataProtector codes)
    {
        parcel.CodeCipher = codes.Protect(RandomNumberGenerator.GetInt32(1_000_000).ToString("D6"));
        parcel.Attempts = 0;
    }

    public static IResult? Confirm(Parcel parcel, TripCommand command, IDataProtector codes)
    {
        if (parcel.Attempts >= 5 || parcel.CodeCipher == null)
            throw new RuleError("Delivery code locked. Ask the sender to issue a new code.");
        if (command.CodCollectedPaisa != parcel.CodPaisa)
            throw new RuleError("Confirm the exact goods amount collected, excluding the delivery fare.", 400);
        if (command.DeliveryCode == null || command.DeliveryCode.Length != 6 || !command.DeliveryCode.All(char.IsAsciiDigit))
            throw new RuleError("Enter the recipient's six-digit delivery code.", 400);
        if (codes.Unprotect(parcel.CodeCipher) != command.DeliveryCode)
        {
            parcel.Attempts++;
            return Results.Json(new { error = "Incorrect delivery code." }, statusCode: 400);
        }
        parcel.DeliveredAt = DateTime.UtcNow;
        parcel.CollectedPaisa = parcel.CodPaisa;
        parcel.CodeCipher = null;
        return null;
    }

    public static object? View(Parcel? parcel, Trip trip, Guid viewer, IDataProtector codes)
    {
        if (parcel == null || (viewer != trip.CustomerId && viewer != trip.RiderId)) return null;
        bool sender = viewer == trip.CustomerId;
        bool showContact = sender || Rules.Assigned(trip.State);
        return new
        {
            recipientName = showContact ? parcel.RecipientName : null,
            recipientPhone = showContact ? parcel.RecipientPhone : null,
            description = showContact ? parcel.Description : null,
            parcel.CodPaisa, parcel.CollectedPaisa, parcel.DeliveredAt,
            deliveryCode = ReadCode(sender, trip, parcel, codes)
        };
    }

    static string? ReadCode(bool sender, Trip trip, Parcel parcel, IDataProtector codes)
    {
        if (!sender || trip.State != "InProgress" || parcel.DeliveredAt != null || parcel.CodeCipher == null) return null;
        try { return codes.Unprotect(parcel.CodeCipher); }
        catch (CryptographicException) { return null; }
    }

    public static IQueryable<Parcel> Collections(RideDb db, Guid rider) =>
        from parcel in db.Set<Parcel>()
        join trip in db.Set<Trip>() on parcel.TripId equals trip.Id
        where trip.RiderId == rider && parcel.CollectedPaisa != null
        select parcel;
}

using System.Text.Json;

namespace QuettaRide;

public sealed record FareBasis(long BasePaisa, long PerKmPaisa, long PerMinutePaisa, long MinimumPaisa,
    long RoundingPaisa, int VehicleMultiplierBps, long MeteredFarePaisa, long BeforeDiscountPaisa, long CustomerAdjustmentPaisa = 0, int? CategoryCommissionBps=null, string? Promo=null, long DiscountPaisa=0, long? OfferFloor=null, bool SpendCredits=true)
{
    public const long OfferStep = 500;
    public const long MaximumCash = 10_000_000;

    public long MinimumOfferPaisa => OfferFloor ?? RoundingPaisa * (long)decimal.Ceiling(
        decimal.Ceiling(MinimumPaisa / (decimal)RoundingPaisa) * VehicleMultiplierBps / 10_000m);

    public static string Capture(Policy policy, VehicleRate vehicle, long metered, long beforeDiscount) =>
        JsonSerializer.Serialize(new FareBasis(policy.Base, policy.PerKm, policy.PerMinute, policy.Minimum,
            policy.RoundTo, vehicle.FareMultiplierBps, metered, beforeDiscount));

    public static FareBasis? Read(Quote quote) => quote.FareBasisJson is { Length: > 0 } snapshot
        ? JsonSerializer.Deserialize<FareBasis>(snapshot) : null;
}

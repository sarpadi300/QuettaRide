using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QuettaRide.Migrations;

[DbContext(typeof(RideDb))]
[Migration("20261211203000_OfferCounters")]
public sealed class OfferCounters : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "Offer" ADD COLUMN IF NOT EXISTS "CounterFare" bigint NULL;
        ALTER TABLE "OperationsPreferences" ADD COLUMN IF NOT EXISTS "CounterSteps" text NOT NULL DEFAULT '10,20';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore a verified backup to remove counter offers.");
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QuettaRide.Migrations;

[DbContext(typeof(RideDb))]
[Migration("20261214183000_ParcelValueCap")]
public sealed class ParcelValueCap : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "OperationsPreferences" ADD COLUMN IF NOT EXISTS "ParcelCapRupees" integer NOT NULL DEFAULT 10000;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore a verified backup to remove the parcel value cap.");
}

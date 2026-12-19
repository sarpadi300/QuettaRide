using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QuettaRide.Migrations;

[DbContext(typeof(RideDb))]
[Migration("20261219140000_RiderCreditWallet")]
public sealed class RiderCreditWallet : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(RiderCredits.PostgresSchema);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore a verified backup to remove rider credit records.");
}

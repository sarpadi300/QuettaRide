using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
namespace QuettaRide;
public sealed class DesignDb : IDesignTimeDbContextFactory<RideDb>
{
    public RideDb CreateDbContext(string[] args)=>new(new DbContextOptionsBuilder<RideDb>().UseNpgsql("Host=localhost;Database=QRDB;Username=design").Options);
}
public static class Setup
{
    public static async Task PrepareSimulation(RideDb db)
    {
        if(await db.Database.EnsureCreatedAsync())return;
        await using var transaction=await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "CustomerCredential" (
                "AccountId" TEXT PRIMARY KEY NOT NULL REFERENCES "Account"("Id") ON DELETE CASCADE,
                "PasswordHash" TEXT NOT NULL, "Cnic" TEXT, "Email" TEXT,
                "ResetCode" TEXT, "ResetUntil" TEXT, "ResetAttempts" INTEGER NOT NULL);
            """);
        await Commerce.UpgradeSqlite(db);
        await db.Database.ExecuteSqlRawAsync(Rides.BookingSqlite);
        await db.Database.ExecuteSqlRawAsync(ManualPayments.Schema.Replace("bytea", "blob").Replace("timestamp with time zone", "text"));
        if(await db.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM pragma_table_info('Quote') WHERE name='FareBasisJson'").SingleAsync()==0)
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Quote\" ADD COLUMN \"FareBasisJson\" TEXT;");
        if(await db.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM pragma_table_info('Trip') WHERE name='CustomerChooses'").SingleAsync()==0)
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE "Trip" ADD COLUMN "CustomerChooses" INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE "Trip" ADD COLUMN "SearchRestarted" TEXT;
                """);
        await db.Database.ExecuteSqlRawAsync(StaffAccess.SqliteSchema);
        await db.Database.ExecuteSqlRawAsync(MapZones.Schema);
        await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS IX_MapZone_Enabled ON MapZone(Enabled)");
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS PublishedVehicleRate (VehicleType TEXT PRIMARY KEY NOT NULL,
                FareMultiplierBps INTEGER NOT NULL, HourlyRatePaisa INTEGER NOT NULL, Version INTEGER NOT NULL);
            """);
        await Commutes.PrepareSqlite(db);
        await CompanyBilling.PrepareSqlite(db);
        await PartnerBonuses.UpgradeSqlite(db);
        await db.Database.ExecuteSqlRawAsync(DeliveryBatches.SqliteSchema);
        await db.Database.ExecuteSqlRawAsync(MerchantCatalog.SqliteSchema);
        await PartnerTraining.UpgradeSqlite(db);
        await ParcelFlow.PrepareSqlite(db);
        await TripIncidents.PrepareSqlite(db);
        await Shops.UpgradeSqlite(db);
        await TripSharing.UpgradeSqlite(db);
        await Instalments.UpgradeSqlite(db);
        await Wallet.UpgradeSqlite(db);
        await db.Database.ExecuteSqlRawAsync(RiderCredits.SqliteSchema);
        if(await db.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM pragma_table_info('Quote') WHERE name='RentalHours'").SingleAsync()==0){
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE "Rider" ADD COLUMN "VehicleType" TEXT NOT NULL DEFAULT 'Bike';
                ALTER TABLE "Quote" ADD COLUMN "VehicleType" TEXT NOT NULL DEFAULT 'Bike';
                ALTER TABLE "Quote" ADD COLUMN "ServiceType" TEXT NOT NULL DEFAULT 'Ride';
                ALTER TABLE "Quote" ADD COLUMN "RentalHours" INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE "Quote" ADD COLUMN "HourlyRatePaisa" INTEGER NOT NULL DEFAULT 0;
                """);
        }
        var upgraded=await db.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM pragma_table_info('Cash') WHERE name='Corrected'").SingleAsync();
        if(upgraded==0){
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE "Cash" ADD COLUMN "Corrected" INTEGER;
                CREATE TABLE "CashCorrection" ("Id" TEXT PRIMARY KEY NOT NULL, "CashId" TEXT NOT NULL REFERENCES "Cash"("Id"),
                    "Before" INTEGER NOT NULL, "After" INTEGER NOT NULL, "Reason" TEXT NOT NULL, "Operator" TEXT NOT NULL,
                    "Operation" TEXT NOT NULL, "Created" TEXT NOT NULL);
                CREATE INDEX "IX_CashCorrection_CashId" ON "CashCorrection" ("CashId");
                CREATE UNIQUE INDEX "IX_CashCorrection_Operation" ON "CashCorrection" ("Operation");
                DROP INDEX "IX_Offer_TripId_RiderId";
                CREATE UNIQUE INDEX "IX_Offer_TripId_RiderId" ON "Offer" ("TripId","RiderId") WHERE "State"='Pending';
                """);
        }
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "OperationsPreferences" ("Id" INTEGER PRIMARY KEY NOT NULL, "SupportPhone" TEXT NOT NULL,
                "SupportHours" TEXT NOT NULL, "PushEnabled" INTEGER NOT NULL, "CounterSteps" TEXT NOT NULL DEFAULT '10,20');
            """);
        if(await db.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM pragma_table_info('Offer') WHERE name='CounterFare'").SingleAsync()==0)
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Offer\" ADD COLUMN \"CounterFare\" INTEGER NULL;");
        if(await db.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM pragma_table_info('OperationsPreferences') WHERE name='CounterSteps'").SingleAsync()==0)
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"OperationsPreferences\" ADD COLUMN \"CounterSteps\" TEXT NOT NULL DEFAULT '10,20';");
        if(await db.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM pragma_table_info('OperationsPreferences') WHERE name='ParcelCapRupees'").SingleAsync()==0)
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"OperationsPreferences\" ADD COLUMN \"ParcelCapRupees\" INTEGER NOT NULL DEFAULT 10000;");
        await transaction.CommitAsync();
    }
    public static async Task Seed(RideDb db,bool demo)
    {
        await using var tx=await db.Database.BeginTransactionAsync();await WriteFilter.Lock(db);
        await StaffAccess.Seed(db);
        if(!await db.Set<Area>().AnyAsync())db.Add(new Area{Enabled=demo});
        if(!await db.Set<Policy>().AnyAsync())db.Add(new Policy{Created=DateTime.UtcNow});
        if(demo){
            foreach(var (phone,name,role) in new[]{(Accounts.CustomerPhone,"Demo Customer","Customer"),(Accounts.OtherCustomer,"Demo Customer B","Customer"),(Accounts.PartnerPhone,"Demo Rider A","Partner"),(Accounts.OtherPartner,"Demo Rider B","Partner")}){
                if(await db.Set<Account>().AnyAsync(x=>x.Phone==phone&&x.Role==role))continue;
                var a=new Account{Phone=phone,Role=role,Name=name};db.Add(a);if(role=="Partner")db.Add(new Rider{AccountId=a.Id,Approved=true,Review="Approved (development)",Plate=phone==Accounts.PartnerPhone?"DEMO-101":"DEMO-102"});
            }
        }
        await db.SaveChangesAsync();await tx.CommitAsync();
    }
    public static readonly string[] Roles=["Administrator","Dispatcher","Support","Finance",StaffAccess.Scoped];
    public static async Task Bootstrap(IServiceProvider sp,IConfiguration cfg)
    {
        var users=sp.GetRequiredService<UserManager<IdentityUser>>();var roles=sp.GetRequiredService<RoleManager<IdentityRole>>();
        var db=sp.GetRequiredService<RideDb>();
        await using var transaction=await db.Database.BeginTransactionAsync();
        await WriteFilter.Lock(db);
        if((await users.GetUsersInRoleAsync("Administrator")).Count>0)throw new InvalidOperationException("An administrator already exists.");
        var name=Rules.Required(cfg["Bootstrap:User"]);var password=cfg["Bootstrap:Password"]??throw new InvalidOperationException("Supply Bootstrap__Password.");
        foreach(var role in Roles)if(!await roles.RoleExistsAsync(role))Check(await roles.CreateAsync(new(role)));
        var user=await users.FindByNameAsync(name);
        if(user!=null)throw new InvalidOperationException("Choose a new bootstrap username.");
        user=new IdentityUser(name);Check(await users.CreateAsync(user,password));Check(await users.AddToRoleAsync(user,"Administrator"));
        await transaction.CommitAsync();
    }
    public static async Task ResetStaffPassword(IServiceProvider services, IConfiguration config)
    {
        var username = Rules.Required(config["Bootstrap:User"]);
        var password = Console.ReadLine();
        if (string.IsNullOrEmpty(password))
            throw new InvalidOperationException("A new password is required.");

        var users = services.GetRequiredService<UserManager<IdentityUser>>();
        var db = services.GetRequiredService<RideDb>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await WriteFilter.Lock(db);
        var user = await users.FindByNameAsync(username);
        if (user == null || !await users.IsInRoleAsync(user, "Administrator"))
            throw new InvalidOperationException("Administrator account does not exist.");
        if (user.LockoutEnd == DateTimeOffset.MaxValue)
            throw new InvalidOperationException("This staff account has been disabled.");

        var token = await users.GeneratePasswordResetTokenAsync(user);
        Check(await users.ResetPasswordAsync(user, token, password));
        Check(await users.ResetAccessFailedCountAsync(user));
        if (user.LockoutEnd != null)
            Check(await users.SetLockoutEndDateAsync(user, null));
        if (!await users.CheckPasswordAsync(user, password))
            throw new InvalidOperationException("Password verification failed.");

        db.Add(new Audit { Actor = "VPS operator", Action = "Reset staff password", Subject = user.Id,
            Reason = "Account recovery", At = DateTime.UtcNow });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
    public static async Task EnrollAuthenticator(IServiceProvider sp,IConfiguration cfg)
    {
        if(Console.IsInputRedirected||Console.IsOutputRedirected)
            throw new InvalidOperationException("Run enrollment in a private interactive terminal.");
        var users=sp.GetRequiredService<UserManager<IdentityUser>>();
        var user=await users.FindByNameAsync(Rules.Required(cfg["Bootstrap:User"]))??
            throw new InvalidOperationException("Staff account does not exist.");
        if(await users.GetTwoFactorEnabledAsync(user))throw new InvalidOperationException("Authenticator already enrolled.");
        Check(await users.ResetAuthenticatorKeyAsync(user));
        Console.WriteLine("Enter this setup key in the account holder's authenticator (time based).");
        Console.WriteLine(await users.GetAuthenticatorKeyAsync(user));
        Console.Write("Current six-digit code: ");
        if(!await users.VerifyTwoFactorTokenAsync(user,TokenOptions.DefaultAuthenticatorProvider,Console.ReadLine()?.Trim()??""))
            throw new InvalidOperationException("Verification failed. Run enrollment again.");
        Check(await users.SetTwoFactorEnabledAsync(user,true));
        Console.WriteLine("Authenticator enabled.");
    }
    public static void Check(IdentityResult result){if(!result.Succeeded)throw new RuleError(string.Join(" ",result.Errors.Select(e=>e.Description)),400);}
}

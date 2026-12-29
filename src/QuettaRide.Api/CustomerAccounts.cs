using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

public sealed class CustomerCredential
{
    public Guid AccountId { get; set; }
    public string PasswordHash { get; set; } = "";
    public string? Cnic { get; set; }
    public string? Email { get; set; }
    public string? ResetCode { get; set; }
    public DateTime? ResetUntil { get; set; }
    public int ResetAttempts { get; set; }
}

public record CustomerLogin(string Phone, string Password, string? Name = null);
public record CustomerDetails(string Cnic, string Email);
public record RecoveryRequest(string Phone, string Email);
public record OwnerCheck(string Phone, string Email, string Cnic);
public record PasswordReset(string Phone, string Code, string Password);
public record PartnerJoin(string Phone, string Password, string? Name, string? Email, string? Cnic, string? Vehicle, string? Plate);

public sealed partial class Accounts
{
    static readonly PasswordHasher<CustomerCredential> passwords = new();
    readonly IDataProtector customerDetails = protection.CreateProtector("customer-account-details-v1");
    readonly IDataProtector recoveryCodes = protection.CreateProtector("customer-recovery-code-v1");

    internal static void MapCustomerAuth(RouteGroupBuilder api, WebApplication app)
    {
        var auth = api.MapGroup("/auth/customer").RequireRateLimiting("phone");
        auth.MapPost("/signup", (CustomerLogin input, Accounts accounts) => accounts.SignUp(input));
        auth.MapPost("/login", (CustomerLogin input, Accounts accounts) => accounts.PasswordLogin(input));
        auth.MapPost("/owner-code", (OwnerCheck input, Accounts accounts) => accounts.ShowOwnerCode(input));
        auth.MapPost("/reset", (PasswordReset input, Accounts accounts) => accounts.ResetPassword(input));
        var partner = api.MapGroup("/auth/partner").RequireRateLimiting("phone");
        partner.MapPost("/signup", (PartnerJoin input, Accounts accounts) => accounts.PartnerSignUp(input));
        partner.MapPost("/login", (CustomerLogin input, Accounts accounts) => accounts.PartnerLogin(input));
        partner.MapPost("/owner-code", (OwnerCheck input, Accounts accounts) => accounts.ShowOwnerCode(input, "Partner"));
        partner.MapPost("/reset", (PasswordReset input, Accounts accounts) => accounts.ResetPassword(input, "Partner"));
        api.MapPost("/customer/account-details", (CustomerDetails input, ClaimsPrincipal user, Accounts accounts) =>
            accounts.CompleteDetails(user.Id(), input)).RequireAuthorization("Customer");
        // Mail delivery runs after the code is committed and the shared write lock is released.
        app.MapPost("/api/auth/customer/recovery", (RecoveryRequest input, Accounts accounts, CancellationToken ct) =>
            accounts.RequestRecovery(input, ct)).RequireRateLimiting("phone");
    }

    internal static Task<bool> NeedsCustomerDetails(RideDb db, Guid id) =>
        db.Set<CustomerCredential>().AnyAsync(x => x.AccountId == id && (x.Cnic == null || x.Email == null));

    internal static async Task RequireCustomerDetails(RideDb db, Guid id)
    {
        if (await NeedsCustomerDetails(db, id))
            throw new RuleError("Enter your CNIC and email before booking a ride.", 403);
    }

    static void ValidatePassword(string? password)
    {
        if (password is not { Length: >= 8 and <= 128 } || string.IsNullOrWhiteSpace(password))
            throw new RuleError("Use a password between 8 and 128 characters.", 400);
    }

    static string EmailAddress(string? input)
    {
        var value = input?.Trim() ?? "";
        if (value.Length > 254 || !MailAddress.TryCreate(value, out var address) ||
            address.Address != value || !address.Host.Contains('.') || value.Any(char.IsWhiteSpace))
            throw new RuleError("Enter a valid email address.", 400);
        return value;
    }

    async Task<IResult> SignUp(CustomerLogin input)
    {
        var phone = Rules.Phone(input.Phone);
        ValidatePassword(input.Password);
        await ServiceControls.Require(db, "CustomerSignup");
        if (Synthetic(phone)) throw new RuleError("This mobile number is reserved.", 400);
        if (await db.Set<Account>().AnyAsync(x => x.Phone == phone && x.Role == "Customer"))
            throw new RuleError("This number already has an account. Sign in to continue.", 409);
        var name = string.IsNullOrWhiteSpace(input.Name) ? "Customer" : Rules.Required(input.Name, 80);
        var account = new Account { Phone = phone, Role = "Customer", Name = name };
        var credential = new CustomerCredential { AccountId = account.Id };
        credential.PasswordHash = passwords.HashPassword(credential, input.Password);
        db.Add(account);
        db.Add(credential);
        return Results.Ok(Issue(account.Id));
    }

    IQueryable<CustomerCredential> CredentialFor(string phone, string role = "Customer") =>
        from credential in db.Set<CustomerCredential>()
        join account in db.Set<Account>() on credential.AccountId equals account.Id
        where account.Enabled && account.Role == role && account.Phone == phone
        select credential;

    async Task<IResult> PasswordLogin(CustomerLogin input)
    {
        var phone = Rules.Phone(input.Phone);
        await RejectIfClosed(phone, "Customer");
        var credential = await CredentialFor(phone).SingleOrDefaultAsync();
        if (credential == null || input.Password is not { Length: >= 8 and <= 128 } ||
            passwords.VerifyHashedPassword(credential, credential.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
            throw new RuleError("Incorrect mobile number or password.", 401);
        return await ReplaceSession(credential.AccountId);
    }

    async Task<IResult> CompleteDetails(Guid id, CustomerDetails input)
    {
        var credential = await db.Set<CustomerCredential>().FindAsync(id)
            ?? throw new RuleError("Account setup is unavailable.", 409);
        if (credential.Email != null && credential.Cnic != null) return Results.NoContent();
        var cnic = input.Cnic?.Trim() ?? "";
        if (!Regex.IsMatch(cnic, @"\A(?:[0-9]{13}|[0-9]{5}-[0-9]{7}-[0-9])\z"))
            throw new RuleError("Enter the 13 digits on your CNIC.", 400);
        var email = EmailAddress(input.Email);
        credential.Cnic = customerDetails.Protect(cnic.Replace("-", ""));
        credential.Email = customerDetails.Protect(email);
        return Results.NoContent();
    }

    async Task<IResult> ShowOwnerCode(OwnerCheck input, string role = "Customer")
    {
        var phone = Rules.Phone(input.Phone);
        var email = EmailAddress(input.Email);
        var cnic = Digits(input.Cnic);
        if (cnic.Length != 13) throw new RuleError("Enter the 13 digits on your CNIC.", 400);
        var credential = await CredentialFor(phone, role).SingleOrDefaultAsync();
        if (credential == null) throw new RuleError("This number does not have an account. Create one to continue.", 404);
        if (credential.Email == null || credential.Cnic == null)
            throw new RuleError("This account has no CNIC and email yet. Sign in with your password or by SMS, then add them.", 409);
        var ownerEmail = customerDetails.Unprotect(credential.Email);
        var ownerCnic = Digits(customerDetails.Unprotect(credential.Cnic));
        if (!string.Equals(email, ownerEmail, StringComparison.OrdinalIgnoreCase) || !string.Equals(cnic, ownerCnic, StringComparison.Ordinal))
            throw new RuleError("These details do not match the owner of this number.", 400);
        var code = RandomNumberGenerator.GetInt32(0, 10_000).ToString("D4");
        credential.ResetCode = recoveryCodes.Protect(code);
        credential.ResetUntil = DateTime.UtcNow.AddMinutes(10);
        credential.ResetAttempts = 0;
        return Results.Ok(new { code });
    }

    static string Digits(string? value) => new(value?.Where(char.IsDigit).ToArray() ?? []);

    async Task<IResult> RequestRecovery(RecoveryRequest input, CancellationToken ct)
    {
        var phone = Rules.Phone(input.Phone);
        var email = EmailAddress(input.Email);
        var pickup = config.GetValue<bool>("Development:Simulation") && config.GetValue<bool>("Development:LocalRecoveryMail");
        var host = config["RecoveryMail:Host"];
        var from = config["RecoveryMail:From"];
        if (!pickup && (string.IsNullOrWhiteSpace(host) || !MailAddress.TryCreate(from, out _)))
            throw new RuleError("Password reset email is currently unavailable. Please try again later.", 503);

        var now = DateTime.UtcNow;
        string code;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await WriteFilter.Lock(db);
            var credential = await CredentialFor(phone).SingleOrDefaultAsync(ct);
            if (credential?.Email == null) return Results.NoContent();
            var destination = customerDetails.Unprotect(credential.Email);
            if (!string.Equals(email, destination, StringComparison.OrdinalIgnoreCase) || credential.ResetUntil > now.AddMinutes(9))
                return Results.NoContent();
            email = destination;
            code = RandomNumberGenerator.GetInt32(100_000_000).ToString("D8");
            credential.ResetCode = recoveryCodes.Protect(code);
            credential.ResetUntil = now.AddMinutes(10);
            credential.ResetAttempts = 0;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        using var mailer = new SmtpClient();
        if (pickup)
        {
            mailer.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
            var directory = config["DataDirectory"] ?? Path.Combine(Directory.GetCurrentDirectory(), ".local");
            mailer.PickupDirectoryLocation = Directory.CreateDirectory(Path.Combine(directory, "recovery-mail")).FullName;
        }
        else
        {
            mailer.Host = host!;
            mailer.Port = config.GetValue("RecoveryMail:Port", 587);
            mailer.EnableSsl = true;
            if (config["RecoveryMail:Username"] is { Length: > 0 } name)
                mailer.Credentials = new NetworkCredential(name, config["RecoveryMail:Password"]);
        }
        using var message = new MailMessage(from ?? "test@localhost", email, "Reset your City Ride password",
            $"Your password reset code is {code}. It expires in 10 minutes. If you didn't request it, you can ignore this email.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try { await mailer.SendMailAsync(message, timeout.Token); }
        catch (Exception ex) when (ex is SmtpException or OperationCanceledException)
        {
            throw new RuleError("We couldn't send the reset email. Try again in a minute.", 503);
        }
        return Results.NoContent();
    }

    async Task<IResult> ResetPassword(PasswordReset input, string role = "Customer")
    {
        ValidatePassword(input.Password);
        var credential = await CredentialFor(Rules.Phone(input.Phone), role).SingleOrDefaultAsync();
        var invalid = Results.Json(new { error = "Incorrect or expired reset code." }, statusCode: 400);
        if (credential?.ResetCode == null || credential.ResetUntil <= DateTime.UtcNow || credential.ResetAttempts >= 5)
            return invalid;
        credential.ResetAttempts++;
        string expected;
        try { expected = recoveryCodes.Unprotect(credential.ResetCode); }
        catch (Exception) { return invalid; }
        if (input.Code is not { Length: 4 or 8 } || input.Code.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(input.Code)))
            return invalid;
        credential.PasswordHash = passwords.HashPassword(credential, input.Password);
        credential.ResetCode = null;
        credential.ResetUntil = null;
        await db.Set<Session>().Where(x => x.AccountId == credential.AccountId && !x.Revoked)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true));
        return Results.NoContent();
    }

    async Task<IResult> PartnerLogin(CustomerLogin input)
    {
        var phone = Rules.Phone(input.Phone);
        await RejectIfClosed(phone, "Partner");
        var credential = await CredentialFor(phone, "Partner").SingleOrDefaultAsync();
        if (credential == null || input.Password is not { Length: >= 8 and <= 128 } ||
            passwords.VerifyHashedPassword(credential, credential.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
            throw new RuleError("Incorrect mobile number or password.", 401);
        return await ReplaceSession(credential.AccountId);
    }

    async Task<IResult> PartnerSignUp(PartnerJoin input)
    {
        var phone = Rules.Phone(input.Phone);
        ValidatePassword(input.Password);
        await ServiceControls.Require(db, "PartnerSignup");
        if (Synthetic(phone)) throw new RuleError("This mobile number is reserved.", 400);
        if (await db.Set<Account>().AnyAsync(x => x.Phone == phone && x.Role == "Partner"))
            throw new RuleError("This number already has a rider account. Sign in to continue.", 409);
        var email = EmailAddress(input.Email);
        var cnic = Digits(input.Cnic);
        if (cnic.Length != 13) throw new RuleError("Enter the 13 digits on your CNIC.", 400);
        var account = new Account { Phone = phone, Role = "Partner", Name = string.IsNullOrWhiteSpace(input.Name) ? "Rider" : Rules.Required(input.Name, 80) };
        var plate = input.Plate?.Trim() ?? "";
        var rider = new Rider
        {
            AccountId = account.Id,
            VehicleType = PartnerVehicle(input.Vehicle),
            Plate = plate.Length == 0 ? "" : Rules.Required(plate, 24),
            Review = "Pending",
            Approved = false
        };
        var credential = new CustomerCredential { AccountId = account.Id };
        credential.PasswordHash = passwords.HashPassword(credential, input.Password);
        credential.Email = customerDetails.Protect(email);
        credential.Cnic = customerDetails.Protect(cnic);
        db.Add(account);
        db.Add(rider);
        db.Add(credential);
        var files = SiteDesk.Riders();
        files[account.Id.ToString()] = new RiderFile { Cnic = cnic, Email = email, Service = rider.VehicleType };
        SiteDesk.SaveRiders(files);
        return Results.Ok(Issue(account.Id));
    }

    async Task RejectIfClosed(string phone, string role)
    {
        var account = await db.Set<Account>().SingleOrDefaultAsync(a => a.Phone == phone && a.Role == role);
        if (account is not { Enabled: false }) return;
        var blocked = SiteDesk.Marks().TryGetValue(account.Id.ToString(), out var mark) && mark == "Blocked";
        throw new RuleError(blocked
            ? "This account is blocked. Call the City Ride office."
            : "This account is suspended. Call the City Ride office.", 403);
    }

    static string PartnerVehicle(string? raw)
    {
        var value = raw?.Trim() ?? "";
        if (value.Equals("Car AC", StringComparison.OrdinalIgnoreCase) || value.Equals("Car-AC", StringComparison.OrdinalIgnoreCase) || value.Equals("CarBusiness", StringComparison.OrdinalIgnoreCase))
            return "CarBusiness";
        if (value.Equals("Car-Eco", StringComparison.OrdinalIgnoreCase) || value.Equals("Car Eco", StringComparison.OrdinalIgnoreCase))
            return "Car";
        return ServicePricing.Vehicles.Contains(value) ? value : "Bike";
    }

    internal async Task SetPartnerPassword(Guid id, string password, string confirm, string? email, string? cnic)
    {
        if (password != confirm) throw new RuleError("Use 8 to 128 characters and make both password fields match.", 400);
        ValidatePassword(password);
        var credential = await db.Set<CustomerCredential>().FindAsync(id);
        if (credential == null)
        {
            credential = new CustomerCredential { AccountId = id };
            db.Add(credential);
        }
        credential.PasswordHash = passwords.HashPassword(credential, password);
        ApplyOwner(credential, email, cnic);
    }

    internal async Task RememberPartnerOwner(Guid id, string? email, string? cnic)
    {
        var credential = await db.Set<CustomerCredential>().FindAsync(id);
        if (credential == null) return;
        ApplyOwner(credential, email, cnic);
    }

    void ApplyOwner(CustomerCredential credential, string? email, string? cnic)
    {
        if (!string.IsNullOrWhiteSpace(email)) credential.Email = customerDetails.Protect(EmailAddress(email));
        var digits = Digits(cnic);
        if (digits.Length == 0) return;
        if (digits.Length != 13) throw new RuleError("Enter the 13 digits on the CNIC.", 400);
        credential.Cnic = customerDetails.Protect(digits);
    }
}

# City Ride

City Ride has two Android apps, one for customers and one for ride partners. The ASP.NET Core 10 API also serves the staff dashboard at `/admin` and real-time updates at `/live`. Production uses PostgreSQL 17 with PostGIS.

## Customer account setup

New customers sign up with a Pakistani mobile number and a password of 8 to 128 characters. Signup signs them in immediately. They enter their CNIC and recovery email once before booking. Returning customers sign in with the same mobile number and password. Earlier SMS accounts use **Sign in with an existing SMS account**.

Apply the `CustomerPasswordSignup` migration with the API release. Configure `RecoveryMail__Host` and `RecoveryMail__From` in the API environment for email password resets. The SMTP connection uses STARTTLS on port 587 by default. Set `RecoveryMail__Port`, `RecoveryMail__Username` and `RecoveryMail__Password` as required by the mail provider. Keep the existing data-protection key directory across deployments so the API can read saved recovery addresses.

## Branches and deployment

To run the admin dashboard locally against the live VPS database, run `pwsh -File .\tools\Run-VpsAdmin.ps1` from the project folder. Open `https://localhost:7291/admin/login` and use your existing staff account. The launcher uses the pinned VPS host key, the deployment SSH identity, and a loopback tunnel on port 55432. The database password is passed to the local process for the session. Closing the launcher closes the tunnel.

The `LocalVpsAdmin` launch profile uses PostgreSQL and skips the dispatch worker. Dashboard edits affect live records. VPS-only document files are unavailable locally. The default `Local` profile still uses simulated SQLite data. Production Compose supplies its own QRDB connection string. Apply matching schema migrations through the normal release before using features that depend on new tables.

Use `develop` for integration and target `main` when a release is ready for the Sarpadi VPS. GitHub Actions verifies changes on both branches and pull requests. A successful push to `main` runs the production deployment job.

Set the GitHub Actions secret `VPS_SSH_KEY` to a deployment key authorized for the VPS `deploy` account. The workflow defaults to the Sarpadi VPS and its pinned public host key in `deploy/vps-known-hosts`. To use a different host, configure the Actions variable `VPS_HOST` and secret `VPS_KNOWN_HOSTS` together. The host serves the API on loopback port 5291, with Nginx providing HTTPS at `ride.sarpadi.com`. The database and private uploads use dedicated Docker volumes.

See [feature coverage](FEATURES.md) and the [deployment workflow](.github/workflows/deploy.yml).

# Local development

## Windows loopback fallback without Docker

For a local development machine with PostgreSQL, Node.js, the .NET SDK, frontend dependencies and a Mailpit executable already installed, a separate local database can be used when Docker is unavailable. This is a development-only path; the loopback proxy marks local HTTP requests as secure for cookie testing and does not provide network transport encryption. Do not expose it to other machines or use real personal data.

Create a separate database and apply migrations using your local PostgreSQL settings. For the existing BuildLink local PostgreSQL instance, the database is `buildlink_local` on `127.0.0.1:55432`; it is separate from test databases. Build the backend and start services from the workspace root:

```powershell
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:ConnectionStrings__BuildLink='Host=127.0.0.1;Port=55432;Database=buildlink_local;Username=buildlink'
dotnet ef database update --project src/backend/BuildLink.Api/BuildLink.Api.csproj
dotnet build BuildLink.sln
./scripts/start-local.ps1
```

Open `http://127.0.0.1:13000`; local confirmation messages are in Mailpit at `http://127.0.0.1:18025`. The script stores process IDs, logs and uploaded files in `.data/local-app` and refuses to start when its ports are in use. Supply `-DatabaseConnection`, `-MailpitPath` or `-WebPort` if your setup differs. PostgreSQL must already be running. Uploaded files are stored unencrypted on the local filesystem and are not scanned unless a scanner is configured; use disposable test data only. This local store is unavailable outside Development and is not a deployment recipe.

## Docker development

1. Copy `.env.example` to `.env` and set local passwords. Start infrastructure with `docker compose up -d postgres minio mailpit`.
2. Install the .NET EF tool if needed: `dotnet tool install --global dotnet-ef --version 10.0.15`.
3. In PowerShell, set a host connection string using your local PostgreSQL password, then run migrations:

   ```powershell
   $env:ConnectionStrings__BuildLink='Host=localhost;Port=5432;Database=buildlink;Username=buildlink;Password=YOUR_LOCAL_PASSWORD'
   dotnet ef database update --project src/backend/BuildLink.Api
   ```

4. In the same terminal, start the API:

   ```powershell
   $env:ASPNETCORE_ENVIRONMENT='Development'
   $env:ASPNETCORE_URLS='http://localhost:8080'
   $env:DevelopmentMail__Host='localhost'
   dotnet run --project src/backend/BuildLink.Api/BuildLink.Api.csproj
   ```

5. In another terminal, install and start the frontend:

   ```powershell
   npm install --prefix src/frontend
   $env:API_ORIGIN='http://localhost:8080'
   npm run dev --prefix src/frontend
   ```

The web app runs on `http://localhost:3000`; the API health endpoint is `http://localhost:8080/health`. Browser localhost secure-cookie behaviour varies; HTTPS is recommended for testing authentication. The Compose application services can be built with `docker compose up --build` after applying migrations; this configuration is for local development only.

Mailpit is available on port 8025; the local S3-compatible Silo console is on 9001. Compose uses Silo because the previously configured MinIO community images are no longer available; see ADR-002. The bucket is private and intended only for local development.

Set `SITE_URL` in `.env` to the browser-visible origin if testing canonical URLs and sitemaps. The Compose API reads optional `MalwareScanner__Host` and `MalwareScanner__Port`; the scanner must be reachable from inside the API container. No scanner service is included in Compose. If none is configured, Development accepts unscanned resumes and images; see the deployment guide before enabling real uploads.

The development registration endpoint requires `DevelopmentMail__Host=localhost` and a running Mailpit SMTP service. It sends a user ID and verification code which can be entered at `/verify-email`. The API and browser must use HTTPS for secure cookies. Set `API_ORIGIN` for the frontend proxy to the API origin.

Outside development, account registration and password recovery require `Smtp__Host`, `Smtp__Port`, `Smtp__Username`, `Smtp__Password` and `Smtp__From`. The SMTP server must support authenticated STARTTLS. `Smtp__TimeoutSeconds` controls the total delivery timeout from 1 to 60 seconds; invalid or missing values use 15 seconds. A timeout can occur after a provider has accepted a message, so delivery status is not guaranteed. Keep credentials in a secret store. Production delivery has not been tested with a provider.

### Provision an administrator

An operator with direct access to the application and database can grant the Administrator role to an existing account whose email is confirmed and which is not suspended. This is a privileged offline command, not a web endpoint. Obtain the account's Identity user ID from the database using your approved administrative process. In the API environment, with the same connection string used for migrations, run:

```powershell
$env:BUILDLINK_ADMIN_USER_ID='<confirmed-user-id>'
$env:BUILDLINK_ADMIN_OPERATOR='<operator-identity>'
$env:BUILDLINK_ADMIN_REASON='<reason-for-grant>'
dotnet run --project src/backend/BuildLink.Api/BuildLink.Api.csproj -- --grant-administrator
Remove-Item Env:BUILDLINK_ADMIN_USER_ID, Env:BUILDLINK_ADMIN_OPERATOR, Env:BUILDLINK_ADMIN_REASON
```

To revoke access, use the same environment variables and replace `--grant-administrator` with `--revoke-administrator`. The command prevents removal of the last administrator and invalidates existing sessions when a role changes.

The command records the supplied operator identity and reason in the audit log. The identity is operator-supplied, so restrict shell and database access and use infrastructure audit controls. The account must sign in again. Do not enable public access to the database or grant administrator access through self-registration. The command has not yet received a production security review.

# BuildLink

BuildLink is a professional discovery, portfolio, recruitment and client-enquiry platform for India's Architecture, Engineering and Construction industry. The initial market is Mumbai.

## Current scope

BuildLink is in active development and is not ready for public deployment. Experimental account, professional profile, portfolio, company, job, enquiry and application workflows exist. Production email configuration, the full MVP, security review and browser testing remain incomplete. See the implementation tracker for details.

## Run locally

Prerequisites: Node.js 24+, npm 11+, .NET SDK 10+, and Docker Desktop for infrastructure.

Follow the [local development guide](docs/LOCAL_DEVELOPMENT.md) for database migration, separate terminal commands and HTTPS setup. The application is not yet configured for automatic production deployment.

## Verification

```powershell
dotnet build src/backend/BuildLink.Api/BuildLink.Api.csproj
npm run lint --prefix src/frontend
npm run typecheck --prefix src/frontend
npm run build --prefix src/frontend
```

See [implementation status](docs/IMPLEMENTATION_STATUS.md) for what is complete and what remains.

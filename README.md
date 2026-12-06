# BuildLink

BuildLink is a professional discovery, portfolio, recruitment and client-enquiry platform for India's Architecture, Engineering and Construction industry. The initial market is Mumbai.

## Current scope

Phase 0 and the public UI foundation (Phase 1) are implemented. The homepage is a responsive Next.js page; the .NET API currently exposes a health endpoint. Identity, persistence and business modules are planned next.

## Run locally

Prerequisites: Node.js 24+, npm 11+, .NET SDK 10+, and Docker Desktop for infrastructure.

```powershell
Copy-Item .env.example .env
docker compose up -d postgres minio mailpit
npm install --prefix src/frontend
npm run dev --prefix src/frontend
dotnet run --project src/backend/BuildLink.Api/BuildLink.Api.csproj
```

The web app runs at `http://localhost:3000`; the API health check is at `http://localhost:8080/health`.

## Verification

```powershell
dotnet build src/backend/BuildLink.Api/BuildLink.Api.csproj
npm run lint --prefix src/frontend
npm run typecheck --prefix src/frontend
npm run build --prefix src/frontend
```

See [implementation status](docs/IMPLEMENTATION_STATUS.md) for what is complete and what remains.

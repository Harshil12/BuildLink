# Local development

1. Copy `.env.example` to `.env` and replace local-only passwords.
2. Start supporting services: `docker compose up -d postgres minio mailpit`.
3. Install frontend packages: `npm install --prefix src/frontend`.
4. Start the UI: `npm run dev --prefix src/frontend`.
5. Start the API: `dotnet run --project src/backend/BuildLink.Api/BuildLink.Api.csproj`.

Mailpit is available on port 8025; MinIO console on 9001. Development storage and email integration are not wired until Phase 2.

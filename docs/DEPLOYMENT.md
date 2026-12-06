# Deployment guide

Build the frontend and backend Docker images, supply secrets through the deployment platform's secret store, run EF Core migrations as a controlled release step, and configure PostgreSQL backups before accepting production data. Terminate TLS at a managed load balancer or reverse proxy; set production cookie security and restrictive allowed origins. No production infrastructure is provisioned by this repository.

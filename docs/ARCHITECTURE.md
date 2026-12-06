# Architecture

BuildLink is a modular monolith in one repository.

```text
Next.js public site and dashboards
        | HTTPS / same-origin cookies
ASP.NET Core API (/api/v1)
        | application services + authorization
PostgreSQL + object-storage abstraction + email provider
```

## Backend boundaries

- **Domain:** entities, state-transition rules and value types.
- **Application:** use cases, validation, DTOs and authorization policies.
- **Infrastructure:** EF Core, Identity, PostgreSQL, object storage and mail implementations.
- **API:** endpoints, auth cookie boundary, Problem Details, rate limiting and OpenAPI.

## Initial data model

Identity uses users, roles and user roles. Core entities will include professional profiles/categories/specialisations/skills, companies/members/locations, portfolio projects/media, jobs/applications/status history, saved records, enquiries/status history, verification requests/documents, notifications, reports and audit logs. All public content has publication/visibility controls and ownership foreign keys.

## Security decisions

- Prefer HttpOnly, Secure, SameSite cookies; apply antiforgery protection to cookie-authenticated mutations.
- Validate upload type/size server-side, assign opaque storage keys, and authorize object reads by ownership/visibility.
- Use PostgreSQL parameterized EF Core queries and DTOs to prevent injection and mass assignment.
- Log security-relevant actions without private document content or secrets.

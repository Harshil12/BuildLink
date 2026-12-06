# Product requirements

## MVP functional requirements

| Area | Requirement |
| --- | --- |
| Public discovery | Guests browse published professionals, companies, portfolios and jobs; filters use shareable URLs. |
| Identity | Accounts use secure email/password registration, verification, reset, lockout and multi-role support. |
| Professionals | A professional manages profile, qualifications, experience, skills, availability, portfolio and privacy. |
| Companies | An owner manages a company, members, locations, portfolio and job listings. |
| Recruitment | Professionals save/apply for jobs; employers manage applications through valid status transitions. |
| Enquiries | Authenticated clients submit and track enquiries to professionals or companies. |
| Administration | Administrators manage taxonomies, moderation, verifications, reports, accounts and audit logs. |

## Non-functional requirements

- Versioned REST API (`/api/v1`), DTO contracts, Problem Details errors and pagination.
- PostgreSQL with EF Core migrations, UTC timestamps, integrity constraints and indexes.
- Server-side role and resource authorization; no browser token storage.
- SEO for public pages; private and unpublished content is not indexable.
- Docker Compose local environment, CI validation, automated tests and documented deployment.

## Acceptance baseline for the current public UI

- The homepage has semantic navigation, search modes, all seven categories, clear entry points and responsive layouts.
- It includes no fabricated user counts, testimonials or verification claims.
- Keyboard focus remains visible and controls are labelled.

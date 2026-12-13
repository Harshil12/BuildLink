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

Portfolio projects may include status, services, collaborators, area in square metres and a chosen cover image. Job listings may specify qualifications, skills, openings and application instructions. Enquiry senders can choose email or phone as their preferred contact method; contact details are restricted to the sender and authorized recipients. Recruiters may follow links to published applicant profiles; an applicant may also opt in to share an unpublished profile and entries with an application employer and revoke that access. Company owners can change non-owner member roles and offer ownership to an existing member, subject to that member's acceptance.

Professionals can indicate that they prefer to respond to enquiries by email, phone or either. This preference is advisory and public; the sender chooses their own preferred contact method, and the professional's personal email and phone are not published by this setting.

Job search supports experience matching and application-deadline filtering. Application and enquiry participants can view status histories. Signed-in users can change passwords and request account deletion; deletion requests are reviewed and do not yet delete accounts.

Professionals may add secondary professional categories for public discovery. Company owners may add business email and telephone details that are shown publicly when the company is published; company search supports service, office state and review-status filters.

Verification evidence is private. Applicants may download their own evidence and remove it while the request is pending; evidence changes invalidate stale review versions.

Professionals and companies can turn off new client enquiries without unpublishing their profiles. Administrators reviewing account-deletion requests can inspect associated-record counts; this does not itself delete or retain records. Account dashboards display counts from database records.

Published company profiles display their open jobs, and notification lists support pagination and marking all notifications as read.

Employers may select configured job skills for discovery, and companies may select specialisations that appear on their published profiles and in company search. These additions require pending database migrations and verification.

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

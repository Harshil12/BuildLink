# BuildLink features implemented

This list describes the product features currently built. Some are still awaiting end-to-end, accessibility and security verification, so inclusion here does not mean the MVP is ready for release.

## Accounts and profiles

- Register, confirm an email address, sign in, change a password and recover a forgotten password.
- Save an account purpose and city, then follow suggested setup steps for professionals, companies or clients.
- Set up a professional profile with a biography, location, experience, website, professional categories and availability.
- Add and browse qualifications, certifications, professional registrations, work experience, skills, software and languages.
- Choose whether a profile is public and whether it accepts new client enquiries.
- Show a preference to respond to enquiries by email, phone or either without publishing personal contact details.
- Upload a profile photo and cover image.
- Request account deletion and follow its review. An optional limited deletion process handles shared applications and enquiries, preserves company verification records, and queues associated personal files for removal. It remains disabled by default and requires ownership transfer for current company owners.

## Companies and portfolios

- Create and publish a company profile with company details, services, specialisations, office locations, business contact details, logo and cover image. The new specialisation migration is pending locally.
- Invite existing members, browse company members and pending invitations, assign and change roles, and offer company ownership to another member for acceptance. Recipients can browse invitations and offers in pages.
- Add and page through portfolio projects, project details, individually named collaborators and roles, images, captions and a cover image for a professional or company. The new collaborator database migration is pending locally.
- Choose whether a company accepts new client enquiries.

## Discovery and work opportunities

- Browse and search professionals, companies and jobs using filters for profession, location and other relevant criteria.
- View public profiles, portfolios, company vacancies and job details; browse additional portfolio projects in pages.
- Save professionals, companies and jobs for later, and browse each saved list in pages.
- Create and publish job listings, including experience, qualifications, searchable skills, work arrangements, salary visibility, openings and deadlines. The new job-skill migration is pending locally.
- Apply for jobs with a cover letter and optional resume, browse application history, track status and withdraw an application.
- Choose whether to share an unpublished professional profile with an employer for an application and stop sharing it later.
- Review applicants and move them through the recruitment process.

## Client enquiries and updates

- Send project enquiries to professionals and companies that accept them, including project details and a preferred contact method.
- Track sent and received enquiries and their status history.
- Receive in-app notifications, browse older notifications and mark them as read.
- See account activity, profile-completion suggestions and shortcuts based on the saved account purpose on the dashboard.

## Administration and trust

- Manage professional categories, specialisations and skills.
- Search accounts, suspend or restore eligible accounts, and browse platform activity and audit records.
- View the overall file-removal queue and items awaiting retry, plus queued-file progress for newly completed eligible account-deletion requests.
- Search and review professional profiles, companies, jobs and portfolio projects, inspect their profile and portfolio images, and record a reason when suppressing or restoring them in the moderation screen.
- Submit identity, professional and company verification requests with private evidence, page through personal requests, view recorded review history, and let administrators page through requests, record decisions and revoke approvals.
- Administrators can record a reason and queue removal of evidence from rejected or revoked verification requests.
- Administrators can place and release verification evidence holds and inspect retention status. An optional scheduled evidence-removal worker is disabled by default and requires an explicitly configured period.
- Administrators can place holds on individual applications, enquiries and audit records. Optional scheduled retention for each category is disabled by default and requires a configured period.
- Administrators can place and release an account hold that blocks account deletion and supported retention removal of associated verification evidence, applications, enquiries and audit events. Other records may require separate holds.
- Let administrators page through active account-deletion requests and inspect associated records before review.
- After a database restore, administrators can review recorded completed deletions and prepare them for a separate, hold-aware deletion review. This requires a separately configured journal and remains disabled by default.
- Report content for review, browse the open report queue in pages, and display BuildLink review indicators where a review has actually been recorded.

Privacy and terms pages are draft templates. BuildLink does not claim external-authority verification based solely on a BuildLink review.

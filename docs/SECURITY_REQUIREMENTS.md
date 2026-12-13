# Security requirements

The frontend and API set basic content-type, frame and referrer headers; the frontend also restricts selected browser permissions. Authenticated API responses are marked `no-store`. A complete content security policy, production TLS and trusted-proxy configuration require deployment-specific implementation and verification.

Use secure HttpOnly cookies, HTTPS in production, antiforgery protection for cookie-authenticated mutations, restrictive CORS, rate limiting and security headers. Enforce role and resource ownership checks server-side. Validate every DTO and upload; use opaque storage keys; protect verification documents; avoid sensitive logs; retain audit records for privileged actions. Privacy and Indian legal obligations require professional review before launch.

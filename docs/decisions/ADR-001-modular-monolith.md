# ADR-001: Modular monolith for MVP

**Status:** Accepted

BuildLink will use a Next.js frontend and a modular ASP.NET Core API backed by PostgreSQL. Module boundaries are enforced in code rather than remote service boundaries. This reduces operational cost and complexity while retaining a future extraction path for proven scaling needs.

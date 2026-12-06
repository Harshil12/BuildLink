# BuildLink engineering rules

1. Read `docs/IMPLEMENTATION_STATUS.md` and inspect Git status before each implementation session.
2. Use TypeScript strict mode and avoid `any`. Keep public UI accessible and responsive.
3. Keep the backend modular (`Identity`, `Professionals`, `Companies`, `Recruitment`, etc.) and return versioned `/api/v1` DTO contracts rather than persistence entities.
4. Enforce authorization on the server; frontend guards are usability only.
5. Do not add secrets, production credentials, fabricated testimonials, metrics, or verification claims.
6. Add or update tests with behaviour changes, execute relevant checks, and record actual outcomes in the implementation tracker.
7. Update architecture/requirements documentation and `docs/IMPLEMENTATION_STATUS.md` at milestone boundaries.
8. Prefer small, accessible components and semantic HTML. Meet WCAG 2.2 AA as the design baseline.

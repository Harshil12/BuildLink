import { expect, test } from "@playwright/test";

test("administrators can navigate verification and deletion queues", async ({ page }) => {
  let pendingHold = false;
  let sharedHold = false;
  let accountHold = false;
  let taxonomyWrites = 0;
  let registrationRedacted = false;
  await page.route("**/api/v1/auth/csrf", route => route.fulfill({ json: { token: "test" } }));
  await page.route("**/api/v1/admin/**", async route => {
    const url = new URL(route.request().url());
    const path = url.pathname;
    if (path.endsWith("/deletion-journal/status")) {
      await route.fulfill({ json: { configured: true, prepared: 1, replayEnabled: true } });
    } else if (path.endsWith("/deletion-journal/prepared/page")) {
      await route.fulfill({ json: { items: [{ requestId: "pending-id", preparedAtUtc: "2026-01-01T00:00:00Z", fileCount: 1 }], page: 1, pageSize: 25, total: 1 } });
    } else if (path.endsWith("/deletion-journal/committed/page")) {
      await route.fulfill({ json: { items: [{ requestId: "replay-id", committedAtUtc: "2026-01-01T00:00:00Z", fileCount: 2 }], page: 1, pageSize: 25, total: 1 } });
    } else if (path.endsWith("/deletion-journal/replay-id/prepare-replay")) {
      await route.fulfill({ json: { id: "replay-id" } });
    } else if (path.endsWith("/retention/settings")) {
      await route.fulfill({ json: [{ kind: "applications", enabled: false, days: null }, { kind: "enquiries", enabled: false, days: null }, { kind: "audit", enabled: false, days: null }] });
    } else if (path.includes("/retention/accounts/") && path.endsWith("/hold")) {
      if (route.request().method() === "GET" && !accountHold) await route.fulfill({ status: 404 });
      else if (route.request().method() === "POST") { accountHold = !accountHold; await route.fulfill(accountHold ? { json: { version: "account-v1" } } : { status: 204 }); }
      else await route.fulfill({ json: { version: "account-v1" } });
    } else if (path.includes("/retention/") && path.endsWith("/hold")) {
      sharedHold = true;
      await route.fulfill({ json: { version: "v2", retentionHeld: true } });
    } else if (path.includes("/retention/") && path.endsWith("/page")) {
      await route.fulfill({ json: { items: [{ id: "e26f3c62-bc16-4b6d-8079-e1a15634e9b2", label: "Rejected", createdAtUtc: "2026-01-01T00:00:00Z", retentionHeld: sharedHold, version: sharedHold ? "v2" : "v" }], page: 1, pageSize: 25, total: 1 } });
    } else if (path.endsWith("/retention-hold")) {
      pendingHold = true;
      await route.fulfill({ json: { version: "v2", retentionHeld: true } });
    } else if (path.endsWith("/verification-requests/queue/page")) {
      const number = Number(url.searchParams.get("page"));
      const status = url.searchParams.get("status");
      await route.fulfill({ json: { items: [{ id: `${status}-${number}`, userId: `${status}-user-${number}`, type: "Identity", registrationNumber: "", version: pendingHold ? "v2" : "v", retentionHeld: pendingHold && status === "Pending" }], page: number, pageSize: 25, total: 26 } });
    } else if (path.endsWith("/deletion-requests/page")) {
      const number = Number(url.searchParams.get("page"));
      await route.fulfill({ json: { items: [{ id: `deletion-${number}`, userId: `deletion-user-${number}`, status: "Pending", version: "v" }], page: number, pageSize: 25, total: 26 } });
    } else if (path.endsWith("/verification-requests/history/page")) {
      await route.fulfill({ json: { items: [{ id: "reviewed-id", userId: "reviewed-user", type: "Professional", status: "Rejected", registrationNumber: registrationRedacted ? "" : "EXAMPLE-123", version: "v1", retentionHeld: false }], page: 1, pageSize: 25, total: 1 } });
    } else if (path.endsWith("/registration-redaction")) {
      registrationRedacted = true; await route.fulfill({ json: { version: "v2" } });
    } else if (path.endsWith("/reports/page") || path.endsWith("/history/page") || path.endsWith("/moderation") || path.endsWith("/users") || path.endsWith("/audit-logs")) {
      await route.fulfill({ json: { items: [], page: 1, pageSize: 25, total: 0 } });
    } else if (path.endsWith("/verification-retention")) {
      await route.fulfill({ json: { enabled: false, days: null, held: 1, eligible: 0 } });
    } else if (path.endsWith("/analytics")) {
      await route.fulfill({ json: { users: 0, companies: 0, publishedProfessionals: 0, publishedJobs: 0, pendingVerifications: 26, openReports: 0 } });
    } else if (path.includes("/taxonomy/") && path.endsWith("/page")) {
      const number = Number(url.searchParams.get("page"));
      await route.fulfill({ json: { items: [{ id: `skill-${number}`, name: `Skill page ${number}`, categoryId: null, isActive: true }], page: number, pageSize: 50, total: 51 } });
    } else if (path.endsWith("/taxonomy")) {
      if (route.request().method() === "POST") taxonomyWrites++;
      await route.fulfill({ json: { skills: [], specialisations: [] } });
    } else if (path.endsWith("/storage-cleanup")) {
      await route.fulfill({ json: { pending: 3, retried: 1, oldestCreatedAtUtc: null, storageConfigured: true, pendingUploads: 2, retriedUploads: 1, unattributedUploads: 1 } });
    } else if (path.endsWith("/deletion-cleanup/page")) {
      await route.fulfill({ json: { items: [{ requestId: "example-request", createdAtUtc: "2026-01-01T00:00:00Z", filesScheduled: 3, pending: 1, retried: 1, uploadsAssociated: 2, uploadsPending: 1, uploadsRetried: 1 }], total: 1, pageSize: 25 } });
    } else {
      await route.fulfill({ json: [] });
    }
  });
  await page.goto("/admin");
  const history = page.getByRole("heading", { name: "Verification review history" }).locator("..");
  const reviewed = history.locator("article").filter({ hasText: "EXAMPLE-123" });
  await reviewed.locator("summary").filter({ hasText: "Remove registration number" }).click();
  await reviewed.getByLabel("Reason", { exact: true }).fill("Retention review");
  await reviewed.getByLabel("Type REDACT to confirm").fill("REDACT");
  await reviewed.getByRole("button", { name: "Remove registration number" }).click();
  await expect(history.getByText("Registration number removed from this request.")).toBeVisible();
  const taxonomyForm = page.locator("form").filter({ has: page.getByRole("button", { name: "Add", exact: true }) });
  await taxonomyForm.getByLabel("Name", { exact: true }).fill("   ");
  await taxonomyForm.getByRole("button", { name: "Add", exact: true }).click();
  expect(await taxonomyForm.getByLabel("Name", { exact: true }).evaluate((field: HTMLInputElement) => field.validationMessage)).toContain("more than spaces");
  await taxonomyForm.getByLabel("Name", { exact: true }).fill("Design");
  await taxonomyForm.getByRole("combobox", { name: "Type", exact: true }).selectOption("Specialisation");
  await taxonomyForm.getByRole("button", { name: "Add", exact: true }).click();
  expect(await taxonomyForm.getByLabel("Category (only for specialisations)").evaluate((field: HTMLSelectElement) => field.validationMessage)).toContain("Choose a category");
  expect(taxonomyWrites).toBe(0);
  await expect(page.getByText(/Unresolved prepared entries: 1/)).toBeVisible();
  await expect(page.getByText("Request: pending-id")).toBeVisible();
  const replay = page.locator("article").filter({ hasText: "Request: replay-id" });
  await replay.getByLabel("Reason for preparing replay").fill("Restoring test backup");
  await replay.getByLabel("This is an isolated restored environment.").check();
  await replay.getByRole("button", { name: "Prepare replay" }).click();
  await expect(replay.getByText(/No account has been removed yet/)).toBeVisible();
  await expect(page.getByText("Scheduled removal: Disabled")).toBeVisible();
  const shared = page.getByRole("heading", { name: "Shared record and audit holds" }).locator("..");
  await expect(shared.getByText("applications: Disabled · No period configured")).toBeVisible();
  const account = shared.getByRole("heading", { name: "Account deletion hold" }).locator("..");
  await account.getByLabel("Account ID").fill("test-account"); await account.getByRole("button", { name: "Check hold" }).click();
  await account.getByLabel("Reason for hold change").fill("Case review"); await account.getByRole("button", { name: "Place account hold" }).click();
  await expect(account.getByText("Account hold placed.")).toBeVisible();
  await account.getByLabel("Reason for hold change").fill("Review completed"); await account.getByRole("button", { name: "Release account hold" }).click();
  await expect(account.getByText("Account hold released.")).toBeVisible();
  const sharedRecord = shared.locator("article").filter({ hasText: "Record ID:" });
  await sharedRecord.getByLabel("Reason for hold change").fill("Preserve shared record");
  await sharedRecord.getByRole("button", { name: "Place hold" }).click();
  await expect(shared.getByText("Retention hold: Active")).toBeVisible();
  await expect(page.locator('input[value="Skill page 1"]')).toBeVisible();
  await page.getByRole("navigation", { name: "Taxonomy pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.locator('input[value="Skill page 2"]')).toBeVisible();
  await expect(page.getByText("Waiting for removal: 3 · Items with failed attempts: 1")).toBeVisible();
  await expect(page.getByText("Uploads being finalized or awaiting cleanup: 2 · Upload cleanup items with failed attempts: 1")).toBeVisible();
  await expect(page.getByText("Older uploads without an identified owner or deletion request: 1")).toBeVisible();
  await expect(page.getByText("Files queued: 3 · Waiting: 1 · Items with failed attempts: 1")).toBeVisible();
  await expect(page.getByText("Abandoned uploads linked: 2 · Waiting: 1 · Items with failed attempts: 1")).toBeVisible();
  await expect(page.getByText("User Pending-user-1")).toBeVisible();
  const pending = page.locator("form").filter({ hasText: "User Pending-user-1" });
  await pending.getByLabel("Reason for hold change").fill("Retain for review");
  await pending.getByRole("button", { name: "Place hold" }).click();
  await expect(pending.getByText("Evidence retention hold: Active.")).toBeVisible();
  await page.getByRole("navigation", { name: "Pending verification pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByText("User Pending-user-2")).toBeVisible();
  await page.getByRole("navigation", { name: "Approved verification pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByText("User Approved-user-2")).toBeVisible();
  await page.getByRole("navigation", { name: "Deletion request pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByText(/User deletion-user-2/)).toBeVisible();
});

test("moderators can review content and record a reasoned decision", async ({ page }) => {
  let suppressed = false;
  let receivedReason = "";
  await page.route("**/api/v1/auth/csrf", route => route.fulfill({ json: { token: "test" } }));
  await page.route("**/api/v1/admin/**", async route => {
    const url = new URL(route.request().url()); const path = url.pathname;
    if (path.endsWith("/deletion-journal/status")) {
      await route.fulfill({ status: 503 });
    } else if (path.endsWith("/moderation/companies/example/media")) {
      await route.fulfill({ json: [{ id: "image-id", label: "logo" }] });
    } else if (path.endsWith("/moderation/companies/example")) {
      await route.fulfill({ json: { id: "example", name: "Example company", description: "Company details", context: "Mumbai", isPublished: false, isSuppressed: true, version: "v1" } });
    } else if (path.endsWith("/moderation/jobs/example/decision")) {
      const body = route.request().postDataJSON() as { action: string; reason: string; version: string };
      receivedReason = body.reason; suppressed = body.action === "unpublish";
      await route.fulfill({ status: 204 });
    } else if (path.endsWith("/moderation/jobs/example")) {
      await route.fulfill({ json: { id: "example", name: "Example role", description: "Content to review", context: "Mumbai", isPublished: true, isSuppressed: false, version: "v1" } });
    } else if (path.endsWith("/moderation")) {
      const kind = url.searchParams.get("kind");
      const items = kind === "jobs" ? [{ id: "example", name: "Example role", isPublished: !suppressed, isSuppressed: suppressed, version: suppressed ? "v2" : "v1" }] : kind === "companies" ? [{ id: "example", name: "Example company", isPublished: false, isSuppressed: true, version: "v1" }] : [];
      await route.fulfill({ json: { items, total: items.length, page: 1, pageSize: 25 } });
    } else if (path.endsWith("/analytics")) {
      await route.fulfill({ json: { users: 0, companies: 0, publishedProfessionals: 0, publishedJobs: 0, pendingVerifications: 0, openReports: 0 } });
    } else if (path.endsWith("/taxonomy")) await route.fulfill({ json: { skills: [], specialisations: [] } });
    else if (path.endsWith("/storage-cleanup")) await route.fulfill({ json: { pending: 0, retried: 0, oldestCreatedAtUtc: null, storageConfigured: true, pendingUploads: 0, retriedUploads: 0 } });
    else if (path.endsWith("/page") || path.endsWith("/users") || path.endsWith("/audit-logs")) await route.fulfill({ json: { items: [], total: 0, page: 1, pageSize: 25 } });
    else await route.fulfill({ json: [] });
  });
  await page.goto("/admin");
  const moderation = page.getByRole("heading", { name: "Content moderation" }).locator("..");
  await moderation.getByLabel("Type").selectOption("jobs");
  await moderation.getByRole("button", { name: "Search content" }).click();
  await moderation.getByRole("button", { name: "Review content" }).click();
  await expect(moderation.getByText("Content to review")).toBeVisible();
  await moderation.getByLabel("Reason for Example role").fill("Violates listing rules");
  await moderation.getByRole("button", { name: "Unpublish and suppress" }).click();
  await expect(moderation.getByText("Suppressed", { exact: true })).toBeVisible();
  expect(receivedReason).toBe("Violates listing rules");
  await moderation.getByLabel("Type").selectOption("companies");
  await moderation.getByRole("button", { name: "Search content" }).click();
  await moderation.getByRole("button", { name: "Review content" }).click();
  await expect(moderation.getByRole("img", { name: "logo" })).toHaveAttribute("src", "/api/v1/admin/moderation/companies/example/media/image-id");
});

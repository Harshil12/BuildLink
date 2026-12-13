import { expect, test } from "@playwright/test";

test("resume removal explains a retention hold", async ({ page }) => {
  await page.route("**/api/v1/auth/csrf", route => route.fulfill({ json: { token: "test" } }));
  await page.route("**/api/v1/account/resumes", route => route.fulfill({ json: [{ id: "resume-1", displayName: "Example resume", createdAtUtc: "2026-01-01T00:00:00Z" }] }));
  await page.route("**/api/v1/account/resumes/resume-1", route => route.fulfill({ status: 409 }));
  await page.goto("/account/resumes");
  await page.getByRole("button", { name: "Remove" }).click();
  await expect(page.getByRole("status")).toContainText("retention hold");
  await expect(page.getByRole("link", { name: "Example resume" })).toBeVisible();
});

test("portfolio owners can reach later projects", async ({ page }) => {
  await page.route("**/api/v1/**", async route => {
    const url = new URL(route.request().url());
    if (url.pathname.endsWith("/professional-profile/me")) await route.fulfill({ status: 404 });
    else if (url.pathname.endsWith("/companies/mine")) await route.fulfill({ json: [] });
    else if (url.pathname.endsWith("/portfolio-projects/mine/page")) {
      const number = Number(url.searchParams.get("page"));
      await route.fulfill({ json: { items: [{ id: `project-${number}`, title: `Project ${number}` }], total: 26, page: number, pageSize: 25 } });
    } else await route.fulfill({ json: [] });
  });
  await page.goto("/account/portfolio");
  await expect(page.getByRole("option", { name: "Project 1" })).toHaveCount(1);
  await page.getByRole("navigation", { name: "Portfolio project pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByRole("option", { name: "Project 2" })).toHaveCount(1);
});

test("applicants can reach older verification requests", async ({ page }) => {
  await page.route("**/api/v1/**", async route => {
    const url = new URL(route.request().url());
    if (url.pathname.endsWith("/verification-requests/mine/page")) {
      const number = Number(url.searchParams.get("page"));
      await route.fulfill({ json: { items: [{ id: `request-${number}`, type: `Request ${number}`, status: "Rejected", decisionNote: "", createdAtUtc: "2026-01-01T00:00:00Z" }], total: 26, page: number, pageSize: 25 } });
    } else await route.fulfill({ json: [] });
  });
  await page.goto("/account/verification");
  await expect(page.getByRole("heading", { name: "Request 1" })).toBeVisible();
  await page.getByRole("navigation", { name: "Verification request pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByRole("heading", { name: "Request 2" })).toBeVisible();
});

test("saved categories have independent pages", async ({ page }) => {
  await page.route("**/api/v1/saved/*/page?*", async route => {
    const url = new URL(route.request().url());
    const kind = url.pathname.split("/")[4];
    const number = Number(url.searchParams.get("page"));
    await route.fulfill({ json: { items: [{ id: `${kind}-${number}`, name: `${kind} item ${number}`, city: "Mumbai" }], total: 26, page: number, pageSize: 25 } });
  });
  await page.goto("/account/saved");
  await expect(page.getByRole("link", { name: "jobs item 1" })).toBeVisible();
  await page.getByRole("navigation", { name: "Saved jobs pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByRole("link", { name: "jobs item 2" })).toBeVisible();
  await expect(page.getByRole("link", { name: "companies item 1" })).toBeVisible();
  await page.getByRole("navigation", { name: "Saved professionals pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByRole("link", { name: "professionals item 2" })).toBeVisible();
});

test("company invitations and ownership offers have independent pages", async ({ page }) => {
  await page.route("**/api/v1/account/**/page?*", async route => {
    const url = new URL(route.request().url());
    const invitation = url.pathname.includes("/invitations/");
    const number = Number(url.searchParams.get("page"));
    await route.fulfill({ json: { items: [{ id: `${invitation ? "invitation" : "offer"}-${number}`, companyName: `${invitation ? "Invitation" : "Offer"} ${number}`, role: "Recruiter", version: "v" }], total: 26, page: number, pageSize: 25 } });
  });
  await page.goto("/account/invitations");
  await expect(page.getByRole("heading", { name: "Invitation 1" })).toBeVisible();
  await page.getByRole("navigation", { name: "Invitation pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByRole("heading", { name: "Invitation 2" })).toBeVisible();
  await expect(page.getByRole("heading", { name: "Offer 1" })).toBeVisible();
  await page.getByRole("navigation", { name: "Ownership offer pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByRole("heading", { name: "Offer 2" })).toBeVisible();
});

test("professionals can reach older profile details", async ({ page }) => {
  await page.route("**/api/v1/profile-entries/mine/page?*", async route => {
    const number = Number(new URL(route.request().url()).searchParams.get("page"));
    await route.fulfill({ json: { items: [{ id: `detail-${number}`, kind: "Qualification", title: `Detail ${number}`, organisation: "", description: "", startYear: null, endYear: null, version: "v" }], total: 26, page: number, pageSize: 25 } });
  });
  await page.goto("/account/profile/details");
  await expect(page.getByRole("option", { name: "Qualification: Detail 1" })).toHaveCount(1);
  await page.getByRole("navigation", { name: "Profile detail pages" }).getByRole("button", { name: "Next" }).click();
  await expect(page.getByRole("option", { name: "Qualification: Detail 2" })).toHaveCount(1);
});

test("account setup offers steps for the saved account purpose", async ({ page }) => {
  await page.route("**/api/v1/account/onboarding", async route => {
    if (route.request().method() === "GET") await route.fulfill({ status: 404 });
    else await route.fulfill({ json: { intendedUse: "Company", city: "Mumbai", isComplete: true, version: "v" } });
  });
  await page.route("**/api/v1/auth/csrf", route => route.fulfill({ json: { token: "test" } }));
  await page.goto("/account/onboarding");
  await page.getByLabel("Primary use").selectOption("Company");
  await page.getByRole("button", { name: "Save and continue" }).click();
  await expect(page.getByRole("heading", { name: "Your next steps" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Create a company profile" })).toHaveAttribute("href", "/account/companies");
  await expect(page.getByText("Your preferences are saved for Mumbai.")).toBeVisible();
});

test("account dashboard suggests actions for the saved purpose without hiding other workflows", async ({ page }) => {
  await page.route("**/api/v1/**", async route => {
    const path = new URL(route.request().url()).pathname;
    if (path === "/api/v1/auth/me") await route.fulfill({ json: { email: "user@example.invalid", roles: [] } });
    else if (path === "/api/v1/account/onboarding") await route.fulfill({ json: { intendedUse: "Company", city: "Mumbai", isComplete: true, version: "v" } });
    else if (path === "/api/v1/professional-profile/me") await route.fulfill({ status: 404 });
    else if (path === "/api/v1/profile-entries/mine/page") await route.fulfill({ json: { items: [], total: 0, page: 1, pageSize: 25 } });
    else if (path === "/api/v1/account/summary") await route.fulfill({ json: { applications: 0, openSentEnquiries: 0, openReceivedEnquiries: 0, unreadNotifications: 0, savedJobs: 0, savedProfessionals: 0, savedCompanies: 0, companyJobs: 0, companyApplications: 0 } });
    else await route.fulfill({ status: 404 });
  });
  await page.goto("/account");
  const suggestions = page.getByRole("region", { name: "Suggested for you" });
  await expect(suggestions.getByRole("link", { name: "Manage your companies" })).toHaveAttribute("href", "/account/companies");
  await expect(page.getByRole("navigation", { name: "Account navigation" }).getByRole("link", { name: "Professional profile" })).toBeVisible();
});

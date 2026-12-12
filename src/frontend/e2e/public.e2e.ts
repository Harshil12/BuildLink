import { expect, test } from "@playwright/test";

test("visitors can reach registration from the home page", async ({ page }) => {
  await page.goto("/");
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Good work starts");
  await page.locator(".header-actions").getByRole("link", { name: "Join BuildLink" }).click();
  await expect(page.getByRole("heading", { name: "Join BuildLink" })).toBeVisible();
  await expect(page.getByLabel("Email address")).toBeVisible();
  await expect(page.getByLabel("Password")).toBeVisible();
  await expect(page.getByLabel("Password")).toHaveAccessibleDescription(/at least 12 characters/);
});

test("mobile visitors can navigate to jobs", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/");
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await expect(page.getByLabel("Search for")).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  await page.getByLabel("Open navigation menu").click();
  await page.locator(".mobile-navigation").getByRole("link", { name: "Jobs" }).click();
  await expect(page).toHaveURL(/\/jobs/);
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
});

test("mobile navigation stays available and marks the current section", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/");
  const navigation = page.getByRole("navigation", { name: "Mobile navigation" });
  await expect(navigation).toBeVisible();
  await expect(navigation.getByRole("link", { name: "Home" })).toHaveAttribute("aria-current", "page");
  await navigation.getByRole("link", { name: "Account" }).click();
  await expect(page).toHaveURL(/\/account$/);
  await expect(navigation.getByRole("link", { name: "Account" })).toHaveAttribute("aria-current", "page");
  await expect(page.locator("main")).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

test("desktop layout does not show the mobile navigation", async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.goto("/");
  await expect(page.getByRole("navigation", { name: "Mobile navigation", includeHidden: true })).toBeHidden();
});

test("search guidance follows the selected destination", async ({ page }) => {
  await page.goto("/");
  await page.getByLabel("Search for").selectOption("jobs");
  await expect(page.getByLabel("Keyword")).toHaveAttribute("placeholder", "Job title or skill");
  await page.getByLabel("Keyword").fill("Architect");
  await page.getByRole("button", { name: "Search BuildLink" }).click();
  await expect(page).toHaveURL(/\/jobs\?q=Architect/);
});

test("homepage content stays visible with reduced motion", async ({ page }) => {
  await page.emulateMedia({ reducedMotion: "reduce" });
  await page.goto("/");
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await expect(page.getByRole("heading", { name: "For clients" })).toBeVisible();
  const duration = await page.locator(".hero-actions .button").first().evaluate(element => getComputedStyle(element).transitionDuration);
  expect(parseFloat(duration)).toBeLessThanOrEqual(0.001);
});

test("mobile discovery filters open and preserve search values", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/professionals");
  const filters = page.locator(".discovery-filters");
  await expect(filters).not.toHaveAttribute("open", "");
  await filters.locator("summary").click();
  await filters.getByLabel("City").fill("Mumbai");
  await filters.getByRole("button", { name: "Search", exact: true }).click();
  await expect(page).toHaveURL(/city=Mumbai/);
  await expect(filters.getByLabel("City")).toHaveValue("Mumbai");
  await expect(filters.getByText("Active", { exact: true })).toBeVisible();
});

test("registration explains an invalid password before sending it", async ({ page }) => {
  let requests = 0;
  await page.route("**/api/v1/auth/register", async route => { requests++; await route.fulfill({ status: 204 }); });
  await page.goto("/register");
  await page.getByLabel("Email address").fill("example@example.invalid");
  const password = page.getByLabel("Password");
  await password.fill("alllowercase123!");
  await page.getByRole("button", { name: "Join BuildLink" }).click();
  await expect(password).toBeFocused();
  expect(await password.evaluate((input: HTMLInputElement) => input.validationMessage)).toContain("uppercase");
  expect(requests).toBe(0);
  await password.fill("ValidPassword123!");
  expect(await password.evaluate((input: HTMLInputElement) => input.validationMessage)).toBe("");
});

test("discovery rejects reversed experience ranges and clears the error when edited", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/professionals");
  const filters = page.locator(".discovery-filters"); await filters.locator("summary").click();
  await filters.getByLabel("Minimum experience").fill("10");
  const maximum = filters.getByLabel("Maximum experience"); await maximum.fill("2");
  await filters.getByRole("button", { name: "Search", exact: true }).click();
  expect(await maximum.evaluate((input: HTMLInputElement) => input.validationMessage)).toContain("greater than or equal");
  await filters.getByLabel("Minimum experience").fill("1");
  expect(await maximum.evaluate((input: HTMLInputElement) => input.validationMessage)).toBe("");
});

test("resume upload rejects an oversized file before contacting the server", async ({ page }) => {
  let uploads = 0;
  await page.route("**/api/v1/account/resumes", async route => { if (route.request().method() === "POST") uploads++; await route.fulfill({ json: [] }); });
  await page.goto("/account/resumes");
  await page.getByLabel("Label").fill("Resume");
  const file = page.getByLabel("PDF file");
  await file.setInputFiles({ name: "large.pdf", mimeType: "application/pdf", buffer: Buffer.alloc(5_000_001) });
  await page.getByRole("button", { name: "Upload resume" }).click();
  expect(await file.evaluate((input: HTMLInputElement) => input.validationMessage)).toContain("no larger than 5 MB");
  expect(uploads).toBe(0);
});

test("job editor rejects reversed salary ranges before sending", async ({ page }) => {
  let writes = 0;
  await page.route("**/api/v1/**", async route => {
    const path = new URL(route.request().url()).pathname;
    if (route.request().method() !== "GET") writes++;
    if (path === "/api/v1/companies/mine") await route.fulfill({ json: [{ id: "company-1", name: "Example company" }] });
    else if (path === "/api/v1/professional-categories") await route.fulfill({ json: [] });
    else if (path === "/api/v1/companies/company-1/jobs") await route.fulfill({ json: [] });
    else await route.fulfill({ status: 404 });
  });
  await page.goto("/account/jobs"); await page.getByRole("combobox", { name: "Company", exact: true }).selectOption("company-1");
  const title = page.getByLabel("Title", { exact: true }); await title.fill("   "); await page.getByLabel("City").fill("Mumbai");
  await page.getByLabel("Description", { exact: true }).fill("Example work");
  await page.getByRole("button", { name: "Create draft" }).click();
  expect(await title.evaluate((input: HTMLInputElement) => input.validationMessage)).toContain("more than spaces");
  expect(writes).toBe(0); await title.fill("Designer");
  await page.getByLabel("Minimum salary (INR)").fill("5000");
  const maximum = page.getByLabel("Maximum salary (INR)"); await maximum.fill("1000");
  await page.getByRole("button", { name: "Create draft" }).click();
  expect(await maximum.evaluate((input: HTMLInputElement) => input.validationMessage)).toContain("greater than or equal");
  expect(writes).toBe(0);
});

test("company form rejects a phone number without enough digits", async ({ page }) => {
  let writes = 0;
  await page.route("**/api/v1/**", async route => {
    if (route.request().method() !== "GET") writes++;
    await route.fulfill({ json: [] });
  });
  await page.goto("/account/companies");
  await page.getByLabel("Company name").fill("Example company"); await page.getByLabel("City").fill("Mumbai");
  const phone = page.getByLabel("Public business phone (optional)"); await phone.fill("+++----");
  await page.getByRole("button", { name: "Create draft" }).click();
  expect(await phone.evaluate((input: HTMLInputElement) => input.validationMessage)).toContain("at least 7 digits");
  expect(writes).toBe(0);
});

test("company form explains a rejected save without discarding entries", async ({ page }) => {
  await page.route("**/api/v1/**", async route => {
    const path = new URL(route.request().url()).pathname;
    if (path === "/api/v1/companies/mine") await route.fulfill({ json: [] });
    else if (path === "/api/v1/auth/csrf") await route.fulfill({ json: { token: "test" } });
    else if (path === "/api/v1/companies" && route.request().method() === "POST") await route.fulfill({ status: 403 });
    else await route.fulfill({ status: 404 });
  });
  await page.goto("/account/companies");
  const name = page.getByLabel("Company name"); await name.fill("Example company");
  await page.getByLabel("City").fill("Mumbai");
  await page.getByRole("button", { name: "Create draft" }).click();
  await expect(page.getByRole("status").first()).toContainText("do not have permission");
  await expect(name).toHaveValue("Example company");
});

test("resume upload explains a server size rejection and preserves the selection", async ({ page }) => {
  await page.route("**/api/v1/**", async route => {
    const path = new URL(route.request().url()).pathname;
    if (path === "/api/v1/account/resumes" && route.request().method() === "GET") await route.fulfill({ json: [] });
    else if (path === "/api/v1/account/resumes") await route.fulfill({ status: 413 });
    else if (path === "/api/v1/auth/csrf") await route.fulfill({ json: { token: "test" } });
    else await route.fulfill({ status: 404 });
  });
  await page.goto("/account/resumes"); await page.getByLabel("Label").fill("My resume");
  const file = page.getByLabel("PDF file");
  await file.setInputFiles({ name: "resume.pdf", mimeType: "application/pdf", buffer: Buffer.from("%PDF-1.4") });
  await page.getByRole("button", { name: "Upload resume" }).click();
  await expect(page.getByRole("status").first()).toContainText("too large");
  await expect(page.getByLabel("Label")).toHaveValue("My resume");
  expect(await file.evaluate((input: HTMLInputElement) => input.files?.[0]?.name)).toBe("resume.pdf");
});

test("company form preserves entries when the security token is rate limited", async ({ page }) => {
  let writes = 0;
  await page.route("**/api/v1/**", async route => {
    const path = new URL(route.request().url()).pathname;
    if (path === "/api/v1/companies/mine") await route.fulfill({ json: [] });
    else if (path === "/api/v1/auth/csrf") await route.fulfill({ status: 429 });
    else { if (route.request().method() !== "GET") writes++; await route.fulfill({ status: 404 }); }
  });
  await page.goto("/account/companies");
  const name = page.getByLabel("Company name"); await name.fill("Example company"); await page.getByLabel("City").fill("Mumbai");
  await page.getByRole("button", { name: "Create draft" }).click();
  await expect(page.getByRole("status").first()).toContainText("Wait a minute");
  await expect(name).toHaveValue("Example company"); expect(writes).toBe(0);
});

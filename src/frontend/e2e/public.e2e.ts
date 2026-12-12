import { expect, test } from "@playwright/test";

test("visitors can reach registration from the home page", async ({ page }) => {
  await page.goto("/");
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Good work starts");
  await page.locator(".header-actions").getByRole("link", { name: "Join BuildLink" }).click();
  await expect(page.getByRole("heading", { name: "Join BuildLink" })).toBeVisible();
  await expect(page.getByLabel("Email address")).toBeVisible();
  await expect(page.getByLabel("Password")).toBeVisible();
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

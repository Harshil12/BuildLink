import { expect, test } from "@playwright/test";

test("a skill filter can select an item from a later page and keep it while searching", async ({ page }) => {
  await page.route("**/api/v1/skills/page**", async route => {
    const url = new URL(route.request().url());
    const number = Number(url.searchParams.get("page"));
    const search = url.searchParams.get("search");
    const items = search ? [] : [{ id: `skill-${number}`, name: `Skill ${number}`, categoryId: null }];
    await route.fulfill({ json: { items, page: number, pageSize: 50, total: 51 } });
  });
  await page.route("**/api/v1/taxonomy/skills/lookup**", route => route.fulfill({ json: [{ id: "skill-2", name: "Skill 2", categoryId: null }] }));
  await page.goto("/jobs");
  await page.getByRole("navigation", { name: "Skill pages" }).getByRole("button", { name: "Next" }).click();
  await page.getByRole("checkbox", { name: "Skill 2" }).check();
  await page.getByLabel("Search skill").fill("other");
  await expect(page.getByRole("button", { name: "Remove Skill 2" })).toBeVisible();
  await expect(page.locator('input[name="skillId"]')).toHaveValue("skill-2");
});

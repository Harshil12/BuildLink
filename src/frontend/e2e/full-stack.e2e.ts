import { expect, test } from "@playwright/test";

test("registration, profile preference and public discovery work against the real API", async ({ page, request }) => {
  test.skip(process.env.BUILDLINK_FULL_STACK !== "1", "Requires the isolated API, database and Mailpit.");
  page.on("response", response => { if (response.url().includes("/api/v1/") && response.status() >= 400 && response.request().method() !== "GET") console.log(`API ${response.request().method()} ${new URL(response.url()).pathname}: ${response.status()}`); });
  if (process.env.BUILDLINK_MOBILE === "1") await page.setViewportSize({ width: 390, height: 844 });
  const email = `browser-${Date.now()}-${Math.floor(Math.random() * 100000)}@example.invalid`;
  const password = "Example-password-483!";
  await page.goto("/register");
  await page.getByLabel("Email address").fill(email);
  await page.getByLabel("Password").fill(password);
  await page.getByRole("button", { name: "Join BuildLink" }).click();
  await expect(page.getByRole("status")).toContainText("check your email");
  const messages = await (await request.get("http://127.0.0.1:18025/api/v1/messages")).json() as { messages: { ID: string; To: { Address: string }[] }[] };
  const message = messages.messages.find(item => item.To.some(recipient => recipient.Address === email));
  expect(message).toBeDefined();
  const delivered = await (await request.get(`http://127.0.0.1:18025/api/v1/message/${message!.ID}`)).json() as { Text: string };
  const userId = delivered.Text.match(/^User ID: (.+)$/m)?.[1].trim();
  const token = delivered.Text.match(/^Verification code: (.+)$/m)?.[1].trim();
  expect(userId).toBeTruthy(); expect(token).toBeTruthy();
  await page.goto("/verify-email");
  await page.getByLabel("User ID").fill(userId!);
  await page.getByLabel("Verification code").fill(token!);
  await page.getByRole("button", { name: "Confirm your email" }).click();
  await expect(page.getByRole("status")).toContainText("Email confirmed");
  await page.goto("/login");
  await page.getByLabel("Email address").fill(email);
  await page.getByLabel("Password").fill(password);
  await page.getByRole("button", { name: "Sign in", exact: true }).click();
  await expect(page).toHaveURL(/\/account$/);
  await page.goto("/account/profile");
  await page.getByLabel("Full name").fill("Full Stack Architect " + Date.now());
  await page.getByRole("combobox", { name: "Profession", exact: true }).selectOption({ index: 1 });
  await page.getByLabel("Headline").fill("Full stack test architect");
  await page.getByLabel("City").fill("Mumbai");
  await page.getByLabel("How you prefer to respond to enquiries").selectOption("Phone");
  await page.getByLabel("Make my profile public").check();
  await page.getByRole("button", { name: "Save profile" }).click();
  await expect(page.getByRole("status").first()).toContainText("Profile saved.");
  await page.getByRole("link", { name: "View public profile" }).click();
  await expect(page.getByText("This professional prefers to respond by phone.", { exact: false })).toBeVisible();
  await page.goto("/professionals?q=Full%20stack%20test%20architect");
  await expect(page.getByText("Full stack test architect", { exact: false }).first()).toBeVisible();

  await page.goto("/account/resumes");
  await page.getByLabel("Label").fill("Browser test resume");
  await page.getByLabel("PDF file").setInputFiles({ name: "test.pdf", mimeType: "application/pdf", buffer: Buffer.from("%PDF-1.4\nBrowser test content\n%%EOF") });
  await page.getByRole("button", { name: "Upload resume" }).click();
  await expect(page.getByRole("status")).toContainText("Resume uploaded.");
  const resumeResponse = await page.request.get(await page.getByRole("link", { name: "Browser test resume" }).getAttribute("href") ?? "");
  expect(resumeResponse.ok()).toBeTruthy();
  expect((await resumeResponse.body()).toString()).toContain("Browser test content");
  await page.getByRole("button", { name: "Remove" }).click();
  await expect(page.getByRole("status")).toContainText("Resume removed.");

  await page.goto("/account/portfolio");
  await page.getByLabel("Profile or company").selectOption({ index: 1 });
  await page.getByLabel("Project title").fill("Browser test portfolio");
  await page.getByLabel("Category").fill("Architecture");
  await page.getByLabel("Location").fill("Mumbai");
  await page.getByLabel("Description").fill("An example project for a browser test.");
  await page.getByLabel("I have permission to publish this project content.").check();
  await page.getByRole("button", { name: "Create draft" }).click();
  await expect(page.getByRole("status").first()).toContainText("Project saved.");
  const image = await page.evaluate(() => {
    const canvas = document.createElement("canvas"); canvas.width = 2; canvas.height = 2;
    canvas.getContext("2d")!.fillRect(0, 0, 2, 2);
    return canvas.toDataURL("image/png").split(",")[1];
  });
  await page.getByLabel("Image", { exact: true }).setInputFiles({ name: "test.png", mimeType: "image/png", buffer: Buffer.from(image, "base64") });
  await page.getByLabel("Caption").fill("Example project image");
  await page.getByRole("button", { name: "Upload image" }).click();
  await expect(page.getByText("Example project image", { exact: true })).toBeVisible();
  await page.getByLabel("I have permission to publish this project content.").check();
  await page.getByLabel("Publish this project", { exact: true }).check();
  await page.getByRole("button", { name: "Save project" }).click();
  await page.getByRole("link", { name: "View public project" }).click();
  await expect(page.getByRole("heading", { name: "Browser test portfolio" })).toBeVisible();

  const companyName = `Example studio ${Date.now()}`;
  await page.goto("/account/companies");
  await page.getByLabel("Company name").fill(companyName); await page.getByLabel("City").fill("Mumbai");
  await page.getByRole("button", { name: "Create draft" }).click();
  await expect(page.getByRole("status").first()).toContainText("Company saved.");
  await page.getByLabel("Make this company public").check(); await page.getByRole("button", { name: "Save company" }).click();
  await expect(page.getByRole("link", { name: "View public company" })).toBeVisible();
  const companyHref = await page.getByRole("link", { name: "View public company" }).getAttribute("href");

  await page.goto("/account/jobs");
  await page.getByRole("combobox", { name: "Company", exact: true }).selectOption({ label: companyName });
  const jobTitle = `Example role ${Date.now()}`;
  await page.getByLabel("Title", { exact: true }).fill(jobTitle); await page.getByLabel("City").fill("Mumbai");
  await page.getByLabel("Description", { exact: true }).fill("An example role for the isolated browser test.");
  await page.getByRole("button", { name: "Create draft" }).click();
  await expect(page.getByRole("status").first()).toContainText("Job saved.");
  await page.getByLabel("Publish this job").check();
  const [securityToken] = await Promise.all([
    page.waitForResponse(response => response.url().includes("/api/v1/auth/csrf")),
    page.getByRole("button", { name: "Save job", exact: true }).click(),
  ]);
  expect(securityToken.status()).toBe(200);
  await expect(page.getByRole("link", { name: "View published job" })).toBeVisible();
  await page.getByRole("link", { name: "View published job" }).click();
  await page.getByLabel("Cover letter (optional)").fill("Example application for the isolated browser test.");
  await page.getByRole("button", { name: "Submit application" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Application submitted" })).toBeVisible();

  await page.goto(companyHref!);
  await page.getByLabel("Project title").fill("Example project"); await page.getByLabel("Project type").fill("Design");
  await page.getByLabel("Location", { exact: true }).fill("Mumbai"); await page.getByLabel("Contact email").fill(email);
  await page.getByLabel("Project description").fill("Example enquiry for the isolated browser test.");
  await page.getByRole("button", { name: "Send enquiry" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Enquiry submitted" })).toBeVisible();
});

import { defineConfig } from "@playwright/test";

export default defineConfig({
  testDir: "./e2e",
  testMatch: "**/*.e2e.ts",
  timeout: 90000,
  use: { baseURL: "http://127.0.0.1:13000", channel: process.env.PLAYWRIGHT_CHANNEL || "chromium" },
  webServer: {
    command: "npm run dev -- --hostname 127.0.0.1 --port 13000",
    url: "http://127.0.0.1:13000",
    reuseExistingServer: process.env.BUILDLINK_REUSE_TEST_SERVER === "1",
    timeout: 120000,
    env: { API_ORIGIN: process.env.API_ORIGIN || "http://127.0.0.1:1" },
  },
});

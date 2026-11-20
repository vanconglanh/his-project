import { defineConfig, devices } from "@playwright/test";

// Config chay e2e truc tiep vao moi truong da deploy (BASE_URL), KHONG khoi dong dev server local.
export default defineConfig({
  testDir: "./",
  workers: 1,
  retries: 0,
  reporter: [["list"]],
  timeout: 90_000,
  expect: { timeout: 15_000 },
  use: {
    baseURL: process.env.BASE_URL || "https://his.diab.vn",
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
  },
  projects: [{ name: "chromium", use: { ...devices["Desktop Chrome"] } }],
});

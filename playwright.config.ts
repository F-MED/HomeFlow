import { defineConfig } from "@playwright/test";

const baseURL = "http://127.0.0.1:41826";
export default defineConfig({
  testDir: "e2e",
  workers: 1,
  timeout: 30000,
  expect: { timeout: 9000 },
  use: {
    baseURL,
    channel: process.env.LOCAL_CHROME ? "chrome" : undefined,
    viewport: { width: 1280, height: 800 },
    trace: "retain-on-failure",
  },
  webServer: {
    command: `dotnet run --project src/Host --no-build --urls ${baseURL}`,
    url: `${baseURL}/health`,
    timeout: 80000,
    env: { DEMO: "true" },
  },
});

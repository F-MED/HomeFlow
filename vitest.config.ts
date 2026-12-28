import { defineConfig } from "vitest/config";
export default defineConfig({
  oxc: { decorator: { legacy: true } },
  test: {
    environment: "jsdom",
    include: ["spec/**/*.test.ts"],
    coverage: {
      provider: "v8",
      include: ["client/*.ts"],
      reporter: ["text", "json-summary", "html"],
      thresholds: { lines: 95, branches: 85, functions: 95, statements: 95 },
    },
  },
});

import "@angular/compiler";
import { expect, it, vi } from "vitest";

const bootstrap = vi.hoisted(() => vi.fn());
vi.mock("@angular/platform-browser", () => ({ bootstrapApplication: bootstrap }));
vi.mock("../client/app", () => ({ App: class {} }));
it("boots the shell with offline support when available", async () => {
  const register = vi.fn();
  Object.defineProperty(navigator, "serviceWorker", { configurable: true, value: { register } });
  await import("../client/main");
  expect(register).toHaveBeenCalledWith("/sw.js");
  Reflect.deleteProperty(navigator, "serviceWorker");
  vi.resetModules();
  await import("../client/main");
  expect(bootstrap).toHaveBeenCalledTimes(2);
});

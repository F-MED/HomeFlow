import "@angular/compiler";
import "fake-indexeddb/auto";
import { Injector, runInInjectionContext } from "@angular/core";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { App } from "../client/app";
import { Board } from "../client/board";
import { Editor } from "../client/editor";
import { Finance } from "../client/finance";
import { offline } from "../client/offline";
import { SettingsPanel } from "../client/settings";
import { Icon } from "../client/shared";
import { request, Store } from "../client/store";
import { type Device, type Home, lanesFor, type Product, type Task, totals, uid } from "../client/types";
import { Voice } from "../client/voice";

vi.mock("@microsoft/signalr", () => ({
  LogLevel: { None: 0 },
  HubConnectionBuilder: class {
    withUrl() {
      return this;
    }
    withAutomaticReconnect() {
      return this;
    }
    configureLogging() {
      return this;
    }
    build() {
      return { on: (_k: string, f: () => void) => f(), start: () => Promise.resolve() };
    }
  },
}));
const day = "2026-01-05";
const time = day + "T10:10:00";
const item = { name: "Eggs", id: "abc", bought: null, brand: "" } as Product;
const task = {
  id: "xyz",
  owner: "Ana",
  due: time,
  status: "todo",
  room: "Office",
  checked: [],
  xp: 5,
} as unknown as Task;
const last = { ...task, id: "done", status: "done", closed: time };
const home = {
  revision: 1,
  settings: { goal: 250, rise: 7, blank: 0, dim: 22, wake: "Casa" },
  people: [{ name: "Ana" }],
  tasks: [task, last, { ...task, equipmentId: "ac", status: "inbox" }],
  items: [item],
  now: time,
  balance: 180,
  ledger: { entries: [], budgets: {}, accounts: ["Bank"] },
} as unknown as Home;
const status = { demo: true, paired: true, speech: false, smart: true };
const ok = (x: unknown) => Response.json(x);
const fail = () => Promise.reject(Error("provider"));
const http = vi.fn(async (url: string, _opts?: RequestInit) => {
  if (url.endsWith("status")) return ok(status);
  if (url.endsWith("change")) return new Response(null, { status: 204 });
  if (url.endsWith("devices")) return ok([]);
  if (url.endsWith("voice")) return ok({ text: "ok" });
  if (url.endsWith("preview")) return ok({ proposal: { intent: "task" } });
  return ok(home);
});
let s: Store;
function create<T>(ctor: new () => T) {
  return runInInjectionContext(
    Injector.create({ providers: [{ provide: Store, useValue: s }] }),
    () => new ctor(),
  );
}
beforeEach(async () => {
  localStorage.clear();
  await offline({ items: [], synced: 0, queue: [] });
  vi.stubGlobal("fetch", http);
  vi.stubGlobal("confirm", () => true);
  s = new Store();
  s.status.set(status);
  s.home.set(structuredClone(home));
});
afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
  http.mockClear();
});
it("filters daily work by window, room and person", async () => {
  const b = create(Board);
  expect(b.rooms()).toEqual(["Office"]);
  expect(b.cards("done")).toHaveLength(1);
  expect(b.clock(task)).toBe("10:10");
  for (const status of ["review", "doing"]) expect(b.clock({ ...task, status })).toBeTruthy();
  expect(b.clock({ ...task, due: "2026-01-08T10:00" })).toBeTruthy();
  const later = { ...task, due: "2026-01-09" };
  expect(lanesFor([later], day, "today", "", "")).toEqual([]);
  expect(lanesFor([later], day, "week", "Ana", "Office")).toHaveLength(1);
  expect(lanesFor([{ ...later, start: day }], day, "today", "", "")).toHaveLength(1);
  expect(lanesFor([task], day, "all", "Ana", "Bad")).toEqual([]);
  b.person.set("B");
  expect(b.shown()).toEqual([]);
  const send = vi.spyOn(s, "send").mockResolvedValue();
  await b.move(task, "todo");
  expect(send).not.toHaveBeenCalled();
  await b.move(task, "doing");
  expect(send).toHaveBeenCalledOnce();
  send.mockRejectedValueOnce(Error("conflict"));
  await b.move(task, "done");
  expect(s.message()).toContain("Alterado");
  expect(new Icon().url).toContain("House");
});
it("conserves cents and handles transfers and unpaid bills", async () => {
  const f = create(Finance);
  expect(f.report().expense).toBe(0);
  s.privateHome.set(home);
  f.lines = "2026-01-05;Salary;100;Work\n2026-01-05;Rice;-10.01;Food";
  f.parse();
  const [salary, rice] = f.preview;
  const report = totals(
    {
      accounts: ["Bank", "Cash"],
      budgets: {},
      entries: [
        { ...salary, account: "Bank" },
        { ...rice, account: "Bank", split: ["A", "B"] },
        { ...rice, account: "Bank", split: ["B"] },
        { ...rice, account: "Bank", kind: "transfer", to: "Cash" },
        { ...salary, account: "Bank", date: "2025-12-10" },
        { ...rice, paid: false },
      ],
    },
    "2026-01",
  );
  expect(report.income).toBe(10000);
  expect(report.expense).toBe(2002);
  expect(report.balances.Cash).toBe(1001);
  expect(report.shares).toMatchObject({ A: 501, B: 1501 });
  expect(f.money(100)).toContain("1,00");
  const send = vi.spyOn(s, "send").mockResolvedValue();
  f.newAccount = "Cash";
  await f.save("account", {});
  expect(f.row.account).toBe("Cash");
  await f.save("import", {});
  expect(f.preview).toHaveLength(0);
  send.mockRejectedValueOnce(Error("locked"));
  await f.save("budget", {});
  expect(s.message()).toContain("PIN");
});
it("requires successful PIN before exposing settings and clears private state", async () => {
  vi.useFakeTimers({ toFake: ["setTimeout", "setInterval", "clearTimeout"] });
  vi.spyOn(s, "start").mockResolvedValue();
  vi.spyOn(s, "sync").mockResolvedValue();
  const app = create(App);
  expect(app.active()).toHaveLength(1);
  expect(app.inbox()).toHaveLength(1);
  expect(app.agenda()).toHaveLength(2);
  expect(app.names()).toBe("Eggs");
  expect(app.xp("Ana")).toBe(5);
  expect(app.next()?.equipmentId).toBe("ac");
  expect(app.service("ac")).toHaveLength(1);
  expect(app.heading()).toBeTruthy();
  expect(app.lastIso()).toContain("1970");
  expect(app.initial()).toBe("Ana");
  expect(app.remaining()).toBe(70);
  expect(app.pct()).toBe(72);
  await app.unlock("", "Ana", "123456");
  expect(s.page()).toBe("settings");
  expect(app.mode()).toBe("");
  vi.advanceTimersByTime(120000);
  expect(s.privateHome()).toBeNull();
  for (const [hour, mode] of [
    ["01", "blank"],
    ["23", "dim"],
    ["11", ""],
  ]) {
    s.home.set({ ...home, now: day + "T" + hour + ":00" });
    expect(app.mode()).toBe(mode);
  }
  app.wake();
  app.reconnect();
  expect(app.idle()).toBe(0);
  vi.spyOn(s, "pair").mockRejectedValue(Error("locked"));
  s.modal.set("pair");
  await app.unlock("bad", "", "");
  expect(s.message()).toContain("PIN");
  vi.advanceTimersByTime(5000);
  expect(s.message()).toBe("");
  vi.spyOn(s, "discard").mockResolvedValue();
  app.reset();
  expect(s.discard).toHaveBeenCalled();
  vi.spyOn(s, "send").mockRejectedValue(new Error("locked"));
  await app.buy(item);
  expect(s.message()).toContain("PIN");
});
it("keeps a pending shopping queue while offline and reconciles after reconnect", async () => {
  s.disconnected.set(true);
  await s.send("item", { ...item, id: "2" });
  await s.send("purchase", { id: "abc", bought: true });
  expect((await offline())?.queue.length).toBe(2);
  expect(s.h.items[0].bought).toBeTruthy();
  await s.sync();
  expect(s.pending()).toBe(0);
  await s.send("task", {});
  await s.unlock({ name: "Ana", pin: "123456" });
  await s.send("member", {}, true);
  s.choose("Ana", "en");
  expect(s.t("Compras")).toBe("Shopping");
  expect(s.t("odd")).toBe("odd");
  await s.discard();
  http.mockResolvedValueOnce(new Response("", { status: 401 }));
  await expect(request("home")).rejects.toThrow("locked");
  http.mockResolvedValueOnce(Response.json({ code: "conflict" }, { status: 409 }));
  await expect(request("change", {})).rejects.toThrow("conflict");
});
it("starts in demo, paired, and offline sessions", async () => {
  const sync = vi.spyOn(s, "sync").mockResolvedValue();
  await s.start();
  expect(sync).toHaveBeenCalled();
  http.mockResolvedValueOnce(ok({ ...status, paired: false, demo: false }));
  await s.start();
  expect(s.modal()).toBe("pair");
  http.mockResolvedValueOnce(ok({ ...status, paired: false }));
  await s.start();
  expect(s.status().paired).toBe(true);
  http.mockImplementationOnce(fail);
  await s.start();
  expect(s.disconnected()).toBe(true);
  s.status.set({ ...status, paired: false });
  s.go("home");
  expect(s.page()).toBe("shop");
  s.report("storage");
  expect(s.message()).toContain("offline");
  vi.stubGlobal("crypto", { getRandomValues: () => [3] });
  expect(uid()).toHaveLength(36);
});
it("edits tasks, attaches a photo, merges duplicate products and registers equipment", async () => {
  const send = vi.spyOn(s, "send").mockResolvedValue();
  s.modal.set("detail:xyz");
  const e = create(Editor);
  e.check(1);
  e.check(2);
  e.check(1);
  expect(e.checked).toEqual([2]);
  await e.move(task, "done");
  await e.update(task);
  e.title = "Plants";
  e.file = new File(["img"], "photo.jpg");
  e.checklist = "a\nb";
  await e.submit();
  expect(send).toHaveBeenCalledWith("task", expect.objectContaining({ checklist: ["a", "b"] }), false);
  http.mockImplementationOnce(fail);
  await e.submit();
  expect(e.busy()).toBe(false);
  e.action = "item";
  send.mockRejectedValueOnce(Error("duplicate"));
  await e.submit();
  expect(send).toHaveBeenCalledWith("merge", expect.anything(), false);
  e.action = "equipment";
  await e.submit();
  expect(send).toHaveBeenCalledWith("equipment", expect.anything(), false);
  send.mockImplementationOnce(fail);
  await e.submit();
  expect(s.message()).toContain("Provedor");
  s.modal.set("devices");
  const d = create(Editor);
  const device = { state: "off", index: 1 } as Device;
  vi.stubGlobal("prompt", () => "111111");
  await d.toggle(device);
  http.mockImplementationOnce(fail);
  await d.toggle(device);
  http.mockImplementationOnce(fail);
  await d.refresh();
  vi.stubGlobal("prompt", () => null);
  await d.toggle(device);
});
it("saves preferences and locks on failed PIN changes", async () => {
  const settings = create(SettingsPanel);
  settings.edit(home.people[0]);
  expect(settings.member.name).toBe("Ana");
  const send = vi.spyOn(s, "send").mockResolvedValue();
  await settings.save("member", {});
  settings.pin = "123456";
  await settings.save("pin", {});
  expect(settings.pin).toBe("");
  send.mockImplementationOnce(fail);
  await settings.save("pin", {});
  expect(s.page()).toBe("home");
});
it("records with explicit consent and previews commands before commit", async () => {
  const v = create(Voice);
  await v.listen();
  expect(s.message()).toContain("Voz");
  class Recognizer {
    start = vi.fn();
    abort = vi.fn();
  }
  vi.stubGlobal("SpeechRecognition", Recognizer);
  v.browser(true);
  const voice = v.speech;
  if (!voice) throw Error("Expected a speech session");
  voice.onresult({ results: [[{ transcript: "other" }]] });
  expect(v.text()).toBe("");
  voice.onresult({ results: [[{ transcript: "Casa Buy eggs" }]] });
  expect(v.text()).toBe("Buy eggs");
  vi.useFakeTimers();
  voice.onend();
  vi.advanceTimersByTime(600);
  expect(voice.start).toHaveBeenCalledTimes(2);
  vi.useRealTimers();
  voice.onerror();
  expect(v.wake()).toBe(false);
  v.browser(false);
  v.speech?.onresult({ results: [[{ transcript: "read" }]] });
  expect(v.text()).toBe("read");
  await v.preview();
  expect(v.draft()?.proposal.intent).toBe("task");
  vi.spyOn(s, "send").mockResolvedValue();
  await v.confirmDraft();
  expect(s.modal()).toBe("");
  http.mockImplementationOnce(fail);
  await v.preview();
  expect(v.busy()).toBe(false);
  vi.spyOn(s, "send").mockImplementationOnce(fail);
  await v.confirmDraft();
  s.status.set({ ...status, speech: true });
  await v.listen();
  vi.stubGlobal(
    "MediaRecorder",
    class {
      state = "recording";
      start() {}
      stop() {}
      stream = { getTracks: () => [{ stop: () => {} }] };
    },
  );
  Object.defineProperty(navigator, "mediaDevices", {
    configurable: true,
    value: { getUserMedia: async () => ({}) },
  });
  await v.listen();
  expect(v.recording()).toBe(true);
  const data = { data: new Blob(["a"], { type: "audio/webm" }) } as BlobEvent;
  v.mic?.ondataavailable?.(data);
  await v.mic?.onstop?.(new Event("stop"));
  expect(v.text()).toBe("ok");
  http.mockImplementationOnce(fail);
  await v.mic?.onstop?.(new Event("stop"));
  v.close();
  expect(v.recording()).toBe(false);
  const stop = vi.fn();
  Object.defineProperty(navigator, "mediaDevices", {
    configurable: true,
    value: { getUserMedia: async () => ({ getTracks: () => [{ stop }] }) },
  });
  s.modal.set("voice");
  const late = v.listen();
  v.suspend();
  await late;
  expect(stop).toHaveBeenCalledOnce();
  expect(s.modal()).toBe("");
  expect(v.recording()).toBe(false);
  vi.useFakeTimers();
  await v.listen();
  vi.advanceTimersByTime(60000);
  expect(v.mic?.onstop).toBeNull();
  expect(v.recording()).toBe(false);
  vi.useRealTimers();
});

it("reports queue conflicts and storage failures without losing retries", async () => {
  s.status.set({ ...status, paired: false });
  s.disconnected.set(true);
  const start = vi.spyOn(s, "start").mockResolvedValue();
  await s.sync();
  expect(start).toHaveBeenCalled();
  s.status.set(status);
  await s.send("purchase", { id: item.id, bought: false });
  http.mockResolvedValueOnce(ok(home)).mockRejectedValueOnce(Error("conflict"));
  await s.sync();
  expect(s.pending()).toBe(1);
  http.mockResolvedValueOnce(ok(home)).mockRejectedValueOnce(new TypeError("offline"));
  await s.sync();
  expect(s.disconnected()).toBe(true);
  http.mockResolvedValueOnce(ok({ ...home, revision: 2 }));
  await s.sync();
  http.mockResolvedValueOnce(ok({ ...home, revision: 3 }));
  await s.sync();
  expect(s.h.revision).toBe(3);
  const fake = vi.spyOn(indexedDB, "open").mockImplementation(() => {
    throw Error("disk");
  });
  await s.persist();
  expect(s.message()).toContain("offline");
  fake.mockRestore();
  const app = create(Icon);
  expect(app.name).toBe("House");
});
it("rejects incomplete offline reads and aborted transactions", async () => {
  const operation = { onerror: () => {}, onsuccess: () => {}, error: Error("storage") };
  const open = vi.spyOn(indexedDB, "open").mockReturnValue(operation as unknown as IDBOpenDBRequest);
  const a = offline();
  operation.onerror();
  await expect(a).rejects.toThrow("storage");
  const transaction = { objectStore: () => ({ get: () => ({}) }), onabort: () => {}, error: Error("abort") };
  Object.assign(operation, { result: { transaction: () => transaction } });
  const b = offline();
  operation.onsuccess();
  transaction.onabort();
  await expect(b).rejects.toThrow("abort");
  open.mockRestore();
});

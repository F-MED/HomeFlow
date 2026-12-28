import { Injectable, signal } from "@angular/core";
import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { offline } from "./offline";
import { english, portuguese } from "./translations";
import { type Home, type Login, type Operation, type Product, uid } from "./types";

export async function request<T>(path: string, body?: unknown): Promise<T> {
  const res = await fetch(`/api/${path}`, {
    headers: { "X-HomeFlow": "1", "Content-Type": body instanceof Blob ? body.type : "application/json" },
    method: body ? "POST" : "GET",
    body: body instanceof Blob ? body : JSON.stringify(body),
    signal: AbortSignal.timeout(35000),
  });
  if (!res.ok)
    throw Error((await res.json().catch(() => ({}))).code ?? (res.status === 401 ? "locked" : "invalid"));
  const bodyText = await res.text();
  return bodyText ? (JSON.parse(bodyText) as T) : (undefined as T);
}
@Injectable({ providedIn: "root" })
export class Store {
  home = signal<Home | null>(null);
  privateHome = signal<Home | null>(null);
  login: Login | null = null;
  page = signal("home");
  modal = signal("");
  message = signal("");
  pending = signal(0);
  disconnected = signal(false);
  last = signal(0);
  member = signal(localStorage.getItem("member") ?? "");
  locale = signal(localStorage.getItem("language") ?? "pt-BR");
  status = signal({ demo: false, paired: false, speech: false, smart: false });
  t = (word: string) => (this.locale() === "en" ? (english[word] ?? word) : (portuguese[word] ?? word));
  private queue: Operation[] = [];
  private notice = 0;
  private syncing = false;
  private unlocked = 0;
  private live = new HubConnectionBuilder()
    .withUrl("/live")
    .withAutomaticReconnect()
    .configureLogging(LogLevel.None)
    .build();
  get h() {
    return this.home() as Home;
  }
  get today() {
    return this.h.now.slice(0, 10);
  }
  date(value: string, clock = false) {
    return new Date(value).toLocaleString(this.locale(), {
      day: "2-digit",
      month: "short",
      ...(clock ? { hour: "2-digit", minute: "2-digit" } : {}),
    });
  }
  report(err: unknown) {
    this.message.set(this.t(err instanceof Error ? err.message : String(err)));
    clearTimeout(this.notice);
    this.notice = window.setTimeout(() => this.message.set(""), 5000);
  }
  async start() {
    const snapshot = await offline().catch(() => undefined);
    if (snapshot) {
      this.queue = snapshot.queue;
      this.pending.set(this.queue.length);
    }
    try {
      const status = await request<ReturnType<Store["status"]>>("status");
      this.status.set(status);
      if (!status.paired) {
        if (status.demo) await this.pair("");
        else this.modal.set("pair");
      } else await this.connect();
    } catch {
      if (snapshot) {
        this.home.set({
          items: snapshot.items,
          now: new Date().toISOString(),
          people: [],
          tasks: [],
          settings: { name: "HomeFlow", logo: "House" },
          equipment: [],
          prizes: [],
        } as unknown as Home);
        this.last.set(snapshot.synced);
        this.page.set("shop");
      }
      this.disconnected.set(true);
    }
  }
  async pair(key: string) {
    await request("pair", { key });
    this.modal.set("");
    this.status.update((s) => ({ ...s, paired: true }));
    await this.connect();
  }
  async connect() {
    this.live.on("refresh", () => this.sync());
    await this.sync();
    void this.live.start().catch(() => {});
  }
  async sync() {
    if (this.syncing) return;
    if (!this.status().paired) {
      if (this.disconnected() && navigator.onLine) await this.start();
      return;
    }
    this.syncing = true;
    try {
      let h = await request<Home>("home");
      while (this.queue.length) {
        const op = this.queue[0];
        try {
          await request("change", { change: { ...op, revision: h.revision } });
        } catch (e) {
          if (e instanceof TypeError) throw e;
          this.report(e);
          break;
        }
        this.queue.shift();
        this.pending.set(this.queue.length);
        h = await request<Home>("home");
      }
      if (!this.home() || h.revision !== this.h.revision || h.now.slice(0, 16) !== this.h.now.slice(0, 16))
        this.home.set(h);
      this.last.set(Date.now());
      this.disconnected.set(false);
      document.title = h.settings.name;
      await this.persist();
    } catch {
      this.disconnected.set(true);
    } finally {
      this.syncing = false;
    }
  }
  async persist() {
    await offline({ items: this.h.items, queue: this.queue, synced: this.last() }).catch(() =>
      this.report("storage"),
    );
  }
  async discard() {
    this.queue = [];
    this.pending.set(0);
    const fresh = await request<Home>("home");
    this.home.set(fresh);
    await this.persist();
    await this.sync();
  }
  async send(action: string, data: unknown, admin = false) {
    const op = { action, data, request: uid() };
    if ((action === "purchase" || action === "item") && (this.disconnected() || !navigator.onLine)) {
      const items =
        action === "item"
          ? [...this.h.items, data as Product]
          : this.h.items.map((p) =>
              p.id === (data as Product).id
                ? { ...p, bought: (data as Product).bought ? new Date().toISOString() : null }
                : p,
            );
      this.queue.push(op);
      this.pending.set(this.queue.length);
      this.home.set({ ...this.h, items });
      await this.persist();
      return;
    }
    await request("change", {
      change: { ...op, revision: this.h.revision },
      access: admin ? this.login : null,
    });
    await this.sync();
    if (admin && this.login) await this.unlock(this.login);
  }
  async unlock(access: Login) {
    const id = ++this.unlocked;
    const data = await request<Home>("private", access);
    if (id === this.unlocked) {
      this.privateHome.set(data);
      this.login = access;
    }
  }
  lock() {
    this.unlocked++;
    this.login = null;
    this.privateHome.set(null);
  }
  close() {
    this.modal.set("");
    this.message.set("");
  }
  go(next: string) {
    if (this.disconnected() && !this.status().paired && next !== "shop") return;
    this.close();
    if (!["finance", "settings"].includes(next)) this.lock();
    this.page.set(next);
  }
  choose(name: string, locale: string) {
    this.lock();
    this.member.set(name);
    this.locale.set(locale);
    localStorage.setItem("member", name);
    localStorage.setItem("language", locale);
    document.documentElement.lang = locale;
    this.close();
  }
}

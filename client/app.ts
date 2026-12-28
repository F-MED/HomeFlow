import { Component, computed, HostListener, inject, signal } from "@angular/core";
import { FormsModule } from "@angular/forms";
import { Board } from "./board";
import { Editor } from "./editor";
import { Finance } from "./finance";
import { SettingsPanel } from "./settings";
import { Icon } from "./shared";
import { Store } from "./store";
import type { Product } from "./types";
import { Voice } from "./voice";
@Component({
  selector: "hf-app",
  imports: [Board, FormsModule, Editor, SettingsPanel, Voice, Finance, Icon],
  templateUrl: "app.html",
})
export class App {
  s = inject(Store);
  t = this.s.t;
  idle = signal(0);
  history = signal(false);
  filter = signal("");
  active = computed(() => this.s.h.items.filter((x) => !x.bought));
  inbox = computed(() => this.s.h.tasks.filter((x) => x.status === "inbox"));
  agenda = computed(() => this.s.h.tasks.filter((x) => !x.closed).sort((a, b) => a.due.localeCompare(b.due)));
  next = computed(() => this.agenda().find((t) => t.equipmentId));
  remaining = computed(() => Math.max(0, this.s.h.settings.goal - this.s.h.balance));
  pct = computed(() =>
    Math.min(100, Math.max(0, Math.round((this.s.h.balance * 100) / this.s.h.settings.goal))),
  );
  nav = [
    ["home", "House", "Início"],
    ["board", "Columns3", "Quadro"],
    ["shop", "ShoppingBasket", "Compras"],
    ["calendar", "CalendarDays", "Agenda"],
    ["care", "Wrench", "Manutenção"],
    ["awards", "Trophy", "Conquistas"],
  ];
  constructor() {
    this.resize();
    void this.s.start();
    setInterval(() => {
      void this.s.sync();
      this.idle.update((s) => s + 10);
      if (this.idle() === 120 && this.s.status().paired) {
        this.s.go("home");
        this.s.member.set("");
      }
    }, 10000);
  }
  @HostListener("window:resize") resize() {
    document.body.style.zoom =
      innerWidth >= 960 ? String(Math.min(innerWidth / 1280, innerHeight / 800)) : "1";
  }
  @HostListener("window:pointerdown") @HostListener("window:keydown") wake() {
    this.idle.set(0);
  }
  @HostListener("window:online") reconnect() {
    void this.s.sync();
  }
  mode() {
    if (this.idle() < 120 || !this.s.h.now) return "";
    const { blank, dim, rise } = this.s.h.settings,
      hour = +this.s.h.now.slice(11, 13);
    const between = (n: number) => (n < rise ? hour >= n && hour < rise : hour >= n || hour < rise);
    return between(blank) ? "blank" : between(dim) ? "dim" : "";
  }
  heading() {
    return new Date(this.s.h.now).toLocaleDateString(this.s.locale(), {
      weekday: "long",
      day: "numeric",
      month: "long",
    });
  }
  names() {
    return this.active()
      .map((x) => x.name)
      .join(", ");
  }
  lastIso() {
    return new Date(this.s.last()).toISOString();
  }
  initial() {
    return this.s.member() || this.s.h.people[0]?.name;
  }
  xp(name: string) {
    return this.s.h.tasks
      .filter((x) => x.owner === name && x.status === "done")
      .reduce((sum, x) => sum + x.xp, 0);
  }
  service(id: string) {
    return this.s.h.tasks.filter((t) => t.equipmentId === id).reverse();
  }
  async buy(p: Product) {
    try {
      await this.s.send("purchase", { id: p.id, bought: !p.bought, expected: p.bought });
    } catch (e) {
      this.s.report(e);
    }
  }
  async unlock(key: string, name: string, pin: string) {
    try {
      if (this.s.modal() === "pair") await this.s.pair(key);
      else {
        await this.s.unlock({ name, pin });
        if (this.s.login) this.s.go("settings");
      }
    } catch (e) {
      this.s.report(e);
    }
  }
  reset() {
    if (confirm(this.t("Descartar alterações locais?"))) void this.s.discard();
  }
}

import { Component, inject, signal } from "@angular/core";
import { FormsModule } from "@angular/forms";
import { Icon } from "./shared";
import { request, Store } from "./store";
import type { Device, Task } from "./types";
import { uid } from "./types";
@Component({ selector: "hf-editor", imports: [FormsModule, Icon], templateUrl: "editor.html" })
export class Editor {
  s = inject(Store);
  t = this.s.t;
  action = this.s.modal();
  day = this.s.today;
  task = this.s.h.tasks.find((x) => this.action === "detail:" + x.id);
  owner = this.task?.owner ?? this.s.member();
  blocked = this.task?.blocked ?? "";
  checked = [...(this.task?.checked ?? [])];
  title = "";
  room = "Casa";
  xp = 5;
  priority = "normal";
  notes = "";
  start = "";
  due = this.day + "T20:00";
  cycle = "fixed";
  every = this.action === "equipment" ? 90 : 0;
  service = "";
  model = "";
  checklist = "";
  rotation: string[] = [];
  unit = "un";
  quantity = 1;
  brand = "";
  category = "Mercado";
  price = 0;
  devices = signal<Device[]>([]);
  file?: File;
  busy = signal(false);
  constructor() {
    if (this.action === "devices") void this.refresh();
  }
  async refresh() {
    try {
      this.devices.set(await request("devices"));
    } catch (e) {
      this.s.report(e);
    }
  }
  async toggle(d: Device) {
    const pin = prompt("PIN");
    if (!pin) return;
    try {
      await request("devices/" + d.index, {
        access: { name: this.s.member() || this.s.h.people[0].name, pin },
        on: d.state !== "on",
      });
      await this.refresh();
    } catch (e) {
      this.s.report(e);
    }
  }
  check(n: number) {
    this.checked = this.checked.includes(n) ? this.checked.filter((i) => i !== n) : [...this.checked, n];
  }
  async save(action: string, data: unknown, admin = false) {
    try {
      this.busy.set(true);
      await this.s.send(action, data, admin);
      this.s.close();
    } catch (e) {
      if (
        e instanceof Error &&
        e.message === "duplicate" &&
        action === "item" &&
        confirm(this.t("Somar à quantidade existente?"))
      )
        await this.save("merge", data);
      else this.s.report(e);
    } finally {
      this.busy.set(false);
    }
  }
  async submit() {
    const name = this.title.trim();
    if (this.action === "item")
      return this.save("item", {
        id: uid(),
        name,
        quantity: this.quantity,
        unit: this.unit,
        brand: this.brand,
        price: this.price,
        category: this.category,
        bought: null,
      });
    if (this.action === "equipment")
      return this.save("equipment", {
        name,
        due: this.due,
        service: this.service,
        model: this.model,
        days: this.every,
        instructions: this.notes,
        cycle: this.cycle,
      });
    const check = this.checklist
      .split("\n")
      .map((v) => v.trim())
      .filter(Boolean);
    try {
      this.busy.set(true);
      const photo = this.file ? (await request<{ id: string }>("photo", this.file)).id : null;
      await this.save("task", {
        title: name,
        due: this.due,
        room: this.room,
        owner: this.owner,
        priority: this.priority,
        xp: this.xp,
        start: this.start || null,
        notes: this.notes,
        every: this.every,
        cycle: this.cycle,
        checklist: check,
        rotation: this.rotation,
        photo,
      });
    } catch (e) {
      this.s.report(e);
      this.busy.set(false);
    }
  }
  move(task: Task, status: string) {
    return this.save("move", { id: task.id, status }, task.status === "review");
  }
  update(task: Task) {
    return this.save("update", {
      id: task.id,
      owner: this.owner,
      blocked: this.blocked,
      checks: this.checked,
    });
  }
}

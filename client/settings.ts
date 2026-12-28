import { Component, inject } from "@angular/core";
import { FormsModule } from "@angular/forms";
import { Store } from "./store";
import type { Person } from "./types";
@Component({ selector: "hf-settings", imports: [FormsModule], templateUrl: "settings.html" })
export class SettingsPanel {
  s = inject(Store);
  t = this.s.t;
  prefs = { ...this.s.h.settings };
  member: Person = { name: "", locale: "pt-BR", review: false, away: false };
  pinName = this.s.h.people[0].name;
  pin = "";
  async save(action: string, data: unknown) {
    try {
      await this.s.send(action, data, true);
      this.s.report("Salvo");
      if (action === "pin") this.pin = "";
    } catch (e) {
      this.s.report(e);
      if (action === "pin") this.s.go("home");
    }
  }
  edit(p: Person) {
    this.member = { ...p };
  }
}

import { CdkDrag, CdkDropList, CdkDropListGroup } from "@angular/cdk/drag-drop";
import { Component, computed, Input, inject, signal } from "@angular/core";
import { FormsModule } from "@angular/forms";
import { Icon } from "./shared";
import { Store } from "./store";
import { lanesFor, type Task } from "./types";
@Component({
  selector: "hf-board",
  imports: [FormsModule, CdkDrag, CdkDropList, CdkDropListGroup, Icon],
  templateUrl: "board.html",
})
export class Board {
  @Input() mini = false;
  s = inject(Store);
  t = this.s.t;
  lane = [
    ["todo", "A fazer", "Circle", "#b5c7e6"],
    ["doing", "Em andamento", "CircleDashed", "#f8c47b"],
    ["done", "Concluídas", "CircleCheck", "#86efdc"],
  ];
  range = signal("today");
  person = signal("");
  room = signal("");
  rooms = computed(() => [...new Set(this.s.h.tasks.map((t) => t.room))]);
  shown = computed(() => lanesFor(this.s.h.tasks, this.s.today, this.range(), this.person(), this.room()));
  cards(key: string) {
    return this.shown().filter((x) => x.status === key || (key === "doing" && x.status === "review"));
  }
  clock(x: Task) {
    if (x.status === "review") return this.t("Revisão");
    if (x.status === "doing") return this.t("Agora");
    return x.due.slice(0, 10) === this.s.today ? x.due.slice(11, 16) : this.s.date(x.due);
  }
  async move(task: Task, status: string) {
    if (task.status === status) return;
    try {
      await this.s.send("move", { id: task.id, status });
    } catch (e) {
      this.s.report(e);
    }
  }
}

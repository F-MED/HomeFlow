import { KeyValuePipe } from "@angular/common";
import { Component, computed, inject, signal } from "@angular/core";
import { FormsModule } from "@angular/forms";
import { Store } from "./store";
import { type Entry, totals } from "./types";
@Component({ selector: "hf-finance", imports: [FormsModule, KeyValuePipe], templateUrl: "finance.html" })
export class Finance {
  s = inject(Store);
  t = this.s.t;
  book = computed(() => this.s.privateHome()?.ledger);
  month = signal(this.s.today.slice(0, 7));
  report = computed(() => totals(this.book() ?? { accounts: [], entries: [], budgets: {} }, this.month()));
  newAccount = "";
  category = "";
  limit = 0;
  lines = "";
  preview: Entry[] = [];
  row: Entry = {
    id: "00000000-0000-0000-0000-000000000000",
    account: this.book()?.accounts[0] ?? "",
    label: "",
    category: "Casa",
    kind: "expense",
    date: this.s.today,
    amount: 0,
    to: "",
    split: [],
    months: 1,
    paid: true,
  };
  money(cents: number) {
    return new Intl.NumberFormat(this.s.locale(), { style: "currency", currency: "BRL" }).format(cents / 100);
  }
  async save(action: string, data: unknown) {
    try {
      await this.s.send(action, data, true);
      if (action === "account") {
        this.row.account = this.newAccount;
        this.newAccount = "";
      }
      if (action === "import") {
        this.lines = "";
        this.preview = [];
      }
      this.s.report("Salvo");
    } catch (e) {
      this.s.report(e);
    }
  }
  parse() {
    this.preview = this.lines
      .trim()
      .split("\n")
      .map((line) => {
        const [date, label, amount, category] = line.trim().split(";");
        return {
          ...this.row,
          date,
          label,
          amount: Math.abs(Number(amount)),
          kind: Number(amount) > 0 ? "income" : "expense",
          category,
          paid: true,
          months: 1,
          split: [],
        };
      });
  }
}

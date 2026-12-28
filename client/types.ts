export interface Person {
  name: string;
  locale: string;
  review: boolean;
  away: boolean;
}
export interface Settings {
  name: string;
  zone: string;
  rotation: boolean;
  approval: boolean;
  finance: boolean;
  goal: number;
  reward: string;
  wake: string;
  logo: string;
  nickname: string;
  dim: number;
  blank: number;
  rise: number;
}
export interface Task {
  id: string;
  title: string;
  room: string;
  owner: string;
  priority: string;
  due: string;
  start: string | null;
  every: number;
  cycle: string;
  xp: number;
  status: string;
  notes: string;
  blocked: string;
  rotation: string[];
  checklist: string[];
  checked: number[];
  equipmentId?: string;
  photo?: string;
  closed?: string;
}
export interface Product {
  id: string;
  name: string;
  quantity: number;
  unit: string;
  category: string;
  brand: string;
  price: number;
  bought: string | null;
}
export interface Entry {
  id: string;
  account: string;
  label: string;
  category: string;
  amount: number;
  kind: string;
  to: string;
  date: string;
  months: number;
  paid: boolean;
  split: string[];
}
export interface Ledger {
  accounts: string[];
  entries: Entry[];
  budgets: Record<string, number>;
}
export interface Home {
  backup?: { local: string | null; drive: string | null };
  revision: number;
  now: string;
  settings: Settings;
  people: Person[];
  tasks: Task[];
  items: Product[];
  equipment: {
    id: string;
    name: string;
    model: string;
    service: string;
    days: number;
    instructions: string;
  }[];
  balance: number;
  prizes: { name: string; at: string; cost: number }[];
  admins?: string[];
  ledger?: Ledger;
}
export interface Device {
  index: number;
  label: string;
  state: string;
  provider: string;
  allowControl: boolean;
}
export interface Login {
  name: string;
  pin: string;
}
export interface Draft {
  summary: string;
  proposal: {
    intent: string;
    title: string;
    owner: string;
    due: string;
    products?: { name: string; quantity: number; unit: string }[];
  };
}
export interface Operation {
  request: string;
  action: string;
  data: unknown;
}
export function lanesFor(tasks: Task[], day: string, range: string, person: string, room: string) {
  const end = new Date(day + "T12:00Z");
  end.setUTCDate(end.getUTCDate() + (range === "week" ? 6 : 0));
  const until = end.toISOString().slice(0, 10);
  return tasks
    .filter(
      (t) =>
        t.status !== "skip" &&
        t.status !== "inbox" &&
        (!person || t.owner === person) &&
        (!room || t.room === room) &&
        (range === "all" ||
          (t.status === "done"
            ? (t.closed ?? "").slice(0, 10) >= day && (t.closed ?? "").slice(0, 10) <= until
            : (t.start || t.due).slice(0, 10) <= until)),
    )
    .sort((a, b) => a.due.localeCompare(b.due));
}
export function totals(book: Ledger, period: string) {
  const balances: Record<string, number> = Object.create(null);
  const spent: Record<string, number> = Object.create(null);
  const shares: Record<string, number> = Object.create(null);
  for (const name of book.accounts) balances[name] = 0;
  let income = 0,
    expense = 0;
  for (const row of book.entries) {
    if (!row.paid) continue;
    const amount = Math.round(row.amount * 100);
    balances[row.account] += row.kind === "income" ? amount : -amount;
    if (row.kind === "transfer") {
      balances[row.to] += amount;
      continue;
    }
    if (!row.date.startsWith(period)) continue;
    if (row.kind === "income") {
      income += amount;
      continue;
    }
    expense += amount;
    spent[row.category] = (spent[row.category] ?? 0) + amount;
    row.split?.forEach((name, i) => {
      shares[name] =
        (shares[name] ?? 0) + Math.floor(amount / row.split.length) + (i < amount % row.split.length ? 1 : 0);
    });
  }
  return { balances, spent, shares, income, expense };
}
export function uid() {
  return (
    crypto.randomUUID?.() ??
    "10000000-1000-4000-8000-100000000000".replace(/[018]/g, (c) =>
      (+c ^ (crypto.getRandomValues(new Uint8Array(1))[0] & (15 >> (+c / 4)))).toString(16),
    )
  );
}

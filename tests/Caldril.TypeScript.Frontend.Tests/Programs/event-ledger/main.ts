import { CommandRejected } from "./account.ts";
import type { Command } from "./account.ts";
import { describeEvent, formatCents } from "./events.ts";
import type { Recorded } from "./events.ts";
import { ConcurrencyError, EventStore } from "./store.ts";

const store = new EventStore(4);

// A read model kept up to date by subscription: balances and the money in the bank.
const balances = new Map<string, number>();
let largestDeposit = 0;
store.subscribe((recorded: Recorded) => {
  const event = recorded.event;
  const before = balances.get(recorded.accountId) ?? 0;
  switch (event.type) {
    case "deposited":
      balances.set(recorded.accountId, before + event.amount);
      largestDeposit = Math.max(largestDeposit, event.amount);
      break;
    case "transfer-in":
      balances.set(recorded.accountId, before + event.amount);
      break;
    case "withdrawn":
    case "transfer-out":
      balances.set(recorded.accountId, before - event.amount);
      break;
    case "opened":
      balances.set(recorded.accountId, 0);
      break;
    default:
      break;
  }
});

function run(accountId: string, command: Command, expectedVersion?: number): void {
  try {
    const produced = store.execute(accountId, command, expectedVersion);
    if (produced === 0) {
      console.log(accountId + " " + command.kind + ": nothing to do");
    }
  } catch (error) {
    if (error instanceof CommandRejected) {
      console.log(accountId + " " + command.kind + " rejected [" + error.code + "]: " + error.message);
    } else if (error instanceof ConcurrencyError) {
      console.log(accountId + " " + command.kind + " conflict: " + error.message);
    } else {
      throw error;
    }
  }
}

function transfer(from: string, to: string, amount: number): void {
  try {
    const id = store.transfer(from, to, amount);
    console.log("transfer #" + String(id) + ": " + formatCents(amount) + " from " + from + " to " + to);
  } catch (error) {
    if (error instanceof CommandRejected) {
      console.log("transfer " + from + " -> " + to + " rejected [" + error.code + "]: " + error.message);
    } else {
      throw error;
    }
  }
}

run("ACC-1", { kind: "open", owner: "Ingrid", overdraftLimit: 50000 });
run("ACC-2", { kind: "open", owner: "Tomas", overdraftLimit: 0 });
run("ACC-1", { kind: "deposit", amount: 250000, reference: "salary" });
run("ACC-1", { kind: "withdraw", amount: 84550, reference: "rent" });
run("ACC-2", { kind: "deposit", amount: 12000, reference: "cash" });
transfer("ACC-1", "ACC-2", 40000);
run("ACC-2", { kind: "withdraw", amount: 60000, reference: "bike" });
run("ACC-1", { kind: "withdraw", amount: 170000, reference: "car" });
run("ACC-1", { kind: "withdraw", amount: 30, reference: "coffee" });
run("ACC-1", { kind: "set-limit", overdraftLimit: 10000 });
run("ACC-1", { kind: "set-limit", overdraftLimit: 50000 });
run("ACC-1", { kind: "deposit", amount: 0, reference: "nothing" });
run("ACC-1", { kind: "open", owner: "Ingrid again", overdraftLimit: 0 });
run("ACC-3", { kind: "deposit", amount: 100, reference: "stray" });

console.log("-- freezing");
run("ACC-2", { kind: "freeze", reason: "card reported lost" });
run("ACC-2", { kind: "freeze", reason: "again" });
run("ACC-2", { kind: "withdraw", amount: 100, reference: "atm" });
run("ACC-2", { kind: "deposit", amount: 500, reference: "refund" });
transfer("ACC-2", "ACC-1", 100);
transfer("ACC-1", "ACC-2", 100);
run("ACC-2", { kind: "unfreeze" });
run("ACC-2", { kind: "unfreeze" });

console.log("-- transfers");
transfer("ACC-1", "ACC-1", 100);
transfer("ACC-1", "ACC-9", 100);
transfer("ACC-2", "ACC-1", 9999999);
transfer("ACC-2", "ACC-1", 1.5);

console.log("-- optimistic concurrency");
const seen = store.version("ACC-2");
run("ACC-2", { kind: "deposit", amount: 700, reference: "first writer" }, seen);
run("ACC-2", { kind: "deposit", amount: 900, reference: "second writer" }, seen);

console.log("-- closing");
run("ACC-2", { kind: "close" });
const remaining = store.load("ACC-2").balance;
transfer("ACC-2", "ACC-1", remaining);
run("ACC-2", { kind: "close" });
run("ACC-2", { kind: "deposit", amount: 100, reference: "late" });
transfer("ACC-1", "ACC-2", 100);

console.log("-- history of ACC-2");
for (const recorded of store.stream("ACC-2")) {
  console.log("  v" + String(recorded.version) + " (#" + String(recorded.sequence) + ") " + describeEvent(recorded.event));
}

console.log("-- state");
for (const id of ["ACC-1", "ACC-2"]) {
  const state = store.load(id);
  console.log(
    id + " " + state.owner + ": " + state.status + ", balance " + formatCents(state.balance) +
      ", " + String(state.deposits) + " deposits, " + String(state.withdrawals) + " withdrawals, read model " +
      formatCents(balances.get(id) ?? 0),
  );
}
console.log("ACC-1 after 3 events: " + formatCents(store.loadAt("ACC-1", 3).balance) + ", after 5: " + formatCents(store.loadAt("ACC-1", 5).balance));
console.log("ACC-2 at version 0: " + store.loadAt("ACC-2", 0).status);
let total = 0;
for (const balance of balances.values()) {
  total += balance;
}
console.log("money in the bank " + formatCents(total) + ", largest deposit " + formatCents(largestDeposit));
console.log(
  "events: " + String(store.all().length) + " (" +
    Array.from(store.countByType().entries()).map(([type, count]) => type + " " + String(count)).join(", ") + ")",
);
console.log("events replayed while loading: " + String(store.eventsReplayed));
console.log("formatting: " + [0, 5, -5, 123456789, -100000].map(formatCents).join(" | "));

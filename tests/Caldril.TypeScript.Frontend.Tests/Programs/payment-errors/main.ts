import { brandOf, luhnValid, masked, money } from "./card.ts";
import type { Card, PaymentRequest } from "./card.ts";
import { chain, classify, PaymentError, resultCode, ValidationError } from "./errors.ts";
import type { Disposition } from "./errors.ts";
import { Clock, ScriptedGateway } from "./gateway.ts";
import type { Fault } from "./gateway.ts";
import { backoff, PaymentService } from "./service.ts";
import type { PaymentResult, RetryPolicy } from "./service.ts";

const policy: RetryPolicy = { maxAttempts: 4, baseDelayMs: 200, maxDelayMs: 500 };
const clock = new Clock();
const gateway = new ScriptedGateway("acquirer", clock);
const service = new PaymentService(gateway, clock, policy, { year: 2026, month: 11 });

function card(number: string, holder: string, expMonth: number = 12, expYear: number = 2028): Card {
  return { number, expMonth, expYear, holder };
}

const alice = card("4242424242424242", "Alice Arden");
const bob = card("5555555555554444", "Bob Brandt");
const carol = card("378282246310005", "Carol Cho");
const dave = card("4111111111111111", "Dave Diaz");
const erin = card("4000056655665556", "Erin Eze");
const frank = card("4012888888881881", "Frank Field");
const grace = card("5105105105105100", "Grace Gill");
const heidi = card("4000000000000002", "Heidi Hahn");
const ivan = card("5200828282828210", "Ivan Ilic");
const judy = card("4000000000000077", "Judy Jung");
const cards = [alice, bob, carol, dave, erin, frank, grace, heidi, ivan, judy];

const opening = new Map<string, number>();
for (const entry of cards) {
  opening.set(entry.number, entry === erin ? 50000 : 1000000);
  gateway.fund(entry.number, opening.get(entry.number) ?? 0);
}
gateway.block(grace.number);

const timeout: Fault = { kind: "timeout", afterMs: 3000 };
const unavailable: Fault = { kind: "status", status: 503 };
const hangUp: Fault = { kind: "crash", message: "socket hang up" };
gateway.script("pay-1002", [timeout]);
gateway.script("pay-1003", [{ kind: "rate-limit", retryAfterMs: 1500 }, timeout]);
gateway.script("pay-1004", [unavailable, unavailable, unavailable, unavailable]);
gateway.script("pay-1009", [hangUp]);
gateway.script("pay-1010", [hangUp, hangUp, hangUp, hangUp]);
gateway.script("pay-1015", [{ kind: "status", status: 400 }]);
const busy: Fault = { kind: "rate-limit", retryAfterMs: 1000 };
gateway.script("pay-1016", [busy, busy, busy]);

function request(key: number, customer: string, paidWith: Card, amountCents: number, currency: string = "EUR"): PaymentRequest {
  return { idempotencyKey: `pay-${key}`, customer, card: paidWith, amountCents, currency };
}

const requests: PaymentRequest[] = [
  request(1001, "alice", alice, 2500),
  request(1002, "bob", bob, 12000),
  request(1003, "carol", carol, 9900, "USD"),
  request(1004, "dave", dave, 4000),
  request(1005, "erin", erin, 75000),
  request(1005, "erin", erin, 75000),
  request(1006, "frank", card("4242424242424241", "Frank Field", 3, 2019), 0, "XXX"),
  request(1006, "frank", frank, 1999),
  request(1007, "grace", grace, 6400, "GBP"),
  request(1008, "heidi", heidi, 900000),
  request(1001, "alice", alice, 2500),
  request(1001, "alice", alice, 9999),
  request(1009, "ivan", ivan, 3300),
  request(1010, "ivan", ivan, 3300),
  request(1011, "judy", judy, 1000),
  request(1012, "judy", judy, 2000),
  request(1013, "judy", judy, 3000),
  request(1014, "judy", judy, 250000),
  request(1015, "bob", bob, 5000),
  request(1016, "carol", carol, 20000, "USD"),
];

function tally<K>(counts: Map<K, number>, key: K): void {
  counts.set(key, (counts.get(key) ?? 0) + 1);
}

function label(error: { readonly name: string }): string {
  return error instanceof PaymentError ? `${error.name}[${error.code}]` : error.name;
}

function lines(index: number, paid: PaymentRequest, result: PaymentResult): string[] {
  const head =
    `#${String(index).padStart(2, "0")} ${paid.idempotencyKey} ${paid.customer.padEnd(5)} ` +
    `${masked(paid.card.number).padEnd(16)} ${money(paid.amountCents).padStart(7)} ${paid.currency}`;
  const tail = `tries ${result.attempts}, waited ${result.waitedMs} ms${result.replayed ? ", replayed" : ""}`;
  if (result.status === "captured") return [`${head} captured 200 ${result.authCode}, ${tail}`];
  const error = result.error;
  const links = chain(error);
  const root = links[links.length - 1];
  const out = [
    `${head} failed ${resultCode(error)} ${classify(error)}, ${tail}`,
    `  ${links.map(label).join(" <- ")}: ${root.message}`,
  ];
  if (error instanceof ValidationError) {
    out.push(`  ${error.problems.map((entry) => `${entry.field}: ${entry.problem}`).join("; ")}`);
  }
  return out;
}

const known = ["79927398713", "79927398710", "4242424242424241", "378282246310005", "4242-4242"];
console.log(`luhn: ${known.map((number) => `${number} ${luhnValid(number) ? "ok" : "bad"}`).join(", ")}`);
const brands = new Map<string, number>();
for (const entry of cards) {
  tally(brands, brandOf(entry.number));
}
const brandCounts = Array.from(brands, ([brand, count]) => `${brand} ${count}`).join(", ");
console.log(`cards: ${brandCounts}; all pass the Luhn check: ${cards.every((entry) => luhnValid(entry.number))}`);
console.log(`backoff before attempts 2 to 6: ${[1, 2, 3, 4, 5].map((attempt) => backoff(policy, attempt)).join(" ")} ms`);

interface ClassStats {
  count: number;
  readonly code: number;
  readonly dispositions: Map<Disposition, number>;
}

const byClass = new Map<string, ClassStats>();
const byDisposition = new Map<Disposition | "captured", number>();
let attempts = 0;
let replays = 0;
let capturedCents = 0;
let index = 0;
for (const paid of requests) {
  index++;
  const result = service.pay(paid);
  for (const line of lines(index, paid, result)) {
    console.log(line);
  }
  attempts += result.replayed ? 0 : result.attempts;
  replays += result.replayed ? 1 : 0;
  if (result.status === "captured") {
    tally(byDisposition, "captured");
    capturedCents += result.replayed ? 0 : paid.amountCents;
  } else {
    const error = result.error;
    const stats = byClass.get(error.name) ?? { count: 0, code: resultCode(error), dispositions: new Map<Disposition, number>() };
    stats.count++;
    tally(stats.dispositions, classify(error));
    tally(byDisposition, classify(error));
    byClass.set(error.name, stats);
  }
}

console.log("-- failures by error class");
for (const name of [...byClass.keys()].sort()) {
  const stats = byClass.get(name);
  if (stats === undefined) continue;
  const within = Array.from(stats.dispositions, ([disposition, count]) => `${disposition} ${count}`).join(", ");
  console.log(`${name.padEnd(25)} ${String(stats.count).padStart(2)}  code ${stats.code}  ${within}`);
}
const order: (Disposition | "captured")[] = ["captured", "retryable", "user-fixable", "fatal"];
console.log(`by disposition: ${order.map((entry) => `${entry} ${byDisposition.get(entry) ?? 0}`).join(", ")}; replays ${replays}`);

let fallen = 0;
for (const entry of cards) {
  fallen += (opening.get(entry.number) ?? 0) - gateway.balance(entry.number);
}
console.log(
  `money: results say ${money(capturedCents)} captured; the gateway settled ${money(gateway.settledCents)} ` +
    `in ${gateway.charges} charges; balances fell by ${money(fallen)}`,
);
console.log(
  `counters: started ${service.started}, finished ${service.finished}, in flight ${service.inFlight}; ` +
    `attempts ${attempts} = gateway calls ${gateway.opened}, closed ${gateway.closed}; clock ${clock.now} ms`,
);

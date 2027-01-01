import { CircuitBreaker } from "./breaker.ts";
import type { BreakerOptions } from "./breaker.ts";
import { countsAgainstService, runClient, ServiceClient } from "./client.ts";
import type { ClientPlan, ClientSummary, Limits } from "./client.ts";
import { RateLimitError } from "./errors.ts";
import { fail, ok, ScriptedService, type Stock } from "./service.ts";
import { Clock, TokenBucket } from "./time.ts";

function at(tick: number): string {
  return `t=${String(tick).padStart(2)}`;
}

console.log("-- a token bucket of 3 that earns a token every 2 ticks");
const bucketClock = new Clock();
const bucket = new TokenBucket("demo", bucketClock, 3, 2);
const takes: string[] = [];
for (const wait of [0, 0, 0, 0, 2, 1, 0, 7, 0, 0, 0]) {
  bucketClock.advance(wait);
  try {
    bucket.take();
    takes.push(`${bucketClock.now}:ok`);
  } catch (error) {
    if (!(error instanceof RateLimitError)) throw new Error("the bucket failed in an unexpected way");
    takes.push(`${bucketClock.now}:wait-to-${error.retryAt}`);
  }
}
console.log(takes.join(" "));

// The stock service answers with the units left; a fallback repeats the last good answer.
console.log("-- one client, call after call: 3 failures open, 6 ticks cool down, 2 trials close");
const clock = new Clock();
const standard: BreakerOptions = { failureThreshold: 3, coolDown: 6, trialCalls: 2, trips: countsAgainstService };
const limits: Limits = { timeout: 4, bucket: 2, refillEvery: 3 };
const script = [ok(1), ok(2), fail(1, "503"), ok(9), fail(1, "503"), ok(1), fail(2, "500"), ok(1), ok(1)];
const stock = new ScriptedService<Stock>("stock", script, (call) => ({ sku: "W-7", units: 100 - 3 * call }));
const changes: string[] = [];
const breaker = new CircuitBreaker<Stock>("stock", clock, standard, (change) => {
  changes.push(`       breaker ${change.from} -> ${change.to} at t=${change.at}: ${change.reason}`);
});
const client = new ServiceClient<Stock>(stock, clock, breaker, limits, (lastGood) => lastGood ?? { sku: "W-7", units: 0 });
let fallbacks = 0;
for (const wait of [0, 1, 1, 1, 1, 1, 2, 4, 1, 3, 4, 1, 0, 0, 0, 0, 3, 0]) {
  clock.advance(wait);
  const outcome = await client.request();
  const head = `${at(outcome.at)} #${String(outcome.call).padStart(2)}`;
  if (outcome.error === undefined) {
    console.log(`${head} served ${outcome.value.units} units, done at t=${clock.now}`);
  } else {
    fallbacks++;
    console.log(`${head} fallback ${outcome.value.units} units: ${outcome.error.name} at t=${outcome.error.tick}, ${outcome.error.message}`);
  }
  // The breaker's listener ran during the call; its lines follow the call's.
  for (const change of changes.splice(0)) {
    console.log(change);
  }
}
console.log(`the service was reached ${stock.calls} times; ${fallbacks} calls fell back; the breaker ends ${breaker.state} at t=${clock.now}`);

function describe(summary: ClientSummary): string {
  const fellBack = summary.rejected + summary.limited + summary.timedOut + summary.failed;
  return (
    `${summary.name.padEnd(8)} ${summary.calls} calls = ${summary.served} served + ${fellBack} fallbacks ` +
    `(open ${summary.rejected}, limited ${summary.limited}, timeout ${summary.timedOut}, failed ${summary.failed}); ` +
    `reached ${summary.reached}; t=${summary.endedAt}; sum ${summary.sum}`
  );
}

const loose: Limits = { timeout: 3, bucket: 10, refillEvery: 1 };
const plans: ClientPlan[] = [
  { name: "pricing", steps: [ok(1), ok(2), ok(1), ok(3), ok(1), ok(2)], waits: [0, 1, 1, 1, 1, 1, 1, 1], breaker: standard, limits: loose },
  {
    name: "search",
    steps: [ok(1), fail(1, "502"), fail(2, "502"), ok(7), ok(1), fail(1, "502"), ok(1), ok(2)],
    waits: [0, 1, 1, 1, 1, 2, 5, 1, 2, 6, 1, 1],
    breaker: standard,
    limits: loose,
  },
  {
    name: "reviews",
    steps: [ok(5), ok(6), ok(4), ok(9), ok(2), ok(1)],
    waits: [0, 0, 0, 1, 3, 1, 4, 1, 1, 1, 5, 1],
    breaker: { failureThreshold: 2, coolDown: 4, trialCalls: 1, trips: countsAgainstService },
    limits: loose,
  },
  {
    name: "geo",
    steps: [ok(1), ok(1), fail(1, "500"), ok(1), ok(1), ok(1)],
    waits: [0, 0, 0, 0, 0, 0, 4, 0, 0, 0, 9, 0],
    breaker: standard,
    limits: { timeout: 3, bucket: 2, refillEvery: 3 },
  },
];

console.log("-- four clients at once, each with its own clock, breaker, bucket and script");
const together = await Promise.all(plans.map((plan) => runClient(plan)));
for (const summary of together) {
  console.log(describe(summary));
  console.log(`         breaker: ${summary.path}`);
}

let agree = 0;
for (let i = 0; i < plans.length; i++) {
  const alone = await runClient(plans[i]);
  const parallel = together.at(i);
  if (parallel !== undefined && describe(alone) === describe(parallel) && alone.path === parallel.path) agree++;
}
const calls = together.reduce((sum, summary) => sum + summary.calls, 0);
const served = together.reduce((sum, summary) => sum + summary.served, 0);
console.log(`in all ${calls} calls, ${served} served, ${calls - served} fallbacks; run one after another, ${agree} of ${plans.length} summaries agree`);

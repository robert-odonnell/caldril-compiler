import { CircuitOpen, NotFoundError, RetriesExhausted, ServiceError, TimeoutError, TransientError } from "./errors.ts";
import { CircuitBreaker, Clock, delayBefore, retry } from "./retry.ts";
import type { Attempt, Backoff, RetryPolicy } from "./retry.ts";
import { classify, ScriptedService } from "./services.ts";

const exponential: Backoff = { kind: "exponential", base: 100, factor: 2, cap: 1000 };
const standard: RetryPolicy = { maxAttempts: 5, backoff: exponential, budget: 0 };

console.log("-- backoff schedules");
const schedules: [string, Backoff][] = [
  ["fixed 250", { kind: "fixed", delay: 250 }],
  ["linear 200", { kind: "linear", step: 200 }],
  ["exponential", exponential],
  ["cap below base", { kind: "exponential", base: 500, factor: 3, cap: 400 }],
];
for (const [name, backoff] of schedules) {
  const delays = [1, 2, 3, 4, 5, 6].map((n) => delayBefore(backoff, n));
  console.log(name.padEnd(15) + delays.join(" "));
}

async function attempt(title: string, service: ScriptedService, policy: RetryPolicy): Promise<void> {
  const clock = new Clock();
  const log: Attempt[] = [];
  let outcome: string;
  try {
    const result = await retry(clock, policy, () => service.fetch("order-17"), log);
    outcome = "ok " + result.value + " after waiting " + String(result.waited) + " ms";
  } catch (error) {
    if (error instanceof RetriesExhausted) {
      outcome = "exhausted [" + classify(error.last) + "] " + error.message;
    } else if (error instanceof ServiceError) {
      outcome = "failed [" + classify(error) + "] " + error.service + ": " + error.message;
    } else if (error instanceof Error) {
      outcome = "crashed [" + classify(error) + "] " + error.message;
    } else {
      throw error;
    }
  }
  console.log(title + ": " + outcome);
  console.log("  attempts at " + log.map((a) => "t=" + String(a.at) + (a.error === null ? " ok" : " x")).join(", ") + "; calls " + String(service.calls));
}

async function main(): Promise<void> {
  console.log("-- retries");
  await attempt("first try", new ScriptedService("orders", []), standard);
  await attempt("two timeouts", new ScriptedService("orders", ["timeout", "timeout"]), standard);
  await attempt("mixed", new ScriptedService("orders", ["busy", "limit", "timeout", "busy"]), standard);
  await attempt("always busy", new ScriptedService("orders", ["busy", "busy", "busy", "busy", "busy", "busy"]), standard);
  await attempt("validation", new ScriptedService("orders", ["busy", "invalid", "ok"]), standard);
  await attempt("not found", new ScriptedService("orders", ["missing"]), standard);
  await attempt("crash", new ScriptedService("orders", ["timeout", "crash"]), standard);
  await attempt("budget of 500 ms", new ScriptedService("orders", ["busy", "busy", "busy", "busy"]), {
    maxAttempts: 10,
    backoff: exponential,
    budget: 500,
  });
  await attempt("rate limit over a short fixed delay", new ScriptedService("orders", ["limit", "limit"]), {
    maxAttempts: 3,
    backoff: { kind: "fixed", delay: 50 },
    budget: 0,
  });
  await attempt("one attempt only", new ScriptedService("orders", ["busy"]), { maxAttempts: 1, backoff: exponential, budget: 0 });

  console.log("-- error classes");
  const samples: unknown[] = [
    new TimeoutError("db", 250),
    new TransientError("db", "reset"),
    new NotFoundError("db", "row 9"),
    new RetriesExhausted(3, new TransientError("db", "reset")),
    new RangeError("bad"),
  ];
  for (const sample of samples) {
    const error = sample instanceof Error ? sample : new Error("?");
    console.log(
      error.name.padEnd(17) + classify(sample).padEnd(24) + "retryable " +
        String(sample instanceof ServiceError && sample.retryable) + " | " + error.message,
    );
  }

  console.log("-- circuit breaker");
  const clock = new Clock();
  const breaker = new CircuitBreaker("inventory", clock, 3, 1000);
  const inventory = new ScriptedService("inventory", ["busy", "busy", "busy", "busy", "ok", "busy", "ok"]);
  const results: string[] = [];
  for (let i = 0; i < 10; i++) {
    try {
      const value = await breaker.call(() => inventory.fetch("sku-" + String(i)));
      results.push("t=" + String(clock.now()) + " " + value);
    } catch (error) {
      if (error instanceof CircuitOpen) {
        results.push("t=" + String(clock.now()) + " rejected until " + String(error.until));
      } else {
        results.push("t=" + String(clock.now()) + " " + classify(error));
      }
    }
    clock.advance(400);
  }
  for (const line of results) {
    console.log(line);
  }
  console.log("transitions: " + breaker.transitions.join(", "));
  console.log("calls that reached the service: " + String(inventory.calls) + " of 10");

  console.log("-- parallel retries keep their order");
  const shared = new Clock();
  const services = [
    new ScriptedService("a", ["busy"]),
    new ScriptedService("b", []),
    new ScriptedService("c", ["timeout", "busy", "limit"]),
  ];
  const fetched = await Promise.all(services.map((service) => retry(shared, standard, () => service.fetch("k"))));
  console.log(fetched.map((r) => r.value + " (" + String(r.attempts.length) + " attempts)").join(", "));
  console.log("total wait " + String(fetched.reduce((sum, r) => sum + r.waited, 0)) + " ms");
}

await main();

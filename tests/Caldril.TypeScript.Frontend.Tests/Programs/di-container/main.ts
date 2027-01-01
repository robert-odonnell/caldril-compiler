import { Container, ResolutionError, token } from "./container.ts";
import {
  ACCOUNTS,
  AccountRepository,
  CLOCK,
  CONFIG,
  Database,
  DATABASE,
  FakeClock,
  IdGenerator,
  IDS,
  LOGGER,
  MAILER,
  MemoryLogger,
  PAYMENTS,
  PaymentService,
  REQUEST,
  RequestContext,
} from "./services.ts";

function build(): Container {
  return new Container()
    .value(CONFIG, { environment: "test", retries: 3, currency: "EUR" })
    .register(LOGGER, () => new MemoryLogger("| "))
    .register(CLOCK, () => new FakeClock(1000))
    .registerDisposable(DATABASE, (r) => new Database(r.resolve(LOGGER), r.resolve(CONFIG).environment))
    .register(ACCOUNTS, (r) => new AccountRepository(r.resolve(DATABASE)))
    .registerDisposable(REQUEST, (r) => new RequestContext(r.resolve(LOGGER), r.resolve(CLOCK)), "scoped")
    .register(
      PAYMENTS,
      (r) => new PaymentService(r.resolve(ACCOUNTS), r.resolve(LOGGER), r.resolve(REQUEST), r.resolve(CONFIG)),
      "scoped",
    )
    .register(IDS, () => new IdGenerator(), "transient");
}

const container = build();
console.log("registered: " + container.describe().join(", "));
console.log("constructed before first use: " + String(container.constructions));

console.log("-- lifetimes");
const accounts = container.resolve(ACCOUNTS);
console.log("singleton shared: " + String(container.resolve(ACCOUNTS) === accounts) + ", database shared: " + String(container.resolve(DATABASE) === container.resolve(DATABASE)));
console.log("transient serials: " + [container.resolve(IDS), container.resolve(IDS), container.resolve(IDS)].map((g) => String(g.serial)).join(", "));
console.log("constructed so far: " + String(container.constructions));
accounts.setBalance("alice", 5000);
accounts.setBalance("bob", 250);

console.log("-- two request scopes");
const first = container.createScope("request-1");
const second = container.createScope("request-2");
const paymentsA = first.resolve(PAYMENTS);
const paymentsB = second.resolve(PAYMENTS);
console.log("same service within a scope: " + String(first.resolve(PAYMENTS) === paymentsA) + ", across scopes: " + String(paymentsA === paymentsB));
console.log("request ids: " + String(first.resolve(REQUEST).id) + " and " + String(second.resolve(REQUEST).id));
console.log("scopes share the singleton repository: " + String(first.resolve(ACCOUNTS) === second.resolve(ACCOUNTS)));
console.log("paid: " + String(paymentsA.pay("alice", "bob", 1200)) + ", " + String(paymentsB.pay("bob", "carol", 2000)) + ", " + String(paymentsB.pay("bob", "carol", 450)));
console.log("balances: alice " + String(accounts.balance("alice")) + ", bob " + String(accounts.balance("bob")) + ", carol " + String(accounts.balance("carol")));
console.log("disposed in request-1: " + String(first.dispose()) + ", again: " + String(first.dispose()));
console.log("disposed in request-2: " + String(second.dispose()));

console.log("-- failures");
function attempt(label: string, action: () => unknown): void {
  try {
    action();
    console.log(label + ": no error");
  } catch (error) {
    if (error instanceof ResolutionError) {
      console.log(label + ": " + error.message + " [depth " + String(error.path.length) + "]");
    } else {
      console.log(label + ": " + (error instanceof Error ? error.message : "?"));
    }
  }
}
attempt("scoped from the root", () => container.resolve(PAYMENTS));
attempt("after dispose", () => first.resolve(REQUEST));
attempt("unregistered", () => container.resolve(MAILER));
attempt("register on a scope", () => second.register(MAILER, () => ({ send: (to) => "to " + to })));
attempt("replace a resolved singleton", () => container.registerDisposable(DATABASE, (r) => new Database(r.resolve(LOGGER), "other")));

const A = token<string>("a");
const B = token<string>("b");
const C = token<string>("c");
const cyclic = new Container()
  .register(A, (r) => "a(" + r.resolve(B) + ")")
  .register(B, (r) => "b(" + r.resolve(C) + ")")
  .register(C, (r) => "c(" + r.resolve(A) + ")");
attempt("cycle", () => cyclic.resolve(A));
const missingDependency = new Container().register(A, (r) => "a(" + r.resolve(B) + ")");
attempt("missing dependency", () => missingDependency.resolve(A));
attempt("resolve again after a failure", () => cyclic.resolve(C));

console.log("-- optional and replaced services");
console.log("mailer present: " + String(container.has(MAILER)) + ", optional resolve: " + String(container.tryResolve(MAILER) === undefined));
container.register(MAILER, () => ({ send: (to: string) => "mail queued for " + to }));
console.log(container.resolve(MAILER).send("ops@example.org") + "; optional now " + String(container.tryResolve(MAILER) !== undefined));
const override = build().value(CONFIG, { environment: "staging", retries: 1, currency: "USD" });
const scope = override.createScope("request-3");
override.resolve(ACCOUNTS).setBalance("dana", 100);
scope.resolve(PAYMENTS).pay("dana", "eve", 60);
const overrideLogger = override.resolve(LOGGER);
console.log("override log: " + overrideLogger.lines.join(" "));

console.log("-- shutdown");
console.log("root disposed: " + String(container.dispose()) + " services, " + String(container.constructions) + " constructed in all");
attempt("use after shutdown", () => container.resolve(LOGGER));

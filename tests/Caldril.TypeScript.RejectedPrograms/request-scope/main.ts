import { Container, ResolutionError, type Module } from "Injection/container.ts";
import { key } from "Injection/key.ts";
import { handle } from "./context.ts";
import { Keys } from "./keys.ts";
import { AuditLog, FakeClock, MemoryDatabase, OrderService, UserSession } from "./services.ts";

const infrastructure: Module = {
  name: "infrastructure",
  register(container) {
    container
      .singleton(Keys.clock, () => new FakeClock())
      .singleton(Keys.database, () => {
        console.log("  opening the database");
        return new MemoryDatabase();
      });
  },
};

const orders: Module = {
  name: "orders",
  register: container => {
    container.use(infrastructure);
    container.scoped(Keys.audit, r => new AuditLog(r.get(Keys.clock), r.get(Keys.session)));
    container.scoped(Keys.orders, r => new OrderService(r.get(Keys.database), r.get(Keys.session), r.get(Keys.audit)));
  },
};

function sessions(users: Record<string, string>): Module {
  let next = 0;
  const ids = Object.keys(users);
  return {
    name: "sessions",
    register(container) {
      container.scoped(Keys.requestId, () => ids[next++ % ids.length]!);
      container.scoped(Keys.session, r => {
        const id = r.get(Keys.requestId);
        return new UserSession(id, users[id] ?? "anonymous");
      });
    },
  };
}

const container = new Container().use(orders, infrastructure, sessions({ "req-1": "ada", "req-2": "bob", "req-3": "eve" }));
console.log(container.modules.join(", "));

for (let i = 0; i < 3; i++) {
  console.log(`request ${i + 1}`);
  const { count, sum } = await handle(container.createScope(), async context => {
    const totals = await context.orders.totals();
    if (totals.count === 0) context.audit.write("nothing to show");
    context.mailer?.send("ops", "orders read");
    return totals;
  });
  console.log(`  ${count} orders, ${sum.toFixed(2)}`);
}

const scope = container.createScope();
console.log(scope.get(Keys.session) === scope.get(Keys.session), scope.get(Keys.clock) === container.createScope().get(Keys.clock));
console.log((await scope.get(Keys.database).query("select 1")).length, scope.get(Keys.database).queries);

const a = key<string>("a"), b = key<string>("b");
container.scoped(a, r => `a${r.get(b)}`).scoped(b, r => `b${r.get(a)}`);
for (const wanted of [a, Keys.mailer]) {
  try {
    console.log(scope.get<unknown>(wanted));
  } catch (error) {
    if (!(error instanceof ResolutionError)) throw error;
    console.log(`${error.name}: ${error.message}; depth ${error.path.length}`);
  }
}

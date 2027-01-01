import type { Key } from "Injection/key.ts";
import type { Resolver, Scope } from "Injection/container.ts";
import { Keys } from "./keys.ts";

/** Looks a service up the first time that it is read. */
export function lazy<T>(load: () => T): () => T {
  let cell: { value: T } | undefined;
  return () => (cell ??= { value: load() }).value;
}

type Services = { [K in keyof typeof Keys]: (typeof Keys)[K] extends Key<infer T> ? T : never };

export class RequestContext {
  readonly #orders: () => Services["orders"];
  readonly #audit: () => Services["audit"];
  readonly resolved: string[] = [];

  constructor(private readonly scope: Resolver) {
    this.#orders = lazy(() => this.resolve(Keys.orders));
    this.#audit = lazy(() => this.resolve(Keys.audit));
  }

  get orders() { return this.#orders(); }
  get audit() { return this.#audit(); }
  get mailer() { return this.scope.tryGet(Keys.mailer); }

  private resolve<T>(key: Key<T>): T {
    this.resolved.push(key.name);
    return this.scope.get(key);
  }
}

export async function handle<R>(scope: Scope, run: (context: RequestContext) => Promise<R>): Promise<R> {
  const context = new RequestContext(scope);
  try {
    return await run(context);
  } finally {
    const disposed = await scope.dispose();
    console.log(`  resolved [${context.resolved.join(", ")}], disposed ${disposed}`);
  }
}

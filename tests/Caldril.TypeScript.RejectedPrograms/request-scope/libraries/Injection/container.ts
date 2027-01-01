import type { Key } from "./key.ts";

export type Lifetime = "singleton" | "scoped" | "transient";

export interface Resolver {
  get<T>(key: Key<T>): T;
  tryGet<T>(key: Key<T>): T | undefined;
}

export type Factory<T> = (resolver: Resolver) => T;

interface Registration<T = unknown> {
  readonly key: Key<T>;
  readonly lifetime: Lifetime;
  readonly factory: Factory<T>;
}

export interface Module {
  readonly name: string;
  register(container: Container): void;
}

export interface Disposable {
  dispose(): void | Promise<void>;
}

function isDisposable(value: unknown): value is Disposable {
  return typeof value === "object" && value !== null && "dispose" in value && typeof value.dispose === "function";
}

export class ResolutionError extends Error {
  constructor(message: string, readonly path: readonly string[]) {
    super(`${message} (${path.join(" -> ")})`);
    this.name = "ResolutionError";
  }
}

export class Container {
  readonly #registrations = new Map<Key<unknown>, Registration>();
  readonly #singletons = new Map<Key<unknown>, unknown>();
  readonly #modules: string[] = [];

  add<T>(key: Key<T>, lifetime: Lifetime, factory: Factory<T>): this {
    this.#registrations.set(key, { key, lifetime, factory });
    return this;
  }

  singleton<T>(key: Key<T>, factory: Factory<T>): this {
    return this.add(key, "singleton", factory);
  }

  scoped<T>(key: Key<T>, factory: Factory<T>): this {
    return this.add(key, "scoped", factory);
  }

  value<T>(key: Key<T>, value: T): this {
    return this.add(key, "singleton", () => value);
  }

  use(...modules: Module[]): this {
    for (const module of modules) {
      if (this.#modules.includes(module.name)) continue;
      this.#modules.push(module.name);
      module.register(this);
    }
    return this;
  }

  get modules(): readonly string[] {
    return this.#modules;
  }

  createScope(): Scope {
    return new Scope(this);
  }

  /** @internal */
  find<T>(key: Key<T>): Registration<T> | undefined {
    return this.#registrations.get(key) as Registration<T> | undefined;
  }

  /** @internal */
  shared<T>(registration: Registration<T>, create: () => T): T {
    if (!this.#singletons.has(registration.key)) this.#singletons.set(registration.key, create());
    return this.#singletons.get(registration.key) as T;
  }
}

export class Scope implements Resolver {
  readonly #instances = new Map<Key<unknown>, unknown>();
  readonly #created: Disposable[] = [];
  readonly #path: string[] = [];

  constructor(private readonly container: Container) {}

  get<T>(key: Key<T>): T {
    const registration = this.container.find(key);
    if (!registration) throw new ResolutionError(`No service for ${key}`, [...this.#path, key.name]);
    if (this.#path.includes(key.name)) throw new ResolutionError("Circular dependency", [...this.#path, key.name]);

    if (registration.lifetime === "singleton") return this.container.shared(registration, () => this.create(registration));
    if (registration.lifetime === "transient") return this.create(registration);

    const existing = this.#instances.get(key);
    if (existing !== undefined) return existing as T;
    const created = this.create(registration);
    this.#instances.set(key, created);
    if (isDisposable(created)) this.#created.push(created);
    return created;
  }

  tryGet<T>(key: Key<T>): T | undefined {
    return this.container.find(key) ? this.get(key) : undefined;
  }

  private create<T>(registration: Registration<T>): T {
    this.#path.push(registration.key.name);
    try {
      return registration.factory(this);
    } finally {
      this.#path.pop();
    }
  }

  async dispose(): Promise<number> {
    let count = 0;
    for (const item of this.#created.reverse()) {
      await item.dispose();
      count++;
    }
    this.#created.length = 0;
    this.#instances.clear();
    return count;
  }
}

// A dependency-injection container. A token names a service and carries its type,
// so `resolve(token)` is typed without casts: the registrations and the instances
// of a token are kept in the token itself, keyed by the container they belong to.

export type Lifetime = "singleton" | "transient" | "scoped";

export type Factory<T> = (resolver: Resolver) => T;

export interface Resolver {
  resolve<T>(token: Token<T>): T;
  tryResolve<T>(token: Token<T>): T | undefined;
}

export interface Disposable {
  dispose(): void;
}

interface Registration<T> {
  readonly lifetime: Lifetime;
  readonly factory: Factory<T>;
  readonly dispose: ((instance: T) => void) | undefined;
}

export class Token<T> {
  readonly name: string;
  // By root container.
  readonly registrations = new Map<Container, Registration<T>>();
  // By the container that owns the instance: the root for a singleton, a scope
  // for a scoped service.
  readonly instances = new Map<Container, T>();
  // The containers resolving this token right now, to detect cycles.
  readonly resolvingIn = new Set<Container>();

  constructor(name: string) {
    this.name = name;
  }
}

export function token<T>(name: string): Token<T> {
  return new Token<T>(name);
}

export class ResolutionError extends Error {
  readonly path: readonly string[];

  constructor(message: string, path: readonly string[]) {
    super(message + (path.length > 0 ? " (while resolving " + path.join(" > ") + ")" : ""));
    this.name = "ResolutionError";
    this.path = path;
  }
}

export class Container implements Resolver {
  private readonly lifetimes: Map<string, Lifetime>;
  // What to do when this container is disposed, in creation order.
  private readonly disposers: (() => void)[] = [];
  private readonly forgetters: (() => void)[] = [];
  private readonly resolving: string[] = [];
  private readonly parent: Container | undefined;
  private disposed = false;
  readonly label: string;
  constructions = 0;

  constructor(label: string = "root", parent?: Container) {
    this.label = label;
    this.parent = parent;
    this.lifetimes = parent === undefined ? new Map() : parent.lifetimes;
  }

  private bind<T>(
    target: Token<T>,
    factory: Factory<T>,
    lifetime: Lifetime,
    dispose: ((instance: T) => void) | undefined,
  ): this {
    if (this.parent !== undefined) {
      throw new Error("register on the root container, not on scope " + this.label);
    }
    if (target.instances.has(this)) {
      throw new Error(target.name + " was already resolved and cannot be replaced");
    }
    target.registrations.set(this, { lifetime, factory, dispose });
    this.lifetimes.set(target.name, lifetime);
    return this;
  }

  register<T>(target: Token<T>, factory: Factory<T>, lifetime: Lifetime = "singleton"): this {
    return this.bind(target, factory, lifetime, undefined);
  }

  // As `register`, and the service is disposed with the container that owns it.
  registerDisposable<T extends Disposable>(target: Token<T>, factory: Factory<T>, lifetime: Lifetime = "singleton"): this {
    return this.bind(target, factory, lifetime, (instance) => instance.dispose());
  }

  value<T>(target: Token<T>, instance: T): this {
    return this.bind(target, () => instance, "singleton", undefined);
  }

  has<T>(target: Token<T>): boolean {
    return target.registrations.has(this.root());
  }

  createScope(label: string): Container {
    return new Container(label, this);
  }

  private root(): Container {
    return this.parent === undefined ? this : this.parent.root();
  }

  resolve<T>(target: Token<T>): T {
    if (this.disposed) {
      throw new ResolutionError("container " + this.label + " is disposed", [target.name]);
    }
    const root = this.root();
    const registration = target.registrations.get(root);
    if (registration === undefined) {
      throw new ResolutionError("nothing is registered for " + target.name, this.resolving.slice());
    }
    if (target.resolvingIn.has(this)) {
      throw new ResolutionError("circular dependency on " + target.name, this.resolving.slice());
    }

    // Singletons live in the root, scoped services in the container asked.
    const owner = registration.lifetime === "singleton" ? root : this;
    if (registration.lifetime !== "transient") {
      const existing = target.instances.get(owner);
      if (existing !== undefined) {
        return existing;
      }
    }
    if (registration.lifetime === "scoped" && this.parent === undefined) {
      throw new ResolutionError(target.name + " is scoped and needs a scope", this.resolving.slice());
    }

    this.resolving.push(target.name);
    target.resolvingIn.add(this);
    let instance: T;
    try {
      instance = registration.factory(this);
    } finally {
      this.resolving.pop();
      target.resolvingIn.delete(this);
    }
    this.constructions++;
    if (registration.lifetime !== "transient") {
      target.instances.set(owner, instance);
      owner.forgetters.push(() => {
        target.instances.delete(owner);
      });
    }
    const dispose = registration.dispose;
    if (dispose !== undefined) {
      owner.disposers.push(() => dispose(instance));
    }
    return instance;
  }

  tryResolve<T>(target: Token<T>): T | undefined {
    return this.has(target) ? this.resolve(target) : undefined;
  }

  // Disposes what this container owns, newest first; returns how many services
  // were disposed.
  dispose(): number {
    if (this.disposed) {
      return 0;
    }
    this.disposed = true;
    const count = this.disposers.length;
    for (let i = this.disposers.length - 1; i >= 0; i--) {
      this.disposers[i]();
    }
    for (const forget of this.forgetters) {
      forget();
    }
    this.disposers.length = 0;
    this.forgetters.length = 0;
    return count;
  }

  describe(): string[] {
    return Array.from(this.lifetimes.entries())
      .map(([name, lifetime]) => name + " [" + lifetime + "]")
      .sort();
  }
}

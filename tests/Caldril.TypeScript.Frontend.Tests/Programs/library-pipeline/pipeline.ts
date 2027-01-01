export type Next = () => Promise<void>;
export type Middleware<C> = (context: C, next: Next) => Promise<void>;

/** Makes one middleware of many. Each calls the ones after it by `next()`. */
export function compose<C>(middleware: readonly Middleware<C>[]): Middleware<C> {
  return (context, next) => {
    let last = -1;
    const dispatch = async (index: number): Promise<void> => {
      if (index <= last) throw new Error("next() was called more than once");
      last = index;
      if (index === middleware.length) return next();
      const step = middleware[index];
      await step?.(context, () => dispatch(index + 1));
    };
    return dispatch(0);
  };
}

export interface Context<S extends object = {}> {
  readonly path: string;
  readonly method: string;
  readonly headers: Map<string, string>;
  state: S;
  status: number;
  body?: string;
}

export class Application<S extends object = {}> {
  readonly #middleware: Middleware<Context<S>>[] = [];
  readonly #errors = new Set<(error: Error, context: Context<S>) => void>();

  constructor(private readonly makeState: () => S) {}

  use(middleware: Middleware<Context<S>>): this;
  use(path: string, middleware: Middleware<Context<S>>): this;
  use(first: string | Middleware<Context<S>>, second?: Middleware<Context<S>>): this {
    if (typeof first === "string") {
      this.#middleware.push((context, next) => (context.path.startsWith(first) ? second!(context, next) : next()));
    } else {
      this.#middleware.push(first);
    }
    return this;
  }

  onError(listener: (error: Error, context: Context<S>) => void): () => void {
    this.#errors.add(listener);
    return () => this.#errors.delete(listener);
  }

  async handle(method: string, path: string): Promise<Context<S>> {
    const context: Context<S> = { path, method, headers: new Map<string, string>(), state: this.makeState(), status: 404 };
    try {
      await compose(this.#middleware)(context, async () => {});
      if (context.body !== undefined && context.status === 404) context.status = 200;
    } catch (thrown) {
      const error = thrown instanceof Error ? thrown : new Error(String(thrown));
      context.status = error instanceof Failure ? error.status : 500;
      context.body = context.status < 500 ? error.message : "Internal error";
      this.#errors.forEach((listener) => listener(error, context));
    }
    return context;
  }
}

export class Failure extends Error {
  constructor(readonly status: number, message: string, options?: ErrorOptions) {
    super(message, options);
  }
}

/** Reports how many steps a request took, by a clock that the caller gives. */
export function timing<C extends { readonly headers: Map<string, string> }>(clock: () => number): Middleware<C> {
  return async (context, next) => {
    const start = clock();
    try {
      await next();
    } finally {
      context.headers.set("x-time", `${clock() - start}`);
    }
  };
}

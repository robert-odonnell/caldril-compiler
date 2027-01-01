import { isProblem, problem, type Problem } from "./problem.ts";
import { readSpec, type Spec, type Values } from "./spec.ts";

export interface Request {
  readonly method: string;
  readonly path: string;
  readonly query: Readonly<Record<string, string>>;
  readonly headers: Readonly<Record<string, string>>;
  readonly body?: string;
}

export interface Response {
  readonly status: number;
  readonly body: string;
}

export interface BaseContext {
  readonly request: Request;
}

export type Middleware<Needs, Adds> = (context: Needs) => Promise<Adds | Problem> | Adds | Problem;
export type Handler<C, R> = (context: C) => R | Promise<R>;

export interface Endpoint {
  readonly method: string;
  readonly path: string;
  readonly steps: readonly string[];
  handle(request: Request): Promise<Response>;
}

type Step = { readonly name: string; readonly run: Middleware<any, object> };

class EndpointBuilder<C extends BaseContext> {
  constructor(private readonly path: string, private readonly steps: readonly Step[]) {}

  query<S extends Spec>(spec: S): EndpointBuilder<C & { readonly query: Values<S> }> {
    return this.with<{ readonly query: Values<S> }>("query", ({ request }) => {
      const { values, errors } = readSpec(spec, request.query);
      return values ? { query: values } : problem(400, "Bad query", errors.join("; "));
    });
  }

  headers<S extends Spec>(spec: S): EndpointBuilder<C & { readonly headers: Values<S> }> {
    return this.with<{ readonly headers: Values<S> }>("headers", ({ request }) => {
      const { values, errors } = readSpec(spec, request.headers);
      return values ? { headers: values } : problem(400, "Bad headers", errors.join("; "));
    });
  }

  use<Adds extends object>(middleware: Middleware<C, Adds>): EndpointBuilder<C & Adds> {
    return this.with<Adds>(middleware.name || "anonymous", middleware);
  }

  get<R>(handler: Handler<C, R>): Endpoint {
    return this.build("GET", handler);
  }

  post<R>(handler: Handler<C, R>): Endpoint {
    return this.build("POST", handler);
  }

  private with<Adds extends object>(name: string, run: Middleware<C, Adds>): EndpointBuilder<C & Adds> {
    return new EndpointBuilder<C & Adds>(this.path, [...this.steps, { name, run }]);
  }

  private build<R>(method: string, handler: Handler<C, R>): Endpoint {
    const { path, steps } = this;
    return {
      method,
      path,
      steps: steps.map(step => step.name),
      async handle(request) {
        let context: BaseContext = { request };
        for (const step of steps) {
          const added = await step.run(context);
          if (isProblem(added)) return respond(added.status, added);
          context = { ...context, ...added };
        }
        try {
          const result = await handler(context as C);
          return isProblem(result) ? respond(result.status, result) : respond(200, result);
        } catch (error) {
          return respond(500, problem(500, "Unexpected error", error instanceof Error ? error.message : String(error)));
        }
      },
    };
  }
}

function respond(status: number, value: unknown): Response {
  return { status, body: JSON.stringify(value) };
}

export function endpoint(path: string): EndpointBuilder<BaseContext> {
  return new EndpointBuilder<BaseContext>(path, []);
}

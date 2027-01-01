import { HttpError, type Method, type Request, type Response } from "./message.ts";
import type { Param } from "./params.ts";

type Awaitable<T> = T | Promise<T>;
type Segment = string | Param<unknown>;

export interface Context {
  readonly request: Request;
  readonly query: ReadonlyMap<string, string>;
}

interface Route {
  readonly method: Method;
  readonly segments: readonly Segment[];
  readonly run: (context: Context, values: readonly unknown[]) => Awaitable<Response>;
}

export class PathBuilder<Args extends readonly unknown[]> {
  constructor(private readonly server: Server, private readonly segments: readonly Segment[]) {}

  path(literal: string): PathBuilder<Args> {
    return new PathBuilder(this.server, [...this.segments, ...literal.split("/").filter(Boolean)]);
  }

  param<T>(param: Param<T>): PathBuilder<[...Args, T]> {
    return new PathBuilder<[...Args, T]>(this.server, [...this.segments, param]);
  }

  get(handler: (context: Context, ...args: Args) => Awaitable<Response>): this {
    return this.on("GET", handler);
  }

  post(handler: (context: Context, ...args: Args) => Awaitable<Response>): this {
    return this.on("POST", handler);
  }

  delete(handler: (context: Context, ...args: Args) => Awaitable<Response>): this {
    return this.on("DELETE", handler);
  }

  private on(method: Method, handler: (context: Context, ...args: Args) => Awaitable<Response>): this {
    this.server.add({ method, segments: this.segments, run: (context, values) => handler(context, ...(values as unknown as Args)) });
    return this;
  }
}

export class Server {
  readonly #routes: Route[] = [];

  route(path: string): PathBuilder<[]> {
    return new PathBuilder<[]>(this, []).path(path);
  }

  add(route: Route): void {
    this.#routes.push(route);
  }

  async handle(request: Request): Promise<Response> {
    const [path = "", search = ""] = request.url.split("?");
    const parts = path.split("/").filter(Boolean);
    const query = new Map(search.split("&").filter(Boolean).map(pair => {
      const [key = "", value = ""] = pair.split("=");
      return [key, decodeURIComponent(value)] as const;
    }));
    const allowed = new Set<Method>();
    try {
      for (const route of this.#routes) {
        const values = match(route.segments, parts);
        if (!values) continue;
        allowed.add(route.method);
        if (route.method === request.method) return await route.run({ request, query }, values);
      }
    } catch (error) {
      if (error instanceof HttpError) {
        const { status, message, details } = error;
        return { status, body: details.length > 0 ? { error: message, details } : { error: message } };
      }
      return { status: 500, body: { error: "Internal error" } };
    }
    return allowed.size > 0
      ? { status: 405, headers: { allow: [...allowed].sort().join(", ") } }
      : { status: 404, body: { error: `No route for ${path}` } };
  }

  describe(): string[] {
    return this.#routes.map(({ method, segments }) => `${method} /${segments.map(s => (typeof s === "string" ? s : `:${s.name}`)).join("/")}`);
  }
}

function match(segments: readonly Segment[], parts: readonly string[]): unknown[] | null {
  if (segments.length !== parts.length) return null;
  const values: unknown[] = [];
  for (const [i, segment] of segments.entries()) {
    const part = parts[i]!;
    if (typeof segment === "string") {
      if (segment !== part) return null;
      continue;
    }
    const value = segment.parse(part);
    if (value === undefined) return null;
    values.push(value);
  }
  return values;
}

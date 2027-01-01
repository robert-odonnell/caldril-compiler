import { Pattern } from "./pattern.ts";

export const methods = ["GET", "POST", "PUT", "DELETE"] as const;
export type Method = (typeof methods)[number];

export type ProblemDetails = {
  type: string;
  title: string;
  status: number;
  detail?: string;
  readonly [extension: string]: unknown;
};

export class HttpError extends Error {
  constructor(readonly status: number, title: string, readonly extensions: Record<string, unknown> = {}) {
    super(title);
  }

  toProblem(): ProblemDetails {
    return { type: `https://example.com/problems/${this.status}`, title: this.message, status: this.status, ...this.extensions };
  }
}

export interface Call<P extends string = string> {
  readonly method: Method;
  readonly path: string;
  readonly params: Readonly<Record<string, string>>;
  readonly body: unknown;
}

export type Result = { status: number; headers: Map<string, string>; body: unknown };
export type Reply = object | undefined;
export type RouteHandler<P extends string> = (call: Call<P>) => Promise<Reply>;

interface Route {
  readonly weight: number;
  readonly source: string;
  readonly table: Partial<Record<Method, (path: string, body: unknown) => { value: Promise<Reply> } | null>>;
  matches(path: string): boolean;
}

export class Router {
  private readonly routes: Route[] = [];

  route<const P extends string>(source: P, handlers: { [M in Method]?: RouteHandler<P> }): Pattern<P> {
    const pattern = new Pattern(source);
    const table: Route["table"] = {};
    function register(method: Method, handler: RouteHandler<P> | undefined): void {
      if (handler === undefined) return;
      table[method] = (path, body) => {
        const params = pattern.match(path);
        if (params === null) return null;
        return { value: handler({ method, path, params, body }) };
      };
    }
    register("GET", handlers.GET);
    register("POST", handlers.POST);
    register("PUT", handlers.PUT);
    register("DELETE", handlers.DELETE);
    this.routes.push({ weight: pattern.weight, source, table, matches: path => pattern.match(path) !== null });
    this.routes.sort((x, y) => (y.weight !== x.weight ? y.weight - x.weight : x.source < y.source ? -1 : 1));
    return pattern;
  }

  *describe(): Generator<string> {
    for (const { source, table } of this.routes) yield `${source} [${Object.keys(table).join(" ")}]`;
  }

  async dispatch(method: Method, path: string, body?: unknown): Promise<Result> {
    const headers = new Map([["content-type", "application/json"]]);
    try {
      const candidates = this.routes.filter(route => route.matches(path));
      if (candidates.length === 0) throw new HttpError(404, "Not found", { path });
      for (const { table } of candidates) {
        const found = table[method]?.(path, body);
        if (found) {
          const value = await found.value;
          return value === undefined ? { status: 204, headers, body: null } : { status: 200, headers, body: value };
        }
      }
      const allowed = [...new Set(candidates.flatMap(route => Object.keys(route.table)))];
      headers.set("allow", allowed.join(", "));
      throw new HttpError(405, "Method not allowed", { allowed });
    } catch (error) {
      const known = error instanceof HttpError ? error : new HttpError(500, "Server error", { detail: error instanceof Error ? error.message : String(error) });
      headers.set("content-type", "application/problem+json");
      return { status: known.status, headers, body: known.toProblem() };
    }
  }
}

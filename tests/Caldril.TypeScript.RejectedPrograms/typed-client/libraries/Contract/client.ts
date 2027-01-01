import type { Client, Contract, Verb } from "./contract.ts";

export interface Wire {
  readonly verb: Verb;
  readonly path: string;
  readonly body?: string;
  readonly headers: Record<string, string>;
}

export interface Reply {
  readonly status: number;
  readonly text: string;
}

export type Transport = (wire: Wire) => Promise<Reply>;
export type Interceptor = (wire: Wire, next: Transport) => Promise<Reply>;

export class ApiError extends Error {
  override readonly name = "ApiError";

  constructor(readonly route: string, readonly status: number, detail: string) {
    super(`${route} failed with ${status}: ${detail}`);
  }

  get retryable(): boolean {
    return this.status >= 500 || this.status === 429;
  }
}

export interface ClientOptions {
  readonly transport: Transport;
  readonly interceptors?: readonly Interceptor[];
}

export function createClient<C extends Contract>(contract: C, { transport, interceptors = [] }: ClientOptions): Client<C> {
  const send = interceptors.reduceRight<Transport>((next, intercept) => wire => intercept(wire, next), transport);
  const client: Record<string, (input?: unknown) => Promise<unknown>> = {};
  for (const [name, spec] of Object.entries(contract)) {
    client[name] = async input => {
      const body = spec.body?.(input);
      const { status, text } = await send({
        verb: spec.verb,
        path: spec.path(input),
        headers: {},
        ...(body !== undefined && { body: JSON.stringify(body) }),
      });
      if (status >= 400) throw new ApiError(name, status, text);
      return spec.output.decode(text === "" ? undefined : JSON.parse(text));
    };
  }
  return client as Client<C>;
}

export const retry = (times: number): Interceptor => async (wire, next) => {
  let reply = await next(wire);
  for (let i = 0; i < times && reply.status >= 500; i++) reply = await next(wire);
  return reply;
};

export const bearer = (token: () => string): Interceptor => (wire, next) => next({ ...wire, headers: { ...wire.headers, authorization: `Bearer ${token()}` } });

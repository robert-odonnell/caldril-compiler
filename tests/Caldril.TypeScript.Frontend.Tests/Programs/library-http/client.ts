export type Method = "GET" | "POST" | "PUT" | "PATCH" | "DELETE";

export interface HttpRequest {
  readonly method: Method;
  readonly url: string;
  readonly headers: Record<string, string>;
  readonly body?: string;
}

export interface HttpResponse {
  readonly status: number;
  readonly headers?: Record<string, string>;
  readonly body: string;
}

export interface Transport {
  send(request: HttpRequest): Promise<HttpResponse>;
}

export type Decoder<T> = (value: unknown) => T;

/** One operation of an API: where it is, what it takes and how its answer is read. */
export interface Endpoint<Args, Result> {
  readonly method: Method;
  readonly url: (args: Args) => string;
  readonly body?: (args: Args) => string;
  readonly decode: Decoder<Result>;
}

export const endpoint = <Args, Result>(
  method: Method,
  url: (args: Args) => string,
  decode: Decoder<Result>,
  body?: (args: Args) => string,
): Endpoint<Args, Result> => ({ method, url, decode, body });

export class HttpError extends Error {
  constructor(readonly request: HttpRequest, readonly status: number, readonly details: unknown) {
    super(`${request.method} ${request.url} gave ${status}`);
    this.name = "HttpError";
  }

  get isClientError(): boolean {
    return this.status >= 400 && this.status < 500;
  }
}

export class DecodeError extends TypeError {
  constructor(readonly path: string, expected: string, value: unknown) {
    super(`${path !== "" ? path : "the answer"} is not ${expected} but ${value === null ? "null" : typeof value}`);
  }
}

export type Send = (request: HttpRequest) => Promise<HttpResponse>;
export type Interceptor = (request: HttpRequest, next: Send) => Promise<HttpResponse>;
export type HeaderSource = Record<string, string> | (() => Record<string, string>);

export interface ClientOptions {
  readonly baseUrl: string;
  readonly transport: Transport;
  readonly headers?: HeaderSource;
  readonly interceptors?: readonly Interceptor[];
}

export type QueryValue = string | number | boolean | null | undefined | readonly (string | number)[];

export function encodeQuery(query: Record<string, QueryValue>): string {
  const parts: string[] = [];
  for (const [key, value] of Object.entries(query)) {
    if (value == null) continue;
    for (const item of Array.isArray(value) ? value : [value]) parts.push(`${encodeURIComponent(key)}=${encodeURIComponent(item)}`);
  }
  return parts.length > 0 ? `?${parts.join("&")}` : "";
}

export class Client {
  private readonly send: Send;

  constructor(private readonly options: ClientOptions) {
    const { transport, interceptors = [] } = options;
    this.send = interceptors.reduceRight<Send>(
      (next, interceptor) => (request) => interceptor(request, next),
      (request) => transport.send(request),
    );
  }

  async call<Args, Result>({ method, url, body, decode }: Endpoint<Args, Result>, args: NoInfer<Args>): Promise<Result> {
    const { baseUrl, headers = {} } = this.options;
    const content = body ? { body: body(args) } : {};
    const request: HttpRequest = {
      method,
      url: baseUrl.replace(/\/$/, "") + url(args),
      headers: {
        accept: "application/json",
        ...(body ? { "content-type": "application/json" } : {}),
        ...(typeof headers === "function" ? headers() : headers),
      },
      ...content,
    };
    const response = await this.send(request);
    const value: unknown = response.body !== "" ? JSON.parse(response.body) : undefined;
    if (response.status >= 400) throw new HttpError(request, response.status, value);
    return decode(value);
  }
}

export const caching = (seconds: number, now: () => number): Interceptor => {
  const cache = new Map<string, { until: number; response: HttpResponse }>();
  return async (request, next) => {
    if (request.method !== "GET") return next(request);
    const known = cache.get(request.url);
    if (known && known.until > now()) return known.response;
    const response = await next(request);
    if (response.status < 300) cache.set(request.url, { until: now() + seconds, response });
    return response;
  };
};

export const nothing: Decoder<undefined> = () => undefined;

export const list = <T>(item: Decoder<T>): Decoder<T[]> => (value) => {
  if (!Array.isArray(value)) throw new DecodeError("", "a list", value);
  return value.map((each) => item(each));
};

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);

export const field = <T>(value: unknown, name: string, read: (value: unknown, path: string) => T): T => {
  if (!isRecord(value)) throw new DecodeError("", "an object", value);
  return read(value[name], name);
};

export const text = (value: unknown, path = ""): string => {
  if (typeof value !== "string") throw new DecodeError(path, "a text", value);
  return value;
};

export const number = (value: unknown, path = ""): number => {
  if (typeof value !== "number") throw new DecodeError(path, "a number", value);
  return value;
};

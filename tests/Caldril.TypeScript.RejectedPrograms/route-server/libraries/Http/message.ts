export type Method = "GET" | "POST" | "PUT" | "DELETE";

export interface Request {
  readonly method: Method;
  readonly url: string;
  readonly headers: ReadonlyMap<string, string>;
  readonly body?: unknown;
}

export interface Response {
  readonly status: number;
  readonly body?: unknown;
  readonly headers?: Record<string, string>;
}

export class HttpError extends Error {
  constructor(readonly status: number, message: string, readonly details: readonly string[] = []) {
    super(message);
    this.name = "HttpError";
  }

  static notFound = (what: string) => new HttpError(404, `${what} not found`);
}

export const ok = <T>(body: T): Response => ({ status: 200, body });
export const created = <T>(body: T, location: string): Response => ({ status: 201, body, headers: { location } });
export const noContent: Response = { status: 204 };

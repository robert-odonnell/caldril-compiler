export interface Issue {
  readonly path: readonly (string | number)[];
  readonly message: string;
}

export type Result<T> = { readonly success: true; readonly data: T } | { readonly success: false; readonly issues: readonly Issue[] };

export const pass = <T>(data: T): Result<T> => ({ success: true, data });
export const reject = (message: string): Result<never> => ({ success: false, issues: [{ path: [], message }] });

export const under = (key: string | number, issues: readonly Issue[]): Issue[] =>
  issues.map(({ path, message }) => ({ path: [key, ...path], message }));

export function format({ path, message }: Issue): string {
  const place = path.map((part, i) => (typeof part === "number" ? `[${part}]` : i > 0 ? `.${part}` : part)).join("");
  return `${place === "" ? "value" : place}: ${message}`;
}

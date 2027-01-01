export interface Problem {
  readonly kind: "problem";
  readonly status: number;
  readonly title: string;
  readonly detail?: string;
}

export function problem(status: number, title: string, detail?: string): Problem {
  return { kind: "problem", status, title, ...(detail !== undefined && { detail }) };
}

export function isProblem(value: unknown): value is Problem {
  return typeof value === "object" && value !== null && (value as { kind?: unknown }).kind === "problem";
}

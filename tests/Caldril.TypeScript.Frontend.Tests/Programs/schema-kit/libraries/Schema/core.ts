export interface Issue {
  readonly path: string;
  readonly code: string;
  readonly message: string;
}

export function formatIssue(issue: Issue): string {
  return issue.path === "" ? issue.message : issue.path + ": " + issue.message;
}

export class SchemaError extends Error {
  constructor(readonly issues: readonly Issue[]) {
    super(issues.map(issue => formatIssue(issue)).join("\n"));
    this.name = "SchemaError";
  }
}

export class Walk {
  readonly issues: Issue[] = [];

  report(path: string, code: string, message: string): void {
    this.issues.push({ path, code, message });
  }

  expected(path: string, type: string, value: unknown): void {
    const got = value === null ? "null" : Array.isArray(value) ? "array" : typeof value;
    this.report(path, "type", `expected ${type}, got ${got}`);
  }

  text(path: string, value: unknown, minimum: number): string | undefined {
    if (typeof value !== "string") {
      this.expected(path, "string", value);
      return undefined;
    }
    if (value.length < minimum) this.report(path, "range", `needs ${minimum} characters or more`);
    return value;
  }
}

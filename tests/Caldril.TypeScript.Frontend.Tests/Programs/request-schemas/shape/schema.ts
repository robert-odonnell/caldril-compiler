import { pass, reject, under, type Issue, type Result } from "./result.ts";

export abstract class Schema<T> {
  declare readonly _type: T;

  abstract check(value: unknown): Result<T>;

  optional(): Schema<T | undefined> {
    return new Wrapped(value => (value === undefined ? pass(undefined) : this.check(value)));
  }

  default(fallback: T): Schema<T> {
    return new Wrapped(value => (value === undefined ? pass(fallback) : this.check(value)));
  }

  refine(test: (value: T) => boolean, message: string): Schema<T> {
    return this.then(value => (test(value) ? pass(value) : reject(message)));
  }

  map<U>(change: (value: T) => U): Schema<U> {
    return this.then(value => pass(change(value)));
  }

  private then<U>(next: (value: T) => Result<U>): Schema<U> {
    return new Wrapped(value => {
      const result = this.check(value);
      return result.success ? next(result.data) : result;
    });
  }
}

class Wrapped<T> extends Schema<T> {
  constructor(private readonly run: (value: unknown) => Result<T>) {
    super();
  }

  override check(value: unknown): Result<T> {
    return this.run(value);
  }
}

export type Infer<S> = S extends Schema<infer T> ? T : never;
export const string = (): Schema<string> => new Wrapped(value => (typeof value === "string" ? pass(value) : reject("expected a string")));
export const number = (): Schema<number> => new Wrapped(value => (typeof value === "number" ? pass(value) : reject("expected a number")));
export const boolean = (): Schema<boolean> => new Wrapped(value => (typeof value === "boolean" ? pass(value) : reject("expected a boolean")));

export const literal = <const L extends string | number>(...allowed: readonly L[]): Schema<L> =>
  new Wrapped(value => {
    const found = allowed.find(item => item === value);
    return found === undefined ? reject(`expected ${allowed.map(item => JSON.stringify(item)).join(" | ")}`) : pass(found);
  });

export const array = <T>(item: Schema<T>): Schema<T[]> =>
  new Wrapped(value => {
    if (!Array.isArray(value)) return reject("expected an array");
    const [data, issues]: [T[], Issue[]] = [[], []];
    value.forEach((element, i) => {
      const result = item.check(element);
      if (result.success) data.push(result.data);
      else issues.push(...under(i, result.issues));
    });
    return issues.length > 0 ? { success: false, issues } : pass(data);
  });

function isRecord(value: unknown): value is Readonly<Record<string, unknown>> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

export class Fields {
  readonly issues: Issue[] = [];
  constructor(private readonly source: Readonly<Record<string, unknown>>) {}

  read<T>(key: string, schema: Schema<T>): T | undefined {
    const result = schema.check(this.source[key]);
    if (result.success) return result.data;
    this.issues.push(...under(key, result.issues));
    return undefined;
  }
}

export const object = <T>(decode: (fields: Fields) => T | undefined): Schema<T> =>
  new Wrapped<T>(value => {
    if (!isRecord(value)) return reject("expected an object");
    const fields = new Fields(value);
    const data = decode(fields);
    if (fields.issues.length > 0) return { success: false, issues: fields.issues };
    return data === undefined ? reject("missing a required field") : pass(data);
  });

/** A field of a query string, where every value is text. */
export const fromText = {
  number: () => string().refine(text => text.trim() !== "" && !Number.isNaN(Number(text)), "expected a number").map(Number),
  boolean: () => string().refine(text => text === "true" || text === "false", "expected true or false").map(text => text === "true"),
  list: () => string().map(text => text.split(",").map(part => part.trim()).filter(part => part !== "")),
};

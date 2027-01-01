import { Schema, type Infer, type Walk } from "./core.ts";

class StringSchema extends Schema<string> {
  constructor(private readonly checks: readonly ((value: string, walk: Walk) => void)[] = []) { super(); }

  private with(check: (value: string, walk: Walk) => void): StringSchema {
    return new StringSchema([...this.checks, check]);
  }

  min(length: number) {
    return this.with((value, walk) => { if (value.length < length) walk.report("range", `needs ${length} characters or more`); });
  }

  matches(pattern: RegExp, what: string) {
    return this.with((value, walk) => { if (!pattern.test(value)) walk.report("format", `is not ${what}`); });
  }

  read(value: unknown, walk: Walk) {
    if (typeof value !== "string") return walk.report("type", `expected string, got ${describe(value)}`);
    this.checks.forEach(check => check(value, walk));
    return value;
  }
}

class NumberSchema extends Schema<number> {
  private low = -Infinity;
  private high = Infinity;

  between(low: number, high: number): this {
    this.low = low;
    this.high = high;
    return this;
  }

  read(value: unknown, walk: Walk): number | undefined {
    if (typeof value !== "number" || Number.isNaN(value)) return walk.report("type", `expected number, got ${describe(value)}`);
    if (value < this.low || value > this.high) return walk.report("range", `${value} is not between ${this.low} and ${this.high}`);
    return value;
  }
}

class BooleanSchema extends Schema<boolean> {
  read(value: unknown, walk: Walk) {
    return typeof value === "boolean" ? value : walk.report("type", `expected boolean, got ${describe(value)}`);
  }
}

class LiteralSchema<const T extends string | number | boolean> extends Schema<T> {
  constructor(private readonly values: readonly T[]) { super(); }
  read(value: unknown, walk: Walk): T | undefined {
    const found = this.values.find(item => item === value);
    return found ?? walk.report("type", `expected ${this.values.map(v => JSON.stringify(v)).join(" or ")}`);
  }
}

class ArraySchema<T> extends Schema<T[]> {
  constructor(private readonly element: Schema<T>) { super(); }
  read(value: unknown, walk: Walk): T[] | undefined {
    if (!Array.isArray(value)) return walk.report("type", `expected array, got ${describe(value)}`);
    const items: T[] = [];
    value.forEach((item: unknown, index) => {
      const read = this.element.read(item, walk.at(index));
      if (read !== undefined) items.push(read);
    });
    return items;
  }
}

export type Shape = { readonly [key: string]: Schema<unknown> };
type OptionalKeys<S extends Shape> = { [K in keyof S]: undefined extends Infer<S[K]> ? K : never }[keyof S];
type Flatten<T> = { [K in keyof T]: T[K] };
export type ObjectOutput<S extends Shape> = Flatten<
  { [K in Exclude<keyof S, OptionalKeys<S>>]: Infer<S[K]> } & { [K in OptionalKeys<S>]?: Infer<S[K]> }
>;

class ObjectSchema<S extends Shape> extends Schema<ObjectOutput<S>> {
  constructor(readonly shape: S, private readonly isStrict = false) { super(); }

  strict(): ObjectSchema<S> {
    return new ObjectSchema(this.shape, true);
  }

  extend<E extends Shape>(more: E): ObjectSchema<S & E> {
    return new ObjectSchema({ ...this.shape, ...more }, this.isStrict);
  }

  read(value: unknown, walk: Walk): ObjectOutput<S> | undefined {
    if (typeof value !== "object" || value === null || Array.isArray(value)) return walk.report("type", `expected object, got ${describe(value)}`);
    const source = value as Record<string, unknown>;
    const output: Record<string, unknown> = {};
    for (const [name, schema] of Object.entries(this.shape)) {
      const inner = walk.at(name);
      if (!(name in source) && !schema.isOptional) {
        inner.report("missing", "is missing");
        continue;
      }
      const read = schema.read(source[name], inner);
      if (read !== undefined) output[name] = read;
    }
    if (this.isStrict) {
      for (const name of Object.keys(source)) if (!(name in this.shape)) walk.at(name).report("unknown_key", "is not known");
    }
    return output as ObjectOutput<S>;
  }
}

function describe(value: unknown): string {
  return value === null ? "null" : Array.isArray(value) ? "array" : typeof value;
}

export const string = () => new StringSchema();
export const number = () => new NumberSchema();
export const boolean = () => new BooleanSchema();
export const literal = <const T extends string | number | boolean>(...values: T[]) => new LiteralSchema(values);
export const array = <T>(element: Schema<T>) => new ArraySchema(element);
export const object = <S extends Shape>(shape: S) => new ObjectSchema(shape);

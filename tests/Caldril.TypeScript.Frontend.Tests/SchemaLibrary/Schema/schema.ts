/** Where an issue is: the names and positions that lead to it from the value that was given. */
export type Path = readonly (string | number)[];

/** One thing that is wrong with a value. */
export interface Issue { readonly path: Path; readonly message: string }

/** What `safeParse` gives: the value with its type, or what is wrong with it. */
export type Result<T> = { readonly success: true; readonly data: T } | { readonly success: false; readonly issues: readonly Issue[] };

/** The type of the values that a schema gives. A member that can be undefined is an optional one. */
export type Infer<S> = S extends Schema<infer T> ? Members<T> : never;

type OptionalNames<T> = { [K in keyof T]-?: undefined extends T[K] ? K : never }[keyof T];
type Members<T> = T extends readonly unknown[] ? T : T extends object
    ? Flat<{ [K in Exclude<keyof T, OptionalNames<T>>]: T[K] } & { [K in OptionalNames<T>]?: T[K] }> : T;
type Flat<T> = { [K in keyof T]: T[K] };

/** The schemas of an object's members. */
export type Shape<T> = { readonly [K in keyof T]: Schema<T[K]> };

export class SchemaError extends Error {
    constructor(readonly issues: readonly Issue[]) {
        super(issues.map(issue => issue.path.length === 0 ? issue.message : `${issue.path.join(".")}: ${issue.message}`).join("; "));
    }
}

export abstract class Schema<T> {
    /** Tests a value that was found at the path. */
    abstract check(value: unknown, path: Path): Result<T>;

    safeParse(value: unknown): Result<T> { return this.check(value, []); }

    parse(value: unknown): T {
        const result = this.check(value, []);
        if (!result.success) throw new SchemaError(result.issues);
        return result.data;
    }

    optional(): Schema<T | undefined> { return new OptionalSchema(this); }
    nullable(): Schema<T | null> { return new NullableSchema(this); }
    or<U>(other: Schema<U>): Schema<T | U> { return new UnionSchema(this, other); }
    default(value: T): Schema<T> { return new DefaultSchema(this, value); }
    refine(test: (value: T) => boolean, message: string): Schema<T> { return new RefinedSchema(this, test, message); }
}

function wrong(path: Path, message: string): { readonly success: false; readonly issues: readonly Issue[] } {
    return { success: false, issues: [{ path, message }] };
}

class StringSchema extends Schema<string> {
    check(value: unknown, path: Path): Result<string> {
        return typeof value === "string" ? { success: true, data: value } : wrong(path, "expected a string");
    }
}

class NumberSchema extends Schema<number> {
    check(value: unknown, path: Path): Result<number> {
        return typeof value === "number" ? { success: true, data: value } : wrong(path, "expected a number");
    }
}

class BooleanSchema extends Schema<boolean> {
    check(value: unknown, path: Path): Result<boolean> {
        return typeof value === "boolean" ? { success: true, data: value } : wrong(path, "expected a boolean");
    }
}

class LiteralSchema<V extends string | number | boolean> extends Schema<V> {
    constructor(private readonly expected: V) { super(); }

    check(value: unknown, path: Path): Result<V> {
        return value === this.expected ? { success: true, data: this.expected } : wrong(path, `expected ${JSON.stringify(this.expected)}`);
    }
}

class OptionalSchema<T> extends Schema<T | undefined> {
    constructor(private readonly inner: Schema<T>) { super(); }

    check(value: unknown, path: Path): Result<T | undefined> {
        return value === undefined ? { success: true, data: undefined } : this.inner.check(value, path);
    }
}

class NullableSchema<T> extends Schema<T | null> {
    constructor(private readonly inner: Schema<T>) { super(); }

    check(value: unknown, path: Path): Result<T | null> {
        return value === null ? { success: true, data: null } : this.inner.check(value, path);
    }
}

class DefaultSchema<T> extends Schema<T> {
    constructor(private readonly inner: Schema<T>, private readonly value: T) { super(); }

    check(value: unknown, path: Path): Result<T> {
        return value === undefined ? { success: true, data: this.value } : this.inner.check(value, path);
    }
}

class RefinedSchema<T> extends Schema<T> {
    constructor(private readonly inner: Schema<T>, private readonly test: (value: T) => boolean, private readonly message: string) { super(); }

    check(value: unknown, path: Path): Result<T> {
        const result = this.inner.check(value, path);
        return !result.success || this.test(result.data) ? result : wrong(path, this.message);
    }
}

class ArraySchema<T> extends Schema<T[]> {
    constructor(private readonly item: Schema<T>) { super(); }

    check(value: unknown, path: Path): Result<T[]> {
        if (!Array.isArray(value)) return wrong(path, "expected an array");
        const data: T[] = [];
        const issues: Issue[] = [];
        value.forEach((entry, position) => {
            const result = this.item.check(entry, [...path, position]);
            if (result.success) data.push(result.data);
            else issues.push(...result.issues);
        });
        return issues.length === 0 ? { success: true, data } : { success: false, issues };
    }
}

function isRecord(value: unknown): value is Record<string, unknown> {
    return typeof value === "object" && value !== null && !Array.isArray(value);
}

class ObjectSchema<T> extends Schema<T> {
    constructor(private readonly shape: Shape<T>) { super(); }

    check(value: unknown, path: Path): Result<T> {
        if (!isRecord(value)) return wrong(path, "expected an object");
        const data: Partial<T> = {};
        const issues: Issue[] = [];
        for (const name of Object.keys(this.shape) as (keyof T & string)[]) {
            const result = this.shape[name].check(value[name], [...path, name]);
            if (result.success) data[name] = result.data;
            else issues.push(...result.issues);
        }
        return issues.length === 0 ? { success: true, data: data as T } : { success: false, issues };
    }
}

class RecordSchema<V> extends Schema<Record<string, V>> {
    constructor(private readonly key: Schema<string>, private readonly value: Schema<V>) { super(); }

    check(value: unknown, path: Path): Result<Record<string, V>> {
        if (!isRecord(value)) return wrong(path, "expected an object");
        const data: Record<string, V> = {};
        const issues: Issue[] = [];
        for (const name of Object.keys(value)) {
            const key = this.key.check(name, [...path, name]);
            const result = this.value.check(value[name], [...path, name]);
            if (!key.success) issues.push(...key.issues);
            if (!result.success) issues.push(...result.issues);
            if (key.success && result.success) data[key.data] = result.data;
        }
        return issues.length === 0 ? { success: true, data } : { success: false, issues };
    }
}

class UnionSchema<A, B> extends Schema<A | B> {
    constructor(private readonly first: Schema<A>, private readonly second: Schema<B>) { super(); }

    check(value: unknown, path: Path): Result<A | B> {
        const first = this.first.check(value, path);
        if (first.success) return first;
        const second = this.second.check(value, path);
        return second.success ? second : wrong(path, "no member of the union accepts this value");
    }
}

class AnyOfSchema<T> extends Schema<T> {
    constructor(private readonly tries: readonly ((value: unknown, path: Path) => Result<T>)[]) { super(); }

    check(value: unknown, path: Path): Result<T> {
        for (const check of this.tries) {
            const result = check(value, path);
            if (result.success) return result;
        }
        return wrong(path, "no member of the union accepts this value");
    }
}

export function string(): Schema<string> { return new StringSchema(); }
export function number(): Schema<number> { return new NumberSchema(); }
export function boolean(): Schema<boolean> { return new BooleanSchema(); }
export function literal<const V extends string | number | boolean>(value: V): Schema<V> { return new LiteralSchema(value); }
export function array<T>(item: Schema<T>): Schema<T[]> { return new ArraySchema(item); }
export function object<T>(shape: Shape<T>): Schema<T> { return new ObjectSchema(shape); }
export function union<A, B, C = never, D = never>(members: readonly [Schema<A>, Schema<B>, Schema<C>?, Schema<D>?]): Schema<A | B | C | D> {
    const [a, b, c, d] = members;
    const tries: ((value: unknown, path: Path) => Result<A | B | C | D>)[] = [(value, path) => a.check(value, path), (value, path) => b.check(value, path)];
    if (c !== undefined) tries.push((value, path) => c.check(value, path));
    if (d !== undefined) tries.push((value, path) => d.check(value, path));
    return new AnyOfSchema(tries);
}
export function record<V>(key: Schema<string>, value: Schema<V>): Schema<Record<string, V>> { return new RecordSchema(key, value); }

/** The object with a name. */
export function named<T extends object>(value: T, name: string): T & { name: string } { return { ...value, name }; }

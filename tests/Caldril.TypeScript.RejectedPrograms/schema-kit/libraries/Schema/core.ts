export type Path = readonly (string | number)[];

export interface Issue {
  readonly path: Path;
  readonly code: "type" | "missing" | "range" | "format" | "unknown_key" | "custom";
  readonly message: string;
}

export type SafeResult<T> =
  | { readonly success: true; readonly data: T }
  | { readonly success: false; readonly issues: readonly Issue[] };

export class SchemaError extends Error {
  override readonly name = "SchemaError";
  constructor(readonly issues: readonly Issue[]) {
    super(issues.map(formatIssue).join("\n"));
  }
}

export function formatPath(path: Path): string {
  return path.reduce<string>((text, part) => (typeof part === "number" ? `${text}[${part}]` : text !== "" ? `${text}.${part}` : part), "");
}

export function formatIssue({ path, message }: Issue): string {
  return path.length > 0 ? `${formatPath(path)}: ${message}` : message;
}

/** What a check collects while it walks a value. */
export class Walk {
  readonly issues: Issue[] = [];
  constructor(readonly path: Path = [], private readonly root?: Walk) {}

  at(part: string | number): Walk {
    return new Walk([...this.path, part], this.root ?? this);
  }

  report(code: Issue["code"], message: string): undefined {
    (this.root ?? this).issues.push({ path: this.path, code, message });
    return undefined;
  }
}

export abstract class Schema<T> {
  abstract read(value: unknown, walk: Walk): T | undefined;

  get isOptional(): boolean {
    return false;
  }

  safeParse(value: unknown): SafeResult<T> {
    const walk = new Walk();
    const data = this.read(value, walk);
    return walk.issues.length === 0 ? { success: true, data: data as T } : { success: false, issues: walk.issues };
  }

  parse(value: unknown): T {
    const result = this.safeParse(value);
    if (!result.success) throw new SchemaError(result.issues);
    return result.data;
  }

  optional(): Schema<T | undefined> {
    return new OptionalSchema(this);
  }

  default(value: T): Schema<T> {
    return new DefaultSchema(this, value);
  }

  transform<U>(convert: (value: T) => U): Schema<U> {
    return new TransformSchema(this, convert);
  }

  refine(test: (value: T) => boolean, message: string): Schema<T> {
    return new RefinedSchema(this, test, message);
  }
}

export type Infer<S> = S extends Schema<infer T> ? T : never;

class OptionalSchema<T> extends Schema<T | undefined> {
  constructor(private readonly inner: Schema<T>) { super(); }
  override get isOptional() { return true; }
  read(value: unknown, walk: Walk) { return value === undefined ? undefined : this.inner.read(value, walk); }
}

class DefaultSchema<T> extends Schema<T> {
  constructor(private readonly inner: Schema<T>, private readonly value: T) { super(); }
  override get isOptional() { return true; }
  read(value: unknown, walk: Walk) { return value === undefined ? this.value : this.inner.read(value, walk); }
}

class TransformSchema<T, U> extends Schema<U> {
  constructor(private readonly inner: Schema<T>, private readonly convert: (value: T) => U) { super(); }
  read(value: unknown, walk: Walk): U | undefined {
    const before = walk.issues.length;
    const read = this.inner.read(value, walk);
    return walk.issues.length > before || read === undefined ? undefined : this.convert(read);
  }
}

class RefinedSchema<T> extends Schema<T> {
  constructor(private readonly inner: Schema<T>, private readonly test: (value: T) => boolean, private readonly message: string) { super(); }
  read(value: unknown, walk: Walk): T | undefined {
    const read = this.inner.read(value, walk);
    if (read !== undefined && !this.test(read)) return walk.report("custom", this.message);
    return read;
  }
}

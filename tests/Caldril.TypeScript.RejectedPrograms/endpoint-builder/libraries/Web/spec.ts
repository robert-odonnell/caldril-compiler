export interface Field<T> {
  readonly name: string;
  parse(raw: string | undefined): { ok: true; value: T } | { ok: false; reason: string };
}

export type Spec = Record<string, Field<unknown>>;
export type Values<S extends Spec> = { [K in keyof S]: S[K] extends Field<infer T> ? T : never };

export const text: Field<string> = {
  name: "text",
  parse: raw => (raw === undefined || raw === "" ? { ok: false, reason: "is required" } : { ok: true, value: raw }),
};

export const integer: Field<number> = {
  name: "integer",
  parse(raw) {
    const value = Number(raw);
    return raw !== undefined && Number.isInteger(value) ? { ok: true, value } : { ok: false, reason: `is not an integer: ${raw}` };
  },
};

export function withDefault<T>(field: Field<T>, fallback: T): Field<T> {
  return { name: `${field.name}?`, parse: raw => (raw === undefined ? { ok: true, value: fallback } : field.parse(raw)) };
}

export function optional<T>(field: Field<T>): Field<T | undefined> {
  return { name: `${field.name}?`, parse: raw => (raw === undefined ? { ok: true, value: undefined } : field.parse(raw)) };
}

export function oneOf<const T extends string>(...allowed: readonly T[]): Field<T> {
  return {
    name: allowed.join("|"),
    parse(raw) {
      const found = allowed.find(item => item === raw);
      return found !== undefined ? { ok: true, value: found } : { ok: false, reason: `must be one of ${allowed.join(", ")}` };
    },
  };
}

export function readSpec<S extends Spec>(spec: S, source: Readonly<Record<string, string>>): { values?: Values<S>; errors: string[] } {
  const values: Record<string, unknown> = {};
  const errors: string[] = [];
  for (const [name, field] of Object.entries(spec)) {
    const result = field.parse(source[name]);
    if (result.ok) values[name] = result.value;
    else errors.push(`${name} ${result.reason}`);
  }
  return errors.length > 0 ? { errors } : { values: values as Values<S>, errors };
}

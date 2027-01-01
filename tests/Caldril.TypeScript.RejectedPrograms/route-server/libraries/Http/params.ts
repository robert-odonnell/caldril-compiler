export interface Param<T> {
  readonly name: string;
  parse(text: string): T | undefined;
}

export const int = (name: string): Param<number> => ({
  name,
  parse: text => (/^\d+$/.test(text) ? Number(text) : undefined),
});

export const text = (name: string): Param<string> => ({ name, parse: value => decodeURIComponent(value) });

export function oneOf<const T extends string>(name: string, ...values: readonly T[]): Param<T> {
  return { name, parse: value => values.find(v => v === value) };
}

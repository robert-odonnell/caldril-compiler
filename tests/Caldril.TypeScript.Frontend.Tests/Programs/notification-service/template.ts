type Holes<T extends string> = T extends `${string}{${infer Name}}${infer Rest}` ? Name | Holes<Rest> : never;
export type Data<T extends string> = { readonly [K in Holes<T>]: string | number };

export interface Template<T extends string> {
  readonly subject: string;
  render(data: Data<T>): string;
}

export function template<const T extends string>(subject: string, text: T): Template<T> {
  return {
    subject,
    render: data => text.replace(/\{(\w+)\}/g, (_, name: string) => String((data as Record<string, string | number>)[name] ?? `{${name}}`)),
  };
}

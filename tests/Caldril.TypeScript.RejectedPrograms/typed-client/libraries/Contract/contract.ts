export type Verb = "GET" | "POST" | "DELETE";

export interface Codec<T> {
  encode(value: T): unknown;
  decode(raw: unknown): T;
}

export interface RouteSpec<Input, Output> {
  readonly verb: Verb;
  readonly path: (input: Input) => string;
  readonly body?: (input: Input) => unknown;
  readonly output: Codec<Output>;
}

export type Contract = Record<string, RouteSpec<any, any>>;

export const route = <Input, Output>(spec: RouteSpec<Input, Output>): RouteSpec<Input, Output> => spec;

export type InputOf<R> = R extends RouteSpec<infer I, any> ? I : never;
export type OutputOf<R> = R extends RouteSpec<any, infer O> ? O : never;

/** A function for each route: one without an input takes no argument. */
export type Client<C extends Contract> = {
  readonly [K in keyof C]: InputOf<C[K]> extends void ? () => Promise<OutputOf<C[K]>> : (input: InputOf<C[K]>) => Promise<OutputOf<C[K]>>;
};

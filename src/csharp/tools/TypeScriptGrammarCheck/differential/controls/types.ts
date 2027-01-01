// Type-level grouping: conditional types, `infer`, operators, and closers that end inside `>>`.
type F1 = (x: number) => string[];
type T1<U> = U extends string ? keyof U : U[] | number;
type T2<F> = F extends (...a: never[]) => infer R ? R : never;
type T3<T> = T extends [infer U extends string] ? U : never;
type T4<T> = T extends infer U extends string ? U : never;
type T5<T> = T extends (infer U extends string ? 1 : 0) ? U : never;
type T6<T> = T extends Array<infer E> ? E extends string ? 1 : 2 : never;
type T7 = X<T extends Y<Z> ? 1 : 2>;
type T8<T> = T extends X<infer U extends Y<Z>> ? U : never;
type T9<T> = T extends X<Y<infer U extends Z<W>>> ? U : never;
type T10<T> = T extends `${infer N extends number}` ? N : never;
type T11<T> = T extends [infer H extends string, ...infer R extends unknown[]] ? [H, R] : never;
type T12<T> = T extends new (...a: any[]) => infer I ? I : never;
type T13<T> = T extends abstract new () => infer I ? I : never;
type T14<T> = T extends keyof infer K extends object ? K : never;
type T15<T> = T extends A | infer U extends B ? U : never;
type T16<T> = T extends () => infer R extends string ? 1 : 2 ? 3 : 4;
type T17<T extends A<B>= C> = T;
type T18 = T extends U ? X : T extends V ? Y : Z;
type T19<T> = T extends X<infer U extends Y<Z> ? 1 : 2> ? U : never;
type T20 = readonly string[] | A & B[][0] | unique symbol;
interface E1<out A, in out B> { a: A; b(x: B): void; get c(): A; }

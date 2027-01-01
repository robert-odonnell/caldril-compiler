// The TypeScript profile's library declarations (engineering/typescript-evolution/phase-3/
// 03-profile.html section 6). The new compiler loads this file into the checker in place of
// TypeScript's own lib files. It declares the supported operations and the names for
// which lowering supplies a specific profile diagnostic.

// A name of the standard library that is not here is TypeScript's own error: @caldril-difference TSD-098

// ---- The global types the checker resolves when it starts ---------------------------------
// The checker looks these up by name (the global Object, Function, array and primitive
// wrapper types), and TypeScript reports a program without them. Their members are what a
// value of the type offers: those lowering supports are declared in the runtime library's sections
// below (interfaces merge), and nothing else is.

// Utility type definitions adapted from Microsoft's TypeScript lib.es5.d.ts (Apache-2.0).
type Record<K extends keyof any, T> = { [P in K]: T };
type Partial<T> = { [P in keyof T]?: T[P] };
type Required<T> = { [P in keyof T]-?: T[P] };
type Readonly<T> = { readonly [P in keyof T]: T[P] };
type Pick<T, K extends keyof T> = { [P in K]: T[P] };
type Extract<T, U> = T extends U ? T : never;
type Exclude<T, U> = T extends U ? never : T;
type PropertyKey = string | number | symbol;
type Omit<T, K extends keyof any> = Pick<T, Exclude<keyof T, K>>;
type ReturnType<T extends (...args: any) => any> = T extends (...args: any) => infer R ? R : never;
type Parameters<T extends (...args: any) => any> = T extends (...args: infer P) => any ? P : never;
type ConstructorParameters<T extends abstract new (...args: any) => any> = T extends abstract new (...args: infer P) => any ? P : never;
type InstanceType<T extends abstract new (...args: any) => any> = T extends abstract new (...args: any) => infer R ? R : never;
type Uppercase<S extends string> = intrinsic;
type Lowercase<S extends string> = intrinsic;
type Capitalize<S extends string> = intrinsic;
type Uncapitalize<S extends string> = intrinsic;
type NoInfer<T> = intrinsic;
type Awaited<T> = T extends null | undefined ? T :
    T extends object & { then(onfulfilled: infer F, ...args: infer _): any } ?
        F extends ((value: infer V, ...args: infer _) => any) ? Awaited<V> : never :
    T;
type NonNullable<T> = T & {};

interface Object {}
interface ObjectConstructor {
    groupBy<T>(items: readonly T[], key: (item: T, index: number) => string): Record<string, T[] | undefined>;
    fromEntries<V>(entries: Iterable<readonly [string, V]>): Record<string, V>;
    // An object with declared members, whose type has no index signature (`{}` written there is an empty dictionary). The last signature of each takes what the profile
    // refuses, so that its refusal is the one error. Each value has the type of one of them, `undefined` for
    // an optional one included.
    // An enum of numbers has the names by value too (TS-ENUM-005(8)), so it is listed as a dictionary: it alone has text under every number and no such key.
    /** @caldril-difference TSD-057 */
    entries<T extends object>(value: [keyof T] extends [never] ? never : string extends keyof T ? never : [keyof T & number] extends [never] ? T extends { readonly [value: number]: string } ? T extends { readonly [value: number]: never } ? T : never : T : T): [string, T[keyof T]][];
    entries<V>(dictionary: Readonly<Record<string, V>>): [string, V][];
    entries(refused: object): [string, unknown][];
    /** @caldril-difference TSD-057 */
    keys<T extends object>(value: [keyof T] extends [never] ? never : string extends keyof T ? never : T): string[];
    /** @caldril-difference TSD-053 */
    keys<V>(dictionary: Readonly<Record<string, V>>): string[];
    keys(refused: object): string[];
    /** @caldril-difference TSD-057 */
    values<T extends object>(value: [keyof T] extends [never] ? never : string extends keyof T ? never : [keyof T & number] extends [never] ? T extends { readonly [value: number]: string } ? T extends { readonly [value: number]: never } ? T : never : T : T): T[keyof T][];
    values<V>(dictionary: Readonly<Record<string, V>>): V[];
    values(refused: object): unknown[];
    /** @caldril-difference TSD-053 */
    hasOwn<V>(dictionary: Readonly<Record<string, V>>, key: string): boolean;
    is(left: number, right: number): boolean;
    is(left: unknown, right: unknown): boolean;
}
declare var Object: ObjectConstructor;

// TypeScript's own members, so that the checker tells a function from any other object. The profile
// has no reflection on functions and binds no `this`: using one is refused (function-member).
interface Function {
    apply(this: Function, thisArg: any, argArray?: any): any;
    call(this: Function, thisArg: any, ...argArray: any[]): any;
    bind(this: Function, thisArg: any, ...argArray: any[]): any;
    toString(): string;
    prototype: any;
    readonly length: number;
    readonly name: string;
    arguments: any;
    caller: Function;
}

type ThisParameterType<T> = T extends (this: infer U, ...args: never) => any ? U : unknown;
type OmitThisParameter<T> = unknown extends ThisParameterType<T> ? T : T extends (...args: infer A) => infer R ? (...args: A) => R : T;

interface CallableFunction extends Function {
    apply<T, R>(this: (this: T) => R, thisArg: T): R;
    apply<T, A extends any[], R>(this: (this: T, ...args: A) => R, thisArg: T, args: A): R;
    call<T, A extends any[], R>(this: (this: T, ...args: A) => R, thisArg: T, ...args: A): R;
    bind<T>(this: T, thisArg: ThisParameterType<T>): OmitThisParameter<T>;
    bind<T, A extends any[], B extends any[], R>(this: (this: T, ...args: [...A, ...B]) => R, thisArg: T, ...args: A): (...args: B) => R;
}

interface NewableFunction extends Function {
    apply<T>(this: new () => T, thisArg: T): void;
    apply<T, A extends any[]>(this: new (...args: A) => T, thisArg: T, args: A): void;
    call<T, A extends any[]>(this: new (...args: A) => T, thisArg: T, ...args: A): void;
    bind<T>(this: T, thisArg: any): T;
    bind<A extends any[], B extends any[], R>(this: new (...args: [...A, ...B]) => R, thisArg: any, ...args: A): new (...args: B) => R;
}

interface IArguments {}

interface Boolean {}
type BooleanConversion = (value: unknown) => boolean;
interface BooleanConstructor extends BooleanConversion {}
declare var Boolean: BooleanConstructor;

interface Number {
    toString(radix?: number): string;
    toFixed(digits?: number): string;
    /** @caldril-difference TSD-011 */
    toExponential(digits: number): string;
    /** @caldril-difference TSD-011 */
    toPrecision(digits: number): string;
}

interface String {}

// 03-profile.html section 6. Fixed buffers and independently bounded views.
declare class ArrayBuffer {
    private readonly __ArrayBuffer: never;
    constructor(length?: number, options?: { maxByteLength: number });
    readonly byteLength: number;
    slice(start?: number, end?: number): ArrayBuffer;
    readonly resizable: boolean;
    readonly maxByteLength: number;
    resize(newByteLength: number): void;
    transfer(newByteLength?: number): ArrayBuffer;
    transferToFixedLength(newByteLength?: number): ArrayBuffer;
}

interface ArrayLike<T> {
    readonly length: number;
    readonly [index: number]: T;
}

interface ProfileTypedArray<T, A> {
    readonly BYTES_PER_ELEMENT: number;
    readonly length: number;
    readonly byteLength: number;
    readonly byteOffset: number;
    readonly buffer: ArrayBuffer;
    [index: number]: T;
    [Symbol.iterator](): ArrayIterator<T>;
    keys(): ArrayIterator<number>;
    values(): ArrayIterator<T>;
    entries(): ArrayIterator<[number, T]>;
    at(index: number): T | undefined;
    subarray(begin?: number, end?: number): A;
    slice(start?: number, end?: number): A;
    set(source: ArrayLike<T>, offset?: number): void;
    fill(value: T, start?: number, end?: number): A;
    copyWithin(target: number, start: number, end?: number): A;
    reverse(): A;
    toReversed(): A;
    sort(compareFn?: (a: T, b: T) => number): A;
    toSorted(compareFn?: (a: T, b: T) => number): A;
    with(index: number, value: T): A;
    includes(searchElement: T, fromIndex?: number): boolean;
    indexOf(searchElement: T, fromIndex?: number): number;
    lastIndexOf(searchElement: T, fromIndex?: number): number;
    join(separator?: string): string;
    toLocaleString(): string;
    forEach(callback: (value: T, index: number, array: A) => void, thisArg?: unknown): void;
    map(callback: (value: T, index: number, array: A) => T, thisArg?: unknown): A;
    filter(predicate: (value: T, index: number, array: A) => unknown, thisArg?: unknown): A;
    some(predicate: (value: T, index: number, array: A) => unknown, thisArg?: unknown): boolean;
    every(predicate: (value: T, index: number, array: A) => unknown, thisArg?: unknown): boolean;
    findIndex(predicate: (value: T, index: number, array: A) => unknown, thisArg?: unknown): number;
    findLastIndex(predicate: (value: T, index: number, array: A) => unknown, thisArg?: unknown): number;
    find(predicate: (value: T, index: number, array: A) => unknown, thisArg?: unknown): T | undefined;
    findLast(predicate: (value: T, index: number, array: A) => unknown, thisArg?: unknown): T | undefined;
    reduce(callback: (accumulator: T, value: T, index: number, array: A) => T): T;
    reduce<U>(callback: (accumulator: U, value: T, index: number, array: A) => U, initialValue: U): U;
    reduceRight(callback: (accumulator: T, value: T, index: number, array: A) => T): T;
    reduceRight<U>(callback: (accumulator: U, value: T, index: number, array: A) => U, initialValue: U): U;
}

interface Int8Array extends ProfileTypedArray<number, Int8Array> {}
declare class Int8Array {
    private readonly __Int8Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<number> | Iterable<number>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<number> | Iterable<number>, mapfn?: (value: number, index: number) => number, thisArg?: unknown): Int8Array;
    static of(...items: number[]): Int8Array;
}

interface Uint8Array extends ProfileTypedArray<number, Uint8Array> {}
declare class Uint8Array {
    private readonly __Uint8Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<number> | Iterable<number>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<number> | Iterable<number>, mapfn?: (value: number, index: number) => number, thisArg?: unknown): Uint8Array;
    static of(...items: number[]): Uint8Array;
}

interface Uint8ClampedArray extends ProfileTypedArray<number, Uint8ClampedArray> {}
declare class Uint8ClampedArray {
    private readonly __Uint8ClampedArray: never;
    constructor(length?: number);
    constructor(source: ArrayLike<number> | Iterable<number>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<number> | Iterable<number>, mapfn?: (value: number, index: number) => number, thisArg?: unknown): Uint8ClampedArray;
    static of(...items: number[]): Uint8ClampedArray;
}

interface Int16Array extends ProfileTypedArray<number, Int16Array> {}
declare class Int16Array {
    private readonly __Int16Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<number> | Iterable<number>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<number> | Iterable<number>, mapfn?: (value: number, index: number) => number, thisArg?: unknown): Int16Array;
    static of(...items: number[]): Int16Array;
}

interface Uint16Array extends ProfileTypedArray<number, Uint16Array> {}
declare class Uint16Array {
    private readonly __Uint16Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<number> | Iterable<number>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<number> | Iterable<number>, mapfn?: (value: number, index: number) => number, thisArg?: unknown): Uint16Array;
    static of(...items: number[]): Uint16Array;
}

interface Int32Array extends ProfileTypedArray<number, Int32Array> {}
declare class Int32Array {
    private readonly __Int32Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<number> | Iterable<number>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<number> | Iterable<number>, mapfn?: (value: number, index: number) => number, thisArg?: unknown): Int32Array;
    static of(...items: number[]): Int32Array;
}

interface Uint32Array extends ProfileTypedArray<number, Uint32Array> {}
declare class Uint32Array {
    private readonly __Uint32Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<number> | Iterable<number>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<never> & { [Symbol.iterator]?: never }, mapfn: (value: undefined, index: number) => number, thisArg?: unknown): Uint32Array;
    static from(source: ArrayLike<number> | Iterable<number>, mapfn?: (value: number, index: number) => number, thisArg?: unknown): Uint32Array;
    static of(...items: number[]): Uint32Array;
}

interface Float32Array extends ProfileTypedArray<number, Float32Array> {}
declare class Float32Array {
    private readonly __Float32Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<number> | Iterable<number>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<number> | Iterable<number>, mapfn?: (value: number, index: number) => number, thisArg?: unknown): Float32Array;
    static of(...items: number[]): Float32Array;
}

interface Float64Array extends ProfileTypedArray<number, Float64Array> {}
declare class Float64Array {
    private readonly __Float64Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<number> | Iterable<number>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<number> | Iterable<number>, mapfn?: (value: number, index: number) => number, thisArg?: unknown): Float64Array;
    static of(...items: number[]): Float64Array;
}

interface BigInt64Array extends ProfileTypedArray<bigint, BigInt64Array> {}
declare class BigInt64Array {
    private readonly __BigInt64Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<bigint> | Iterable<bigint>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<bigint> | Iterable<bigint>, mapfn?: (value: bigint, index: number) => bigint, thisArg?: unknown): BigInt64Array;
    static of(...items: bigint[]): BigInt64Array;
}

interface BigUint64Array extends ProfileTypedArray<bigint, BigUint64Array> {}
declare class BigUint64Array {
    private readonly __BigUint64Array: never;
    constructor(length?: number);
    constructor(source: ArrayLike<bigint> | Iterable<bigint>);
    constructor(buffer: ArrayBuffer, byteOffset?: number, length?: number);
    static readonly BYTES_PER_ELEMENT: number;
    static from(source: ArrayLike<bigint> | Iterable<bigint>, mapfn?: (value: bigint, index: number) => bigint, thisArg?: unknown): BigUint64Array;
    static of(...items: bigint[]): BigUint64Array;
}

declare class DataView {
    private readonly __DataView: never;
    constructor(buffer: ArrayBuffer, byteOffset?: number, byteLength?: number);
    readonly byteLength: number;
    readonly byteOffset: number;
    readonly buffer: ArrayBuffer;
    getInt8(byteOffset: number): number;
    setInt8(byteOffset: number, value: number): void;
    getUint8(byteOffset: number): number;
    setUint8(byteOffset: number, value: number): void;
    getInt16(byteOffset: number, littleEndian?: boolean): number;
    setInt16(byteOffset: number, value: number, littleEndian?: boolean): void;
    getUint16(byteOffset: number, littleEndian?: boolean): number;
    setUint16(byteOffset: number, value: number, littleEndian?: boolean): void;
    getInt32(byteOffset: number, littleEndian?: boolean): number;
    setInt32(byteOffset: number, value: number, littleEndian?: boolean): void;
    getUint32(byteOffset: number, littleEndian?: boolean): number;
    setUint32(byteOffset: number, value: number, littleEndian?: boolean): void;
    getFloat32(byteOffset: number, littleEndian?: boolean): number;
    setFloat32(byteOffset: number, value: number, littleEndian?: boolean): void;
    getFloat64(byteOffset: number, littleEndian?: boolean): number;
    setFloat64(byteOffset: number, value: number, littleEndian?: boolean): void;
    getBigInt64(byteOffset: number, littleEndian?: boolean): bigint;
    setBigInt64(byteOffset: number, value: bigint, littleEndian?: boolean): void;
    getBigUint64(byteOffset: number, littleEndian?: boolean): bigint;
    setBigUint64(byteOffset: number, value: bigint, littleEndian?: boolean): void;
}

type ArrayBufferLike = ArrayBuffer;
type ArrayBufferView = Int8Array | Uint8Array | Uint8ClampedArray | Int16Array | Uint16Array | Int32Array | Uint32Array |
    Float32Array | Float64Array | BigInt64Array | BigUint64Array | DataView;

// spec: 03-profile.html §5, §7 Q5. An explicit UTC instant.
declare class Date {
    private readonly __date: never;
    constructor(value: number | string);
    static parse(text: string): number;
    static UTC(year: number, month?: number, day?: number, hours?: number, minutes?: number, seconds?: number, ms?: number): number;
    valueOf(): number;
    getTime(): number;
    toISOString(): string;
    getUTCFullYear(): number;
    getUTCMonth(): number;
    getUTCDate(): number;
    getUTCDay(): number;
    getUTCHours(): number;
    getUTCMinutes(): number;
    getUTCSeconds(): number;
    getUTCMilliseconds(): number;
}

// INTRINSIC-014. Global and sticky matches update lastIndex.
declare class RegExp {
    private readonly __regexp: never;
    lastIndex: number;
    readonly hasIndices: boolean;
    constructor(pattern: string, flags?: string);
    readonly source: string;
    readonly flags: string;
    readonly global: boolean;
    readonly ignoreCase: boolean;
    readonly multiline: boolean;
    readonly dotAll: boolean;
    readonly unicode: boolean;
    readonly sticky: boolean;
    test(text: string): boolean;
    exec(text: string): RegExpExecArray | null;
    toString(): string;
}

interface RegExpStringIterator<T> {
    next(): GeneratorResult<T, undefined>;
    [Symbol.iterator](): RegExpStringIterator<T>;
}

type RegExpGroups = { [name: string]: string | undefined };
// A match is an array of its captures, or with g of every matched text. Reading a group that took no
// part traps. at(index) and a named group give undefined for it.
/** @caldril-difference TSD-083 */
interface RegExpMatchArray extends Array<string> {}
declare class RegExpMatchArray {
    private constructor();
    private readonly __match: never;
    0: string;
    readonly index: number;
    readonly input: string;
    readonly groups: RegExpGroups | undefined;
}
type RegExpExecArray = RegExpMatchArray;

interface Array<T> {}

// Each statically requested level removes one array layer.
// Rows of known types leave the elements of each, `{ a: number } | { a: number; b: string }`, where inferring one element type
// from them keeps the first alone. Rows of a type parameter are read at its constraint, by the overload after it.
type ProfileKnownRow<A> = A extends readonly unknown[] ? unknown : never;
type ProfileFlatElement<T, D extends number, Level extends unknown[] = []> =
    Level["length"] extends D ? T : T extends readonly (infer E)[] ? ProfileFlatElement<E, D, [...Level, unknown]> : T;

// TypeScript profile section 5, JSON.
/** @caldril-difference TSD-060 */
type JsonValue = null | boolean | number | string | JsonValue[] | JsonObject;
// JSON has no undefined: a read of a missing member gives it, and storing it removes the member.
interface JsonObject { [key: string]: JsonValue | undefined; }
interface JsonGlobal {
    parse(text: string): JsonValue;
    stringify(value: unknown): string;
    /** Writes only the members with these names, in their order, at every depth, and each member on a line of its own. */
    stringify(value: unknown, names: readonly string[] | null | undefined, space?: string | number): string;
}
declare var JSON: JsonGlobal;

interface ArrayConstructor {
    new<T>(): T[];
    new<T>(length: number): T[];
    of<T>(...items: T[]): T[];
    from<T>(items: Iterable<T>): T[];
    from<T, U>(items: Iterable<T>, map: (value: T, index: number) => U, thisArg?: unknown): U[];
    from<U>(items: { length: number }, map: (value: undefined, index: number) => U, thisArg?: unknown): U[];
    /** @caldril-difference TSD-041 */
    isArray(value: unknown): value is readonly unknown[];
}

declare var Array: ArrayConstructor;

// `readonly T[]`. Declared so that the checker tells a readonly array from a writable one: the
// profile refuses viewing a `T[]` as a `readonly U[]` of another element type.
interface ReadonlyArray<T> {}

interface TemplateStringsArray extends ReadonlyArray<string> {
    readonly raw: readonly string[];
}

// The type of an async function's result (03-profile.md section 5, Async). Reactions run on
// fresh tasks.
// A checker-only unique symbol associates a result type with a task, so an unrelated object
// that has the methods is not a task.
declare const profileTaskResult: unique symbol;
interface Promise<out T> {
    readonly [profileTaskResult]: T;
    then<U = T, V = never>(onfulfilled?: ((value: T) => U | PromiseLike<U>) | null,
        onrejected?: ((reason: unknown) => V | PromiseLike<V>) | null): Promise<U | V>;
    /** @caldril-difference TSD-072 */
    catch<V = never>(onrejected?: ((reason: unknown) => V | PromiseLike<V>) | null): Promise<T | V>;
    finally(onfinally?: (() => unknown) | null): Promise<T>;
}

// The contextual type of a value an async function returns is `T | PromiseLike<T>`. The checker infers a
// call's result from it through `then`, so the member is TypeScript's own (lib.es5.d.ts).
/** @caldril-difference TSD-070 */
interface PromiseLike<out T> {
    then<U = T, V = never>(onfulfilled?: ((value: T) => U | PromiseLike<U>) | null,
        onrejected?: ((reason: any) => V | PromiseLike<V>) | null): PromiseLike<U | V>;
}

// Task creation and ordered joins use the profile scheduler (section 6).
interface PromiseFulfilledResult<T> { status: "fulfilled"; value: T; }
/** @caldril-difference TSD-072 */
interface PromiseRejectedResult { status: "rejected"; reason: unknown; }
type PromiseSettledResult<T> = PromiseFulfilledResult<T> | PromiseRejectedResult;
// A promise with the functions that settle it. They are the ones that an executor is given.
interface PromiseWithResolvers<T> {
    promise: Promise<T>;
    resolve: (value: T | Promise<T>) => void;
    reject: (reason: object) => void;
}

interface PromiseConstructor {
    reject<T = never>(reason?: unknown): Promise<T>;
    race<T extends readonly unknown[] | []>(values: T): Promise<Awaited<T[number]>>;
    race<T>(values: Iterable<T | Promise<T>> | readonly (T | Promise<T>)[]): Promise<Awaited<T>>;
    any<T extends readonly unknown[] | []>(values: T): Promise<Awaited<T[number]>>;
    any<T>(values: Iterable<T | Promise<T>> | readonly (T | Promise<T>)[]): Promise<Awaited<T>>;
    allSettled<T extends readonly unknown[] | []>(values: T): Promise<{ -readonly [P in keyof T]: PromiseSettledResult<Awaited<T[P]>> }>;
    allSettled<T>(values: Iterable<T | Promise<T>> | readonly (T | Promise<T>)[]): Promise<PromiseSettledResult<Awaited<T>>[]>;
    new<T>(executor: (resolve: (value: T | Promise<T>) => void, reject: (reason: object) => void) => void): Promise<T>;
    withResolvers<T>(): PromiseWithResolvers<T>;
    resolve(): Promise<void>;
    resolve<T>(value: T): Promise<Awaited<T>>;
    resolve<T>(value: T | Promise<T>): Promise<Awaited<T>>;
    all<T extends readonly unknown[] | []>(values: T): Promise<{ -readonly [P in keyof T]: Awaited<T[P]> }>;
    all<T>(values: Iterable<T | Promise<T>>): Promise<Awaited<T>[]>;
}

declare var Promise: PromiseConstructor;

// ---- console: the program's text output -----------------------------------------------------
// Our own small declaration, not the DOM library's. Each method takes any values; lowering
// supports one number, boolean or string argument to `log`, printed on its own line.

interface Console {
    log(...data: unknown[]): void;
    error(...data: unknown[]): void;
}

declare var console: Console;

// ---- Error: what a program throws and catches -----------------------------------------------
// The profile's errors (03-profile.md P-3; 07-exceptions.md, 15-lowering-
// exceptions-and-statements.md). An error is an object: `throw x` throws x itself, and
// `catch (e)` receives that very object, as `unknown`, so `instanceof`, a subclass's fields,
// `e.name` and `e === x` work. An Error, an object of a class derived from it, or an object of
// any other class of the program is thrown; nothing else is. A class, so that `new` is the only way to make one (calling `Error(m)` is an error)
// and `instanceof` narrows. The constructor sets `message` ("" without one) and `name` (the
// class's own name, "Error", "RangeError", "TypeError" or "SyntaxError"); a subclass may set its own `name`.
// The optional cause is carried as unknown. `toString()` is the error's text, which a template
// literal and String(e) write: the name, ": " and the message, or the name alone when the
// message is empty, or the message alone when the name is (03-profile.md section 10). A subclass
// may override it.

interface ErrorOptions { cause?: unknown; }

declare class Error {
    cause?: unknown;
    constructor(message?: string, options?: ErrorOptions);
    name: string;
    message: string;
    toString(): string;
}

// The runtime library's failures for bad input (03-profile.md Q6/P-4): `"x".repeat(-1)` throws
// a RangeError, `[].reduce(f)` a TypeError, each with JavaScript's message.
declare class RangeError extends Error {
    constructor(message?: string, options?: ErrorOptions);
}

declare class TypeError extends Error {
    constructor(message?: string, options?: ErrorOptions);
}

declare class SuppressedError extends Error {
    error: unknown;
    suppressed: unknown;
    constructor(error: unknown, suppressed: unknown, message?: string);
}

declare class AggregateError extends Error {
    /** @caldril-difference TSD-072 */
    errors: unknown[];
    constructor(errors: readonly unknown[], message?: string, options?: ErrorOptions);
}

declare class URIError extends Error {
    constructor(message?: string, options?: ErrorOptions);
}

declare class SyntaxError extends Error {
    constructor(message?: string, options?: ErrorOptions);
}

// ---- The runtime library: arrays, strings, Math and Number ------------------------------------
// phase-3/19-runtime-library-start.md. Each member is lowered to the runtime library's helpers
// (Caldril.TypeScript.Runtime) or to a VM primitive; the note's binding list names each one. Only what is
// lowered is declared, with the profile's semantics (03-profile.md section 5), which differ from
// JavaScript's where the comments say so. Optional parameters behave as in JavaScript.

// A raw VM array, dense and of one element type. Indices count from 0; a read or write outside
// 0 <= index < length, or at an index that is not an integer, traps (profile Q2): the element type
// stays T: @caldril-difference TSD-004
// at(i) is the read that gives undefined outside (phase-3/14, item 16).
interface Array<T> {
    // Assigning n <= length truncates the array in place, as JavaScript's does; a length beyond
    // the current one traps, since arrays are dense: append with push (phase-3/14, item 18).
    length: number;
    [index: number]: T;
    // Counts from the end for a negative index; undefined outside the array.
    at(index: number): T | undefined;
    // Appends in place; the new length.
    push(...items: T[]): number;
    // Removes and returns the last element, or the first; undefined for an empty array.
    pop(): T | undefined;
    shift(): T | undefined;
    unshift(...items: T[]): number;
    reverse(): this;
    copyWithin(target: number, start: number, end?: number): this;
    splice(start: number, deleteCount?: number, ...items: T[]): T[];
    fill(value: T, start?: number, end?: number): this;
    toReversed(): T[];
    toSorted(compareFn?: (a: T, b: T) => number): T[];
    toSpliced(): T[];
    toSpliced(start: number, deleteCount?: number, ...items: T[]): T[];
    with(index: number, value: T): T[];
    slice(start?: number, end?: number): T[];
    /** @caldril-difference TSD-037 */
    concat(...items: (readonly T[])[]): T[];
    concat(item: T): T[];
    // SameValueZero: NaN is found.
    includes(searchElement: T, fromIndex?: number): boolean;
    // Strict equality: NaN is never found.
    indexOf(searchElement: T, fromIndex?: number): number;
    lastIndexOf(searchElement: T, fromIndex?: number): number;
    // Elements that are numbers, strings or booleans; their text as String(x) gives it.
    join(separator?: string): string;
    // The callbacks take the element, its index and the array, or fewer of them.
    forEach(callbackfn: (value: T, index: number, array: T[]) => void, thisArg?: unknown): void;
    map<U>(callbackfn: (value: T, index: number, array: T[]) => U, thisArg?: unknown): U[];
    filter<S extends T>(predicate: (value: T, index: number, array: T[]) => value is S, thisArg?: unknown): S[];
    filter(predicate: (value: T, index: number, array: T[]) => unknown, thisArg?: unknown): T[];
    some(predicate: (value: T, index: number, array: T[]) => unknown, thisArg?: unknown): boolean;
    /** @caldril-difference TSD-038 */
    every(predicate: (value: T, index: number, array: T[]) => unknown, thisArg?: unknown): boolean;
    findIndex(predicate: (value: T, index: number, array: T[]) => unknown, thisArg?: unknown): number;
    findLastIndex(predicate: (value: T, index: number, array: T[]) => unknown, thisArg?: unknown): number;
    find<S extends T>(predicate: (value: T, index: number, array: T[]) => value is S, thisArg?: unknown): S | undefined;
    find(predicate: (value: T, index: number, array: T[]) => unknown, thisArg?: unknown): T | undefined;
    findLast<S extends T>(predicate: (value: T, index: number, array: T[]) => value is S, thisArg?: unknown): S | undefined;
    findLast(predicate: (value: T, index: number, array: T[]) => unknown, thisArg?: unknown): T | undefined;
    // A primitive constraint proves the result even while T is still open.
    flat(this: readonly (string | number | boolean)[], depth?: number): T[];
    flat<A extends readonly unknown[]>(this: readonly A[] & ProfileKnownRow<A>, depth?: 1): A[number][];
    flat<U>(this: readonly (readonly U[])[], depth?: 1): U[];
    flat<D extends number = 1>(depth?: D): ProfileFlatElement<T, D>[];
    flatMap<U>(callback: (value: T, index: number, array: T[]) => U | readonly U[], thisArg?: unknown): U[];
    // Without an initial value an empty array fails with a TypeError, as in JavaScript.
    reduce(callbackfn: (previousValue: T, currentValue: T, currentIndex: number, array: T[]) => T): T;
    reduce(callbackfn: (previousValue: T, currentValue: T, currentIndex: number, array: T[]) => T, initialValue: T): T;
    reduce<U>(callbackfn: (previousValue: U, currentValue: T, currentIndex: number, array: T[]) => U, initialValue: U): U;
    reduceRight(callbackfn: (previousValue: T, currentValue: T, currentIndex: number, array: T[]) => T): T;
    reduceRight(callbackfn: (previousValue: T, currentValue: T, currentIndex: number, array: T[]) => T, initialValue: T): T;
    reduceRight<U>(callbackfn: (previousValue: U, currentValue: T, currentIndex: number, array: T[]) => U, initialValue: U): U;
    // Stable, in place; returns the array. Without a comparator, numbers, strings and booleans
    // are ordered by their text, compared by code point (JavaScript compares UTF-16 units).
    sort(compareFn?: (a: T, b: T) => number): this;
}

// readonly T[]: the same VM array, through a view without the members that change it. Without
// this declaration the checker would read `readonly T[]` as a writable T[].
interface ReadonlyArray<T> {
    readonly length: number;
    readonly [index: number]: T;
    at(index: number): T | undefined;
    toReversed(): T[];
    toSorted(compareFn?: (a: T, b: T) => number): T[];
    toSpliced(): T[];
    toSpliced(start: number, deleteCount?: number, ...items: T[]): T[];
    with(index: number, value: T): T[];
    slice(start?: number, end?: number): T[];
    /** @caldril-difference TSD-037 */
    concat(...items: (readonly T[])[]): T[];
    concat(item: T): T[];
    includes(searchElement: T, fromIndex?: number): boolean;
    indexOf(searchElement: T, fromIndex?: number): number;
    lastIndexOf(searchElement: T, fromIndex?: number): number;
    join(separator?: string): string;
    forEach(callbackfn: (value: T, index: number, array: readonly T[]) => void, thisArg?: unknown): void;
    map<U>(callbackfn: (value: T, index: number, array: readonly T[]) => U, thisArg?: unknown): U[];
    filter<S extends T>(predicate: (value: T, index: number, array: readonly T[]) => value is S, thisArg?: unknown): S[];
    filter(predicate: (value: T, index: number, array: readonly T[]) => unknown, thisArg?: unknown): T[];
    some(predicate: (value: T, index: number, array: readonly T[]) => unknown, thisArg?: unknown): boolean;
    /** @caldril-difference TSD-038 */
    every(predicate: (value: T, index: number, array: readonly T[]) => unknown, thisArg?: unknown): boolean;
    findIndex(predicate: (value: T, index: number, array: readonly T[]) => unknown, thisArg?: unknown): number;
    findLastIndex(predicate: (value: T, index: number, array: readonly T[]) => unknown, thisArg?: unknown): number;
    find<S extends T>(predicate: (value: T, index: number, array: readonly T[]) => value is S, thisArg?: unknown): S | undefined;
    find(predicate: (value: T, index: number, array: readonly T[]) => unknown, thisArg?: unknown): T | undefined;
    findLast<S extends T>(predicate: (value: T, index: number, array: readonly T[]) => value is S, thisArg?: unknown): S | undefined;
    findLast(predicate: (value: T, index: number, array: readonly T[]) => unknown, thisArg?: unknown): T | undefined;
    // A primitive constraint proves the result even while T is still open.
    flat(this: readonly (string | number | boolean)[], depth?: number): T[];
    flat<A extends readonly unknown[]>(this: readonly A[] & ProfileKnownRow<A>, depth?: 1): A[number][];
    flat<U>(this: readonly (readonly U[])[], depth?: 1): U[];
    flat<D extends number = 1>(depth?: D): ProfileFlatElement<T, D>[];
    flatMap<U>(callback: (value: T, index: number, array: readonly T[]) => U | readonly U[], thisArg?: unknown): U[];
    reduce(callbackfn: (previousValue: T, currentValue: T, currentIndex: number, array: readonly T[]) => T): T;
    reduce(callbackfn: (previousValue: T, currentValue: T, currentIndex: number, array: readonly T[]) => T, initialValue: T): T;
    reduce<U>(callbackfn: (previousValue: U, currentValue: T, currentIndex: number, array: readonly T[]) => U, initialValue: U): U;
    reduceRight(callbackfn: (previousValue: T, currentValue: T, currentIndex: number, array: readonly T[]) => T): T;
    reduceRight(callbackfn: (previousValue: T, currentValue: T, currentIndex: number, array: readonly T[]) => T, initialValue: T): T;
    reduceRight<U>(callbackfn: (previousValue: U, currentValue: T, currentIndex: number, array: readonly T[]) => U, initialValue: U): U;
}

// Strings count Unicode code points (03-profile.md section 5): "é".length and "😀".length are
// both 1, and every position below is a code-point position. Storage stays UTF-8.
interface String {
    toString(): string;
    readonly length: number;
    // The code point at index, as a string; outside the string it traps, as an array read does
    // (profile Q2), where JavaScript gives undefined.
    readonly [index: number]: string;
    // "" outside the string.
    charAt(pos: number): string;
    // A whole code point, never a surrogate half; undefined outside the string.
    codePointAt(pos: number): number | undefined;
    // Counts from the end for a negative index; undefined outside the string.
    at(index: number): string | undefined;
    slice(start?: number, end?: number): string;
    substring(start: number, end?: number): string;
    indexOf(searchString: string, position?: number): number;
    lastIndexOf(searchString: string, position?: number): number;
    includes(searchString: string, position?: number): boolean;
    startsWith(searchString: string, position?: number): boolean;
    endsWith(searchString: string, endPosition?: number): boolean;
    padStart(maxLength: number, fillString?: string): string;
    padEnd(maxLength: number, fillString?: string): string;
    repeat(count: number): string;
    // ECMAScript white space and line terminators.
    trim(): string;
    trimStart(): string;
    trimEnd(): string;
    // Unicode 17.0.0 default case conversion (P-9), without locale tailoring.
    toUpperCase(): string;
    toLowerCase(): string;
    // A string separator; "" splits into code points.
    replace(pattern: string, replacement: string): string;
    replace(pattern: string, replacement: (match: string, offset: number, input: string) => string): string;
    replaceAll(pattern: string, replacement: string): string;
    replaceAll(pattern: string, replacement: (match: string, offset: number, input: string) => string): string;
    localeCompare(other: string): number;
    split(separator?: string, limit?: number): string[];
    split(separator: RegExp, limit?: number): string[];
    /** @caldril-difference TSD-008 */
    match(pattern: RegExp): RegExpMatchArray | null;
    /** @caldril-difference TSD-008 */
    matchAll(pattern: RegExp): RegExpStringIterator<RegExpExecArray>;
    /** @caldril-difference TSD-008 */
    search(pattern: RegExp): number;
    replace(pattern: RegExp, replacement: string): string;
    replaceAll(pattern: RegExp, replacement: string): string;
    replace<T extends readonly unknown[]>(pattern: RegExp, replacement: (match: string, ...args: T) => string): string;
    replaceAll<T extends readonly unknown[]>(pattern: RegExp, replacement: (match: string, ...args: T) => string): string;

    // The string intrinsics of the VM (caldril-contracts/intrinsics.json, section 6 of the profile), which a
    // TypeScript string has as methods (profile
    // section 6): each method under its own name, but `length()` and `slice(start, length)`,
    // whose names the members above take. These work in the UTF-8 bytes the string is stored
    // in: an offset is a byte offset, not a position. An offset or count must be an integer from
    // -2147483648 to 2147483647, or the call traps IntegerOverflow; an offset outside the string,
    // or one inside a code point where a boundary is needed, traps InvalidString. None makes a
    // string that is not well-formed UTF-8.
    // <generated by rl run intrinsics.generate from caldril-contracts/intrinsics.json>
    // The byte length (INTRINSIC-STRING-011).
    byte_length(): number;
    // The byte at a byte offset, 0 to 255 (INTRINSIC-STRING-011).
    byte_at(index: number): number;
    // The code points in the bytes [fromByte, toByte), both code-point boundaries
    // (INTRINSIC-STRING-015).
    code_points(fromByte: number, toByte: number): number;
    // The byte offset count code points after the boundary fromByte, or the byte length when the
    // string ends first (INTRINSIC-STRING-016).
    advance(fromByte: number, count: number): number;
    // The least byte offset at or after fromByte where needle's bytes occur, or -1
    // (INTRINSIC-STRING-017).
    index_of(needle: string, fromByte: number): number;
    // Whether value's bytes occur at the byte offset at; false for an offset outside the string
    // (INTRINSIC-STRING-006).
    starts_with_at(value: string, at: number): boolean;
    // The bytes [fromByte, toByte), both code-point boundaries, as a new string
    // (INTRINSIC-STRING-018).
    cut(fromByte: number, toByte: number): string;
    // The number the whole string spells in Caldril's f64 notation, rounded to nearest, or NaN when
    // it spells none or one outside the binary64 range (INTRINSIC-STRING-019). Caldril's notation
    // is not the profile's: it has no leading `+` or white space, and writes the infinities `inf`
    // and `infinity`. `Number(text)` and `parseFloat(text)` are the profile's conversions.
    parse_f64_or_nan(): number;
    // This string followed by other (INTRINSIC-STRING-002).
    /** @caldril-difference TSD-008 */
    concat(other: string): string;
    // </generated>
}

// A stored conversion exposes only its call signature. Its object input must
// supply the text method that a direct String(x) resolves at the call site.
interface StringConvertible { toString(): string; }
type StringConversion = (value: string | number | bigint | boolean | null | undefined | StringConvertible) => string;

interface StringConstructor {
    raw(pieces: TemplateStringsArray, ...substitutions: unknown[]): string;
    // A value's text, as a template literal writes it (03-profile.md section 10): a number in the
    // profile's notation, a boolean as "true" or "false", a string as itself, the absent value as
    // "undefined", a union by its member, and an object through the toString() its type declares
    // (14, item 68). A value with no text (an object whose type declares no toString, an array,
    // a function) is refused where it is written.
    (value: unknown): string;
    // A lone surrogate (U+D800 to U+DFFF) fails: UTF-8 cannot hold one.
    fromCodePoint(...codePoints: number[]): string;
}

declare var String: StringConstructor;

// The VM computes identical results on every host. Both pow and ** use
// the bundled fdlibm pow, so 10 ** -4 prints 0.00009999999999999999.
interface Math {
    readonly E: number;
    readonly LN10: number;
    readonly LN2: number;
    readonly LOG2E: number;
    readonly LOG10E: number;
    readonly PI: number;
    readonly SQRT1_2: number;
    readonly SQRT2: number;
    abs(x: number): number;
    acos(x: number): number;
    acosh(x: number): number;
    asin(x: number): number;
    asinh(x: number): number;
    atan(x: number): number;
    atanh(x: number): number;
    atan2(y: number, x: number): number;
    cbrt(x: number): number;
    ceil(x: number): number;
    cos(x: number): number;
    cosh(x: number): number;
    exp(x: number): number;
    expm1(x: number): number;
    floor(x: number): number;
    clz32(x: number): number;
    imul(x: number, y: number): number;
    fround(x: number): number;
    f16round(x: number): number;
    hypot(...values: number[]): number;
    sumPrecise(values: Iterable<number>): number;
    log(x: number): number;
    log1p(x: number): number;
    log10(x: number): number;
    log2(x: number): number;
    max(...values: number[]): number;
    min(...values: number[]): number;
    /** @caldril-difference TSD-016 */
    pow(x: number, y: number): number;
    random(): number;
    round(x: number): number;
    sign(x: number): number;
    sin(x: number): number;
    sinh(x: number): number;
    sqrt(x: number): number;
    tan(x: number): number;
    tanh(x: number): number;
    trunc(x: number): number;
}

declare var Math: Math;

interface BigInt {
    toString(radix?: number): string;
    /** @caldril-difference TSD-006 */
    toLocaleString(): string;
}

interface BigIntConstructor {
    (value: bigint | number | string | boolean): bigint;
    asIntN(bits: number, value: bigint): bigint;
    asUintN(bits: number, value: bigint): bigint;
}

declare var BigInt: BigIntConstructor;

/** @caldril-difference TSD-013 */
type NumberConversion = (value: string | boolean | number | bigint) => number;
interface NumberConstructor extends NumberConversion {
    (value: string | boolean | number | bigint | undefined): number;
    readonly EPSILON: number;
    readonly MAX_SAFE_INTEGER: number;
    readonly MIN_SAFE_INTEGER: number;
    readonly MAX_VALUE: number;
    readonly MIN_VALUE: number;
    readonly NaN: number;
    readonly NEGATIVE_INFINITY: number;
    readonly POSITIVE_INFINITY: number;
    isFinite(number: number): boolean;
    /** @caldril-difference TSD-013 */
    isInteger(number: number): boolean;
    isNaN(number: number): boolean;
    isSafeInteger(number: number): boolean;
    parseFloat(string: string): number;
    parseInt(string: string, radix?: number): number;
}

declare var Number: NumberConstructor;

declare var NaN: number;
declare var Infinity: number;
// A non-decimal value beyond 2^53 fails.
declare function parseInt(string: string, radix?: number): number;
declare function parseFloat(string: string): number;
declare function isNaN(number: number): boolean;
declare function isFinite(number: number): boolean;
// spec: TS-TEXT-013. A malformed escape throws a URIError.
declare function encodeURIComponent(uriComponent: string | number | boolean): string;
declare function decodeURIComponent(encodedURIComponent: string): string;
declare function encodeURI(uri: string): string;
declare function decodeURI(encodedURI: string): string;

// ---- Iteration: what for…of, spread and array destructuring are typed by ---------------------
// Profile §7 Q4 and §10. The checker recognizes the library symbol and obtains
// the yield, return and next types through the upstream iterator declarations.
// Built-in collections have dedicated lowering. A source method with this
// same symbol key returns a generator or a cursor with a fixed next method.
// An unspecified completion or input is unknown. It needs a
// checked representation before it can be used at a concrete type.

declare const rillProvisionBrand: unique symbol;

interface Provision<T> {
    readonly [rillProvisionBrand]: (service: T) => T;
}

// Section 8.9. The host's root handle of the native interface T.
declare function create<T>(): T;

declare function provide(token: unknown, provider: unknown): void;

declare function providers<T>(token: Provision<T>): Providers<T>;

interface Providers<T> {
    count(): number;
    at(index: number): Provider<T>;
    get(key: ProviderKey): Provider<T>;
    [Symbol.iterator](): Iterator<Provider<T>>;
}

interface Provider<T> {
    key(): ProviderKey;
    create(): T;
}

declare class ProviderKey {
    private constructor();
    static fromText(moduleName: string, digest: string, typeName: string): ProviderKey;
    moduleName(): string;
    digest(): string;
    typeName(): string;
    equals(other: ProviderKey): boolean;
    toString(): string;
}

interface SymbolConstructor {
    // Section 6. Without a contextual Provision<T> the result must be
    // symbol, so a const declaration can introduce a unique computed key.
    // An explicit Provision<T> supplies the interface.
    <T = never>(description?: string): [T] extends [never] ? symbol : Provision<T>;
    for(key: string): symbol;
    readonly iterator: unique symbol;
    readonly asyncIterator: unique symbol;
    readonly dispose: unique symbol;
    readonly asyncDispose: unique symbol;
}

declare var Symbol: SymbolConstructor;

interface Disposable {
    [Symbol.dispose](): void;
}

interface AsyncDisposable {
    [Symbol.asyncDispose](): Promise<void>;
}

interface IteratorYieldResult<TYield> {
    done?: false;
    value: TYield;
}

interface IteratorReturnResult<TReturn> {
    done: true;
    value: TReturn;
}

// TYield is the step of an iterator that always writes `done`. One alias names both, because TypeScript infers an
// item type from an alias's arguments, and would otherwise take the final value's type for the item's too.
/** @caldril-difference TSD-072 */
type IteratorResult<T, TReturn = unknown, TYield = IteratorYieldResult<T>> = TYield | IteratorReturnResult<TReturn>;

interface Iterator<T, TReturn = unknown, TNext = unknown> {
    next(...[value]: [] | [TNext]): IteratorResult<T, TReturn>;
    // An opaque completion can be observed but cannot be supplied to a
    // cursor whose accepted completion type is unknown to the caller.
    return?(value: unknown extends TReturn ? never : TReturn): IteratorResult<T, TReturn>;
    throw?(e?: unknown): IteratorResult<T, TReturn>;
}

interface Iterable<T, TReturn = unknown, TNext = unknown> {
    [Symbol.iterator](): Iterator<T, TReturn, TNext>;
}

// A generator produces both fields on every step, including its completed next().
interface GeneratorYieldResult<T> extends IteratorYieldResult<T> {
    done: false;
}
interface GeneratorReturnResult<R> extends IteratorReturnResult<R> {}
/** @caldril-difference TSD-074 */
type GeneratorResult<T, R> = GeneratorYieldResult<T> | GeneratorReturnResult<R>;

// A generator with only a yield type can finish without returning a
// value. Use void for that completion in both sync and async views.
// An explicit unknown completion still requires a return (TS2355).
// Keep the protocols structural. A completed next() may yield undefined,
// but return() still takes TReturn.
// Inheriting Iterator<T, TReturn | undefined, TNext> would also put
// undefined in the base return method's input type.
interface IterableIterator<T, TReturn = void, TNext = unknown> {
    next(): GeneratorResult<T, TReturn | undefined>;
    next(value: TNext): GeneratorResult<T, TReturn | undefined>;
    return(value: TReturn): GeneratorResult<T, TReturn>;
    throw(e: unknown): GeneratorResult<T, TReturn>;
    [Symbol.iterator](): IterableIterator<T, TReturn, TNext>;
}

// Profile section 10 (Q4). The checker supplies all three iteration types.
interface Generator<T = unknown, TReturn = void, TNext = unknown> {
    next(): GeneratorResult<T, TReturn | undefined>;
    next(value: TNext): GeneratorResult<T, TReturn | undefined>;
    return(value: TReturn): GeneratorResult<T, TReturn>;
    throw(e: unknown): GeneratorResult<T, TReturn>;
    [Symbol.iterator](): Generator<T, TReturn, TNext>;
}

// Profile §10. Each async resume returns a distinct task for its result.
interface AsyncIterator<T, TReturn = unknown, TNext = unknown> {
    next(...[value]: [] | [TNext]): Promise<IteratorResult<T, TReturn>>;
    return?(value: unknown extends TReturn ? never : TReturn | Promise<TReturn>): Promise<IteratorResult<T, TReturn>>;
    throw?(e?: unknown): Promise<IteratorResult<T, TReturn>>;
}
interface AsyncIterable<T, TReturn = unknown, TNext = unknown> {
    [Symbol.asyncIterator](): AsyncIterator<T, TReturn, TNext>;
}
interface AsyncIteratorObject<T, TReturn = unknown, TNext = unknown> extends AsyncIterator<T, TReturn, TNext> {
    [Symbol.asyncIterator](): AsyncIteratorObject<T, TReturn, TNext>;
}
interface AsyncIterableIterator<T, TReturn = void, TNext = unknown> {
    next(): Promise<GeneratorResult<T, TReturn | undefined>>;
    next(value: TNext): Promise<GeneratorResult<T, TReturn | undefined>>;
    return(value: TReturn | Promise<TReturn>): Promise<GeneratorResult<T, TReturn>>;
    throw(e: unknown): Promise<GeneratorResult<T, TReturn>>;
    [Symbol.asyncIterator](): AsyncIterableIterator<T, TReturn, TNext>;
}
interface AsyncGenerator<T = unknown, TReturn = void, TNext = unknown> extends AsyncIterableIterator<T, TReturn, TNext> {
    [Symbol.asyncIterator](): AsyncGenerator<T, TReturn, TNext>;
}

interface IteratorObject<T, TReturn = unknown, TNext = unknown> extends Iterator<T, TReturn, TNext> {
    [Symbol.iterator](): IteratorObject<T, TReturn, TNext>;
}

// undefined: the profile's checker is strict (strictBuiltinIteratorReturn).
type BuiltinIteratorReturn = intrinsic;

// Each step of a built-in iterator has both fields, as a generator's has.
interface ArrayIterator<T> extends IteratorObject<T, BuiltinIteratorReturn, unknown> {
    next(...[value]: [] | [unknown]): IteratorResult<T, undefined, GeneratorYieldResult<T>>;
    [Symbol.iterator](): ArrayIterator<T>;
}

interface StringIterator<T> extends IteratorObject<T, BuiltinIteratorReturn, unknown> {
    next(...[value]: [] | [unknown]): IteratorResult<T, undefined, GeneratorYieldResult<T>>;
    [Symbol.iterator](): StringIterator<T>;
}

interface Array<T> {
    entries(): ArrayIterator<[number, T]>;
    keys(): ArrayIterator<number>;
    values(): ArrayIterator<T>;
    [Symbol.iterator](): ArrayIterator<T>;
}

interface ReadonlyArray<T> {
    entries(): ArrayIterator<[number, T]>;
    keys(): ArrayIterator<number>;
    values(): ArrayIterator<T>;
    [Symbol.iterator](): ArrayIterator<T>;
}

interface String {
    [Symbol.iterator](): StringIterator<string>;
}

// ---- Map and Set ---------------------------------------------------------------------------------
// The runtime library's generic ordered hash tables (phase-3/29-map-and-set.md and
// phase-3/37-collections-and-pairs.md).
// - Keys and elements compare as `===` does (identity for objects, value for primitives, -0 equal
//   to 0), except that NaN is one key: every NaN finds every other NaN.
// - An entry keeps the key it was created with: setting an equal key replaces only the value.
//   A key of -0 is held as 0.
// - Iteration (for…of, forEach, keys(), values(), entries(), spread) visits entries in insertion
//   order and reads the collection as it goes: an entry added during the iteration is visited, one
//   deleted before it is reached is not, a key deleted and added again is a new entry at the end,
//   and an iteration started before clear() visits only what is added after it.
// - A Map entry is a fixed [K, V] tuple. Materializing entries copies live pairs in order.

interface MapIterator<T> extends IteratorObject<T, BuiltinIteratorReturn, unknown> {
    next(...[value]: [] | [unknown]): IteratorResult<T, undefined, GeneratorYieldResult<T>>;
    [Symbol.iterator](): MapIterator<T>;
}

interface SetIterator<T> extends IteratorObject<T, BuiltinIteratorReturn, unknown> {
    next(...[value]: [] | [unknown]): IteratorResult<T, undefined, GeneratorYieldResult<T>>;
    [Symbol.iterator](): SetIterator<T>;
}

interface ReadonlyMap<K, V> {
    readonly size: number;
    forEach(callbackfn: (value: V, key: K, map: ReadonlyMap<K, V>) => void, thisArg?: unknown): void;
    get(key: K): V | undefined;
    has(key: K): boolean;
    [Symbol.iterator](): MapIterator<[K, V]>;
    entries(): MapIterator<[K, V]>;
    keys(): MapIterator<K>;
    values(): MapIterator<V>;
}

interface Map<K, V> extends ReadonlyMap<K, V> {
    getOrInsert(key: K, value: V): V;
    getOrInsertComputed(key: K, compute: (key: K) => V): V;
    clear(): void;
    delete(key: K): boolean;
    forEach(callbackfn: (value: V, key: K, map: Map<K, V>) => void, thisArg?: unknown): void;
    set(key: K, value: V): this;
}

interface MapConstructor {
    groupBy<K, T>(items: readonly T[], key: (item: T, index: number) => K): Map<K, T[]>;
    // From a built-in iterable of fixed pairs, including readonly pairs.
    new <K, V>(entries?: Iterable<readonly [K, V]> | null): Map<K, V>;
}

declare var Map: MapConstructor;

interface ReadonlySet<T> {
    entries(): SetIterator<[T, T]>;
    /** @caldril-difference TSD-091 */
    union(other: ReadonlySet<T>): Set<T>;
    intersection(other: ReadonlySet<T>): Set<T>;
    difference(other: ReadonlySet<T>): Set<T>;
    symmetricDifference(other: ReadonlySet<T>): Set<T>;
    isSubsetOf(other: ReadonlySet<T>): boolean;
    isSupersetOf(other: ReadonlySet<T>): boolean;
    isDisjointFrom(other: ReadonlySet<T>): boolean;
    readonly size: number;
    forEach(callbackfn: (value: T, value2: T, set: ReadonlySet<T>) => void, thisArg?: unknown): void;
    has(value: T): boolean;
    [Symbol.iterator](): SetIterator<T>;
    keys(): SetIterator<T>;
    values(): SetIterator<T>;
}

interface Set<T> extends ReadonlySet<T> {
    add(value: T): this;
    clear(): void;
    delete(value: T): boolean;
    forEach(callbackfn: (value: T, value2: T, set: Set<T>) => void, thisArg?: unknown): void;
}

interface SetConstructor {
    // From an array, a string (its code points), another Set, or a Map's or Set's keys() or values().
    new <T>(values?: Iterable<T> | null): Set<T>;
}

declare var Set: SetConstructor;

interface WeakMap<K extends object, V> {
    get(key: K): V | undefined;
    set(key: K, value: V): this;
    has(key: K): boolean;
    delete(key: K): boolean;
    getOrInsert(key: K, value: V): V;
    getOrInsertComputed(key: K, compute: (key: K) => V): V;
}

interface WeakMapConstructor {
    new <K extends object, V>(entries?: Iterable<readonly [K, V]> | null): WeakMap<K, V>;
}

declare var WeakMap: WeakMapConstructor;

interface WeakSet<T extends object> {
    add(value: T): this;
    has(value: T): boolean;
    delete(value: T): boolean;
}

interface WeakSetConstructor {
    new <T extends object>(values?: Iterable<T> | null): WeakSet<T>;
}

declare var WeakSet: WeakSetConstructor;

// Section 6, Timers. Each callback's parameter tuple checks the supplied arguments.
declare function setTimeout<A extends readonly unknown[]>(callback: (...args: A) => void, delay?: number, ...args: A): number;
declare function setTimeout<A extends readonly unknown[]>(callback: (...args: A) => void, delay?: number, ...args: [...A, ...unknown[]]): number;
declare function setTimeout(callback: (value: undefined) => void, delay?: number): number;
declare function setInterval<A extends readonly unknown[]>(callback: (...args: A) => void, delay?: number, ...args: A): number;
declare function setInterval<A extends readonly unknown[]>(callback: (...args: A) => void, delay?: number, ...args: [...A, ...unknown[]]): number;
declare function clearTimeout(handle?: number): void;
declare function clearInterval(handle?: number): void;

// Section 6, Isolates.
interface RunIsolatedOptions {
    // "console", "fs", "clock", "args", "spawn", or a native library's name.
    grants?: readonly string[];
    onRequest?: (text: string) => string;
    heapBytes?: number;
    units?: number;
}
declare function runIsolated(run: () => string, options?: RunIsolatedOptions): string;
declare function runIsolated(run: () => Promise<string>, options?: RunIsolatedOptions): string;
declare function request(text: string): string;

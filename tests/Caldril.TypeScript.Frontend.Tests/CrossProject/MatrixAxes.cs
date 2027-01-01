namespace Caldril.TypeScript.Frontend.Tests.CrossProject;

// The axes of the cross-project conformance matrix (engineering/named-type-information-design.html,
// section 7). This file is the source of truth for the
// constructs, the positions and the validity table; MatrixGenerator emits every case from it,
// and no case is written by hand.
//
// A construct is a type with a library-side declaration set, a sample value and a show
// expression over `v` that prints a value of it deterministically. A position is a library
// template and an importer template over the construct. Placeholders:
// - {T}: the construct's type; {S}: its sample, a fresh value each time it is written;
// - {P}: the cell's prefix, which keeps a batch's names apart;
// - LIBSHOW(x) and APPSHOW(x): the construct's show, on the library's and the importer's side;
// - TOP(x): the importer's show at its top level, where it may await.
internal sealed record Construct(
    string Id,
    string Title,
    string Declarations,
    string[] Values,
    string[] Types,
    string Type,
    string Sample,
    string Show,
    // Declarations that live with the positions' project rather than the declaring one (B3, B4),
    // so a construct can name classes of two projects.
    string SecondDeclarations = "",
    string[]? SecondValues = null,
    // The importer's top-level show of {x}, when it differs from Show (a task is awaited there).
    string? TopShow = null,
    // Importer-side helpers TopShow needs.
    string AppHelpers = "",
    // A construct that is not a type gives its own templates for the positions it has; every
    // other position is N/A for it, with NotATypeReason.
    IReadOnlyDictionary<string, (string Library, string Importer, string[] Exports)>? Templates = null,
    string? NotATypeReason = null,
    // A class whose instances are values of the type: what a catch tests a thrown value against.
    string? Thrown = null);

internal sealed record Position(string Id, string Title, string Group, string Library, string Importer, string[] Exports, string[]? TypeExports = null);

internal static class MatrixAxes
{
    private const string Dim = "export class Dim { constructor(readonly mm: number) {} }";

    public static readonly Construct[] Constructs =
    [
        new("number", "a number", "", [], [], "number", "41.5", "\"n\" + v"),
        new("string", "a string", "", [], [], "string", "\"txt\"", "\"s:\" + v"),
        new("boolean", "a boolean", "", [], [], "boolean", "true", "v ? \"yes\" : \"no\""),
        new("literal", "a literal type", "export type On = \"on\";", [], ["On"], "On", "\"on\"", "\"lit \" + v"),
        new("string-choice", "a union of string literals", "export type Mode = \"on\" | \"off\";", [], ["Mode"], "Mode", "\"off\"", "\"mode \" + v"),
        new("enum", "an enum member", "export enum Color { Red = 1, Green = 2 }", ["Color"], [], "Color", "Color.Green", "\"color \" + v"),
        new("class", "a closed class", Dim, ["Dim"], [], "Dim", "new Dim(3)", "\"dim \" + v.mm", Thrown: "Dim"),
        new("abstract-class", "an abstract class",
            "export abstract class Shape { abstract area(): number; }\nexport class Square extends Shape { constructor(readonly side: number) { super(); } area(): number { return this.side * this.side; } }",
            ["Shape", "Square"], [], "Shape", "new Square(3)", "\"area \" + v.area()", Thrown: "Square"),
        new("derived-class", "a derived class",
            "export class Animal { name(): string { return \"animal\"; } legs(): number { return 4; } }\nexport class Bird extends Animal { override name(): string { return \"bird\"; } override legs(): number { return 2; } }",
            ["Animal", "Bird"], [], "Bird", "new Bird()", "v.name() + \" \" + v.legs()", Thrown: "Bird"),
        new("generic-class", "a generic class at closed arguments",
            "export class Box<T> { constructor(readonly item: T) {} get(): T { return this.item; } }",
            ["Box"], [], "Box<number>", "new Box<number>(5)", "\"box \" + v.get()"),
        new("generic-binder", "a generic class at the importer's binder",
            "export class Box<T> { constructor(readonly item: T) {} get(): T { return this.item; } }",
            ["Box"], [], "Box<string>", "new Box<string>(\"b\")", "\"box \" + v.get()",
            NotATypeReason: "the construct is a use at the importer's own binder; only function, method, type-argument and extends positions have one",
            Templates: new Dictionary<string, (string, string, string[])>
            {
                ["fn-param"] = ("export function {P}f<U>(x: Box<U>): U { return x.get(); }",
                    "function {P}g<V>(b: Box<V>): V { return {P}f<V>(b); }\nconsole.log(\"box \" + {P}g<string>(new Box<string>(\"b\")));", ["{P}f"]),
                ["fn-result"] = ("export function {P}f<U>(u: U): Box<U> { return new Box<U>(u); }",
                    "function {P}g<V>(v: V): Box<V> { return {P}f<V>(v); }\nconsole.log(\"box \" + {P}g<string>(\"b\").get());", ["{P}f"]),
                ["method-param"] = ("export class {P}H<U> { m(x: Box<U>): U { return x.get(); } }",
                    "function {P}g<V>(h: {P}H<V>, b: Box<V>): V { return h.m(b); }\nconsole.log(\"got \" + {P}g<string>(new {P}H<string>(), new Box<string>(\"b\")));", ["{P}H"]),
                ["type-argument"] = ("export class {P}Pair<U> { constructor(readonly left: Box<U>, readonly right: U) {} }",
                    "function {P}g<V>(v: V): {P}Pair<V> { return new {P}Pair<V>(new Box<V>(v), v); }\nconst {P}p = {P}g<string>(\"b\");\nconsole.log(\"pair \" + {P}p.left.get() + {P}p.right);", ["{P}Pair"]),
                ["extends"] = ("export class {P}H<U> { constructor(readonly v: U) {} get(): U { return this.v; } }",
                    "class {P}K<V> extends {P}H<V> { twice(): V[] { return [this.get(), this.get()]; } }\nconst {P}k = new {P}K<string>(\"b\").twice();\nconsole.log({P}k[0] + {P}k[1]);", ["{P}H"]),
            }),
        new("class-value", "a class value", Dim, ["Dim"], [], "typeof Dim", "Dim", "\"made \" + new v(4).mm"),
        new("class-alias", "a class alias", Dim + "\nexport const Measure = Dim;", ["Dim", "Measure"], [], "Dim", "new Measure(6)", "\"dim \" + v.mm"),
        new("interface", "an interface", "export interface Point { readonly x: number; y: number }", [], ["Point"], "Point", "{ x: 1, y: 2 }", "\"pt \" + v.x + \",\" + v.y"),
        new("type-literal", "a type literal", "", [], [], "{ a: number; b?: string }", "{ a: 1 }", "\"lit \" + v.a + (v.b ?? \"-\")"),
        new("shape-alias", "an alias of a shape", "export type Pair = { key: string; count: number };", [], ["Pair"], "Pair", "{ key: \"k\", count: 2 }", "\"pair \" + v.key + v.count"),
        new("union-primitive-class", "a union of a primitive with a class", Dim + "\nexport type Scalar = number | Dim;", ["Dim"], ["Scalar"], "Scalar", "new Dim(2)",
            "typeof v === \"number\" ? \"n\" + v : \"dim \" + v.mm", Thrown: "Dim"),
        new("union-common-base", "a union of classes with a common base",
            "export class Pet { speak(): string { return \"...\"; } }\nexport class Cat extends Pet { override speak(): string { return \"meow\"; } }\nexport class Dog extends Pet { override speak(): string { return \"woof\"; } }",
            ["Pet", "Cat", "Dog"], [], "Cat | Dog", "new Dog()", "v.speak()", Thrown: "Dog"),
        new("union-two-projects", "a union of classes from two projects", Dim, ["Dim"], [], "Dim | Vec", "new Vec(1, 2)",
            "v instanceof Dim ? \"dim \" + v.mm : \"vec \" + v.x + \",\" + v.y",
            SecondDeclarations: "export class Vec { constructor(readonly x: number, readonly y: number) {} }", SecondValues: ["Vec"], Thrown: "Vec"),
        new("union-error-base", "a union of classes whose common base is a runtime error class",
            "export class NotFound extends Error { constructor() { super(\"not found\"); } }\nexport class Denied extends Error { constructor() { super(\"denied\"); } }",
            ["NotFound", "Denied"], [], "NotFound | Denied", "new Denied()", "\"err \" + v.message", Thrown: "Denied"),
        new("unknown", "unknown", "", [], [], "unknown", "\"u\"", "typeof v === \"string\" ? \"str \" + v : \"other\""),
        new("optional-absent", "an optional value, absent", Dim, ["Dim"], [], "Dim | undefined", "undefined", "v === undefined ? \"absent\" : \"dim \" + v.mm"),
        new("nullable-present", "a nullable value, present", Dim, ["Dim"], [], "Dim | null", "new Dim(4)", "v === null ? \"null\" : \"dim \" + v.mm", Thrown: "Dim"),
        new("array", "an array", "", [], [], "number[]", "[1, 2]", "\"arr \" + v.join(\",\")"),
        new("readonly-array", "a readonly array", "", [], [], "readonly string[]", "[\"a\", \"b\"]", "\"ro \" + v.join(\"+\")"),
        new("tuple", "a tuple", "", [], [], "[number, string]", "[1, \"a\"]", "\"tup \" + v[0] + v[1]"),
        new("class-array", "an array of a class", Dim, ["Dim"], [], "Dim[]", "[new Dim(1), new Dim(2)]", "\"dims \" + v.length + \" \" + v.at(1)?.mm"),
        new("map", "a Map", "", [], [], "Map<string, number>", "new Map<string, number>()", "\"map \" + v.size"),
        new("set", "a Set", "", [], [], "Set<number>", "new Set<number>()", "\"set \" + v.size"),
        new("error-subclass", "an Error subclass",
            "export class AppError extends Error { constructor(readonly code: number) { super(\"bad \" + code); } }",
            ["AppError"], [], "AppError", "new AppError(7)", "v.message + \" \" + v.code", Thrown: "AppError"),
        new("function-type", "a function type", "", [], [], "(n: number) => number", "(n: number) => n + 1", "\"f \" + v(1)"),
        new("callback-class", "a callback over a class", Dim, ["Dim"], [], "(d: Dim) => string", "(d: Dim) => \"cb \" + d.mm", "v(new Dim(5))"),
        new("promise", "Promise<T>", "", [], [], "Promise<number>", "Promise.resolve(3)", "\"task\"",
            TopShow: "(await top({x}))", AppHelpers: "async function top(v: Promise<number>): Promise<string> { return \"awaited \" + (await v); }"),
        new("promise-void", "Promise<void>", "", [], [], "Promise<void>", "Promise.resolve()", "\"task\"",
            TopShow: "(await top({x}))", AppHelpers: "async function top(v: Promise<void>): Promise<string> { await v; return \"done\"; }"),
        new("generic-overload", "a generic overload",
            "export function pick<T>(x: T): T;\nexport function pick<T>(x: T, y: T): T;\nexport function pick<T>(x: T, y?: T): T { return y === undefined ? x : y; }",
            ["pick"], [], "number", "1", "\"\" + v",
            NotATypeReason: "an overload is a callable, not a type; it has the one call position",
            Templates: new Dictionary<string, (string, string, string[])>
            {
                ["fn-param"] = ("", "console.log(\"\" + pick<number>(1) + pick<string>(\"a\", \"b\"));", []),
            }),
        new("obligation-bounded", "a binder with an equality obligation, bounded",
            "export function distinct<K extends string | number>(keys: K[]): number { const seen = new Set<K>(); for (const key of keys) seen.add(key); return seen.size; }",
            ["distinct"], [], "number", "1", "\"\" + v",
            NotATypeReason: "an obligation is a binder's requirement; it has the one call position",
            Templates: new Dictionary<string, (string, string, string[])>
            {
                ["fn-param"] = ("", "console.log(\"distinct \" + distinct<string>([\"a\", \"b\", \"a\"]) + \" \" + distinct([1, 1]));", []),
            }),
        new("obligation-unbounded", "a binder with an equality obligation, unbounded",
            "export function distinctAny<K>(keys: K[]): number { const seen = new Set<K>(); for (const key of keys) seen.add(key); return seen.size; }",
            ["distinctAny"], [], "number", "1", "\"\" + v",
            NotATypeReason: "an obligation is a binder's requirement; it has the one call position",
            Templates: new Dictionary<string, (string, string, string[])>
            {
                ["fn-param"] = ("", "console.log(\"distinct \" + distinctAny<string>([\"a\", \"b\", \"a\"]));", []),
            }),
        new("keyof", "a keyof type", "export interface Options { alpha: number; beta: string }\nexport type OptionKey = keyof Options;", [], ["Options", "OptionKey"], "OptionKey", "\"beta\"", "\"key \" + v"),
        new("mapped", "a mapped type", "export interface Options { alpha: number; beta: string }\nexport type Flags<T> = { [K in keyof T]: boolean };", [], ["Options", "Flags"],
            "Flags<Options>", "{ alpha: true, beta: false }", "\"flags \" + v.alpha + \",\" + v.beta"),
        new("bigint", "a bigint", "", [], [], "bigint", "12345678901234567890n", "\"big \" + v + (v > 5 ? \"+\" : \"-\") + (v === 12345678901234567890n)"),
        new("json-value", "a JSON value", "", [], [], "JsonValue", "{ z: [1, null], a: \"t\" }", "\"json \" + JSON.stringify(v)"),
        new("regex", "a regular expression", "", [], [], "RegExp", "/([a-z])\\w*/g", "\"re \" + v.source + v.flags + \" \" + \"- one\".replaceAll(v, \"<$1>\")"),
        new("regex-match", "a regular expression match", "", [], [], "RegExpMatchArray",
            "(() => { const m = \"-a\".match(/(\\w)(\\d)?/); if (m === null) throw new Error(); return m; })()",
            "\"match \" + v.at(0) + v.index + (v.at(2) ?? \"none\") + (v.at(9) ?? \"past\")"),
        new("weak-map", "a WeakMap", Dim, ["Dim"], [], "WeakMap<Dim, number>", "new WeakMap<Dim, number>()", "\"weak \" + (v.get(new Dim(1)) ?? 0)"),
        new("weak-set", "a WeakSet", Dim, ["Dim"], [], "WeakSet<Dim>", "new WeakSet<Dim>()", "\"weak \" + v.has(new Dim(1))"),
        new("typed-array", "a typed array", "", [], [], "Uint8Array", "new Uint8Array([1, 300])", "\"bytes \" + v.join() + \" \" + v.byteLength"),
        new("data-view", "a DataView over an ArrayBuffer", "", [], [], "DataView", "new DataView(new ArrayBuffer(4), 1)", "\"view \" + v.byteLength + v.byteOffset + v.getUint8(0) + v.buffer.byteLength"),

        // What the checker reads from a constant's initializer crosses with its declaration.
        new("const-literal", "a constant's literal type, widened where it is copied",
            "export enum Color { Red = 1, Green = 2 }\nexport const count = 5;\nexport const label = \"a\";\nexport const red = Color.Red;\nexport const big = 7n;\nexport class Fixed { static readonly limit = 3; readonly unit = \"mm\"; }",
            ["Color", "count", "label", "red", "big", "Fixed"], [], "number", "1", "\"\" + v",
            NotATypeReason: "a constant is a declaration, not a type; it has the one binding position",
            Templates: new Dictionary<string, (string, string, string[])>
            {
                ["binding"] = ("", "const {P}xs = [count];\n{P}xs.push(6);\nlet {P}l = label;\n{P}l = \"b\";\nlet {P}r = red;\n{P}r = Color.Green;\nlet {P}n = big;\n{P}n = 8n;\nlet {P}m = Fixed.limit;\n{P}m = 4;\nlet {P}u = new Fixed().unit;\n{P}u = \"cm\";\nconsole.log({P}xs.join() + {P}l + {P}r + {P}n + {P}m + {P}u);", []),
            }),
        // A declaration has no form for a union of literals that widens, in TypeScript either.
        new("const-literal-union", "a constant whose type is a union of literals, widened where it is copied",
            "export const count = 5;\nexport const either = count > 6 ? \"on\" : \"off\";", ["either"], [], "number", "1", "\"\" + v",
            NotATypeReason: "a constant is a declaration, not a type; it has the one binding position",
            Templates: new Dictionary<string, (string, string, string[])>
            {
                ["binding"] = ("", "let {P}e = either;\n{P}e = \"other\";\nconsole.log({P}e);", []),
            }),
        new("const-key", "a constant as a computed member key",
            "export enum Name { First = \"first\" }\nexport const key = \"k\";\nexport const index = -1;\nexport const named = Name.First;",
            ["Name", "key", "index", "named"], [], "number", "1", "\"\" + v",
            NotATypeReason: "a constant is a declaration, not a type; it has the one binding position",
            Templates: new Dictionary<string, (string, string, string[])>
            {
                ["binding"] = ("", "const {P}o = { [key]: 1, [index]: 2, [named]: 3 };\nconsole.log(\"keys \" + {P}o.k + {P}o[index] + {P}o.first);", []),
            }),
        new("const-regex", "a constant pattern, whose text gives the types of its matches",
            "export const word = /([a-z])\\w*/;\nexport const space = /\\s+/;\nexport const all = new RegExp(\"o\", \"g\");",
            ["word", "space", "all"], [], "number", "1", "\"\" + v",
            NotATypeReason: "a constant is a declaration, not a type; it has the one binding position",
            Templates: new Dictionary<string, (string, string, string[])>
            {
                ["binding"] = ("", "const {P}m = \"- one\".match(word);\nif ({P}m === null) throw new Error();\nconst {P}parts: string[] = \"a b\".split(space);\nconst {P}all = \"foo\".match(all);\nconsole.log(({P}m.at(9) ?? \"past\") + {P}m.index + {P}parts.join() + ({P}all?.length ?? 0) + \"one\".replace(word, (whole, first: string, at: number) => whole + first + at.toFixed(1)));", []),
            }),
        new("const-json", "a constant object written as JSON",
            "export const settings = { name: \"a\", sizes: [1, 2], on: true };",
            ["settings"], [], "number", "1", "\"\" + v",
            NotATypeReason: "a constant is a declaration, not a type; it has the one binding position",
            Templates: new Dictionary<string, (string, string, string[])>
            {
                ["binding"] = ("", "settings.name = \"b\";\nconsole.log(JSON.stringify(settings));", []),
            }),
    ];

    public static readonly Position[] Positions =
    [
        new("fn-param", "function parameter", "function",
            "export function {P}f(x: {T}): string { return LIBSHOW(x); }",
            "console.log({P}f({S}));", ["{P}f"]),
        new("fn-param-optional", "optional function parameter", "function",
            "export function {P}f(x?: {T}): string { return x === undefined ? \"none\" : LIBSHOW(x); }",
            "console.log({P}f({S}) + \" \" + {P}f());", ["{P}f"]),
        new("fn-param-rest", "rest parameter", "function",
            "export function {P}f(...xs: {TA}[]): string { let r = \"\"; for (const x of xs) r = r + LIBSHOW(x) + \"|\"; return r; }",
            "console.log({P}f({S}, {S}));", ["{P}f"]),
        new("fn-result", "function result", "function",
            "export function {P}f(): {T} { return {S}; }",
            "const {P}r = {P}f();\nconsole.log(TOP({P}r));", ["{P}f"]),
        new("binding", "exported binding, read live", "binding",
            "export let {P}b: {T} = {S};\nexport function {P}set(v: {T}): void { {P}b = v; }",
            "console.log(TOP({P}b));\n{P}set({S});\nconsole.log(TOP({P}b));", ["{P}b", "{P}set"]),
        new("field-read", "public field, read", "field",
            "export class {P}H { f: {T}; constructor(v: {T}) { this.f = v; } }",
            "const {P}h = new {P}H({S});\nconsole.log(TOP({P}h.f));", ["{P}H"]),
        new("field-write", "public field, written", "field",
            "export class {P}H { f: {T}; constructor(v: {T}) { this.f = v; } show(): string { return LIBSHOW(this.f); } }",
            "const {P}h = new {P}H({S});\n{P}h.f = {S};\nconsole.log({P}h.show());", ["{P}H"]),
        new("field-readonly", "readonly field", "field",
            "export class {P}H { readonly f: {T}; constructor(v: {T}) { this.f = v; } }",
            "const {P}h = new {P}H({S});\nconsole.log(TOP({P}h.f));", ["{P}H"]),
        new("field-protected", "protected field, read by a subclass", "field",
            "export class {P}H { protected f: {T}; constructor(v: {T}) { this.f = v; } }",
            "class {P}K extends {P}H { peek(): string { return APPSHOW(this.f); } }\nconsole.log(new {P}K({S}).peek());", ["{P}H"]),
        new("field-private", "private field (layout only)", "field",
            "export class {P}H { private f: {T}; constructor(v: {T}) { this.f = v; } show(): string { return LIBSHOW(this.f); } }",
            "class {P}K extends {P}H { }\nconsole.log(new {P}K({S}).show());", ["{P}H"]),
        new("static-read", "static field, read", "static",
            "export class {P}H { static f: {T} = {S}; }",
            "const {P}r = {P}H.f;\nconsole.log(TOP({P}r));", ["{P}H"]),
        new("static-write", "static field, written", "static",
            "export class {P}H { static f: {T} = {S}; static show(): string { return LIBSHOW({P}H.f); } }",
            "{P}H.f = {S};\nconsole.log({P}H.show());", ["{P}H"]),
        new("accessor-get", "accessor, get", "accessor",
            "export class {P}H { private v: {T}; constructor(v: {T}) { this.v = v; } get f(): {T} { return this.v; } set f(x: {T}) { this.v = x; } }",
            "const {P}r = new {P}H({S}).f;\nconsole.log(TOP({P}r));", ["{P}H"]),
        new("accessor-set", "accessor, set", "accessor",
            "export class {P}H { private v: {T}; constructor(v: {T}) { this.v = v; } get f(): {T} { return this.v; } set f(x: {T}) { this.v = x; } show(): string { return LIBSHOW(this.v); } }",
            "const {P}h = new {P}H({S});\n{P}h.f = {S};\nconsole.log({P}h.show());", ["{P}H"]),
        new("accessor-compound", "accessor, compound update", "accessor",
            "export class {P}H { private v: {T}; constructor(v: {T}) { this.v = v; } get f(): {T} { return this.v; } set f(x: {T}) { this.v = x; } }",
            "const {P}h = new {P}H({S});\n{P}h.f += {S};\nconsole.log(APPSHOW({P}h.f));", ["{P}H"]),
        new("method-param", "instance method parameter", "method",
            "export class {P}H { m(x: {T}): string { return LIBSHOW(x); } }",
            "console.log(new {P}H().m({S}));", ["{P}H"]),
        new("method-result", "instance method result", "method",
            "export class {P}H { m(): {T} { return {S}; } }",
            "const {P}r = new {P}H().m();\nconsole.log(TOP({P}r));", ["{P}H"]),
        new("static-method", "static method", "method",
            "export class {P}H { static m(x: {T}): {T} { return x; } }",
            "const {P}r = {P}H.m({S});\nconsole.log(TOP({P}r));", ["{P}H"]),
        new("ctor-param", "constructor parameter", "method",
            "export class {P}H { readonly s: string; constructor(x: {T}) { this.s = LIBSHOW(x); } }",
            "console.log(new {P}H({S}).s);", ["{P}H"]),
        new("override-param", "an importer override's parameter, reached from the library", "inheritance",
            "export class {P}H { take(x: {T}): string { return \"base\"; } run(): string { return this.take({S}); } }",
            "class {P}K extends {P}H { override take(x: {T}): string { return \"over \" + APPSHOW(x); } }\nconsole.log(new {P}K().run());", ["{P}H"]),
        new("override-result", "an importer override's result, reached from the library", "inheritance",
            "export class {P}H { give(): {T} { return {S}; } run(): string { return LIBSHOW(this.give()); } }",
            "class {P}K extends {P}H { override give(): {T} { return {S}; } }\nconsole.log(new {P}K().run());", ["{P}H"]),
        new("extends", "extends", "inheritance",
            "export class {P}H { v: {T}; constructor(v: {T}) { this.v = v; } describe(): string { return LIBSHOW(this.v); } }",
            "class {P}K extends {P}H { constructor() { super({S}); } more(): string { return this.describe() + \"/\" + APPSHOW(this.v); } }\nconsole.log(new {P}K().more());", ["{P}H"]),
        new("extends-derived", "extends through a library-derived class", "inheritance",
            "export class {P}H { v: {T}; constructor(v: {T}) { this.v = v; } describe(): string { return LIBSHOW(this.v); } }\nexport class {P}D extends {P}H { constructor(v: {T}) { super(v); } }",
            "class {P}K extends {P}D { constructor() { super({S}); } more(): string { return this.describe() + \"/\" + APPSHOW(this.v); } }\nconsole.log(new {P}K().more());", ["{P}D"]),
        new("implements-view", "an implements listing used as a view", "inheritance",
            "export interface {P}I { get(): {T}; }\nexport class {P}H implements {P}I { get(): {T} { return {S}; } }",
            "const {P}i: {P}I = new {P}H();\nconst {P}r = {P}i.get();\nconsole.log(TOP({P}r));", ["{P}H"], ["{P}I"]),
        new("union-member", "union member", "container",
            "export function {P}f(x: {TA} | boolean): string { return typeof x === \"boolean\" ? \"bool\" : LIBSHOW(x); }",
            "console.log({P}f({S}) + \" \" + {P}f(true));", ["{P}f"]),
        new("array-element", "array element", "container",
            "export function {P}f(xs: {TA}[]): string { let r = \"\"; for (const x of xs) r = r + LIBSHOW(x) + \";\"; return r; }\nexport function {P}g(): {TA}[] { return [{S}]; }",
            "console.log({P}f([{S}, {S}]));\nconst {P}a = {P}g();\nconst {P}r = {P}a[0];\nconsole.log(TOP({P}r));", ["{P}f", "{P}g"]),
        new("map-value", "Map value", "container",
            "export function {P}f(m: Map<string, {T}>): string { return m.has(\"k\") ? LIBSHOW(m.get(\"k\")!) : \"none\"; }\nexport function {P}g(): Map<string, {T}> { const m = new Map<string, {T}>(); m.set(\"k\", {S}); return m; }",
            "const {P}m = new Map<string, {T}>();\n{P}m.set(\"k\", {S});\nconsole.log({P}f({P}m));\nconst {P}r = {P}g().get(\"k\")!;\nconsole.log(TOP({P}r));", ["{P}f", "{P}g"]),
        new("set-value", "Set value", "container",
            "export function {P}f(s: Set<{T}>): string { let r = \"\"; for (const x of s) r = r + LIBSHOW(x); return r; }\nexport function {P}g(): Set<{T}> { const s = new Set<{T}>(); s.add({S}); return s; }",
            "const {P}s = new Set<{T}>();\n{P}s.add({S});\nconsole.log({P}f({P}s) + \" \" + {P}g().size);", ["{P}f", "{P}g"]),
        new("type-argument", "type argument", "container",
            "export class {P}Box<U> { constructor(readonly item: U) {} get(): U { return this.item; } }\nexport function {P}f(b: {P}Box<{T}>): string { return LIBSHOW(b.get()); }",
            "const {P}b = new {P}Box<{T}>({S});\nconsole.log({P}f({P}b));\nconst {P}r = {P}b.get();\nconsole.log(TOP({P}r));", ["{P}Box", "{P}f"]),
        new("shape-member", "shape member", "container",
            "export interface {P}W { v: {T} }\nexport function {P}f(w: {P}W): string { return LIBSHOW(w.v); }\nexport function {P}g(): {P}W { return { v: {S} }; }",
            "console.log({P}f({ v: {S} }));\nconst {P}r = {P}g().v;\nconsole.log(TOP({P}r));", ["{P}f", "{P}g"], ["{P}W"]),
        new("callback", "a library callback into importer code", "control",
            "export function {P}f(cb: (x: {T}) => string): string { return cb({S}); }",
            "console.log({P}f((x: {T}) => \"cb \" + APPSHOW(x)));", ["{P}f"]),
        new("throw-catch", "a thrown and caught value", "control",
            "export function {P}f(x: {T}): void { throw x; }",
            "try { {P}f({S}); } catch (e) { console.log(e instanceof {C} ? \"caught \" + APPSHOW(e) : \"other\"); }", ["{P}f"]),
        new("await-result", "await, the library's task", "control",
            "export async function {P}f(x: {T}): Promise<{T}> { return x; }",
            "const {P}r = await {P}f({S});\nconsole.log(TOP({P}r));", ["{P}f"]),
        new("await-param", "await, the importer's task", "control",
            "export async function {P}f(p: Promise<{T}>): Promise<string> { const x = await p; return LIBSHOW(x); }",
            "async function {P}mk(): Promise<{T}> { return {S}; }\nconsole.log(await {P}f({P}mk()));", ["{P}f"]),
    ];

    // The boundaries, one column each (design section 7).
    public static readonly (string Id, string Title)[] Boundaries =
    [
        ("B0", "one file (the oracle)"),
        ("B1", "two files in one project"),
        ("B2", "a library and an importer"),
        ("B3", "two libraries and one importer: the type in one, the position in the other"),
        ("B4", "a schema 5 re-export: the position's library re-exports the type"),
    ];

    // The validity table: why a combination has no case. Every other combination is a cell.
    public static string? NotApplicable(Construct construct, Position position)
    {
        if (construct.Templates is { } templates)
            return templates.ContainsKey(position.Id) ? null : construct.NotATypeReason;
        if (position.Id == "throw-catch" && construct.Thrown is null)
            return "only an object of a class is thrown (profile section 7, P-3), and a catch tests it with instanceof";
        if (position.Id == "accessor-compound" && construct.Id is not ("number" or "string"))
            return "a compound update needs a number or a string";
        if (position.Id is "await-result" or "await-param" && construct.Id is "promise" or "promise-void")
            return "a task of a task flattens: Promise<Promise<T>> is not a distinct type";
        if (position.Id is "union-member" && construct.Id is "boolean")
            return "the position's own member is boolean, so the union does not keep the construct apart";
        if (position.Id is "fn-param-optional" && construct.Id is "optional-absent")
            return "an optional parameter of a type that includes undefined cannot tell absence from the value";
        return null;
    }
}

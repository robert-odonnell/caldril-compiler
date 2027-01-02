using Caldril.TypeScript.Frontend.Findings;

namespace Caldril.TypeScript.Frontend.Tests;

// How a program sees a difference. Value is the exception the owner decided by name: the program gets another value.
public enum DifferenceForm
{
    Type,
    Refusal,
    NotBuiltYet,
    Trap,
    Throw,
    Value,
    // The result agrees with JavaScript for this historical difference.
    Agreement,
}

// Each example records a current or historical difference. Its sources are the refusal rules named here and
// every '@caldril-difference' tag with its id in the compiler, the runtime library and lib.profile.d.ts. Expected is what
// the example prints (Throw, Value, Agreement), or part of the diagnostic or trap (Type, Refusal, NotBuiltYet, Trap).
internal sealed record Difference(
    string Id, string Area, string JavaScript, string Caldril, DifferenceForm Form, string Reason, string Example, string Expected, params ProfileRule[] Rules)
{
    internal bool HasSourcePosition { get; init; }
    internal TestLevel Level { get; init; } = TestLevel.Level4;
}

internal static class DifferencesFromJavaScript
{
    // Rules of the value and library sections that restrict a name JavaScript does not have.
    public static readonly ProfileRule[] OfRillAlone =
    [
        Refusals.ProvideAtTopLevel, Refusals.GlobalThisTokenOperations, Refusals.IsolatedFunction,
        Refusals.IsolatedOptions, Refusals.ProviderTypeHeritage, Refusals.TokenAnnotation,
        Refusals.ProvisionTokenInterface, Refusals.ProvisionTokenUse, Refusals.ProvideDeclaration, Refusals.ProvidersArgument, Refusals.ProvidersFunctionValue,
        Refusals.ExportedGenericOverride,
    ];

    public static readonly Difference[] Rows =
    [
        // ---- text ----
        new("TSD-001", "Strings", "Length, index and position count UTF-16 units.",
            "Level 4 uses UTF-16 positions.", DifferenceForm.Agreement,
            "An indexed unit can be half of a surrogate pair.",
            """const s = "a😀b"; console.log(s.length, s.indexOf("b"), s.charCodeAt(1));""", "4 3 55357"),
        new("TSD-002", "Strings", "Relational comparison and default sort use UTF-16 units.",
            "Level 4 compares UTF-16 units.", DifferenceForm.Agreement, "The high surrogate precedes U+FF5E.",
            """console.log("😀" > "～", ["😀", "～"].sort().join(""));""", "false 😀～"),
        new("TSD-003", "Strings", "A string may hold half of a surrogate pair.",
            "A literal can hold a lone surrogate.", DifferenceForm.Agreement, "Read its code unit before console encoding.",
            "console.log(\"\\uD83D\".charCodeAt(0));", "55357", Refusals.LoneSurrogate),
        new("TSD-004", "Strings", "s[n] and a[n] are undefined at a position that does not exist, and a write there grows the array.",
            "Level 3 checks a required array index.", DifferenceForm.Trap, "The consuming operation relies on this check.",
            "const a = [1, 2]; const n = 2; console.log(a[n]);", "InvalidArray: InRange") { Level = TestLevel.Level3, HasSourcePosition = true },
        new("TSD-005", "Strings", "A numeric string can be used as an array key.",
            "An indexed read that assumes the position exists is not in Caldril at level 4.", DifferenceForm.Refusal, "Use a numeric position and handle absence.",
            """const a = [1, 2]; console.log(a["0"]);""", "An indexed read that assumes the position exists is not in Caldril at level 4.", Refusals.ArrayIndexKey, Refusals.StringIndexKey),
        new("TSD-006", "Strings", "toLocaleString follows the host's locale.", "Number.toLocaleString has no lowering yet.", DifferenceForm.NotBuiltYet,
            "The standard declaration accepts the call, but the runtime needs a locale service.",
            "console.log((5).toLocaleString());", "Caldril cannot yet compile `Number.toLocaleString`."),
        new("TSD-007", "Strings", "$&, $1 and the like have a meaning in the replacement of a string pattern.",
            "A computed replacement can include the matched text.", DifferenceForm.Agreement,
            "The $& directive stands for the whole match.",
            """
            const text = "$" + "&";
            console.log("abc".replace("b", "[" + text + "]"));
            """, "a[b]c", Refusals.ReplacementDirective),
        new("TSD-008", "Strings", "concat takes any number of strings; match and search also take a string.",
            "A string can supply the search pattern.", DifferenceForm.Agreement, "The string becomes a regular expression.",
            """console.log("a.b".search("."));""", "0"),
        new("TSD-009", "Strings", "TypeScript maps the case of a literal type with an older Unicode table.",
            "Level 4 refuses a literal type whose case mapping differs at run time.", DifferenceForm.Refusal,
            "The checker and runtime must agree on the literal value.",
            "const c: Capitalize<'ƛx'> = 'ƛx'; console.log(c);", "TypeScript maps 'ƛx' to 'ƛx' and the runtime gives 'Ƛx'.", Refusals.LiteralCaseMapping),
        // ---- numbers ----
        new("TSD-010", "Numbers", "toString(radix) writes fractions.",
            "A non-decimal radix can represent the fractional part.", DifferenceForm.Agreement, "One half is the first binary fraction.",
            "console.log((0.5).toString(2));", "0.1"),
        new("TSD-011", "Numbers", "toFixed, toExponential and toPrecision convert their argument, and the last two may omit it.",
            "Precision can be omitted.", DifferenceForm.Agreement, "An omitted precision requests ordinary number formatting.",
            "console.log((1.5).toPrecision());", "1.5"),
        new("TSD-012", "Numbers", "Unary + converts its operand to a number.",
            "Strict TypeScript requires an operand of known type.", DifferenceForm.Type,
            "Narrow an unknown value before converting it.",
            """function parse(s: unknown) { return +s; }""", "'s' is of type 'unknown'.", Refusals.UnaryPlus, Refusals.ArithmeticOperand, Refusals.Comparison),
        new("TSD-013", "Numbers", "Number(x) converts any value; Number.isInteger and its kin take any value.",
            "Number.isInteger accepts nonnumeric inputs.", DifferenceForm.Agreement, "The test does not coerce text to a number.",
            """console.log(Number.isInteger("5"));""", "false"),
        new("TSD-015", "Numbers", "x.toFixed(d) writes 1e21 and above in exponential form.", "The threshold includes 1e21.",
            DifferenceForm.Agreement, "Large magnitudes use ordinary number formatting.",
            "console.log((1e21).toFixed(1));", "1e+21"),
        new("TSD-016", "Numbers", "** and Math.pow may differ between engines in the last digit.", "They give one result on every host.",
            DifferenceForm.Value, "A program gives the same numbers everywhere.",
            "const x = 1.45; console.log(x ** 3);", "3.0486249999999995"),

        // ---- conditions and absent values ----
        new("TSD-020", "Absent values", "Any value is a condition; 0, NaN, 0n and \"\" are false.",
            "A condition tests the value for truth.", DifferenceForm.Agreement, "Zero selects the false branch.",
            "const n: number | undefined = [0].at(0); if (n) console.log(n); else console.log(\"zero\");", "zero", Refusals.BooleanOperands),
        new("TSD-021", "Absent values", "Any value may be compared with null or undefined.",
            "A strict null comparison is allowed.", DifferenceForm.Agreement, "A present string differs from null.",
            """const x: string | undefined = ["a"].at(0); console.log(x === null);""", "false", Refusals.AbsentComparison),
        new("TSD-022", "Absent values", "x! and x as T do nothing at run time.",
            "Level 3 checks an asserted Map result.", DifferenceForm.Trap, "The consuming operation relies on this check.",
            """const m = new Map<string, number>(); console.log(m.get("a")!);""", "TypeMismatch: expected a value of type number") { Level = TestLevel.Level3, HasSourcePosition = true },
        new("TSD-023", "Absent values", "A call without a result gives undefined, which is a value.",
            "A switch can compare a void result.", DifferenceForm.Agreement, "A function with no return statement supplies undefined.",
            """function f(): void { } switch (f()) { default: console.log("d"); }""", "d", Refusals.VoidSwitch, Refusals.VoidConditionalBranch),
        new("TSD-024", "Any", "TypeScript lets a value of any go anywhere untested.",
            "Level 3 checks the value entering the number slot.", DifferenceForm.Trap, "The consuming operation relies on this check.",
            """const a: any = "one"; const n: number = a; console.log(n);""", "TypeMismatch: expected a value of type number") { Level = TestLevel.Level3, HasSourcePosition = true },
        new("TSD-025", "Any", "Every value has a text: String(x) writes an object as [object Object] and an array as its elements.",
            "A plain object with an unknown static type has a default text.", DifferenceForm.Agreement,
            "The conversion uses the object's runtime kind.",
            """const u: unknown = { a: 1 }; console.log(String(u));""", "[object Object]"),
        new("TSD-026", "Any", "\"k\" in o answers for any object.",
            "A Map seen as object still has its size property.",
            DifferenceForm.Agreement, "The in operator includes inherited accessors.",
            """function has(o: object): boolean { return "size" in o; } console.log(has(new Map<string, number>()), has({}));""", "true false"),

        // ---- arrays ----
        new("TSD-030", "Arrays", "An array may have missing elements ([1, , 3]).",
            "An omitted array element is not in Caldril at level 4.", DifferenceForm.Refusal, "Use a dense list.",
            "console.log([1, , 3].length);", "An omitted array element is not in Caldril at level 4.", Refusals.ArrayHole),
        new("TSD-031", "Arrays", "A longer length makes missing elements.",
            "A length write cannot create holes.", DifferenceForm.Trap, "The consuming operation relies on this check.",
            "const a = [1]; const n = 5; a.length = n; console.log(a.length);", "InvalidArray: NoHoles", Refusals.ArrayLengthGrowth) { Level = TestLevel.Level3, HasSourcePosition = true },
        new("TSD-032", "Arrays", "The slots of new Array(n) are missing, and read as undefined.",
            "An array operation that can leave a hole is not in Caldril at level 4.", DifferenceForm.Refusal, "Initialize every element.",
            "const a = new Array<number>(3); console.log(a[0]);", "An array operation that can leave a hole is not in Caldril at level 4.", Refusals.UnwrittenArraySlot),
        new("TSD-033", "Arrays", "A callback that shortens the array it walks leaves the rest out.",
            "This iteration requires the next element.", DifferenceForm.Trap, "The consuming operation relies on this check.",
            "const a = [1, 2, 3]; a.map(x => { a.length = 1; return x; });", "InvalidArray: The callback made the array shorter, so the next element is gone.") { Level = TestLevel.Level3 },
        new("TSD-034", "Arrays", "TypeScript lets a Dog[] be written through an Animal[], and a number be any numeric enum's value.",
            "Writing or deleting a field through an incompatible type is not in Caldril at level 4.", DifferenceForm.Refusal, "A string could enter a numeric array.",
            "const a: number[] = [1]; const b: (number | string)[] = a; b.push(\"x\");", "Writing or deleting a field through an incompatible type is not in Caldril at level 4.", Refusals.ProfileAssignability, Refusals.WritableArrayCovariance, Refusals.WritableDictionaryValue, Refusals.FreshArrayElement),
        new("TSD-035", "Arrays", "sort() without a comparator orders any elements by their text, so 10 comes before 9.",
            "Default sorting uses the text of each number.", DifferenceForm.Agreement, "The text of 10 sorts before the text of 9.",
            "console.log([10, 9].sort().join());", "10,9", Refusals.SortWithoutComparator),
        new("TSD-036", "Arrays", "flat takes any number as its depth.",
            "A computed depth is accepted.", DifferenceForm.Agreement, "Two levels expose all three elements.",
            "const depth = Number(\"2\"); console.log([1, [2, [3]]].flat(depth).length);", "3", Refusals.FlatDepth),
        new("TSD-037", "Arrays", "concat takes any mix of arrays and values.",
            "A concat call accepts values and arrays together.", DifferenceForm.Agreement, "A single element and the elements of the second array are appended.",
            "console.log([1].concat(2, [3]).join());", "1,2,3"),
        new("TSD-038", "Arrays", "TypeScript narrows an array that passed every with a type guard.",
            "An every predicate can narrow array elements.", DifferenceForm.Agreement, "The predicate excludes undefined.",
            """const xs: (string | undefined)[] = ["a"]; if (xs.every(x => x !== undefined)) { const ys: string[] = xs; console.log(ys.length); }""", "1"),
        new("TSD-039", "Arrays", "thisArg sets a function's this.",
            "The callback receives the supplied thisArg at level 3.", DifferenceForm.Agreement, "The mapping call provides the receiver.",
            "class A { k = 2; m(x: number) { return x * this.k; } } const a = new A(); console.log([1].map(a.m, new A()).join());", "2", Refusals.ThisArgument) { Level = TestLevel.Level3 },
        new("TSD-040", "Arrays", "join and String() give any object a text (\"[object Object]\").",
            "Joining an array converts plain objects to text.", DifferenceForm.Agreement, "An ordinary object has a default text conversion.",
            "console.log([{ a: 1 }].join());", "[object Object]", Refusals.JoinElementText),
        new("TSD-041", "Arrays", "Array.isArray gives any[].", "It gives readonly unknown[]. A value of an open type can then only be read as that array, or copied with [...x].",
            DifferenceForm.Type, "The elements' type is not known.",
            "function f(x: string | number[]) { if (Array.isArray(x)) { x.push(\"a\"); } } f([1]);", "not assignable to parameter of type 'number'"),
        new("TSD-043", "Arrays", "A filter's type guard is TypeScript's word.",
            "Narrowing filtered elements without testing them is not in Caldril at level 4.", DifferenceForm.Refusal, "Test the element before narrowing it.",
            "const xs: unknown[] = [1]; const ys = xs.filter((x): x is { a: number } => true); console.log(ys.length);", "Narrowing filtered elements without testing them is not in Caldril at level 4.", Refusals.FilterUnknownTest, Refusals.FilterNever),
        new("TSD-044", "Arrays", "An Iterable<T> or AsyncIterable<T> is the value it was given.",
            "Comparing iterables tests identity.", DifferenceForm.Agreement, "Separate arrays are separate values.",
            "function f(x: Iterable<number>, y: Iterable<number>): boolean { return x === y; } console.log(f([1], [1]));", "false", Refusals.IterableIdentity),
        new("TSD-045", "Arrays", "sort puts undefined last and does not ask the comparator about it.", "The comparator sees only defined elements.",
            DifferenceForm.Agreement, "Undefined values follow every defined element.",
            """
            const a: (number | undefined)[] = [2, undefined, 0];
            a.sort((x, y) => {
                if (x === undefined || y === undefined) throw new Error("unexpected comparison");
                return x - y;
            });
            console.log(a.join(), a.at(-1) === undefined);
            """, "0,2, true"),
        new("TSD-046", "Arrays", "a.with(i, v) throws RangeError for an index outside the array, and drops an index's fraction.",
            "The index is truncated and a range error can be caught.", DifferenceForm.Agreement, "Check the converted index before updating the copy.",
            """
            const a = [1, 2];
            console.log(a.with(1.5, 3).join());
            try { a.with(5, 1); } catch (e) { console.log(e instanceof RangeError, a.join()); }
            """, "1,3\ntrue 1,2"),
        new("TSD-047", "Arrays", "Array.from({ length: n }) takes a negative or a fractional length.", "The length is truncated and bounded below by zero.", DifferenceForm.Agreement,
            "The array-like input uses the converted length.",
            "function count(n: number) { return Array.from({ length: n }, () => 0).length; } console.log(count(-1), count(2.5));", "0 2"),

        // ---- objects and dictionaries ----
        new("TSD-050", "Dictionaries", "A key that is not there reads as undefined.",
            "Level 3 checks a required dictionary entry.", DifferenceForm.Trap, "The consuming operation relies on this check.",
            """const d: Record<string, number> = {}; console.log(d["a"]);""", "TypeMismatch: KeyPresent") { Level = TestLevel.Level3, HasSourcePosition = true },
        new("TSD-051", "Dictionaries", "Array index keys come first in ascending order.",
            "Other string keys keep insertion order, including in JSON.", DifferenceForm.Agreement,
            "Object.keys and JSON.stringify follow ordinary own key order.",
            """const d: Record<string, number> = { b: 1, "2": 2, a: 3, "1": 4 }; console.log(Object.keys(d).join(), JSON.stringify(d));""", "1,2,b,a {\"1\":4,\"2\":2,\"b\":1,\"a\":3}"),
        new("TSD-052", "Dictionaries", "A dictionary inherits toString, constructor and the like, and 'in' finds them.",
            "The in operator sees the prototype, but a typed entry read returns undefined for a missing key.",
            DifferenceForm.Value, "Only dictionary entries can supply a value of the declared element type.",
            """
            const d: Record<string, number | undefined> = {};
            console.log(d["toString"] === undefined, "toString" in d, Object.hasOwn(d, "toString"));
            """, "true true false"),
        new("TSD-053", "Dictionaries", "Object.hasOwn, Object.keys, Object.values and Object.entries take any object.",
            "Object.hasOwn tests an instance field.", DifferenceForm.Agreement, "The constructor initializes an own property.",
            "class P { a = 1 } console.log(Object.hasOwn(new P(), \"a\"));", "true", Refusals.DictionaryOwnership, Refusals.DictionaryEnumeration),
        new("TSD-054", "Dictionaries", "TypeScript takes an assertion's or a guard's word that a value is a dictionary.",
            "Accessing an object through `any` or `unknown` is not in Caldril at level 4.", DifferenceForm.Refusal, "A type assertion does not check the dictionary entries.",
            "const u: unknown = {}; const d = u as Record<string, number>; console.log(Object.keys(d).length);", "Accessing an object through `any` or `unknown` is not in Caldril at level 4.", Refusals.DictionaryAssertion, Refusals.DictionaryPredicate, Refusals.FiniteRecordKey, Refusals.FiniteRecordFieldType),
        new("TSD-055", "Dictionaries", "delete removes any key.",
            "Deleting a property with `delete` is not in Caldril at level 4.", DifferenceForm.Refusal, "An entry can also be a declared field.",
            """interface D { [key: string]: number; a: number } const d: D = { a: 1 }; const k = "a" + ""; delete d[k]; console.log("x");""", "Deleting a property with `delete` is not in Caldril at level 4.", Refusals.DeleteOnKeyedDictionary),
        new("TSD-056", "Dictionaries", "A pattern may take any computed key (const { [k]: v } = o).",
            "A computed pattern key is evaluated at level 3.", DifferenceForm.Agreement, "The rest excludes the selected name.",
            """const f = (o: { a: number; b: number }, k: "a" | "b") => { const { [k]: v, ...rest } = o; return [v, rest]; }; console.log(JSON.stringify(f({ a: 1, b: 2 }, "a")));""", "[1,{\"b\":2}]", Refusals.DestructuringComputedKey) { Level = TestLevel.Level3 },
        new("TSD-057", "Dictionaries", "A spread copies every member of the object, whatever its type says, and Object.keys, Object.values, Object.entries, for…in and console.log list every one.",
            "At level 3 a spread copies the actual own fields.", DifferenceForm.Agreement, "The narrower view still refers to the original value.",
            "interface A { a: number } interface D { a: number; d?: number } const y = { a: 1, d: 2 }, seen: A = y, copy: A = { ...seen }, all: D = { ...copy }; if (all.d === 2) console.log(Object.values(seen).length);", "2") { Level = TestLevel.Level3 },
        // spec: CMP-HIL-014(6)
        new("TSD-058", "Objects", "A field declared without a value is set to undefined when its class is initialized.",
            "An optional field replaces a value written by a base constructor call.", DifferenceForm.Agreement, "Initialization defines an own property.",
            """
            class A { constructor() { this.m(); } m(): void { } }
            class B extends A { f?: number; override m(): void { this.f = 1; } }
            const b = new B();
            console.log(b.f, Object.hasOwn(b, "f"));
            """, "undefined true"),

        // ---- JSON and dates ----
        new("TSD-060", "JSON", "JSON.parse gives any.",
            "Using a value of type `any` without narrowing it is not in Caldril at level 4.", DifferenceForm.Refusal, "Narrow the parse result before reading a property.",
            """console.log(JSON.parse("{}").a);""", "Using a value of type `any` without narrowing it is not in Caldril at level 4."),
        new("TSD-061", "JSON", "JSON.stringify takes any value, a replacer and an indent, and leaves out what it cannot write.",
            "An ordinary class instance can be serialized.", DifferenceForm.Agreement, "A Set has no enumerable own data fields.",
            "class A { a = 1; b = new Set([2]); } console.log(JSON.stringify(new A()));", "{\"a\":1,\"b\":{}}", Refusals.JsonStringify, Refusals.JsonDirectCall, Refusals.JsonStore),
        new("TSD-062", "JSON", "JSON text may nest as deeply as memory allows.", "More than 128 levels throws RangeError.", DifferenceForm.Throw,
            "Text from outside does not decide how much stack is used.",
            """
            try { JSON.parse("[".repeat(200) + "]".repeat(200)); console.log("read"); } catch (e) { console.log(e instanceof RangeError); }
            """, "true"),
        new("TSD-063", "Dates", "An invalid date has a time value of NaN.",
            "The invalid date exists and its time is NaN.", DifferenceForm.Agreement, "Reading the time does not require a valid calendar date.",
            """function read(s: string) { return new Date(s); } console.log(Number.isNaN(read("x").getTime()));""", "true"),
        new("TSD-064", "Dates", "new Date() reads the clock, and dates have local fields, setters and a text.",
            "The numeric Date constructor uses UTC.", DifferenceForm.Agreement, "The month index starts at zero. This example uses a UTC host.",
            "console.log(new Date(2020, 1, 1).getTime());", "1580515200000", Refusals.DateWithoutInstant),
        new("TSD-065", "JSON", "JSON.stringify writes a Map as {}.",
            "A Map serializes as an empty object.", DifferenceForm.Agreement, "Map entries are not enumerable own fields.",
            """const u: unknown = new Map<string, unknown>([["a", 1]]); console.log(JSON.stringify(u));""", "{}") { Level = TestLevel.Level3 },
        new("TSD-066", "Dates", "A fractional second can be written with a single digit.", "One fractional digit represents tenths of a second.", DifferenceForm.Agreement,
            "A tenth of a second is 100 milliseconds.",
            """function read(s: string) { return new Date(s); } console.log(read("2024-05-06T07:08:09.1Z").getUTCMilliseconds());""", "100"),

        // ---- promises, errors and generators ----
        new("TSD-070", "Promises", "await and a promise's result take any value, and call its then method if it has one.",
            "Awaiting an object with a nonstandard then signature has no lowering yet.", DifferenceForm.NotBuiltYet,
            "The method needs both PromiseLike callbacks.",
            "class T { then(f: (x: number) => void) { f(1); } } console.log(await new T());", "Caldril cannot yet compile await on an object whose then method does not match PromiseLike<T>.", Refusals.AwaitNonPromise),
        new("TSD-071", "Promises", "Anything can be thrown, and a promise rejected with anything or nothing.",
            "A thrown string can be caught.", DifferenceForm.Agreement, "The exception retains its value.",
            """try { throw "x"; } catch (e) { console.log(e === "x"); }""", "true", Refusals.ThrowNonClassObject, Refusals.RejectionReason),
        new("TSD-072", "Promises", "TypeScript types a caught reason, a cause's holder and an iterator's return value as any.",
            "Using a value of type `any` without narrowing it is not in Caldril at level 4.", DifferenceForm.Refusal, "Narrow the reason before reading its message.",
            """await Promise.reject(new Error("x")).catch(e => { console.log(e.message); });""", "Using a value of type `any` without narrowing it is not in Caldril at level 4."),
        new("TSD-073", "Generators", "A generator may yield in a finally, and rethrow after a yield.",
            "A generator may yield inside finally.", DifferenceForm.Agreement, "Iteration sees the second yield while leaving the protected body.",
            "function* g() { try { yield 1; } finally { yield 2; } } console.log([...g()].length);", "2", Refusals.GeneratorYieldInFinally, Refusals.GeneratorRethrowAfterYield),
        new("TSD-074", "Generators", "TypeScript's next() on a generator gives a result whose value may be any, and return() may omit its value.",
            "The done branch carries the return type.", DifferenceForm.Agreement, "Advance the iterator to its return before checking the value.",
            """function* g(): Generator<number, string> { yield 1; return "a"; } const it = g(); it.next(); const r = it.next(); if (r.done) { const s: string = r.value; console.log(s); }""", "a"),
        // ---- regular expressions ----
        new("TSD-080", "Regular expressions", "Without the u flag a pattern matches UTF-16 units.",
            "Level 4 uses Unicode matching only when requested.", DifferenceForm.Agreement, "A dot without u consumes one unit.",
            """console.log(/^.$/.test("😀"), /ß/i.test("ẞ"));""", "false false"),
        new("TSD-081", "Regular expressions", "test and exec with g or y continue from lastIndex.",
            "A global expression supports test.", DifferenceForm.Agreement, "A match advances lastIndex.",
            """const r = /a/g; console.log(r.test("aa"), r.lastIndex);""", "true 1", Refusals.StatefulRegex),
        new("TSD-082", "Regular expressions", "Patterns have backreferences.",
            "This regular expression is not in Caldril at level 4.", DifferenceForm.Refusal, "Compare captures after matching.",
            "console.log(/(a)\\1/.test(\"aa\"));", "This regular expression is not in Caldril at level 4.", Refusals.RegexBackreference),
        new("TSD-083", "Regular expressions", "A group that took no part in the match reads as undefined, though TypeScript types it string.",
            "Level 3 checks a capture consumed as a required string.", DifferenceForm.Trap, "The consuming operation relies on this check.",
            """const m = /(a)|b/.exec("b")!; console.log(m[1]);""", "TypeMismatch: LibraryHolds for string") { Level = TestLevel.Level3, HasSourcePosition = true },
        new("TSD-084", "Regular expressions", "A replacement's $<name> of a group that the pattern does not have puts nothing there.",
            "An unmatched group name contributes empty text.", DifferenceForm.Agreement, "The expression has a named group but no group named y.",
            """console.log("a".replace(/(?<x>a)/, "$<y>"));""", "", Refusals.ReplacementGroup),
        new("TSD-085", "Library", "setTimeout and setInterval fire at once for a delay that is NaN or longer than 2147483647 ms.", "They throw RangeError.", DifferenceForm.Throw,
            "Another delay than the one written would be a silent error.",
            "try { setTimeout(() => {}, Infinity); } catch (e) { console.log(e instanceof RangeError); }", "true"),
        new("TSD-086", "Library", "Date.UTC reads the years 0 to 99 as 1900 to 1999.", "Date.UTC also normalizes the month.", DifferenceForm.Agreement,
            "The year adjustment precedes month overflow.",
            "console.log(new Date(Date.UTC(50, 0)).getUTCFullYear(), new Date(Date.UTC(50, 12)).getUTCFullYear());", "1950 1951"),
        new("TSD-087", "Library", "A typed array whose length is NaN is empty.", "NaN converts to a zero length.", DifferenceForm.Agreement,
            "The constructor applies ToIndex before allocating the buffer.",
            """console.log(new Uint8Array(Number("12a")).length);""", "0"),

        // ---- collections, buffers, symbols and the rest ----
        new("TSD-090", "Collections", "A string cannot be added to a WeakSet.", "Strict TypeScript rejects a string element type.",
            DifferenceForm.Type, "Strings do not meet the WeakKey constraint.",
            "new WeakSet<string>();", "Type 'string' does not satisfy the constraint 'WeakKey'.", Refusals.WeakCollectionKey),
        new("TSD-091", "Collections", "union, intersection and the like take any set-like object with any elements.",
            "An intersection of sets with different element types has no lowering yet. Their union works.", DifferenceForm.NotBuiltYet, "The result needs a common element representation.",
            """console.log(new Set([1]).intersection(new Set([1, "a"])).size);""", "Caldril cannot yet compile a collection intersection."),
        new("TSD-092", "Buffers", "An ArrayBuffer may be resizable.", "The options argument has no lowering yet.", DifferenceForm.NotBuiltYet, "Use a fixed buffer.",
            "console.log(new ArrayBuffer(1, { maxByteLength: 2 }).byteLength);", "Caldril cannot yet compile buffer options.", Refusals.ResizableArrayBuffer),
        new("TSD-093", "Symbols", "Symbol() may be called anywhere, and a symbol has a text.",
            "Each Symbol call creates a distinct value.", DifferenceForm.Agreement, "A shared description does not establish identity.",
            """function f() { return Symbol("a"); } console.log(f() === f());""", "false", Refusals.SymbolOutsideDeclaration, Refusals.UniqueSymbolDeclaration, Refusals.UniqueSymbolAssertion, Refusals.SymbolKeyedMember),
        new("TSD-094", "Symbols", "Symbol.for finds a symbol by its text, across the whole program.",
            "Symbol.for returns a symbol for a registry key.", DifferenceForm.Agreement, "Two requests for the same key agree.",
            """const s = Symbol.for("a"); console.log(s === Symbol.for("a"));""", "true"),
        new("TSD-095", "Console", "console.log writes any value in the host's format, -0 as -0, and reads %s in its first argument.",
            "It writes each argument in one format of its own and a space between. An instance of a class without toString() is refused.", DifferenceForm.Value,
            "The output is the program's, the same on every host.",
            """console.log("%s", 1, null, 2n);""", "%s 1 null 2n", Refusals.ConsolePrinting),
        new("TSD-096", "Library", "A library function is a value like any other.",
            "A callback may be a library function.", DifferenceForm.Agreement, "The index becomes the radix argument.",
            """console.log(["1", "2"].map(parseInt).join());""", "1,NaN", Refusals.LibraryFunctionValue, Refusals.ParseIntValue, Refusals.StoredStringConversion, Refusals.StoredConversionMember),
        new("TSD-097", "Library", "globalThis is an object with every global.",
            "A globalThis reference can be stored.", DifferenceForm.Agreement, "The global object has object type.",
            "const g = globalThis; console.log(typeof g);", "object", Refusals.GlobalThisUse, Refusals.GlobalThisMember),
        // spec: CMP-HIL-006(10)
        new("TSD-098", "Library", "String.normalize converts text to the requested Unicode normalization form.",
            "Unicode normalization is unavailable.", DifferenceForm.NotBuiltYet, "Use a declared Unicode service.",
            """console.log("e\u0301".normalize("NFC"));""", "Unicode normalization is not available yet"),
        new("TSD-099", "Library", "A program can assign a global of the library (Number = ...), and NaN = 1 does nothing or throws.",
            "Assigning to a global or one of its properties is not in Caldril at level 4.", DifferenceForm.Refusal, "Use a local variable.",
            "NaN = 1;", "Assigning to a global or one of its properties is not in Caldril at level 4.", Refusals.LibraryBindingWrite),
        new("TSD-100", "Promises", "for await and an async yield* take turns for every step of a synchronous source.",
            "A queued tick runs before the body.", DifferenceForm.Agreement,
            "The async-from-sync iterator unwraps the value before the loop resumes.",
            """
            const order: string[] = [];
            async function each(): Promise<void> { for await (const n of [1]) order.push("item"); }
            const loop = each();
            const tick = Promise.resolve().then(() => { order.push("tick"); });
            await loop;
            await tick;
            console.log(order.join());
            """, "tick,item"),
        new("TSD-101", "Classes", "A field without an initializer becomes undefined after super() returns.",
            "The derived field replaces a value written by a base constructor call.", DifferenceForm.Agreement,
            "An ordinary field declaration defines an own property.",
            """
            class Base { constructor() { this.start(); } start(): void {} }
            class Counter extends Base { count: number | undefined; override start(): void { this.count = 1; } }
            console.log(new Counter().count);
            """, "undefined"),
        new("TSD-102", "Promises", "Promise.resolve and a then handler call the then method of any object they are given.",
            "Level 3 checks for a hidden then method.", DifferenceForm.Trap, "The consuming operation relies on this check.",
            "class Base { value = 7; } class Waiting extends Base { then(done: (value: number) => void) { done(1); } } const make = (): Base => new Waiting(); console.log((await Promise.resolve(make())).value, (await Promise.resolve(1).then(() => make())).value);", "TypeMismatch: A promise is given an object whose type does not show that it has a 'then' method.") { Level = TestLevel.Level3, HasSourcePosition = true },
        // spec: CMP-HIL-019(1)
        new("TSD-103", "Promises", "Leaving an await using scope waits a turn even for a null resource.",
            "The queued callback runs before the scope exits.", DifferenceForm.Agreement, "The disposal step still suspends.",
            """
            const order: string[] = [];
            async function leave(): Promise<void> { { await using none = null; } order.push("left"); }
            const tick = Promise.resolve().then(() => { order.push("tick"); });
            const left = leave();
            await left;
            await tick;
            console.log(order.join());
            """, "tick,left"),
        // spec: CMP-HIL-014(1)
        new("TSD-111", "Classes", "Two objects of a class give one function for a method, so a.m === b.m is true.",
            "Both instances give the same unbound method.", DifferenceForm.Agreement,
            "Reading a method does not bind the receiver.",
            """
            class A { m(): number { return 1; } }
            const a = new A(), f = a.m, g = new A().m;
            console.log(f === a.m, f === g, new Set([f, g]).size);
            """, "true true 1", Refusals.MethodIdentity),
    ];
}

# upgrade-check

For one move only: a consumer that goes from the install line (type rules 2, one absent value at run time) to
main (type rules 3, where null and undefined are two values). Delete this directory, its line in
`Caldril.TypeScript.Frontend.csproj` and its two in `Caldril.Compiler.slnx` when the consumers have moved. It is not packed.

Some programs compile on both sides and give another answer, with no diagnostic. This lists the places, with the
reason and the usual correction. `consumer-upgrade.md` in caldril-system describes the whole move.

```
dotnet run --project eng/upgrade-check -c Release -- lib/Lib.rproj app/App.rproj
```

**Give every project of the system at once.** They are checked from source as one program, so generic code in a
library is judged by the types that the programs give it: `orElse<T>` is listed if some call has `T` as
`number | null`, and the report names that call. No project has to be built first, and the install line's `.rmod`
files are not read. A library that you have only as a module needs one that main's `caldril-compile` built (`-r`).

## What it lists

| Kind | Example | Listed when |
|---|---|---|
| A test for one absent value | `v === undefined`, `case null:` | the value can be the other one |
| null and undefined compared | `a === b` | one can be null while the other is undefined |
| A default that null took | `{ v = d }`, `(x = d)` | the value can be null |
| null and undefined as keys or elements | `map.get(k)`, `new Set(xs)`, `xs.includes(x)`, `a.union(b)` | both can be there. One entry for each collection in a class or function |
| typeof of null | `typeof v` as text, or against `"undefined"` or `"object"` | the value can be null |
| The text of null | `${v}`, `"" + v`, `String(v)`, `console.log(v)` | the value can be null, and null is not its only absent value |
| The order of an intersection | `a.intersection(b)` | always |
| The order of keys in JSON text | `JSON.stringify(d)` | a dictionary or parsed JSON is in what is written, so a key can be a whole number |
| The text of a negative zero | `${n}`, `n.toFixed(2)` | counted. `--zero` lists them, since no type says which numbers can be -0 |

It leaves out forms that ask for both, such as `x === null || x === undefined`, `x == null` and `??`.

Generic code that no given project uses with null or undefined is counted, and `--all` lists it. Use it for a library
whose other users you did not give.

## What it cannot see

- **A value that its type is wrong about**: after `as`, or from a class that a wider type hides.
- **Anything behind an error.** A type error leaves a place without a type, so the report ends with `NOT COMPLETE` and the
  errors, and the exit code is 2. Correct those first: most are forms that main refuses, or imports of Caldril modules.

Exit code: 0 nothing found, 1 something found, 2 not complete.

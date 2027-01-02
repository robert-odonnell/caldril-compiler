# Caldril compiler

This repository holds the .NET 10 TypeScript compiler for the Caldril VM, its tools
(caldril-compile, caldril-index, caldril-browser and the rest), the TypeScript runtime library and the VS Code
extension under `editors/vscode`. caldril-system mounts it at `components/caldril-compiler`, beside
its siblings caldril-rdpg, caldril-contracts and caldril-vm, and holds the specification it implements
([`../../spec`](../../spec/README.html)). The C++ VM is a separate consumer under
[`../caldril-vm`](../caldril-vm/README.md); the compiler never embeds it.

## Solution layout

`Caldril.Compiler.slnx` groups the implementation by the ownership boundaries in
the specification:

- `Caldril.Rmod.Assembler` owns the public RMOD v10 catalog, bytecode and module
  construction model, producer verification, serialization and the writing of module files (`Artifacts/`).
  `Core/` holds what every layer above it shares: source text, diagnostics, ids and the compilation budget.
- `Caldril.Backend` verifies executable IR and emits modules through the public assembler API.
- `Caldril.Hil` holds the high-level IL that describes a checked TypeScript program, its verifier, the analyses over it and
  the table of what each level refuses (`Bans.txt`). `Caldril.Hil.Run` interprets it, which is how level 1 runs.
- `Caldril.TypeScript.Frontend` checks TypeScript and builds HIL in `Hil/`. A library publishes its
  declarations and checked definitions in a [HIL object](../../spec/40-compiler/29-hil-object-files.html).
  `HilLowering/` chooses storage and dispatch slots for the linked program and generates the
  executable IR that `Caldril.Backend` emits. `Manifest/` handles project inputs and file access.
  `Runtime/` provides the runtime operations that the compiler builds itself.
- `src/csharp/Caldril.TypeScript.Runtime/Library` builds the runtime object, `Caldril.TypeScript.Runtime.rhil`.
- `caldril-compile` is the compiler CLI; `caldril-index` writes the symbol index of TypeScript sources.
- `caldril-browser` republishes `caldril-compile`'s command contract to a browser as WebAssembly.
- [`Caldril.Compiler.Native`](src/csharp/tools/Caldril.Compiler.Native/caldril_compiler.h) exports
  a Native AOT C API for in-memory compilation. The build embeds the declaration pack, parsed
  trees and runtime object. `TypeScriptProgramCompiler.CompileHost` checks a guest library
  and links its object with named exports under one allocation budget and cancellation token.
  Build the platform library with `rl run embedding.build` from caldril-system.
- `hil` runs, checks and reports on the high-level IL of a program, `Caldril.ModuleGuard` compares two modules' contracts, and
  `Caldril.DeclarationWriter` writes the pinned declaration pack.

The frontend meets the rest of the system at the executable IR backend, the RMOD format and the VM.
Every module it writes passes the VM's loader and verifier, which, not the compiler, is the safety
boundary for any RMOD producer.

Structural TypeScript types run on the nominal VM. Every object value is the
raw handle of its instance, so `===` and `Map` and `Set` keys are true
identity. An object type that is not a class is a shape, compiled to a VM
interface whose conformance the compiler proves at compile time. Where writes
would make TypeScript's rules unsound the language is stricter: mutable
members are invariant, for example.

A compile names one of four levels. Level 1 is JavaScript, which only the high-level IL's interpreter runs. The VM runs
levels 2 to 4: `--level 2`, `3` or `4`, and 4 when none is given. A higher level refuses more. A program that cannot
be compiled at its level is refused; the compiler never tries another level or another generator
([levels and lowering](../../spec/40-compiler/28-from-the-hil-to-the-vm.html)).

Use `caldril-compile compile main.ts --level 4 --rewrite-hil` to try equivalent HIL for selected refusals.
The option is off by default. From level 2 it can rewrite `==` and `!=` for known primitive combinations,
nullable unions and reference identity. For example, `"01"` compares equal to the number `1` and unequal to
the string `"1"`. It can also turn direct string calls such as `s.substr(1, 2)` into `s.slice(1, 3)`.

For ordinary records, dictionaries and arrays, `for…in` can iterate a snapshot of the keys, skipping keys
removed before their turn. This includes a fresh `Object.assign` result when the target and sources
establish an ordinary object. A local plain object with property additions or deletions can use an ordered map
shared by its aliases when every use is known. If a key can be an array index, the snapshot orders
indices numerically before the other names, including keys added through another alias.
From level 3 the compiler can replace local `var` declarations with `let`, keeping a single binding
when closures share a loop variable.
From level 2 it can preserve a missing read as `undefined` when every use observes the raw value,
including through a destructuring binding. At level 4 it can guard a typed-array store against a
nonintegral or out-of-range index and defer a non-null check until the property is read.
A private function with known callers can read the original
argument count and unchanged positional arguments.

The compiler can follow the actual fields of local data objects through `any`, `unknown` and a second
writable type. An alias sees writes to the original. An object spread makes a fresh copy, including fields
hidden by an interface, when the compiler can account for the keys and their order. Object rest
destructuring keeps those hidden fields too and excludes the keys already taken by the pattern.
A private helper can return the copy even when its callers supply different hidden fields.
This also works for a fresh `Object.assign({}, input)` target. After a local deletion, an ordinary
object can be returned when its required fields remain present and no other alias can escape.
For `Object.values` and `Object.entries`, all the values, including hidden ones, must fit the result array.
The compiler checks the values actually written. For example, writes of `1` and `2` can supply a
field typed `1 | 2`. Incrementing that field produces a general `number` and loses this proof.
Computed writes count for every key they can name.

For `shape as Named`, a read of a single field only needs evidence for that field. A write through
a wider view can use the original field when every possible receiver accepts the value. The compiler
follows private aliases and calls in both directions. The shape algebra checks saved reads, individual
writes and the results of spreads. Another reference to the same object always sees its updates.
An inferred private copy may reach a declared return type through local constants. The compiler checks
hidden fields against that return type and keeps nested references shared. A caller-side assertion still
needs its own proof.

A helper can receive a wider view of an object if each write fits the original field. For instance,
a helper taking `Box<any>` can store `"x"` in a `Box<string>`. Passing a separate `Box<number>`
to a reader doesn't send it to the writer. This proof can follow nested data fields and a fresh
event object into known callbacks. If the callback can change, or the event is kept, the proof stops.

A private view of a dictionary with string keys can expose optional fields. A write must fit the dictionary
and every use of the field. For example, `String(q.sid)` can observe the actual value, including
`undefined`. Calling `q.sid.toUpperCase()` needs evidence that the value is a string at that read.

An array can be passed to a wider element type for reading, removal or reordering when every use
of that reference is known. The compiler follows private aliases, helper calls and the arrays
returned by `reverse` and `sort`. Elements remain shared. For example, a helper can pop and dispose
of listeners. It cannot keep the list or insert a disposable that is missing listener fields.

With `--rewrite-hil`, a `.tsx` file can use a known classic JSX factory that returns a scalar or a
plain data record. The compiler checks the tag, attributes and children against the factory's
parameters. An element without attributes passes `null`. An omitted optional child adds no argument.
The compiler checks the number and position of children when the factory takes a rest tuple.

Save this example as `card.tsx`.

```tsx
/** @jsxRuntime classic */
/** @jsx h */
interface Props { id: string; n?: number }
interface Card { tag: string; props: Props | null }
declare namespace h {
    namespace JSX {
        type Element = Card;
        interface IntrinsicElements { card: Props }
    }
}
function h(tag: string, props: Props | null): Card {
    return { tag, props };
}
const item = <card id="z" />;
console.log(JSON.stringify(item.props));
if (item.props) item.props.n = 4;
console.log(JSON.stringify(item.props));
```

Compile and run it with the following commands.

```sh
caldril-compile compile card.tsx --level 4 --rewrite-hil
caldril-run card.rmod --allow console:write
```

The program prints `{"id":"z"}`, then `{"id":"z","n":4}`. The factory can keep the original props
object. Optional fields stay absent until written, even if the write happens after the call.
A factory or component stored in a `const` must be initialized before use. Automatic JSX runtimes,
attribute spreads and calls the compiler cannot verify remain excluded.

The compiler checks the resulting HIL at the requested level and reports remaining refusals at their original
locations. Source files stay unchanged. Use the same flag with `--metadata` to check without writing a module,
or set `TypeScriptProject.RewriteHil` in the .NET API.
The [Excluded programs](tests/Caldril.Hil.Run.Tests/Excluded) include runnable examples for
[level 2](tests/Caldril.Hil.Run.Tests/Excluded/same-kind-equality.ts),
[level 3](tests/Caldril.Hil.Run.Tests/Excluded/local-var.ts) and
[level 4](tests/Caldril.Hil.Run.Tests/Excluded/typed-array-store.ts).
See [computed assignment](tests/Caldril.Hil.Run.Tests/Excluded/computed-assignment.ts) for a runtime key
checked with `Object.hasOwn` and [dynamic properties](tests/Caldril.Hil.Run.Tests/Excluded/dynamic-properties.ts)
for deletion and reinsertion through an alias.

The compiler can also preserve declared accessors as calls, widen a result when it knows every caller,
and check a literal choice of base class or the first iteration of a counted loop on a fresh syntax tree.
It keeps the original diagnostics if that second TypeScript check fails. Dynamic imports, decorators,
prototype changes, runtime property hooks and global mutation stay excluded. The flag does not change
regular expression syntax.

Run `dotnet test tests/Caldril.Hil.Tests -c Release --filter FullyQualifiedName~HilAlternatives` to check
the compiler against the interpreter's examples at every applicable level. Each accepted program runs
on the linked VM and must print the expected output. Each retained exclusion must still be refused.

The compiler is deliberately batch-only. It has no workspace,
incremental query graph, runtime host, or monolithic build-and-run CLI.

## Current status

The repository contains the end-to-end batch compiler and its single RMOD v10
contract. Completion is determined by the repository-level gate (`rl run repo.verify` on Linux) and the governed
conformance chapters, not by this feature summary.

- Strong IDs, diagnostics, the shared RMOD v10 opcode, intrinsic, and section
  catalogs, typed bytecode assembly, module construction, producer and consumer
  verification, and serialization path are implemented.
- Fresh `hello`, arithmetic, branch, loop, direct-call, and divide-by-zero
  modules are generated in C#, written as RMOD v10, and executed by the
  native `caldril-run` VM during the fragment test suite. Wrapping `i32`
  arithmetic, masked shifts, and the signed division/modulo overflow edge are
  covered on the same executable seam.
- `grammar/TypeScript.ebnf` is the tracked source grammar. `Caldril.TypeScript.Frontend` references rdpg's
  source generator, which generates the lexer and parser from it on every build;
  they compile against rdpg's `Rdpg.Runtime`.
- The `caldril-compile` command contract implements manifests, references, diagnostics, exit codes, verified RMOD emission, and atomic
  output publication. A diagnostic failure never replaces an existing module.
- For a program, `caldril-compile` emits one RMOD v10 image. Its structural module
  model carries portable types, origin libraries and their digests, imports and exports, callable and type
  templates, instantiation roots, tokens, layouts, closures, virtual and
  interface dispatch, exception regions, source spans, and patch/relocation
  metadata. The VM's reader, loader, linker, verifier, and template
  stamper consume that format. The exact boundary is documented in the
  [RMOD v10 contract](../../spec/60-contracts-and-host-profiles/02-rmod.html).
- Tests compile TypeScript at levels 2 to 4 and run it on the native VM: the language and library forms of the
  [TypeScript profile](../../engineering/typescript-evolution/phase-3/03-profile.html), projects that reference
  one another, generics from linked libraries, tasks, timers and isolates.
- `IntrinsicLifecycle.json`, in the caldril-contracts component, is the machine-readable lifecycle ledger
  for the [intrinsic contract](../../spec/60-contracts-and-host-profiles/04-intrinsic-contract.html).
  Focused tests check that the ledger covers every catalog ID exactly once,
  classifies public, internal and retired identities, and matches the machine arities.

## Build and test

The repository pins the .NET SDK in `global.json` and targets `net10.0` with C#
14. From the repository root, the complete Windows gate tests rdpg, builds and
tests the current Visual C++ VM and this solution, packages the toolchain, and
compiles and executes every checked-in example:

```powershell
pwsh -NoProfile -File .\eng\verify-windows.ps1
```

The component gates are `eng/test-windows.ps1`, `eng/build-windows.ps1`, and
`eng/test-examples.ps1`.

To build only the VM from an x64 Visual Studio developer PowerShell, run from
`../caldril-vm`:

```powershell
cmake --preset windows-msvc
cmake --build --preset windows-msvc-debug
ctest --preset windows-msvc-debug
```

Then, from this directory:

```powershell
dotnet restore Caldril.Compiler.slnx
dotnet build Caldril.Compiler.slnx --no-restore
dotnet test Caldril.Compiler.slnx --no-build --no-restore
dotnet run --project src/csharp/tools/caldril-compile -- --help
dotnet run --project src/csharp/tools/caldril-index -- --status
```

For a source-to-runtime smoke test:

```powershell
dotnet run --project src/csharp/tools/caldril-compile -- path\to\main.ts -o main.rmod
..\caldril-vm\out\build\windows-msvc\Debug\caldril-disassemble.exe main.rmod
..\caldril-vm\out\build\windows-msvc\Debug\caldril-run.exe main.rmod
..\caldril-vm\out\build\windows-msvc\Debug\caldril-trace.exe main.rmod
```

## Building with libraries

Use a project without `main:` to publish a library. A project with `main:`
or a standalone TypeScript entry builds a program. From the caldril-system root,
the packaged tools can build and run Dispatch in three steps.

```sh
bin/caldril-compile examples/dispatch/Carriers.rproj -o examples/Carriers.rhil
bin/caldril-compile examples/dispatch.ts -r examples/Carriers.rhil -o examples/dispatch.rmod
bin/caldril-run examples/dispatch.rmod --allow "console:read,write" --allow spawn:invoke --allow "clock:invoke,delegate"
```

When the first argument is a `.ts` or `.rproj` path, the `compile` verb is optional.
Scripts can also use `caldril-compile compile <input> [options]`.

Repeat `-r` for each library in the dependency graph, or list the paths under
`references:` in the project manifest. Imports use the library's `module:`
identity followed by the source path. The object filename can differ from that
identity. The compiler finds `std/Caldril.TypeScript.Runtime.rhil` beside the tools.

The linker checks the name and digest of each pinned dependency. If an object
is missing, supply it to the link. If a pin has changed, rebuild its consumers
in dependency order. Rebuild a library that only has an old `.rmod` from source.
The linker shares one instance of a library within each program. Independently
linked programs have independent state.

### Linking a host without a main file

Use `caldril-compile link` when a host selects an exported function. For example, the
prepared-program benchmark provides a native facade and a policy library.

```sh
bench=components/caldril-vm/hosting/dotnet/benchmarks/prepared-program
bin/caldril-compile "$bench/ScopeFacade.rproj" -o ScopeFacade.rhil
bin/caldril-compile "$bench/ScopePolicy.rproj" -r ScopeFacade.rhil -o ScopePolicy.rhil
bin/caldril-compile link --host ScopePolicy --entry scopes.ts.check -r ScopePolicy.rhil -r ScopeFacade.rhil -o ScopePolicy.rmod
```

`--host` names the library that owns the entries. Include its object in the
references. Repeat `--entry` to select additional exports, or omit it to retain
all free exports of the host library. The linker keeps providers independently
of that selection. The host loads `ScopePolicy.rmod`, supplies the native
implementations and calls `scopes.ts.check`. Provider keys retain the defining
library's identity and object digest.

### Module tools

`Caldril.Rmod.FragmentTests` references only `Caldril.Rmod.Assembler`. That independent
dependency boundary is the executable C#-to-C++ seam. Set `CALDRIL_RUN_PATH` to
an alternate `caldril-run.exe` path when the preset output is not being used.

On Linux the pinned VM is the GCC 15 build of the `linux-gcc` preset,
`../caldril-vm/out/build/linux-gcc/Release/caldril-run` and its siblings (`rl run vm.build -- --config release --tools`), and
`eng/verify-linux.sh`, `eng/test-linux.sh` and `eng/build-linux.sh` are the
gates; the commands above are otherwise the same.

## NuGet packages

`eng/PackCompiler.proj` packs the compiler libraries for in-process use: `Caldril.TypeScript.Frontend`, `Caldril.Backend`,
`Caldril.Rmod.Assembler` and `Caldril.Hil`, with the pinned `Caldril.Shapes` and `Rdpg.Runtime` they depend on. From caldril-system, `rl run compiler.pack` writes them to
`bin/sdk/nuget`, and `package.build` packs them with the rest of the host SDK. A project is packed only
through that file: `Directory.Build.targets` fails a direct `dotnet pack`, so no package carries a version
it did not derive.

The version is `<VersionPrefix>-g<12 hex of this commit>.rdpg.g<12 hex of the rdpg commit>.shapes.g<12 hex of the shapes commit>`.
`Caldril.Shapes` and `Rdpg.Runtime` each use `<its prefix>-g<12 hex of its own commit>`. Dependencies between the packages are pinned exactly. Packing
refuses a caldril-compiler, caldril-shapes or caldril-rdpg tree with modified or untracked files, because the version names a
commit and the package must hold that commit's source. Packing is deterministic: the same commits give
the same bytes.

The application supplies the runtime object from the matching toolchain.
Load `std/Caldril.TypeScript.Runtime.rhil` with `TypeScriptLibrary.Load(path)` and assign
it to `TypeScriptProject.RuntimeLibrary`. Load application libraries the same
way, or use `TypeScriptLibrary.Read(bytes)` for objects already in memory.
A successful library compile returns `Library.Bytes`. A successful program
compile returns `Image` for the module writer.

## Browser build

`src/csharp/tools/caldril-browser` compiles the same compiler to `browser-wasm` and
publishes `caldril-compile`'s command contract to a page through `[JSExport]`. It is not
in `Caldril.Compiler.slnx`, so the Windows gate does not require the `wasm-tools`
workload. Install that workload and build the bundle from the repository root:

```powershell
dotnet workload install wasm-tools
pwsh -NoProfile -File .\eng\build-wasm.ps1
```

The bundle lands in `bin/wasm` and must be served over HTTP, not opened from
disk; `npm run dev` from the repository root serves it. It carries its own
`std` directory, built by the host `caldril-compile` in the same script, because the
compiler resolves its runtime library by path.

A page has no directory tree, so `caldril-browser` supplies the file interfaces the
driver already abstracts — `ICompilerFileSystem` and `IRmodV6ArtifactWriter` —
over a dictionary the page fills and drains. Everything between those seams is
the compiler that `caldril-compile.exe` runs. `bin/wasm/caldril-compiler.js`
wraps the exports:

```js
import { loadRillCompiler } from './caldril-compiler.js';

const caldril = await loadRillCompiler();
const { exitCode, error, module } = await caldril.compile('console.log("hello".slice(1));');
// module is a Uint8Array of RMOD bytes, or null when a diagnostic stopped the compile.
```

Pass `{ level: 2 }`, `{ level: 3 }` or `{ level: 4 }` as the second argument to
`compile` to choose the level. With `run` and `inspect`, include `'--level', '3'` in the
argument list. Omitting the level selects level 4. The first
command fetches `TypeScript.declarations` from the same toolchain directory as
the runtime library. It checks the ordered names and texts against the native
compiler's pin before parsing them. A failed download or a mismatched pack
stops that command. Project files cannot replace the toolchain's declarations.

The browser uses the same project manifests and object files as the CLI.
In the virtual file system, build a library without a `main:` entry. Reference
its object from the program and import by the library's published name.

```js
caldril.writeText('/caldril/lib/words.ts', 'export const word: string = "hello";');
caldril.writeText('/caldril/lib/Words.rproj', 'module: Words\nfiles:\n  words.ts\n');
const library = await caldril.run(['compile', '/caldril/lib/Words.rproj', '-o', '/caldril/Words.rhil']);
if (library.exitCode !== 0) throw new Error(library.error);

caldril.writeText('/caldril/app/main.ts',
    'import { word } from "Words/words.ts"; console.log(word.slice(1));');
caldril.writeText('/caldril/app/app.rproj',
    'module: App\nmain: main.ts\nfiles:\n  main.ts\nreferences:\n  ../Words.rhil\n');
const build = await caldril.run(['compile', '/caldril/app/app.rproj', '-o', '/caldril/app/App.rmod']);
if (build.exitCode !== 0) throw new Error(build.error);
const app = caldril.readBytes('/caldril/app/App.rmod');
```

The program already contains the runtime code and library code it needs.
With the full browser bundle, pass just that image to the VM.

```js
import { loadRillRuntime } from './caldril-runtime.js';

const runtime = await loadRillRuntime();
const result = await runtime.run(app, { allow: 'console:write' });
if (result.exitCode !== 0) throw new Error(result.error);
console.log(result.output); // ello
```

[Bundle and timing measurements](src/csharp/tools/caldril-browser/measurements.md)

A page can verify the runtime library and prepare the TypeScript
declarations before the first command.

```js
const caldril = await loadRillCompiler();
caldril.prepareTypeScript().catch(error => console.warn(error.message));   // while the user is still typing
```

`prepareTypeScript()` is optional. Without it the first command loads the declarations. Preparation runs in the same queue as compilation. Calling it again
is harmless. If it rejects, the next command that needs the failed input retries
it. Preparation holds the thread as a compile does.

`caldril.run(['compile', '/caldril/main.ts', '--metadata'])` takes the argument vector a shell
would pass to `caldril-compile`, so every command, option, and exit code is the one the
CLI documents. The same bundle carries the VM, so a page can run the module it
just built; see [`../caldril-vm`](../caldril-vm/README.md#build-for-the-browser). The compiler runs on the main thread and holds it for the length
of a compile; a page that stays responsive should host it in a worker.

The bundle's `index.html` is a playground built on those two APIs: it compiles and runs
what is typed into it.

### The published package

`rl run wasm.publish` (`scripts/wasm/publish.{sh,ps1}`, `eng/publish-compiler-wasm.mjs`)
packages the compiler alone, without the VM or the example pages, as the npm-style
package `@caldril/compiler-wasm` in `artifacts/packages/caldril-compiler-wasm` (`--tarball`
also writes `caldril-compiler-wasm-<version>.tgz` beside it; `--bundle bin/wasm` packages
an existing bundle instead of building one). Nothing is uploaded anywhere: a consumer
copies the directory or the tarball.

| Path | What it is |
|---|---|
| `package.json` | `name`, `version`, `type: module`, `exports` (`.` is `caldril-compiler.js` with `caldril-compiler.d.ts`), `private` |
| `manifest.json` | the package described, below |
| `caldril-compiler.js`, `caldril-compiler.d.ts` | the entry, `loadRillCompiler`, and its type declarations |
| `_framework/*` | exactly the files `dotnet.boot.js` names, plus `dotnet.js` and `dotnet.boot.js`; each also as `<name>.br` (brotli, quality 11) |
| `std/Caldril.TypeScript.Runtime.rhil`, `std/Caldril.TypeScript.Runtime.rhil.br` | the compiler's runtime object and its Brotli encoding |
| `std/TypeScript.declarations`, `std/TypeScript.declarations.br` | pinned TypeScript declaration pack and its Brotli encoding |

`manifest.json` (`schema: "caldril-compiler-wasm"`, `schemaVersion: 1`) holds `name` and
`version` (the version in `src/csharp/tools/caldril-browser/package/package.json` with
`-dev.<commit>`, and `.dirty` when the checkout had tracked changes), `commit`, `dirty`,
`entry`, `types`, `toolchain` (`typeScriptRuntime` and `typeScriptDeclarations` paths under `std`),
`formats` (the `rhil` and `rmod` versions observed in the package smoke test), `runtime` (the .NET SDK,
the main assembly, the boot configuration) and `files`: every other file with its
`path`, `size` and `sha256`. A consumer can verify a copy against it before loading it.

Before it replaces the output, the script loads the staged package in a fresh Node
process, compiles at level 4, and checks that a level's refusals and stale references are kept. It reports the raw and Brotli sizes, the
cold load and the compile times.

The API is `caldril-compiler.js`'s, above. Paths in the virtual file system are absolute
POSIX paths; relative ones resolve against `/caldril`, and the toolchain sits in
`/caldril/std`. A multi-file compile writes the sources (and a `.rproj`) with `writeText`,
calls `run(['compile', '/caldril/app.rproj', '-o', '/caldril/App.rmod'])` and reads the module
with `readBytes`. A project records project-relative source names. Matching sources, names,
references and options give the same RMOD bytes as desktop `caldril-compile` (CMP-EMIT-013).
Under Node, `fetch` does not read the `file:` URLs
the loader uses for `std/`; the smoke test reads them from disk through a small `fetch`
wrapper. A page serves the package over HTTP, with `.wasm` as `application/wasm`.

`caldril-browser` sets `InvariantGlobalization` and uses the browser's Unicode NFC normalization
for checking duplicate manifest entries. File lookup and emission use the listed spelling.
The browser suite runs the published compiler under Node,
compares its TypeScript modules with desktop output byte for byte, and checks program
output against recorded expectations on the native and WebAssembly VMs. Run it with `rl run wasm.test`.

## Completion gate

The [Compiler specification](../../spec/40-compiler/README.html) owns phase and
lowering requirements. Every normative executable IR construct, template and patch form,
metadata section, malformed invariant, cross-module link case, and end-to-end
program must remain covered. The gates (`rl run repo.verify` on Linux, `eng/verify-windows.ps1` on Windows) hold
against a freshly built VM, compiler, packaged toolchain, and example suite.

## Untrusted input limits and idle fuzzing

See [compiler input hardening](../../engineering/compiler-input-hardening-2026-11-23.html)
for depth/type budgets, review proof timings, corpus byte identity and adoption.
`rl run compiler.fuzz --target source` and `--target module` are reproducible idle
mutation targets, and `--level` chooses the level of a source run (4 when absent); they are intentionally outside fast check-in tests.

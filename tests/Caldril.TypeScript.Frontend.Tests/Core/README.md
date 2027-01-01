# The core tests

Each case is a small program that checks one rule or reproduces a fault.
A failure names its case, for example `Core/array.ts:359`. Single-project
cases can share compiles and runs.

Each multi-module case runs the caldril-compile driver independently. The driver reads
sources from memory so the compiler can diagnose names that Windows refuses
as filenames. It writes and rereads each library as a `.rhil` object on disk.
The runner checks that the linked `.rmod` has no module references.

Run the set, from caldril-compiler:

```sh
dotnet test tests/Caldril.TypeScript.Frontend.Tests --filter "FullyQualifiedName~CoreTests"
```

It needs the VM (`rl run vm.build -- --config release --tools`, in caldril-system). A file that passed is not run again
until its inputs change; `RILL_TEST_FORCE=1` runs it all the same. For one file, add its name to the filter:
`"FullyQualifiedName~CoreTests&DisplayName~array"`.

## A case

```ts
//# level 3 `pop()!` … trap there
// spec: TS-ARRAY-003(2)
const xs: number[] = [];
console.log(xs.pop()!);
//^ trap InvalidArray: array index must be an integer from zero to length minus one
```

| Line | Meaning |
| --- | --- |
| `//# intent` | Starts a case, which is compiled at level 4. `//# alone intent` compiles and runs it by itself, as `main.ts`. |
| `//# level 2 intent`, `//# level 3 intent`, `//# level 4 intent` | Run the case alone at that level. Use level 3 to check a trap for a form that level 4 refuses. |
| `//# compile intent` | Check the linked image without running it. The optional level goes before `compile`. |
| `//! import library Interface.method` | Require this native import in a multi-module `compile` case. |
| `// spec: TS-CLASS-004(1)` | The rule the case checks, at its clause where it has one. |
| `//@ name.ts`, `//@ Library/name.ts` | Start another file in the program or in a named library. List libraries in dependency order. |
| `//= text` | A line that the case prints. |
| `//! id` | Expect one refusal per diagnostic. Give its rule id, TypeScript code or words from its message. |
| `//! = message` | Match the full text of a diagnostic without a code. |
| `//! note: text` | Check advice attached to a multi-module diagnostic. |
| `//^ text` | Part of the trap that ends the case. |

A new rule or a repaired fault gets a case here, in the file of its topic. Where a change alters what a case does on
purpose, change the case with it.

# Combining typed programs

Caldril.Hil.Combine is a command-line tool. It runs only when invoked directly.
Build the native host and the TypeScript runtime with this checkout. Point
`RILL_TS_UPSTREAM` at the TypeScript source checkout containing
`tsc/internal/bundled/libs`. From the compiler directory run

```sh
dotnet build tests/Caldril.Hil.Combine -c Release
tests/Caldril.Hil.Combine/bin/Release/net10.0/Caldril.Hil.Combine ../../bin ../../bin/std/Caldril.TypeScript.Runtime.rhil 0 2000 results 50
```

The arguments are the native host directory, runtime object file, first seed,
number of programs, output directory and optional time in seconds and batch size.
Use a fresh output directory for each run. Continue from the reported next seed.
Use `--show 123` in place of all arguments to print one original program.

Each seed selects a value, storage, transfer and operation. The tool checks
independent files together under strict TypeScript and runs each program
separately. It applies both levels' bans before the common lowering. A row
of `runs.tsv` records each level. The summary counts each applicable ban once
per program. Refusals retain the lowering reason. For a disagreement the
seed directory contains the shortest reproducing combination of the original
layers and both observations in `result.json`. The original observations are in
`original.json`. Reduction also tries to inline a value used just once.
The final operation stays fixed.

Seeds from 1000000 onwards shuffle three or four blocks. They share a
number, so a callback, a getter or even a finally clause can change the
next operation. Every third seed runs the VM with a 256 KiB heap. A
Published program builds a `.rhil` library first, then links it into the client
at each allowed level. Parallel and Namespace programs use source imports.
The reducer tries subsets in order of source length, keeping the heap size.

From the compiler directory, replay the seeds in tests/Caldril.Hil.Combine/replay.txt
with the same host and runtime as above.

```sh
tests/Caldril.Hil.Combine/bin/Release/net10.0/Caldril.Hil.Combine ../../bin ../../bin/std/Caldril.TypeScript.Runtime.rhil --replay replay-results
```

Seeds from 2000000 also include nested scopes. A `using` declaration or
a loop over a generator can surround the remaining blocks. Compiler
invariant failures are reported separately from refusals and reduced like
traps. The original message stays with the reproducer.

## Decorator checks

`Caldril.Hil.Tests` checks the level of each decorator refusal and its advice.
`Caldril.Hil.Run.Tests` runs the standard and experimental examples and the
excluded program with the level 1 interpreter. The level comes from
`Caldril.Hil/Bans.txt` and applies equally to classes, members and parameters
where the selected TypeScript mode permits them.

| Decorator mode | Level 1 | Level 2 | Level 3 | Level 4 |
| --- | --- | --- | --- | --- |
| Standard | Interpret | Refuse | Refuse | Refuse |
| `experimentalDecorators` | Interpret | Refuse | Refuse | Refuse |

## Programs compared with Node

`node-programs` generates small TypeScript programs and compares what each prints
with what it prints on Node 24. It needs the built host and runtime in `../../bin`.

```sh
dotnet build tests/Caldril.Hil.Combine -c Release
node tests/node-programs/run.mjs                          # 6,000 programs from every form, a few minutes
node tests/node-programs/run.mjs --all                    # every program
node tests/node-programs/run.mjs --only closures/undefTyped
node tests/node-programs/run.mjs --against before/answers.jsonl
```

In a caldril-system checkout `rl run programs.test` builds the runner and starts it, and
`rl run full.test` runs every program together with the HIL, VM and front-end tests.

`--compiler-options "--level 4 --called-only"` gives every program options of
`caldril-compile`: `--level`, `--called-only`, `--rewrite-hil`, `--names`, `--debug`,
`--allocation-limit` and `--error-limit`. Options that name files don't apply. Both `rl` commands take it too;
with `full.test` it reaches only the programs, since each test chooses its own options.

`--sets`, `--count`, `--level`, `--at-once` and `--out` change what runs and where the
answers go. `--from 1` selects other programs of each form. `--against` takes the
answers of an earlier run and lists what matched Node then and does not now.

| Set | Programs | What varies |
| --- | --- | --- |
| `spreads` | 8,716 | An object literal with a spread: operand, position, place and member type |
| `closures` | 4,830 | A variable that a function assigns and that is read after it ran |
| `programs` | 5,726 | Small scripts over rows of data. `SEED` and `COUNT` give others |
| `shapes` | 7,481 | Assignment operators, pairs that become a Map, arms of different types, later members |
| `joins` | 9,128 | Two forms on one value, carried through a third, in 12 places |
| `joins-next` | 6,594 | The same with forms that were refused when the set was made |
| `made` | 12,189 | A value made at another type than its own, then asked what it has |
| `everyday` | 17,133 | Values made in one place and read or changed in another: results, lists that begin empty, changed fields, guards |

The result is a table of Pass and Fail. A program passes when it prints what it prints on
Node, when a rule of the level refuses it, or when `expected.json` lists its type error or
its stop. Everything else fails: another output, "cannot yet compile", a type error or a
stop that is not listed. The exit code is 1 when a program prints something else, breaks
the compiler, or is worse than in the run given with `--against`. Judge a difference by the specification:
Node only finds candidates. List an intended difference in `accepted.json` with its rule
and the start of the programs' ids.

A new program must run on Node, end in `result.emit(...)` of what it checks, and not
depend on what the language leaves open, such as how often a comparator is called.

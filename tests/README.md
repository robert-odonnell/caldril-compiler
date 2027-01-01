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

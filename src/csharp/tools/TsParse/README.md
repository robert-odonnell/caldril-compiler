# tsparse

Parses TypeScript with the parser rdpg generates from the TypeScript grammar,
`components/caldril-compiler/grammar/TypeScript.ebnf`, and dumps the syntax tree, or surveys a whole source tree and
reports what the grammar cannot yet parse.

```
dotnet run --project components/caldril-compiler/src/csharp/tools/TsParse/TsParse -- <file.ts> [--raw] [--tokens]
dotnet run --project components/caldril-compiler/src/csharp/tools/TsParse/TsParse -- <dir|file>... [--trees <dir>] [--errors] [--verbose] [--jobs N]
```

- One file: the tree goes to stdout, errors (with the source line) to stderr.
  `--tokens` also lists the tokens; `--raw` keeps rdpg's `__syn_*` group,
  optional and repeat nodes and writes every node on its own line, instead of
  folding single-child chains into `A > B > C`.
- Directories: every `.ts` file under them is parsed. `.tsx`, `.d.ts`,
  `node_modules`, `dist`, `out` and dot-directories are skipped. Each failing
  file prints its first error (`--errors` prints all of them), then the first
  errors and all errors are summarised by message, most common first. `--trees`
  writes each file's tree to `<dir>/<relative path>.tree`.

The exit code is 0 when everything parsed cleanly.

## How it is built

rdpg's source generator completes `TsParse.Generated.TypeScriptLexer` and
`TypeScriptParser` (declared in `Syntax.cs`) from the grammar on every build,
and they compile against `Rdpg.Runtime`. The lexer comes from the grammar's `@lexer` block, the same one
the TypeScript compiler lexes with. The runtime reads its tokens through
`@split` views and guard cursors, accepts the `@soft($Identifier)` words
wherever an identifier is expected, recovers, and reports the parse to
`TreeSink`, which builds the tree and words the errors.

Point it at another grammar with
`-p:TypeScriptGrammar=path/to/grammar.ebnf`.

## Reading the errors

- A decision that chooses no production reports `unexpected X; expected one of ...`;
  a mismatched token reports `expected X, found Y`. Recovery then skips to the
  rule's `@recover` or follow tokens, so later errors in a file are often cascades.
- A guard that trial-parses a large construct moves errors. An arrow function is
  guarded by `@try(ArrowHead)`, so a parameter list the grammar cannot parse makes
  the guard fail, and the error shows up where `(` was read as a parenthesised
  expression instead, typically `expected CloseParen, found Colon`.
- Every generated loop skips a token when an iteration consumes nothing, so a
  parse always ends.

As of 2026-09-23, all 779 `.ts` files (281k lines) under `D:\Projects\CAD` parse
cleanly.

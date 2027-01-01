# TypeScript grammar check

The compiler's TypeScript grammar (`grammar/TypeScript.ebnf`) checked through rdpg's
parser inspector (`tools/RdpgParserInspector` in rdpg): against TypeScript 5.9.3
(`reference/`), against the Go parser of a pinned microsoft/TypeScript checkout
(`reference-go/`), and through the TypeScript frontend's elaboration of inspected trees
(`../RdpgParserInspector.TypeScript`). `Caldril.TypeScriptGrammarCheck.Tests` runs `verify.mjs`
and the recorded differential controls (`differential/`).

```sh
rl run rdpg.inspect --grammar components/caldril-compiler/grammar/TypeScript.ebnf --corpus path/to/sources --pattern '*.ts' --root path/to/sources --out run.jsonl
rl run rdpg.compare --input-file run.jsonl --out compared-summary.jsonl
```

For the repository's TypeScript grammar, `rdpg.inspect` supplies the trusted
`TypeScriptLexer.TokenRules.cs` that validates identifiers and string escapes.
The Go differential and the recorded controls use the same lexer rules.

The registry commands exit 0 when the run completes, whether or not it recorded findings
(parse failures, reference discrepancies, elaboration diagnostics); `--strict` makes
recorded findings exit 1, for a gate. The inspector does not select the grammar's JSX mode, so TSX is not compared here.

For large corpora, use `--summary`. To compare and elaborate summaries,
pass `--root` to `rl run rdpg.compare`: sources are reattached only when their recorded
SHA-256 matches. The reference then compares acceptance only, recording zero
structural checks. Full captures compare binary/prefix grouping, if/else
attachment, arrow bodies and selected statement boundaries. Other syntax kinds
are counted as unclassified; partial agreement is not a conformance certificate.

`rl run rdpg.compare` installs the locked Node dependency, compares the reference,
builds an AST for each clean retained source, and compacts the result. It
preserves elaboration errors in its output and returns 1 for those errors.
Binding, typechecking, code generation and execution
are not run. Tree-export exceptions are recorded per file without losing the
other files' diagnostics.

The individual stages are also available:

```sh
npm ci --prefix components/caldril-compiler/src/csharp/tools/TypeScriptGrammarCheck/reference
node components/caldril-compiler/src/csharp/tools/TypeScriptGrammarCheck/reference/compare.mjs run.jsonl reference.jsonl
dotnet run --project components/caldril-compiler/src/csharp/tools/RdpgParserInspector.TypeScript -- reference.jsonl elaborated.jsonl
node components/caldril-compiler/src/csharp/tools/TypeScriptGrammarCheck/reference/compact.mjs elaborated.jsonl summary.jsonl
```

## The TypeScript Go parser

Every file record carries `treeHash` and `shapeHash`: digests of the parse as a host reads
it (rule nodes, tokens, skipped and missing elements, each with its parent and span;
synthetic rules left out, their children given to the nearest named rule). `treeHash`
names tokens by kind, `shapeHash` by text. Two grammars parse a source alike when the
hashes agree; `reference-go/tree-identity.mjs` compares two runs and says which added rules
account for each difference.

`reference-go/` holds a second reference, kept apart from the TypeScript 5.9.3 one above:
the Go parser of a pinned microsoft/TypeScript checkout, with the acceptance matrix and a
structural comparison built on it. Its README has the contract and the commands.
`differential` checks the TypeScript grammar against recorded
trees of that parser without needing it.

The 37 negative controls in `differential/negatives.json` all produce syntax
errors in the TypeScript frontend. The generic parser rejects 32 directly.
For the five unary expressions to the left of `**`, the inspector must preserve
the operand tree. The control compares all operator spans against the pinned
Go parser's tree. The frontend's `SyntaxTree.CheckExponentiation` then reports
TS17006 on the full unary operand. The same five inputs are covered by
`ParserCoverageTests.ExponentiationReportsAnInvalidLeftOperand`.

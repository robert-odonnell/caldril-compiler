# Differential checks against the TypeScript Go parser

The TypeScript grammar (`components/caldril-compiler/grammar/TypeScript.ebnf`) is measured against
Microsoft's own parser: the Go implementation under `tsc/internal/parser` of
[microsoft/TypeScript](https://github.com/microsoft/TypeScript). That parser is a
reference and an oracle. Nothing here links it into the compiler, and RDPG stays the parser.

The older comparison beside this one (`../reference`, TypeScript 5.9.3 through its
JavaScript API, `rl run rdpg.compare`) is unchanged and separate. Results from the two are
never mixed: a result says which reference produced it.

## The contract

A source is **valid syntax** when the reference parser reports no syntactic diagnostic for
it (`SourceFile.Diagnostics()` after `parser.ParseSourceFile`). No checker runs, so a source
with type errors, or with a grammar error only the checker reports, is valid syntax. The
script kind comes from the file name. The recorded comparison includes `.ts`, `.mts`
and `.cts` and counts `.d.ts` separately. It excludes `.tsx`, `.jsx`, JavaScript and JSON.
The generic RDPG inspector runs the grammar with the compiler's token
validators. The harness passes the trusted project file
`TypeScriptLexer.TokenRules.cs` to `--lexer-partial`. The inspector compiles
this C# source into its lexer. To measure TSX, contextual
slash scanning or scope-sensitive `await` and `yield`, use the front end's
`SyntaxParser.Parse` with the source path. Its adapter selects the lexical mode
and may reclassify tokens before the final parse. Keep those results separate
from this gate.

Pinned reference used for the recorded results: microsoft/TypeScript
`502a981024b79219b447ed5f376a529df50118e3`, built with go1.27.4.

## Tools

| File | Does |
|---|---|
| `tsoracle/main.go`, `tsoracle/build.sh` | The oracle: one JSON line per source with the parser's diagnostics and, on request, its tree as a flat node list. Offsets are converted to UTF-16 code units, the unit RDPG reports. |
| `build-corpus.mjs` | Splits upstream test files into the units their `// @filename:` directives declare, as the upstream harness does, and classifies each unit's source mode. |
| `acceptance.mjs` | Joins the corpus, the oracle's verdicts and an `rdpg.inspect --summary` run into the acceptance matrix: valid accepted or rejected, invalid rejected or accepted, and where the first diagnostic of each side lies. |
| `tree-identity.mjs` | Compares two inspector runs by `treeHash`: which sources a baseline grammar parsed are parsed identically by a candidate, and which rules account for each difference. |
| `facts.mjs`, `compare-go.mjs` | The structural comparison: operator grouping, suffix chains, conditional and type-level relations as source-anchored facts read from both trees. |
| `record-controls.mjs` | Records the oracle's trees for the controls of `../differential`. |
| `differential.mjs`, `pinned.json`, `expected-upstream.json` | The gate `rl run rdpg.differential`: the whole upstream run, compared with the recorded result. `pinned.json` names the reference revision; `expected-upstream.json` is the result recorded at it. |

## Comparing the AST before binding

Use the front-end test for an exhaustive structural comparison with the
pinned Go AST. From the compiler repository, with Go and the .NET SDK on PATH,
run the following commands.

```sh
export RILL_TS_UPSTREAM=/path/to/microsoft/TypeScript
work=$(mktemp -d)
bash src/csharp/tools/TypeScriptGrammarCheck/reference-go/tsoracle/build.sh "$RILL_TS_UPSTREAM" "$work"
export RILL_TS_AST_ORACLE="$work/tsoracle"
dotnet test tests/Caldril.TypeScript.Frontend.Tests --filter FullyQualifiedName~UpstreamTreeTests
```

The checkout must be at the revision in `pinned.json`. Set `RILL_TS_AST_CASE`
to a substring of the fixture path for a focused corpus run. A second test
compares all 116 bundled declaration files. The tests skip when the checkout
or oracle is unavailable. No compiler or indexer process needs Go.

The oracle's `"ast": true` request returns rows in pre-order. Each row carries
the numeric kind, full start, end, parent index, flags, token text, display
kind, operator or keyword kind, type-only marker and export-equals marker.
The root has parent index -1. Positions count UTF-16 units. JSON text values
containing lone surrogates travel as arrays of UTF-16 units. The display
kind helps locate failures because .NET can print an enum alias. The original
`"nodes": true` request for grammar comparisons still uses token starts.

All TypeScript virtual units from compiler, conformance and transpile are
eligible, including TSX and declaration files. Only a diagnostic from the Go
parser excludes a tree. The test compares the RDPG adapter's complete
`ForEachChild` traversal, checks parent pointers and fails if Caldril rejects
an eligible input. Neither checker diagnostics nor Caldril profile acceptance
enter the comparison.

## Comparing binding

Build the same oracle and set the same two environment variables as for the
syntax comparison. From the compiler repository run

```sh
dotnet test tests/Caldril.TypeScript.Frontend.Tests --filter FullyQualifiedName~UpstreamBindingTests
```

This selects the same virtual TypeScript files and bundled declarations.
`RILL_TS_AST_CASE` also works here. The native parser alone decides whether
a source required recovery. A binder diagnostic never removes a case from
the comparison. A host supplies both binders with the same rooted virtual
filename, independent of the filesystem running the tests.

A request with `"bind": true` returns `fileName` and `binding` on a clean
parse. When both AST and binding are requested the AST is captured first.
The C# counterparts are `BoundFile.cs`, `BoundLookup.cs` and `BoundFlow.cs`.

* `nodes` follows AST preorder. Each row holds flags, symbol, local symbol,
  next container and the local table. `external` is the module indicator.
* `symbols` rows hold name, flags, declaration indices in order, value
  declaration, parent, export symbol, members and exports. `count` is the
  binder's allocation count. `globals` and `patterns` describe global
  exports and ambient module patterns. Each table preserves insertion order.
* `lookup` queries every identifier, including declarations and unresolvable
  names. It records lookup in value, type and namespace space, references
  with and without globals, value and import declarations, export containers
  with both prefix settings, and all referenced value declarations.
* `flow` holds AST attachments and the complete reachable flow graph,
  including branch order, shared antecedents, loops, switches and reduced
  labels. The comparison follows edges iteratively.
* `diagnostics` contains raw binder diagnostics in report order. Rows hold
  code, UTF-16 start and end, message, related information, category and
  message chain. No checker filtering or suppression has run.

A missing link is -1. Node indices start at zero. Symbol and flow indices
use first encounter in the same traversal on both sides. A private name
uses the identity of the owning class, and a pattern module name uses the
attributes node, after checking the corresponding allocation ID. This
retains sharing without fixing process-specific allocation numbers.

This comparison exercises one TypeScript source file at a time. A script's
locals supply its globals. Cross-file module loading, alias target resolution
and type inference belong to the program and checker.

## The gate

```sh
rl run rdpg.differential --typescript /path/to/microsoft/TypeScript --work /path/to/scratch
```

builds the inspector, builds `tsoracle` into the work directory when `--oracle` does not
name one, runs every step below over the upstream corpus and compares the outcome with
`expected-upstream.json`: the corpus manifest, the acceptance matrix, the units still
rejected or wrongly accepted by name, the units a parser limit stopped, and every
structural difference fact by fact. It exits 0 when the result is the recorded one and 1,
with the differences listed, when it is not. `--update` records the run as the new expected
result; do that only with the differences reviewed.

It is optionally provisioned. It needs a microsoft/TypeScript checkout at the commit in
`pinned.json` and either a built `tsoracle` or Go 1.27, none of which `rl run setup.linux`
installs. When one is missing, or the checkout is at another commit, it prints
`UNAVAILABLE:` with what is missing and exits 3. That is not a pass: a sign-off that cites
this gate cites a run that printed `PASS`, with its work directory kept.

The application corpora and the comparison of two grammars are not part of the gate; the
commands for them are below.

## Reproducing

```sh
TS=/path/to/microsoft/TypeScript            # at the pinned commit
W=/path/to/scratch
components/caldril-compiler/src/csharp/tools/TypeScriptGrammarCheck/reference-go/tsoracle/build.sh $TS $W/bin
D=components/caldril-compiler/src/csharp/tools/TypeScriptGrammarCheck/reference-go
I="dotnet components/caldril-rdpg/tools/RdpgParserInspector/bin/Debug/net10.0/RdpgParserInspector.dll"
G=components/caldril-compiler/grammar/TypeScript.ebnf
L=components/caldril-compiler/src/csharp/Caldril.TypeScript.Frontend/Syntax/TypeScriptLexer.TokenRules.cs

# corpus: every conformance and compiler test, split into units
node $D/build-corpus.mjs $TS/tsc/testdata/tests/cases $W/upstream conformance compiler
# reference verdicts
node -e 'for (const l of require("fs").readFileSync(process.argv[1]+"/units.jsonl","utf8").trim().split("\n")) { const r = JSON.parse(l); if (r.path) console.log(JSON.stringify({ path: r.path, file: process.argv[1]+"/units/"+r.path })); }' $W/upstream | $W/bin/tsoracle > $W/upstream/oracle.jsonl
# acceptance
$I --grammar $G --lexer-partial "$L" --summary --no-observer --root $W/upstream/units --out $W/up.jsonl $W/upstream/units
node $D/acceptance.mjs $W/upstream/units.jsonl $W/upstream/oracle.jsonl $W/up.jsonl $W/up-rows.jsonl
# structure (a full capture, streamed)
$I --grammar $G --lexer-partial "$L" --no-observer --trace-limit 0 --root $W/upstream/units $W/upstream/units | node $D/compare-go.mjs /dev/stdin $W/up-structure.jsonl --oracle $W/bin/tsoracle
# tree identity against another grammar's run
node $D/tree-identity.mjs $W/up-baseline.jsonl $W/up.jsonl --list
```

`dotnet test components/caldril-compiler/tests/Caldril.TypeScriptGrammarCheck.Tests` runs the controls without the oracle,
from the recorded trees.

## Focused analysis comparison

Run these commands from the system checkout with the absolute `TS` and `W`
paths. Use a clean git checkout at the pin and
Go 1.27 with VCS metadata enabled. Keep build products outside that checkout.

```sh
mkdir -p "$W"
(cd "$TS/tsc" && go build -pgo=off -trimpath -o "$W/tsc" ./cmd/tsc)
dotnet build components/caldril-compiler/src/csharp/tools/caldril-index
rl run ts.check-analysis -- --upstream "$TS" --tsc "$W/tsc"
```

The script verifies the native compiler's revision and the clean pinned
`tsc` module. It writes a small project to a temporary directory and runs
native `tsc --noEmit --listFiles` with strict checking, preserved modules
and JSX, and the ES2022 and ESNext.Disposable libraries. It passes those
same library files to `caldril-index index` and compares diagnostic file names,
UTF-16 start offsets and codes.

The script builds `tsanalysis/main.go` through a temporary Go overlay using
the pinned module and the dependencies cached when building `tsc`. It
passes the same compiler options and project files to this helper. For
each exported `probe*` constant, the helper looks up the declaration name
at its UTF-8 byte position and returns the native checker's
`TypeToString(GetTypeAtLocation(node))`. The index uses the same query.
Declaration emit can qualify names differently for use in another file.

The comparison fails on any difference in those records. The project includes a module
read before its augmentation, an overloaded `Symbol.hasInstance` predicate,
standard decorators, a generic mixin and JSX callback children. It also checks
static block assignments, named imports from an export assignment, disposable
resources, regular expression results and date concatenation. Positive probes
must produce no unexpected diagnostics. It leaves message text, end offsets
and other symbols to the separate checker baseline tests.
The script deletes the temporary project, overlay and helper binary on exit.

## Provenance and licence

`tsoracle/main.go` is written for this repository. It calls
`tsc/internal/parser.ParseSourceFile`, `tsc/internal/scanner.GetTokenPosOfNode` and the
`tsc/internal/ast` node accessors of the checkout it is built in, and copies no upstream
source. microsoft/TypeScript is licensed under Apache-2.0 (`LICENSE.txt`, `NOTICE.txt`
in the checkout); a binary built from it carries that licence and notice and is not
committed or distributed here. Upstream test inputs are read in place from the checkout and
are not copied into this repository; the controls and regression cases are written for it.
The recorded oracle output for the controls is data the reference parser produced about
this repository's own sources. A release that ships anything derived from upstream needs
the licence review the investigation calls for.

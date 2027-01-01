# Auditing grammar and regular expression diagnostics

A whole project can fail for an unrelated reason. To test profile §1 rule 4
directly, give each primary error its own negative control where possible.
Keep a separate denominator for errors that occur alone. The
[per-site reduction](README.md#follow-an-error-through-compilation) checks
individual errors in real upstream projects. The inventory below also
covers codes that happen to have no example in those projects.

## Reproduce the audit

Use the pinned checkout, toolchains and three prebuilt libraries from the
[harness setup](README.md). Run from the compiler repository. Use fresh
output directories and build the tests after editing either control file.
No fixture collection or baseline refresh is needed.

```bash
set -eu
h=src/csharp/tools/TypeScriptGrammarCheck/reference-go/tscheck
tests=tests/Caldril.TypeScript.Frontend.Tests
dll=$tests/bin/Debug/net10.0/Caldril.TypeScript.Frontend.Tests.dll
run=$(mktemp -d)
native=$run/bin/tscheck
std=$RILL_TS_STD_DIR

bash "$h/build.sh" "$RILL_TS_UPSTREAM" "$run/bin"
dotnet build "$tests"
dotnet "$dll" -noColor -xml "$run/grammar.xml" \
  -class Caldril.TypeScript.Frontend.Tests.Checking.NativeSafetyTests \
  -class Caldril.TypeScript.Frontend.Tests.Checking.RegexScannerCoverageTests
python3 "$h/grammar_inventory.py" --upstream "$RILL_TS_UPSTREAM" \
  --caldril "$dll" --native "$native" --std "$std" \
  --xunit "$run/grammar.xml" --out "$run/inventory"

python3 "$h/grammar_controls.py" --caldril "$dll" --native "$native" --std "$std" \
  --out "$run/grammar-safety"
python3 "$h/grammar_controls.py" --caldril "$dll" --native "$native" --std "$std" \
  --controls "$tests/Checking/regex-coverage.json" --out "$run/regex-safety"
```

The xUnit class contains an opt-in stream driver. The Python harness
starts it separately. Its skip in the ordinary class run is expected.
Keep the same build in place between the test run and the audit.

Use just `--upstream` and `--out` for a static work list. Supplying
`--native`, `--caldril` and `--std` together adds a native replay. Only a
run with matching xUnit evidence can give credit for a passing negative
test. More than one `--xunit` is allowed for disjoint test selections.

## What counts

`grammar-inventory.csv` has one row per family and code. The pin has
256 checker codes and 51 scanner codes, 306 distinct codes overall.
TS1005 has two rows because a scanner test cannot exercise the checker
branch. The 438 references include four lines with two alternative
messages each. More than one branch can emit a code. A passing row
establishes one example for the code, leaving other branches subject
to the site comparison and further negative tests.

* `identifier` and `upstream_sites` link the pin's generated message to
  every reference found, relative to `tsc/internal`, with line number
  and function. The seven related messages and one suggestion are
  reported separately. Even messages whose declared category is
  `Error` can serve only as related information here.
* `rill_candidates` links uses of named C# diagnostics, inline diagnostic
  construction and scanner reports, relative to `Caldril.TypeScript.Frontend`.
  `literal_only` flags numbers with no identified call site.
  `test_mentions` locates potential evidence in
  `Caldril.TypeScript.Frontend.Tests`. Generated tables are excluded. These
  three source searches are heuristic. An unused declaration or a test
  asserting the absence of a code earns no credit.
* `control`, `test`, `method`, `phase` and `reason` come from
  [grammar controls](../../../../../../tests/Caldril.TypeScript.Frontend.Tests/Checking/grammar-coverage.json) and
  [scanner controls](../../../../../../tests/Caldril.TypeScript.Frontend.Tests/Checking/regex-coverage.json). A blank phase uses semantic
  diagnostics. A syntax control follows a scanner or parser error that
  occurs before the checker can issue the same diagnostic.
* `native` reports whether native reproduced the specified primary error
  at the same path, code, phase and half-open UTF-16 range after a
  leading BOM. `isolated` requires exactly that error across all project
  inputs. For `multiple`, `companion_codes` lists every other occurrence,
  including repeated codes. `other-primary` records a
  different expected diagnostic for a guard or related message.
  Unavailable results and errors in compiler options or library inputs
  cannot produce a match. `native.jsonl` retains the full responses.
* `xunit` matches the theory's class, method and first argument, the
  code. The script checks the test assembly path and embedded control
  files. A missing, skipped, ambiguous or failed result cannot count.
* `coverage=compile` requires the native observation and a passing test
  that exercises the fixed compile path, checks the specified error
  and prevents a module. `options` covers diagnostic behavior under
  analysis-specific settings. It contributes no evidence to the module
  count. `open` keeps the reason a primary error lacks a direct test.
  A related-message test never substitutes for a primary error.

The audit fails on missing primary controls, unexplained open controls,
stale embedded inputs and unmatched required evidence. Read the pending
list in `summary.json` even when the command succeeds. Each
`grammar_controls.py` run separately checks the production compiler on
fixed controls, including its raw checker and public diagnostic channels,
entry into lowering and the count of emitted modules. Use
`isolatedPassed` for the one-error subset. A project with a second error
cannot prove which error blocked emission.

## Scope and limits of the source scan

The scanner for the pinned Go source recognizes gofmt function boundaries
and skips Go comments, strings and test files. It reads `grammarchecks.go`,
`checkGrammar*` methods, callers of grammar error helpers, the resolution
mode callback in `ast`, and the verbatim module message selector. It follows
the pin's direct assignments and `core.IfElse` message choices. It also
reads `scanner/regexp.go` and the shared slash rescan, escape and Unicode
escape routines. It deliberately includes unreachable guards and shared
branches, which are easy to overlook when counting only emitted errors.

This is a source audit for a fixed revision. It cannot discover arbitrary
message flow after a refactor. On a pin update review newly introduced
helpers, aliases, message arguments and shared scanner paths before
updating the expected counts. General parser recovery, binder checks
and type relation diagnostics remain in the broader corpus comparison.

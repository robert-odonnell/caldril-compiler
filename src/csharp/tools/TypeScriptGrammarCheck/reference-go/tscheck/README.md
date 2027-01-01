# Pinned TypeScript checker comparison

Run these commands from the compiler repository. Set `RILL_TS_UPSTREAM` to a
clean checkout of microsoft/TypeScript at
`502a981024b79219b447ed5f376a529df50118e3` including `tsc/testdata`. Use
the SDK in the compiler's global.json, the Go toolchain in the reference
checkout and Python 3.11 or newer. The harness is test-only.

```bash
set -eu
export RILL_TS_UPSTREAM=/path/to/TypeScript
export PYTHONDONTWRITEBYTECODE=1
h=src/csharp/tools/TypeScriptGrammarCheck/reference-go/tscheck
tests=tests/Caldril.TypeScript.Frontend.Tests
dll=$tests/bin/Debug/net10.0/Caldril.TypeScript.Frontend.Tests.dll
run=$(mktemp -d)
bash "$h/build.sh" "$RILL_TS_UPSTREAM" "$run/bin"
dotnet build "$tests"
python3 -m unittest discover -s "$h"
python3 "$h/collect.py" "$run" --native "$run/bin/tscheck" --jobs 2 --timeout 120
python3 "$h/baseline_coverage.py" "$RILL_TS_UPSTREAM" "$run/native" "$run/coverage.jsonl"
python3 "$h/collect.py" "$run" --caldril "$dll" --jobs 2 --timeout 120
python3 "$h/compare.py" "$run" --safety-dll "$dll" --safety-native "$run/bin/tscheck" --std "$RILL_TS_STD_DIR"
```

From the system checkout, the registered commands run the Python tests and
both collections followed by the comparison. Use absolute paths for the run
directory and checkout. Build the native worker and test DLL as above.

```bash
rl run ts.test-tscheck
rl run ts.tscheck -- --upstream "$RILL_TS_UPSTREAM" --native "$run/bin/tscheck" \
  --out-dir "$run" --std "$RILL_TS_STD_DIR"
```

Use `--caldril` for a different test DLL and `--filter` for a focused replay.
Omit `--std` for analysis only. Run the separate baseline coverage audit
above on a complete native capture.

The standing check requires the three prebuilt Caldril libraries described
below. An analysis-only comparison omits all three safety arguments and reports
the module count as unmeasured. For the pinned stress cases allow 600
seconds per request. A failed native fixture can be retried with the same
binary and a text file of suite-relative paths, before collecting Caldril data.

```bash
python3 "$h/collect.py" "$run" --native "$run/bin/tscheck" --only retry.txt --force --timeout 600
```

Use the same `--only list.txt` (one suite-relative path per line) or
`--filter 'pattern'` on both collections and comparison for a focused run.
The separate coverage audit always checks the complete inventory. A failed
audit leaves a report. The remaining comparisons can still be run to measure
the available cases. A small example uses
`--filter '^compiler/metadataOfUnionWithNull[.]ts$'`.
Re-run collection with identical binaries to resume. Use `--force` to replace
selected captures after a timeout. Each worker processes one request at a
time. A timeout or worker exit becomes an explicit failure and the next
request starts a new worker. Use a fresh directory for a changed reference
build, or a new `--label` for changed Caldril binaries. Do not reuse a capture
after modifying its inputs. To measure a new build against the same oracle:

```bash
dotnet build "$tests"
python3 "$h/collect.py" "$run" --caldril "$dll" --label next --timeout 120
python3 "$h/compare.py" "$run" --label next --before "$run/caldril/comparison/failures.txt"
```

## What the comparison measures

The Go build uses an overlay to run the pinned test runner and baseline
walker in place. It expands configurations and virtual projects for all
13,212 .ts and .tsx fixtures under compiler, conformance and transpile.
Transpile fixtures have extra checker queries even without a .types file.
The native runner chooses source files, module boundaries, checking policy,
compiler options and bundled libraries. Caldril gets these inputs and the raw
virtual package files, links and JavaScript filenames. It parses, binds,
resolves imports and checks independently. It never receives the reference
answers. This measures checker behavior for the same program. It does not
test command-line project discovery, output generation or the Caldril profile.

The test host replays signature help, inlay hint and hover queries for
`@checkOrder: editorfirst`. These are checker calls, without an editor UI
or a full language server. Signature help restores the normal signature
cache. For `isolated`, the baseline queries follow the harness's input order
even when the module graph puts an imported file first. The report still
identifies results by the files of the compiled program.

* Checker diagnostics include semantic and global diagnostics. Match the
  multiset of code, file, start and end. A move produces one missing and
  one extra occurrence. Syntax recovery is a separate metric. Configuration
  and project construction diagnostics are preserved in `program.jsonl`
  outside the checker score.
* The fixture host follows the pin's per-file JavaScript policy. With
  `checkJs` omitted, it checks plain JS and publishes the same 98 eligible
  codes as `plainJSErrors` in `tsc/internal/compiler/program.go`. The Caldril
  capture retains the full bind and check rows for those files in
  `rawPlainJsDiagnostics`, using the same spans as `diagnostics`.
  Explicit `checkJs: false` skips JS diagnostics and `checkJs: true`
  checks JS normally. The last leading `// @ts-check` or
  `// @ts-nocheck` overrides that setting. This JS publication rule
  has no effect on TypeScript files or Caldril compilation.
* The type walk uses the pin's actual .types writer. The independent
  `baseline_coverage.py` audit checks the fixture header, virtual file,
  source line, expression, traversal order and type for every checked-in row.
  The raw metric includes additional sites, including supporting declarations
  and configurations with no .types file. The published denominator counts
  repeated sections, package redirects and historical copies. Copied rows
  map only through unchanged source and baseline lines. Historical counts
  are a subset of the total. The raw comparison keeps full display paths.
* A symbol includes its internal name and **all** ordered declaration
  locations. Alias targets are compared independently, including imported
  declarations. Only compiler-local allocation numbers in generated names
  are removed. Declaration paths and positions still identify the owner.
* For each call-like node the selected declaration and the instantiated
  signature are checked independently. A synthetic overload can have a null
  declaration. The signature includes native display text and the ordered
  instantiated type arguments, even those absent from parameters and results.

Locations use UTF-16 offsets, an exclusive end, raw AST start including
leading trivia, numeric node kind and an occurrence ordinal. Diagnostics use
their own ranges. The separate baseline audit uses trivia-free starts for
printed expressions. A failed query is a status difference, never a match.

## When different text carries the same information

Run the display check on an existing comparison. The worker uses the
same pinned TypeScript parser and only needs the saved observations.

```bash
"$run/bin/tscheck" -test.run '^TestRillPresentationPairs$'
python3 "$h/presentation.py" "$run/caldril/comparison" --captures "$run/native" \
  --upstream "$RILL_TS_UPSTREAM" --native "$run/bin/tscheck"
```

`presentation.json` reports exact matches, additional display-only matches,
their sum, unresolved differences, missing and extra sites for each group.
`published` counts every occurrence in the audited .types files. The
script verifies the reference and discrepancy fingerprints and reconciles
the differing published rows before giving credit. `presentation.jsonl`
identifies each type or signature difference by the first nine fields
of its original row and gives its verdict, reason and published weight.

The worker compares parsed trees, ignoring redundant type parentheses,
some spacing, equivalent string and property quotes and optional member
separators. A second pass also permits union member order to differ,
retaining multiplicity. Overload order, intersections, modifiers, literal
contents and type arguments remain significant. A symbol or overload
difference at the same site disqualifies it. Missing, elided, oversized
or unparseable displays stay unresolved or missing. A different alias
or a more specific result needs independent evidence of meaning.

This count is for triage. Exact differences, diagnostic counts, regression
checks and compilation safety results are unchanged.

## Reading the report

Each label's `comparison/` contains:

* `summary.json` gives counts by metric, configuration group and failure
  category. `clean` means a TypeScript-only project without native diagnostics.
  Recovery, mixed inputs, configuration errors and negative semantic cases
  remain visible as separate groups. An unavailable reference has no
  invented expected results. Support library totals overlap the raw totals.
* `projects.jsonl` has one array per configuration containing the fixture,
  configured name, group and difference count. A fixture-level failure may
  have no configurations and appears in the difference file.
* `differences.jsonl` has one array per discrepancy containing the fixture,
  configured name, group, metric, path, start, end, node kind or diagnostic
  code, ordinal, classification, expected and observed values. Categories
  describe observations. A display change alone does not prove a change in
  assignability. Failed queries and missing results can both be counted.
* `pending.txt` lists incomplete fixtures. `--partial` permits a progress
  report. `--strict` fails on any difference or incomplete full inventory.
* `failures.txt` records the SHA-256 digest of each complete difference.
  `--before` requires a complete comparison against the same reference
  content. It fails for any new or changed mismatch even when the total
  improves. Retain the previous summary alongside the fingerprints.

Only test inputs in the trusted upstream checkout should be used. The Go
worker invokes the native test harness. Captures can contain complete
source text and belong outside the repository.

For a site-by-site breakdown run
`python3 "$h/convergence.py" "$run/caldril/comparison" "$run/next/comparison"`.
The new report gains `changes.jsonl` (the first nine difference fields,
status query if applicable and change) and `convergence.json` grouped by
metric. A site can be cleared, introduced, changed or unchanged. If a probe
times out or recovers, all its missing observations affect these counts.
Inspect status rows before attributing a change to the type system.

## Direction of diagnostic differences and compilation safety

Run the directional report against the complete comparison. It separates
two risks that an aggregate difference count hides.

```bash
python3 "$h/diagnostic_risk.py" "$run"
python3 "$h/safety.py" "$run" --native "$run/bin/tscheck" --caldril "$dll" --std "$RILL_TS_STD_DIR" --silent-only
```

`diagnostic-risk.json` counts errors and affected configurations by group.
`diagnostic-risk.jsonl` identifies each affected input, both sets of unmatched
codes and spans, and configurations where diagnostics could not be measured.

* **Upstream only** means that Caldril omitted an exact semantic or global
  diagnostic. This is the first direction to investigate for safety.
  `withMissing` counts configurations with at least one omission. `silent`
  counts the subset without any Caldril checker or syntax error.
* **Caldril only** means that upstream did not report this exact diagnostic.
  Read this in the clean TypeScript group to find valid code Caldril blocks.
* A changed location or diagnostic code contributes to both directions.
  The breakdown pairs the same code in the same file first, then different
  codes at an identical span. This is descriptive. A pair is never counted
  as an exact match. The unpaired counts are the remainders in each direction.
* Unavailable programs, recovery, mixed inputs, and options that triggered
  configuration diagnostics are separate. A worker failure or a failed
  source file is unmeasured, never an apparent acceptance.

The standing safety check runs in an independent **compilation** process. It reads
only the candidate's source files and the prebuilt runtime library
`Caldril.TypeScript.Runtime.rmod` from the supplied directory. There is no connection from an analysis result to lowering.
The test creates a fresh project and calls the public compile entry point,
observes the last compiler stage and entry to lowering, and discards any
in-memory image. No candidate is run or written as a module. The entry file
is the last non-declaration source in program order, or null for a library.
Inputs with the same ordered names, source texts and entry file reuse one
compilation. Counts are reported per TypeScript configuration and the
distinct input count is also recorded.

### Native tsc rejects the program, and Caldril produced a module

The target is **zero**. Profile §1 rule 4 requires rejection for a
TypeScript error in any declaration, including unused declarations.
The original fixture and the safety check have different references.

1. For analysis, preserve the option matrix, libraries and check order
   from each fixture. The result identifies candidate programs.
2. For safety, start a fresh native program with the same project files
   as the public Caldril compiler. `CompilerOptions.Profile` defines the
   project settings. The C# worker exports them and the text of the actual
   Caldril declaration library to the Go worker. No fixture options, test
   directives, editor queries or expected results cross this boundary.
   Caldril-only dictionary and assignability rules have no TypeScript switch.
   The native worker
   checks user declaration files and reports errors in the toolchain
   library itself in `libraryDiagnostics`. A control checks a valid ES module and a second checks for TS2322.
3. The Caldril worker receives only the source texts, paths and entry point.
   Compare the two independent results. An image counts only if the
   second native run reports a syntax, semantic or global error. A
   successful native check, a failed worker and a rejected program are
   separate outcomes. There are no diagnostic code exclusions.

The comparison command uses `--corpus`. It probes all available TypeScript-only
inputs, including configurations with fixture-option errors, clean projects
and syntax recovery. For the older selection without recovery, pass
`--all-typescript`. When run separately, `safety.py` defaults to the original
semantic-negative cohort. The command fails on a module for a
rejected input, a missing reference result or a failed worker. The
`safety` entry in `summary.json` records the count, target and scope.
A skipped check has a null count. The detailed `safety/summary.json`
also records the options and binary and settings hashes.

`safety/outcomes.jsonl` lists native rejections first. Within that group
it puts modules before lowering without output, then inconclusive results
and early refusals. `nativeCompileResult` holds the second native answer.
`fixtureErrors` and `upstreamOnly` are the original fixture diagnostics and
the missing occurrences in analysis. Counts use configurations. Repeated
inputs also have a distinct project count.

For focused investigations use `--only` on the comparison or run
`safety.py` after `diagnostic_risk.py`. `--silent-only` selects cases
where Caldril reported no checker or syntax error under the fixture settings.
`--include-partial` selects all measured cases with an omission. Use
`--report-only` to gather data without failing on an image. `--strict`
additionally fails on lowering a native rejection, limits, unsupported input,
internal error or unmeasured negative case. `--jobs` bounds concurrency.
Use `--recheck` and a fresh `--out` directory to apply a newer compiler
to an older cohort. Its results cannot replace the original safety score.

For each confirmed safety defect, add a negative `CompileProject` test
naming the fixture and citing profile §1 rule 4. Assert the checker
diagnostic and a null image. When the second native check accepts a
program, keep it valid under Caldril’s settings and retain any analysis
discrepancy in the original comparison.

### Full corpus and recovered sources

Run after `compare.py` and `diagnostic_risk.py` on the complete selection.
The first command is also run by `compare.py` with the safety arguments.
The second takes the option failures and fixture failures with no native
program and recovers source sets with the pinned runner's virtual-file
parser. It needs the Go toolchain and the pinned upstream checkout.

```bash
python3 "$h/safety.py" "$run" --label current --report "$report" --corpus \
  --native "$run/bin/tscheck" --caldril "$dll" --std "$RILL_TS_STD_DIR" --jobs 2 --timeout 240
python3 "$h/safety_unavailable.py" "$run" --upstream "$RILL_TS_UPSTREAM" \
  --native "$run/bin/tscheck" --caldril "$dll" --std "$RILL_TS_STD_DIR" --jobs 2 --timeout 240 \
  --out "$report/recovered"
python3 "$h/inventory.py" --native "$run/native" --out "$report/inventory" --report current "$report"
python3 "$h/families.py" "$report/inventory" --select clean types mapped-or-conditional > "$run/selection.txt"
```

`selected.jsonl` lists the corpus inputs before checking. A source set
is the exact ordered list of virtual paths and texts plus the entry
point. Both workers run once per distinct input, even when the fixture
options originally selected several programs. `distinctScore` counts
those inputs once. The ordinary counters count configurations. The
`mixed` group is excluded. `excluded.jsonl` identifies recovery cases
with non-TypeScript files and empty input lists. `remapped.jsonl` names
Windows paths presented as virtual roots (`C:/a.ts` becomes `/C/a.ts`)
to both hosts. This does not rewrite source text or implement Windows
path semantics. Exclusions from recovery of missing programs are listed
separately. Recovering a source set cannot recover the original analysis
configuration. Keep the two denominators separate.

The corpus report writes `profile-review.csv`. A policy candidate must be
accepted by native under Caldril settings, have no errors in either pre-profile
observation, and be refused solely as `OutOfProfile`. These are review
candidates. A policy is not proven wrong by TypeScript acceptance alone.
`implementation` and `policy-and-implementation` identify programs with
only `NotBuiltYet` or both kinds. `masked-native-error` requires a native
semantic rejection, two clean Caldril observations, and a profile-only refusal.
Resolve the missing error before relaxing any related rule. Unmeasured
and truncated answers cannot establish these conditions.

Counts use distinct inputs. Each message counts once per input.
`sole_message` counts inputs where that text and category explain all
reported refusals. It cannot predict whether a relaxed rule would let a
program compile. Messages may include a name or type, so a rule can span
multiple rows. The example columns prefer an input with just that reason.

The inventory groups every observed difference in `families.csv`, including
configuration failures and repeated occurrences. Each row points to a
one-based line in `outstanding.jsonl`. Diagnostic codes retain direction.
Display categories describe symptoms and can have multiple causes. Use the
group, metric and family columns with `--select` to generate an `--only`
list. The selector checks counts against the full inventory before returning
a sorted unique fixture list.

### Policy review and allowance checks

From the compiler checkout use a scratch folder outside the repository.
The collector reads the current and original Exercism projects.

```bash
work="$run/policy"
mkdir -p "$work"
python3 "$h/policy_projects.py" --compiler "$PWD" \
  --out "$work/projects.jsonl"
python3 "$h/policy_measure.py" --input "$work/projects.jsonl" --out "$work/local" \
  --native "$run/bin/tscheck" --caldril "$dll" --std "$RILL_TS_STD_DIR"
```

The local command records all results before exiting nonzero if a
native rejection emitted a module or a worker was unavailable. Inspect
`local/summary.json`. The two Exercism samples overlap by exercise.
Never add them together to estimate the frequency of a feature.

The next commands produce a source list verified against the safety
hashes, walk the pinned AST and rank observed refusals. They can run
on recorded failures. Omit the local scan and both local ranking arguments
for a standalone upstream report.

```bash
python3 "$h/policy_rank.py" --safety "$report/safety" --captures "$run/native" --out "$work/inputs.jsonl"
python3 "$h/policy_sites.py" --upstream "$RILL_TS_UPSTREAM" --input "$work/inputs.jsonl" --out "$work/sites.jsonl"
python3 "$h/policy_sites.py" --upstream "$RILL_TS_UPSTREAM" --input "$work/local/inputs.jsonl" --out "$work/local-sites.jsonl"
python3 "$h/policy_rank.py" --safety "$report/safety" --sites "$work/sites.jsonl" \
  --local "$work/local" --local-sites "$work/local-sites.jsonl" --out "$work/rank"
```

`policy-rules.csv` groups the eligible projects by rule. The sort keys
are the number of projects with that rule alone in each local sample,
then the upstream sole count and rule name. The separate present columns
never break ties. `policy-pairs.csv` counts projects with exactly two
distinct rules. `NA` means every local observation in the sample was
incomplete. Usage labels are judgements about the TypeScript construct.
They do not estimate its popularity or authorize a change. A diagnostic
that cannot be mapped with confidence excludes the whole project from
both rankings and appears in `unclassified.csv`.

Files ending in `-after-approvals.csv` remove just the approved sites
from the reported blockers, without changing compilation. The parser
classifies import types, unary `void`, and `==` or `!=` with a literal
null operand on either side, including parentheses. An equality
comparison with another operand stays a separate reason even in the
same file. Every full project with one of those AST nodes goes to
`allowance.py`, including negative controls outside the ranking.

```bash
LC_ALL=C sort -u "$work"/rank/Upstream-*.txt > "$work/affected.txt"
python3 "$h/allowance.py" --safety "$report/safety" --captures "$run/native" \
  --only "$work/affected.txt" --out "$work/control" --report-only \
  --caldril "$dll" --native "$run/bin/tscheck" --std "$RILL_TS_STD_DIR" --timeout 300
python3 "$h/policy_gate.py" --safety "$report/safety" --replay "$work/control" --rank "$work/rank"
```

The gate verifies identical workers, settings, input coverage and
per-project outcomes, then reapplies `allowance.assess` to each group.
An incomplete program, missing checker error, unsafe lowering or no
semantic negative control prevents a pass. A separate replay of
previously isolated errors still matters. Passing those controls cannot
cancel a failed full-project check. For any new proposal, first define
its complete syntax or semantic incidence, add matching negative
controls, and run the gate over all affected inputs. A ranking alone
is insufficient. Always repeat the module check on the changed build.

If a full safety sweep started before the companion analysis was ready,
`safety.py --reuse <previous-safety-directory>` can populate the new
report. It verifies identical native capture, pin, binary and settings
hashes, then reselects the input hashes using the current analysis.
The worker retries unmeasured answers and failures. A changed compiler,
library or reference requires fresh results.

### Follow an error through compilation

For a TS-only comparison across all parseable inputs, also include the
programs that were clean under fixture options or had project diagnostics.
The fixed compile settings can change either verdict. Mixed-language
projects and syntax recovery stay in the analysis comparison.

```bash
cat "$h/valid-replay.txt" "$h/scope-controls.txt" | LC_ALL=C sort -u > "$run/scope.txt"
python3 "$h/collect.py" "$run" --caldril "$dll" --label current --only "$run/scope.txt"
report="$run/scope-current"
python3 "$h/compare.py" "$run" --label current --only "$run/scope.txt" --out "$report"
python3 "$h/diagnostic_risk.py" "$run" --label current --report "$report"
python3 "$h/safety.py" "$run" --label current --report "$report" --all-typescript \
  --caldril "$dll" --native "$run/bin/tscheck" --std "$RILL_TS_STD_DIR"
python3 "$h/isolate.py" "$run" --safety "$report/safety" --attempts 4 \
  --caldril "$dll" --native "$run/bin/tscheck" --std "$RILL_TS_STD_DIR"
```

Each row in `outcomes.jsonl` records the second native verdict, raw
`checkerErrors` from the public compiler, public diagnostics, entry into
lowering and the final outcome. The raw observation includes project
binder and checker errors before profile reporting, as tuples of path, TS
number and half-open UTF-16 start and end. A global error has no file.
Its tuple uses an empty path and two zero offsets even if the public
compiler attaches the error to a project span. Diagnostics attached
to actual library files are excluded. An empty array means no errors.
The second observation, `beforeProfileErrors`, captures TS errors in the
project diagnostic bag immediately before the profile runs. For example,
the project host can diagnose a missing import before binding. A later
profile diagnostic may carry the TS error only as a note. Null or missing
observations, including those from older builds and truncated snapshots,
are unmeasured. Neither observer can supply input to a compiler pass.

`stages` in the summary counts **distinct source inputs**. For native
semantic rejections, `covered` means every native diagnostic has a matching
code and span, `partial` means at least one is missing but Caldril diagnosed
something, and `silent` means Caldril diagnosed nothing in the raw observation.
A different span counts as a miss and an extra. `semanticByChecker` splits
each group by public outcome. `publicCoverageByChecker` compares the public
TS errors with native independently. It distinguishes exact matches for all
or some errors, unrelated TS errors, no TS errors and incomplete reports.
`beforeProfileByChecker` makes the same comparison for the project bag.
On semantic rejections with **both** observations, `boundary.missingInRaw`
counts the raw misses and `boundary.missingAfterBoth` counts native
diagnostics missing from both sources. See the per-input list
`missingAtBoundary`. A diagnostic present twice in native and once at
each Caldril observation still counts as one miss. The union uses the maximum
multiplicity at each code and span. Check `boundary.unmeasured` before
interpreting these counts. Entering lowering with either observation
showing errors fails the check.

A missing standalone public diagnostic
(`projection`) can reflect a combined note or more specific profile advice.
Check `checkerErrorsReachedLowering` independently. The target is zero even
when the native compiler accepted the program. Native acceptance with
Caldril errors is recorded separately.

`isolate.py` tries to remove unrelated lines without moving any UTF-16
positions. It recompiles a candidate only if the pinned reference reports
just the targeted semantic error, at its original location, without syntax
or project diagnostics. See `isolation/summary.json` and
`isolation/outcomes.jsonl`. Counts of attempts, targets, successful
isolations, uncovered targets and inconclusive runs are distinct. A failed
reduction gives no evidence of safety. Review the reduced source and add
each confirmed counterexample to the permanent negative cases below.
Use `--report-only` for historical measurements.

### Per-error safety

Use a complete fixed-settings `safety.py --corpus` report as the selection.
Both partial and silent misses count. A target consists of the source
hash, path, code and half-open UTF-16 span. Count repeated diagnostics and
repeated configurations separately from distinct sites. A successful
isolation must reproduce the single target at its original location,
with no syntax, program or library error. Caldril receives just the source
and entry point. An already isolated original is eligible after a new
native check. Even a zero module count leaves the check incomplete if a
target was uncovered, timed out, hit a limit or lacked an observation.

```bash
args=("$run" --safety "$report/safety" --native "$run/bin/tscheck"
      --caldril "$dll" --std "$RILL_TS_STD_DIR" --jobs 2 --timeout 60
      --include-unmeasured --recheck)
python3 "$h/isolate.py" "${args[@]}" --out "$run/lines" --attempts 12 --report-only
python3 "$h/isolate.py" "${args[@]}" --refine "$run/lines" --out "$run/refined" --attempts 14
```

`--include-unmeasured` adds a separate stratum for native errors on
programs without raw checker observations. `confirmedMisses` excludes it.
`--recheck` permits a newer Caldril build, with the same pin, native worker,
libraries and settings. Use a fresh output directory for changed inputs.
The second pass rechecks the saved programs and tries new cuts for every
remaining target. It uses native declaration spans and symbol references
as hints. Regex substitutions are labelled separately. Every trial still
needs the exact native verdict. `--report-only` records failing results
without stopping the command. The ordinary check fails for unsafe
lowering, an emitted module or incomplete evidence.

To follow up on the remaining targets, keep the failed check's output
and use a new directory. The same program hashes must still reproduce
every existing witness.

```bash
python3 "$h/isolate.py" "${args[@]}" --refine "$run/refined" --context \
  --out "$run/context" --attempts 14
```

With `--context`, unresolved targets first try blanking siblings inside a
scope or a comma list. These `prune-*` methods preserve the retained
source verbatim. If a second error is inherent to the surrounding syntax,
`context-*` probes can replace that syntax, for example by moving an
unchanged module specifier from an import assignment into a static
import. They preserve the entry point, files, line breaks, target text
and UTF-16 offsets. They test the diagnostic in a different context, so
report them separately from pure cuts. The `contextSubstitutions` summary
is a subset of the total, including on replay. Both kinds of probe must
meet the same native single-error check and zero-module target.

A further `--context` run can fit individual parts of a declaration
around a token on different lines. For example, an explicit property in
a destructuring assignment can separate two errors on the same shorthand
name. A regex probe places the original token directly after a slash and
keeps the Unicode mode. If a malformed quantifier or Unicode property
still triggers a second diagnostic, the site remains uncovered. A
different token of the same width can serve as a separate control only.

For multiple inheritance, `prune-base` can blank a single base and its
comma to leave one incompatible override. The recursive function, method
and variable probes replace a dependency cycle with a self-reference.
The definite assignment and early `super` probes supply a local context
for a read. These last two groups are context substitutions. The pin has
to reproduce the same single diagnostic even when a probe keeps the exact
token and range.

Keep syntax failures in their own report. Use the original Caldril captures
that correspond to the safety selection. Add `--include-damaged` to try
semantic targets from files where parsing failed and compilation used a
blank tree. These are unavailable checker observations.

```bash
python3 "$h/recovery_inventory.py" "$run" --safety "$report/safety" \
  --captures "$run/current" --out "$run/recovery" --isolate --attempts 2 \
  --native "$run/bin/tscheck" --caldril "$dll" --std "$RILL_TS_STD_DIR" --upstream "$RILL_TS_UPSTREAM"
```

The [grammar audit](grammar-inventory.md) checks diagnostic families
independently of the available fixture reductions.

### Reduced programs

Every run of `safety.py` also checks [the safety controls](../../../../../../tests/Caldril.TypeScript.Frontend.Tests/Checking/safety-reductions.json). These are
standalone programs where another error in a larger fixture could have
hidden unsafe compilation. The same inputs and expected UTF-16 diagnostic
ranges drive `CompileSafetyReductionTests`. The workers receive only the
entry source and optional dependency files, with settings supplied separately to native.
They never receive the expected error codes or spans.

The reductions have their own zero target, separate from the upstream
configuration and distinct-input counts. See `reductions.jsonl` and the
`reductions` object in the safety summary. A control fails if native no
longer returns the expected error, Caldril misses its code or span, or Caldril
reaches lowering. A semantic control requires the exact error in raw
checking, immediately before the profile, and in public compilation.
The worker labels any result with a profile refusal `refused`, even if
it also has the TypeScript error. A refusal alone fails the check.
Syntax controls stop before semantic checking.

Generic inference controls cover open awaited types and writable arrays.
When compilation fixes a type for storage, the pre-profile diagnostic set
also includes TypeScript inference on the same bound files. Check both
views even if a profile refusal independently prevents lowering.
The actual native verdict decides whether an image is
a safety failure. Use `--report-only` for historical measurements.

### Original safety cohort

The original 26 images and four lowering failures can be replayed as
30 candidate configurations across 25 fixtures. This list selects
sources, without encoding expected rejections or excluding positive
results. After capture, run the following focused standing check.

```bash
python3 "$h/compare.py" "$run" --only "$h/safety-replay.txt" --out "$run/safety-replay" \
  --safety-native "$run/bin/tscheck" --safety-dll "$dll" --std "$RILL_TS_STD_DIR"
```

### Valid TypeScript and regression replay

The 306 fixtures in `valid-replay.txt` include every native-clean program
with an extra error at the earlier focused checkpoint, related positive and
negative cases, and the original safety cohort. No selection is based on
whether the new checker passes. Keep the same input list and native captures
on both sides. Replace `trial` with a fresh label for each build.

```bash
python3 "$h/collect.py" "$run" --caldril "$dll" --only "$h/valid-replay.txt" --label trial
python3 "$h/compare.py" "$run" --label trial --only "$h/valid-replay.txt" --out "$run/trial-valid" \
  --safety-native "$run/bin/tscheck" --safety-dll "$dll" --std "$RILL_TS_STD_DIR"
python3 "$h/convergence.py" "$run/before-valid" "$run/trial-valid"
```

Use `safety.py --report-only` to record a compiler build that fails a
reduced program. Its upstream program counts and its reduced examples
remain separate. Never reuse compiler or native cache entries with
different input data or settings.

### Imports and checker output

`import-controls.txt` selects 210 fixtures for import resolution, JSX,
name display, signature and diagnostic checks. Use fresh labels and
the same native captures on both sides. The public compilation check
includes every eligible TypeScript configuration in the selection.

```bash
python3 "$h/collect.py" "$run" --caldril "$dll" --only "$h/import-controls.txt" --label trial
python3 "$h/compare.py" "$run" --label trial --only "$h/import-controls.txt" --out "$run/trial-import"
python3 "$h/diagnostic_risk.py" "$run" --label trial --report "$run/trial-import"
python3 "$h/safety.py" "$run" --label trial --report "$run/trial-import" --all-typescript \
  --caldril "$dll" --native "$run/bin/tscheck" --std "$RILL_TS_STD_DIR"
python3 "$h/convergence.py" "$run/before-import" "$run/trial-import"
```

### Rechecking valid TypeScript

`clean-controls.txt` freezes the 472 fixtures that had at least one
outstanding native-clean configuration in the inventory at `452235eb`.
Keep every configuration in each fixture. The 522 native-clean cases,
12 negative cases and 56 configuration cases have separate counters.
Replaying the selection on both builds avoids treating improvements
from intervening builds as new fixes. The 210 import controls above
are disjoint and include the original circular-default and generator
examples. The additional compilation probe below covers every negative
configuration of the 472 fixtures and the permanent reductions.

```bash
python3 "$h/collect.py" "$run" --caldril "$dll" --label trial --only "$h/clean-controls.txt" --timeout 210
python3 "$h/compare.py" "$run" --label trial --only "$h/clean-controls.txt" --out "$run/trial-clean"
python3 "$h/diagnostic_risk.py" "$run" --label trial --report "$run/trial-clean"
python3 "$h/convergence.py" "$run/before-clean" "$run/trial-clean"
python3 "$h/safety.py" "$run" --label trial --report "$run/trial-clean" \
  --caldril "$dll" --native "$run/bin/tscheck" --std "$RILL_TS_STD_DIR"
```

After collecting both selections with the same build and label, combine
them into a single report for the inventory without running either
checker again.

```bash
LC_ALL=C sort -u "$h/clean-controls.txt" "$h/import-controls.txt" > "$run/combined.txt"
python3 "$h/compare.py" "$run" --label trial --only "$run/combined.txt" --out "$run/trial-combined"
```

### Import, generator and alias checks

`attribute-controls.txt` freezes 239 fixtures, including the four
raw-silent projects from the previous two selections. It covers import
attributes, type-only exports, verbatim imports, generators and the
indexed-access recursion control. `attribute-cross-checks.txt` holds
167 other fixtures with related imports, generators or return assertions
drawn from the 682 earlier fixtures. Run the two lists on each compiler
using separate labels. The commands below assume reports from the
previous label named `before` are present.

```bash
for group in attribute-controls attribute-cross-checks; do
  python3 "$h/collect.py" "$run" --caldril "$dll" --label trial --only "$h/$group.txt" --timeout 210
  python3 "$h/compare.py" "$run" --label trial --only "$h/$group.txt" --out "$run/trial-$group"
  python3 "$h/diagnostic_risk.py" "$run" --label trial --report "$run/trial-$group"
  python3 "$h/convergence.py" "$run/before-$group" "$run/trial-$group"
done
python3 "$h/safety.py" "$run" --label trial --report "$run/trial-attribute-controls" \
  --caldril "$dll" --native "$run/bin/tscheck" --std "$RILL_TS_STD_DIR" --all-typescript
LC_ALL=C sort -u "$h/attribute-controls.txt" "$h/attribute-cross-checks.txt" > "$run/attributes.txt"
python3 "$h/compare.py" "$run" --label trial --only "$run/attributes.txt" --out "$run/trial-attributes"
```

For a like-for-like repeat of the previous safety checks, supply each
original report and its original label to `safety.py` with `--recheck`,
the current test DLL and a new `--out` directory. Use `--all-typescript`
for the import controls and the default negative selection for the clean
controls. Combine outcomes by source hash with `safety_stages.stage_score`.
The selections overlap. Count permanent reductions and isolated targets
separately. The last combined analysis report above can be appended to
the inventory as one revision.

### Remembering differences between focused runs

Use `inventory.py` to keep a work list when a change only justifies a
focused replay. Supply a complete comparison first and every subsequent
replay in chronological order. Use distinct labels identifying the builds.
The native directory must contain the original captures for every fixture.

```bash
python3 "$h/inventory.py" --native "$run/native" --out "$run/inventory" \
  --report base "$run/base/comparison" --report trial "$run/trial-import"
```

The last report for a fixture replaces its earlier observations, including
when the new comparison matches exactly. The script checks the native
revision and recomputes each selection's reference digest. Inspect
`inventory.json` for the number of fixtures retained from each build,
`outstanding.csv` for groups of differences and `outstanding.jsonl` for
the underlying comparison rows prefixed by the build label.
`remaining-clean.txt` can be passed to `--only` to focus the next replay.
Never use this mixed-build work list as a score for the current compiler.

### Before a profile allowance

Profile §1, rule 4 requires a TypeScript error anywhere to prevent
compilation. Before relaxing a refusal, select the affected complete
programs and their isolated negatives. Check every native error against
the raw checker under the same settings. Include all affected programs,
including those that have another reason to fail. A matching project
host error, a different checker error or another profile refusal cannot
satisfy the precondition.

Build the native worker with `build.sh`. Its parser overlay recollects
the references and augmentations of a project declaration file when the
host gives the file module scope. It leaves the ambient profile library
alone. Every new reference session checks the actual library against an
empty file. A library error on that control stops the comparison before
any candidate is scored. Library errors caused by project declarations
are recorded separately, and errors on the project side still count.

```bash
python3 "$h/allowance.py" --safety "$report/safety" --captures "$run/native" \
  --only affected-programs.txt --out "$run/allowance-projects" \
  --native "$run/bin/tscheck" --caldril "$dll" --std "$RILL_TS_STD_DIR"
python3 "$h/allowance.py" --isolation "$report/isolation" \
  --only affected-isolations.txt --out "$run/allowance-isolations" \
  --native "$run/bin/tscheck" --caldril "$dll" --std "$RILL_TS_STD_DIR"
```

Each selection contains one source hash per line, taken from `hash` or
`isolatedHash` in the respective outcomes. Omit `--only` for the entire
recorded set. Use a fresh output directory. The worker receives the
sources alone. The pin, input hashes, fresh compiler settings and both
binaries are recorded. Use `--recheck` when rebuilding the native worker
from the same upstream revision. An isolated target must remain the sole
native error at the exact original location.

Read `summary.json` and inspect `failures` and `stages` in
`outcomes.jsonl`. A missing raw error, a stale target, a limit or other
incomplete observation, unsafe lowering or a selection with no negative
control fails the check. Use `--report-only` for investigation. A failed
report cannot support an allowance. Isolation covers only the programs
that could be reduced. Also check the original affected programs and
review any unresolved targets before changing the profile.

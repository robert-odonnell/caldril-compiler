# Exercism TypeScript corpus

The 113 projects come from the practice exercises in
[exercism/typescript](https://github.com/exercism/typescript/tree/73ab2c1b210431092f5a45683a96e2d3fb3012d1/exercises/practice)
at commit `73ab2c1b210431092f5a45683a96e2d3fb3012d1`. The MIT license is in
[LICENSE](LICENSE).

The upstream solutions are at `exercises/practice/<exercise>/.meta/proof.ci.ts`
in the pinned commit. 51 exercises include the verbatim MIT
proof in `original/`, under the filename imported by the upstream Jest tests,
alongside the original test driver and project manifest.
The edited solution stays in the exercise directory. The other 62 exercises
have a single variant. Gigasecond retains its original `Readonly<Date>`
input and `Date` result. Its six checks compare instants in UTC milliseconds.

Each `main.ts` translates the upstream case bodies into ordinary TypeScript
with typed comparisons and explicit exception checks. Case labels retain the
enclosing groups. Skipped groups and skipped cases run alongside enabled cases.
[REPORT.md](REPORT.md) records the omissions and measurements.

`expected.txt` records the output with every included case passing.
[known-failures.txt](known-failures.txt) records the current first cause for
each exercise directory that differs.

The 37 level 4 compilation refusals are pinned in the respective
`original/expected-diagnostics.txt` files. Each refusal must match all
diagnostics in emission order, including the project-relative path,
one-based line and column, diagnostic code, refusal class and message.

Eight other originals run at level 4. Bowling, Connect, Crypto Square,
Kindergarten Garden, Robot Name and Sieve run at level 3. The original
Crypto Square solution also fails its 54-character case under Node.
Its own `original/expected.txt` records that output. The adapted solution
must pass the case.

`ExercismCorpusTests` selects level 3 for 15 adapted projects that rely on
runtime checks. The other 98 run at level 4. The budget cases remain
listed in `known-failures.txt`.

## Solution edits

These notes record why each solution was first adapted. The section numbers are those of the [profile](../../../../../engineering/typescript-evolution/phase-3/03-profile.html).
Several of the forms compile now: the baselines in `original/` hold the current results for the verbatim solutions.

- **acronym**. Remove the comparison of a string with `undefined`. A strict comparison needs a type that includes the absent value (§5).
- **affine-cipher**. Use `codePointAt` and `fromCodePoint` with the ASCII base. Strings use code points (§§5–6).
- **all-your-base**. Use explicit base, length and match tests and type the result array. Conditions require booleans (§5).
- **allergies**. Compare the allergy bit mask with zero. Conditions require booleans (§5).
- **alphametics**. Solve one column at a time, reusing the assignment and pruning branches when the sum fixes a conflicting digit.
- **armstrong-numbers**. Convert the input to bigint and use strict equality. Coercing equality is excluded (§5).
- **bowling**. Allocate frame slots for the game and its bonus rolls, and guard lookbacks before the first frame. An indexed read or write must be in bounds (§5, §7 Q2).
- **change**. Store visited balances in a numeric-keyed `Map`. Dictionary keys must be strings (§6).
- **connect**. Check both coordinates before reading a neighbor. An indexed read must be in bounds (§5, §7 Q2).
- **crypto-square**. Append joined columns with `push`. Array indexing cannot extend an array (§5). Pad each transposed column to the row count before joining, preserving the boundaries of a non-square grid.
- **diamond**. Use `codePointAt` and `fromCodePoint` for the ASCII letters. Strings use code points (§§5–6).
- **diffie-hellman**. Construct both errors with `new Error`. Constructors require `new` (§12.1).
- **dnd-character**. Pass a numeric sort comparator and roll with a fixed-seed generator. Default sort is for strings and `Math.random` is not built yet (§6).
- **etl**. Iterate over own dictionary entries with `Object.entries`. Prototype reflection is excluded (§2).
- **flower-field**. Check neighbor coordinates in the filter and produce text before joining. Conditions require booleans and indexed reads must be in bounds (§§5–6).
- **game-of-life**. Copy the matrix with `this.matrix.map(row => [...row])`. JSON arrays hold `JsonValue` elements, and a checked assertion cannot retype those slots as rows of numbers (§§6, 11).
- **grade-school**. Use string grade keys and check for missing entries. Quote the same keys in the driver fixtures. Dictionaries have string keys and a missing key traps (§6).
- **isogram**. Use `codePointAt` with an explicit fallback for an empty character. Strings use code points (§§5–6).
- **kindergarten-garden**. Require presence when looking up a student and only populate complete plots. A missing key traps and indexing must be in bounds (§§5–6).
- **knapsack**. Construct dense memo rows with optional cells and use `new Array` for the weight indices. An array constructor is called with `new` and storage must admit the values it holds (§6, §12.1).
- **largest-series-product**. Remove the global flag from the predicate regex. `RegExp.test` requires a pattern without `g` or `y` (§6).
- **linked-list**. Check both nodes for presence in the loop condition. Logical operators require booleans (§5).
- **minesweeper**. Check neighbor coordinates in the filter and produce text before joining. Conditions require booleans and indexed reads must be in bounds (§§5–6).
- **nucleotide-count**. Check the four literal bases before updating their named fields. An `in` key must come from a closed set of declared member names (§§2, 11).
- **ocr-numbers**. Store the ten patterns in a dense array indexed by digit and replace `substr` with `slice`. Dictionary keys must be strings and the profile string library supplies `slice` (§6).
- **palindrome-products**. Keep lexicographic factor order with explicit tuple ordering and a comparator, use explicit conditions, and expose the result members as readonly. Default sort is for strings and a wider structural view requires readonly members (§§5–6, §11).
- **pangram**. Generate the alphabet with `Array.from` and `fromCodePoint`, and default missing counts with `??`. Arrays use construction, strings use code points, and presence is explicit (§§5–6, §12.1).
- **poker**. Count ranks in a numeric-keyed `Map` and iterate over its entries. Dictionary keys must be strings (§6).
- **protein-translation**. Look up codons through a string dictionary, supply the missing-entry fallback and use explicit conditions. A missing key traps unless the value type includes undefined, and conditions require booleans (§§5–6).
- **pythagorean-triplet**. Check optional factors and zero explicitly. Conditions and logical operators require booleans (§5).
- **raindrops**. Check for an empty result string. Conditions require booleans (§5).
- **list-ops**. Represent the empty list by an absent first node. Each present node carries its own value and a tail of the same element type.
- **react**. Use a common graph node for inputs, observers and computed cells. Role flags control propagation. The callback test records notifications so it can distinguish a suppressed update from an update with a new value.
- **rectangles**. Compare the row count with zero. Conditions require booleans (§5).
- **rna-transcription**. Declare the lookup's value type with undefined so an unknown nucleotide reaches the program's own error. A missing key traps otherwise (§6).
- **robot-name**. Generate a full permutation of name ordinals from a fixed seed. The exhaustive test uses one bit per name to check all 676,000 names within the VM allocation budget.
- **robot-simulator**. Check for an empty message, dispatch the three known instructions explicitly and replace the setter-only accessor with a method. Conditions, member lookup and class accessors must have supported types and shapes (§§2, 5, 9).
- **rotational-cipher**. Use code-point operations for letters and check regex match presence. Strings use code points and conditions require booleans (§§5–6).
- **run-length-encoding**. Group equal characters within eligible spans explicitly and declare both decoder captures as `string`. Regex backreferences are excluded and an undeclared capture is `unknown` (§6, INTRINSIC-012).
- **say**. Write `classifier` and `zeroTo99` directly in the error strings. The profile excludes function name reflection (§12.1).
- **scrabble-score**. Check for an absent word and use `Number.NaN` for a missing score, preserving the original arithmetic result. Conditions require booleans, and a missing key traps unless the value type includes undefined (§§5–6).
- **secret-handshake**. Compare the filter and reversal masks with zero. Conditions and predicate results require booleans (§5).
- **series**. Check for an empty series. Conditions require booleans (§5).
- **sieve**. Append sieve flags with `push` and use `at` for the candidate probe. Index assignment cannot grow a dense array, and `at` can return absence (§5, §7 Q2).
- **spiral-matrix**. Construct the rows with `Array.from` and `new Array<number>`. Arrays use construction and a declared element type (§6, §12.1).
- **state-of-tic-tac-toe**. Allocate the scoring array with `new Array<number>` and default absent matches with `??`. Arrays use construction and presence is explicit (§§5–6, §12.1).
- **tournament**. Check and require dictionary entries explicitly and order tied names by code point. A missing key traps and locale collation is excluded (§6).
- **transpose**. Probe rows with `at` and append new rows with `push`. The `in` operator requires a closed key and array indexing cannot grow the array (§§2, 5, 11).
- **variable-length-quantity**. Compare bit masks directly with zero and handle zero before indexing the buffer. Conditions require booleans and array access must be in bounds (§5).
- **word-count**. Use `??` for a missing count. Logical operands require booleans (§5).
- **word-search**. Replace `substr` with `slice(2, 2 + word.length)` (§§6, 12.1). Probe coordinates with bounds-safe reads, return `undefined` for a miss, and store both matches and misses in one string-keyed dictionary. Indexing requires bounds, conditions require booleans, and object enumeration operates on dictionaries (§§5–6, 11).
- **wordy**. Use stateless predicate regexes and literal global patterns for the whole matches. `test` forbids `g` and `y`, and global `match` yields strings (§6).
- **yacht**. Count dice in a string-keyed dictionary with explicit writes, testing for a key with `Object.hasOwn`. Dictionary keys must be strings and a missing key traps (§6).

## Re-record the native results

From the compiler component directory, run the tests with the native
`caldril-run` built for this checkout. Set `CALDRIL_RUN_PATH` to its absolute path
when it is outside the standard build output.

```sh
RILL_TEST_TIER=all RILL_TS_EXERCISM_RECORD=1 dotnet test tests/Caldril.TypeScript.Frontend.Tests \
  --filter FullyQualifiedName~ExercismCorpusTests
```

Set `RILL_TS_EXERCISM_DUMP` to a scratch directory to save all diagnostics,
stdout, stderr and instruction counts. Review the changes to
`known-failures.txt`, `original/expected-diagnostics.txt` and the two
`original/expected-runtime-failure.txt` files. Run the same test filter with record mode unset to verify them. The `Programs/` suite keeps its own
`RILL_TS_PROGRAMS_RECORD` and `RILL_TS_PROGRAMS_DUMP` settings.

To validate a translated driver, run `node --experimental-strip-types main.ts`
in its project directory and compare stdout byte for byte with `expected.txt`.
Use `--experimental-transform-types` for solutions with enums or parameter
properties. Keep the upstream expectations when the reference solution itself
fails a case.

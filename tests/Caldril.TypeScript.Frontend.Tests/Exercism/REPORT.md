# Exercism TypeScript corpus report

## Paired corpus

The suite covers 164 variants across 113 exercises. The recorded results are:

| Variant | Cases | Recorded result |
| --- | ---: | --- |
| Exercise directories | 113 | 110 match stdout, 3 exhaust the instruction budget ([known-failures.txt](known-failures.txt)) |
| Verbatim originals | 51 | 37 are refused at level 4, 2 end in a trap at level 3, 12 match their recorded output |

[Solution edits and recording instructions](README.md)

## Earlier measurements

The corpus uses Exercism TypeScript `73ab2c1` and the upstream assertions.
The first measurement used verbatim solutions with Caldril compiler `fc58f123`.
The corrected measurement used compiler `12319094`. Both used the Release
native VM `f453835e` from enclosing checkout `309b2ffe` and the same
1,000,000,000-instruction budget. [Profile](../../../../../engineering/typescript-evolution/phase-3/03-profile.html)

### Native results from the earlier measurements

| Measurement | As written | With edits |
| --- | ---: | ---: |
| Exercism projects | 113 | 113 |
| Compiled | 56 | 100 |
| Matched expected output | 51 | 93 |
| Matched with at least one runnable case | 50 | 92 |
| Recorded failures | 62 | 20 |
| Compile failure classified as profile | 46 | 1 |
| Compile failure classified as gap | 11 | 12 |
| Runtime traps | 4 | 2 |
| Instruction-budget stops | 1 | 4 |
| Output mismatches | 0 | 1 |
| Wall-clock timeouts | 0 | 0 |

Two Bucket is the matching project with zero runnable cases. It measures
compilation and module startup. Gigasecond retains its `Date` API. Bowling,
Connect and Sieve now match their expected output after the profile bounds
fixes. The 11 original gaps, Game of Life and Nth Prime retain their original
solutions and exact failure lines. [Solution edits](README.md#solution-edits)

The corrected Exercism run passed all 114 xUnit checks in record mode.
Verification with record mode unset passed all 114 Exercism checks and all
187 Programs checks. These checks include each suite’s failure-list check.
[Recorded first causes](known-failures.txt)

## First causes in the earlier measurements

The class describes the first observed failure. The bug class includes
execution traps and upstream output mismatches. The workload class is a program
whose search exhausts the 1,000,000,000-instruction budget: measured on the native
VM, alphametics takes 48 billion instructions, nth-prime 9.9 billion and, derived
from smaller runs, palindrome-products 255 billion and pythagorean-triplet about
418 trillion, with no defect found in the generated code. Robot Name keeps all
676,000 names live and exceeds the VM's live-allocation limit.

| Exercise | Class | First cause |
| --- | --- | --- |
| `alphametics` | workload | `budget: instruction budget 1000000000 exhausted` |
| `crypto-square` | bug | Output line 8 differs. The 54-character case expects eight chunks and the reference produces seven. |
| `custom-set` | profile | `compile: custom-set.ts:79:26: Argument of type 'Set<T>' is not assignable to parameter of type 'Record<string, T>'.` |
| `flatten-array` | gap | `compile: flatten-array.ts:5:48: Argument of type 'A[] | Extract<A, readonly unknown[]>' is not assignable to parameter of type '(A | A[])[]'.` |
| `gigasecond` | profile | `compile: gigasecond.ts:7:16: Cannot find name 'Date'.` |
| `list-ops` | gap | `compile: list-ops.ts:89:37: A function value of type '(initial: TReturn | undefined, value: T) => TReturn' cannot be used as '(initial: TReturn, value: T) => TReturn' because '(initial: TReturn, value: T) => TReturn' passes its argument 1 as a 'TReturn', which the function takes as a 'TReturn | undefined' only through a conversion. A function value is stored as another function type only as the same closure, with nothing converted; write an arrow function that calls it, as in '(x) => f(x)'.` |
| `nth-prime` | workload | `budget: instruction budget 1000000000 exhausted` |
| `palindrome-products` | workload | `budget: instruction budget 1000000000 exhausted` |
| `pythagorean-triplet` | workload | `budget: instruction budget 1000000000 exhausted` |
| `react` | gap | `compile: react.ts:127:41: The new TypeScript compiler does not support a narrowed type yet: 'observer' is declared 'ObserverR' and narrowed to 'ComputedR' here.` |
| `robot-name` | workload | `run: exit 1: trap BudgetExhausted: live allocation count budget exhausted` |
| `simple-cipher` | profile | `compile: simple-cipher.ts:9:21: Property 'fromCharCode' does not exist on type 'StringConstructor'.` The profile note names `String.fromCodePoint`; the solution also needs `Math.random`. |
| `sublist` | gap | `compile: sublist.ts:31:40: Argument of type 'string' is not assignable to parameter of type 'RegExp'.` |

The wider readonly result in Palindrome Products compiles at `12319094`.
Its factor search now reaches the instruction limit. React exposes a gap in
narrowing structural observer and subject types after the equality adapter and
boolean-condition edits. Robot Name passes nine cases and exhausts the live
allocation budget during the all-676,000-names case. The port keeps the
swap-and-pop selection and formats names from the pool's ordinals. The
missing members and overloads in the original gaps remain on their recorded
lines. [Recorded first causes](known-failures.txt)

### Driver validation from the earlier measurements

The corpus includes 1,610 cases. All 113 projects type-checked with TypeScript
5.9.3 under `strict`, `noImplicitOverride`, `useUnknownInCatchVariables`,
and the ES2022 library, with a declaration for `console.log`. All 113 starting
solutions matched the pinned upstream proof byte for byte. The 65 solutions
outside the set of edits still do.

- **Crypto Square** retains the upstream assertion for the explicitly skipped
  54-character plaintext case. The expected text has eight chunks and the
  supplied solution produces seven.
- **Pythagorean Triplet** includes the explicitly skipped case with sum 30,000.
  The source loops over all increasing triples up to 29,999. Independently
  solving `b = s(s - 2a) / (2(s - a))` and checking the integer triples
  recovered all five expected results for the large case.

### Omitted cases and assertions

- **Bank Account** omits “changing balance directly throws error.” The source
  tests a runtime assignment to a getter-only property through
  `@ts-expect-error`. The profile rejects the assignment statically.
- **Gigasecond** omits all six cases. “date only specification of time,”
  “second test for date only specification of time,” “third test for date only
  specification of time,” “full time specified,” “full time with day
  roll-over,” and “does not mutate the input” require the verbatim
  `Readonly<Date>` API. Section 5 and §7 Q5 exclude `Date`.
- **Robot Simulator** keeps “invalid robot bearing” and checks that it throws
  an instance of both `InvalidInputError` and `Error`. The prototype read in
  that case is excluded by §2 and was omitted.
- **Two Bucket** omits all 11 cases. The first two “start with bucket one” and
  “start with bucket two” cases in each of the 3/5 and 7/11 groups, the
  1/3 “start with bucket two” case, the 2/3 “start with bucket one and end with
  bucket two” case, “measure using bucket one much bigger than bucket two,”
  “measure using bucket one much smaller than bucket two,” “Not possible to
  reach the goal,” “With the same buckets but a different goal, then it is
  possible,” and “Is impossible” directly call `TwoBucket.moves()`. The upstream
  proof declares `moves` private, so strict checking rejects every call.
  The corpus preserves the solution's visibility and imports it to measure
  compilation.

## Original failure distribution

### Profile

| Count | Cause | Exercises |
| ---: | --- | --- |
| 14 | Boolean conditions and operators (§5, Conditions) | all-your-base, allergies, flower-field, linked-list, minesweeper, protein-translation, pythagorean-triplet, raindrops, rectangles, robot-simulator, secret-handshake, series, variable-length-quantity, word-count |
| 5 | Array construction without `new` (§12.1) | alphametics, knapsack, pangram, spiral-matrix, state-of-tic-tac-toe |
| 5 | Nonstring dictionary keys (§6, Dictionaries; §12.1) | change, grade-school, ocr-numbers, poker, yacht |
| 4 | Regex match or replacement result uses the wrong capture type (§6, Regular expressions) | crypto-square, pig-latin, run-length-encoding, wordy |
| 4 | String code units (§5, Strings; §6, Strings) | affine-cipher, diamond, isogram, rotational-cipher |
| 3 | Possibly absent dictionary read (§6, Dictionaries) | kindergarten-garden, scrabble-score, tournament |
| 1 | Definite assignment assertions on fields (§10, Definite assignment) | clock |
| 1 | Nondeterministic `Math.random` (§6, Numbers and text) | robot-name |
| 2 | Numeric or tuple sort with no comparator (§6, Arrays) | dnd-character, palindrome-products |
| 2 | Open or numeric operand of in (§2, closed keys; §11, in on a union) | nucleotide-count, transpose |
| 1 | Coercing equality (§2 and §5, Comparison) | armstrong-numbers |
| 1 | Date exclusion (§5, Date, Intl, locale; §7 Q5) | gigasecond |
| 1 | Generic function stored at fixed call signature (§3, function value representations; §10, Function values) | react |
| 1 | Global regex used with test (§6, Regular expressions) | largest-series-product |
| 1 | Prototype access (§2, Classes and fixed shapes) | etl |

### Gap

| Count | Cause | Exercises |
| ---: | --- | --- |
| 6 | Missing library member or overload | anagram, diffie-hellman, matrix, say, sublist, word-search |
| 3 | Generic shape conversion or predicate handling | flatten-array, list-ops, strain |
| 1 | Field definite-assignment analysis | simple-cipher |
| 1 | Object enumeration argument restriction | custom-set |

### Runtime

| Count | Cause | Exercises |
| ---: | --- | --- |
| 3 | Array bounds trap (§5, Collections; §7 Q2) | bowling, connect, sieve |
| 1 | Instruction-budget exhaustion | nth-prime |
| 1 | TypeMismatch trap in checked assertion | game-of-life |

The first measurement grouped runtime symptoms together. Bowling, Connect and
Sieve hit the profile's documented bounds traps and were eligible for edits. Nth
Prime runs a finite algorithm that exhausts the configured budget. Game of
Life traps on the checked cast of a decoded JSON array.

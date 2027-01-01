# Running HIL

Use `Runner.Run(program, writer, limits, entry)` with an optional module file name.
Each run owns a fresh store. Result carries an uncaught error or a reason execution stopped.
The byte allowance counts cumulative managed allocations on the executing thread, including temporary values.

Without a compiler supplied through Host.Compile, code is never made of a text. `eval` of a text, `Function` and its kin throw an EvalError, which a program can catch
(HostEnsureCanCompileStrings leaves it to the host).

Console arguments are separated by one space, and values are written as the VM writes them. A text at the top prints
as it is and one inside a value in JSON quotes. An object shows its enumerable own members in JavaScript's order,
`{ a: 1, "a-b": 2 }`, after the name of its class where it has one, or what its own `toString` gives. A map prints as
`Map(1) { "a" => 1 }`, and a value whose contents say nothing as what it is: `[Function]`, `[class Dog]`, `[Promise]`.
What lies inside four others is left out: `{...}`. An accessor prints as `[Accessor]` and is not run, and a place
without an item as `<hole>`. The VM goes by the type where a value does not tell: it quotes the keys of a record and
leaves out what is `private`, and this does neither.

## Patterns

The interpreter parses a pattern once and runs its alternatives in order.
The stack of choices holds a position, pending terms and a capture snapshot.
A lookaround has its own choices. The step allowance covers parsing and backtracking.

.NET does not expose the full ECMAScript
sets of script and script extension values, binary properties, properties of strings,
aliases or simple case folds. Patterns/Unicode.txt supplies those from Unicode 17.0.0.
See Patterns/properties.py for how to build it and Patterns/Unicode-LICENSE.txt for the terms.

## Shared memory

A shared block keeps one allocation up to its maximum byte length. Growth publishes
the new length without moving bytes. Each agent has its own machine. Waiters are
queued by byte address and asynchronous waits settle on the waiting agent.
The test host allows four worker agents. Blocking calls check for shutdown and
are bounded by the run's time limit or sixty seconds, whichever comes first.

## Temporal

Instants count nanoseconds from the Unix epoch. A plain date and time uses
the same arithmetic on the local ISO clock. A zoned date and time keeps its
instant and its zone identifier separately. This lets adding a day preserve
the clock reading across an offset change.

Named zones use TimeZoneInfo. Its offsets have minute precision, so historical
offsets with seconds are lost. The host supplies its zone names and aliases.
Outside years 1 through 9999 the offset is taken at the nearest supported date.
Transitions are searched a day at a time up to 500 years away. Closely spaced
changes can be missed. A clock supplied by the host has millisecond precision.

The calendar classes supplied by .NET have different supported ranges.
HebrewCalendar, ChineseLunisolarCalendar, KoreanLunisolarCalendar and
UmAlQuraCalendar in particular cover only part of the ISO range. The Hijri
calendar and the lunisolar tables can give different dates from ICU. There
is no .NET calendar for Coptic, Ethiopic, Amete Alem or Indian national dates.
Operations needing those tables can throw RangeError.

## Modules

A deferred namespace is distinct from the ordinary namespace for the same
module. Its asynchronous dependencies are evaluated up front. Reading the
exports runs the synchronous dependencies and the module. Symbols and
the name then do not trigger this step.

The host supplies data for JSON, text and immutable byte imports. It may
also supply names of opaque module sources. The test host supplies the
module source required by the test262 host contract. A JavaScript module
has no source phase representation.

## Internationalization

Intl uses CultureInfo, CompareInfo, RegionInfo, StringInfo and the same
calendars and zones as Temporal. A host with an invariant current culture
uses en-US. Number formatting keeps decimal strings and BigInts separate
from binary floating point when rounding.

The globalization API has no general data for likely subtags and aliases,
plural categories, relative times, list patterns, unit names, compact forms,
localized display names, date intervals or flexible day periods. The
interpreter uses basic English forms and host separators where available.
Other languages can get the unit code, a generic pattern or the plural
category other. Locale queries for scripts, calendars, zones and week
rules can be incomplete. Date patterns and ranges are assembled from
fields and can differ in order, punctuation and which parts are shared.
Grapheme boundaries use StringInfo. Word and sentence breaks are estimates.

## Hosts and conformance

The optional `Host` supplies a clock in milliseconds since the epoch, a name for
the host bindings and bytes for non-code imports. Without a clock, runs keep
the interpreter's virtual time. Module evaluation shares a result across each
cycle. Reactions and async iterator continuations run on the job queue of the
same interpreter.

`hil standard` supplies a clock and a small test host. It counts early errors
separately from execution. Each execution has a step and time allowance as
well as the cumulative byte allowance. A program that constructs a string
over the whole Unicode range spends part of these allowances before matching
its first character.

The command hil run --eval and the conformance host supply a compiler for scripts.
Direct eval uses its caller's bindings. Indirect eval and the function constructors use global names.
Each realm has its own globals, intrinsics and module instances. All realms of
one agent share the store, symbols and job queue. A ShadowRealm passes only
primitive values and wrapped functions across its boundary.
JavaScript functions retain a slice of their original source. Where there is no
JavaScript source, string conversion uses the native function form. Sloppy ordinary functions expose null for the legacy caller
and arguments properties. Strict functions inherit the restricted accessors.

## Optional parts of the standard

Annex B is optional outside browsers. Most of it is present, with no aim to complete it.

| Feature or host operation | Support | What the tests exercise |
| --- | --- | --- |
| `__proto__` | There | The literal setter changes the prototype. Computed and shorthand keys create data properties. |
| `__defineGetter__`, `__defineSetter__`, `__lookupGetter__`, `__lookupSetter__` | There | A pair of accessors can be installed and found through the prototype chain. |
| HostEnsureCanCompileStrings | Off by default | Without a host compiler, evaluating source text throws `EvalError`. |
| HostLoadImportedModule | There | Imports resolve to modules supplied with the program. |
| HostEnqueuePromiseJob | There | Promise reactions and await continuations run in queue order before the next timer. |
| AgentCanSuspend | There | A worker can wake a waiting agent. A host can disallow blocking. |

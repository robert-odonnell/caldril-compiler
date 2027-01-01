The corpus runner discovers each directory containing a TypeScript project manifest and compares native stdout with its expected.txt. The historical cohorts and measurement method are documented in [the program corpus](../../../../../engineering/typescript-evolution/phase-3/31-program-corpus.html).

The default is level 4. `ProgramCorpusTests` selects level 3 for projects that use runtime checks such as indexed reads. The [schema sample](schema-kit) also runs at levels 2 and 3 and must print the same validation results at all three levels.

Programs excluded by design are kept in the [archive](../../TypeScript.RejectedPrograms/README.md).

| Program | Rule behind the expected output |
| --- | --- |
| absence-guards | Profile §5. Both guards recognize either absent value. Present 5 adds to 7, and each absent input takes the corresponding sentinel branch. |
| interface-rows | Profile §4. Fresh arrays accept the class and literal at their interface type. Tuple positions retain the label array and interface value. The shared class instance reflects its update to 7 in both places. |
| dictionary-pairs | Profile §6, dictionary construction. Each pair supplies a string key and value. A later duplicate replaces the value at the first insertion position. The mapped case doubles the values before insertion. |
| library-emitter | An event emitter as a library publishes it. The tuple of each event types its listeners, `emit` and `next`; listeners run in the order in which they were added, over the list as it was when the event was sent. |
| library-result | Result and Option as tagged unions. `map`, `andThen` and `orElse` run their function on one side only, `all` stops at the first error, and an Option of `undefined` is none. |
| library-cache | An LRU cache with sizes and a lifetime by a clock that the program passes, and `memoize` and `dedupe` for single-argument functions. The least recently used entry goes first; one call runs for all that wait for it. |
| library-machine | A state machine from a table of typed states and events. The first line whose guard holds applies; leaving, the action and entering run in that order. |
| library-options | A command line parser from a declaration of options, with help text. Short flags combine, `--no-` turns a flag off, and a value may follow `=`. |
| library-query | A query builder over generators. Nothing is read before the result is, each reading starts again, and `take` stops its source. The sort is stable. |
| library-graph | A dependency graph with topological order, cycle errors and change listeners, one of them ended by `using`. A node follows all that it needs, in insertion order otherwise. |
| library-table | Tables of text with alignment by code points, and a diff by the longest common subsequence. |
| library-pipeline | Middlewares in layers over a typed context, as in Koa. What stands before `next()` runs inwards, what stands after it outwards; a second `next()` is an error. |
| library-store | A store with selectors, batches and combined values. A listener hears of a change of what it selected only, and once for each batch. |
| library-retry | Retry with backoff, timeout, a rate limit and a limited map, over a clock that the program moves. The attempts, waits and starts come at the times that the options say. |
| library-http | An HTTP client over a transport interface, with decoders and interceptors. A wrong status and a wrong answer are errors of their own; the cache answers until its time is over. |
| library-parser | Parser combinators, with arithmetic and JSON written in them. A choice goes on only where nothing was read, and an error names its line, its column and what was expected. |
| library-money | Amounts of money in whole units and days of the calendar, as classes. Shares lose no unit, rounding goes to even, and a month later stays inside the month. |

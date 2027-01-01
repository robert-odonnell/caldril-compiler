# Node host program corpus

These 21 TypeScript programs were written for this corpus. Section 6 of the
profile excludes ambient host APIs. It supports a small set of built-ins,
including `console.log` with a console grant and timers with a clock grant. Section 8
defines static imports of listed project files and linked modules, and
excludes npm, `node_modules` and CommonJS. [TypeScript profile](../../../../../engineering/typescript-evolution/phase-3/03-profile.html)

Each `original/` contains the Node source and a compiler diagnostic baseline.
The 21 originals pin 32 errors in emission order at level 4. Each baseline line is `<file>:<line>:<column>: <code> <refusal class> <message>`.
Locations are project-relative and one-based. The class is `OutOfProfile`,
`NotBuiltYet` or `none`. Backslashes and embedded line breaks in messages are
escaped so each diagnostic occupies one line. Profile guidance on a TypeScript error
follows its message after an escaped line break.

Each of the 15 `profile/` projects runs on the native VM and must exit cleanly
with stdout matching its `expected.txt`. Its `grants.txt` gives one value per
line for repeated `caldril-run --allow` options. `args.txt` gives one argument per
line, and the runner sends `stdin.txt` to stdin and closes the pipe.
The runner copies each case's `fixtures/` into its temporary working directory
before starting the VM. The write case also writes there and reads the output
file back through the same file service. The file cases import `caldril:fs`.
[Standard services](../../../../../spec/60-contracts-and-host-profiles/14-standard-services.html)

Run the following command from the compiler component directory to re-record.
Set `CALDRIL_RUN_PATH` if the native VM is outside the standard build output.

```sh
RILL_TEST_TIER=all RILL_TS_HOST_RECORD=1 dotnet test tests/Caldril.TypeScript.Frontend.Tests \
  --filter FullyQualifiedName~HostProgramCorpusTests
```

Review the diagnostic changes and repeat with `RILL_TS_HOST_RECORD` unset.
`RILL_TS_HOST_DUMP` can save the compilation and native run details to a
scratch directory.

Use the original sources to check compiler diagnostics. For runnable profile projects, check stdout against the case’s `expected.txt` with its recorded grants and inputs.

## First diagnostics

Level 4 checks the project and TypeScript declarations before applying level rules.
An unresolved import can produce a project error followed by a TypeScript error.
The alternatives below describe how the runnable variants use the host.

| Node construct | First diagnostic | Alternative | Profile result |
| --- | --- | --- | --- |
| [`import fs from "node:fs"`](word-count-file/original/expected-diagnostics.txt) | `RILL0600` The project lists the files main.ts. | Use `caldril:fs`. | `5` via `Fs.readAllText`. |
| [`import { readFileSync } from "fs"`](json-config/original/expected-diagnostics.txt) | `RILL0600` The project lists the files main.ts. | Use `caldril:fs`. | `preview:8080` and `invalid configuration` via `Fs.readAllText` and `JSON.parse`. |
| [`process.argv`](cli-arguments/original/expected-diagnostics.txt) | `TS2304` Cannot find name 'process'. | Use `caldril:args`. | `Hello, Ada Lovelace (verbose)` via `Args.get`. |
| [`process.env.NODE_ENV`](environment-name/original/expected-diagnostics.txt) | `TS2304` Cannot find name 'process'. | There is no process environment service. | Refusal only. The standard services have no process environment. |
| [`process.exit(64)`](exit-status/original/expected-diagnostics.txt) | `TS2304` Cannot find name 'process'. | There is no API for setting an OS exit status. | Refusal only. A profile TypeScript entry cannot select an OS exit status. |
| [`process.stdout.write`](stdout-write/original/expected-diagnostics.txt) | `TS2304` Cannot find name 'process'. | Use `caldril:console`. | `building...done` via `Console.write`. |
| [`process.stdin`](stdin-lines/original/expected-diagnostics.txt) | `TS2304` Cannot find name 'process'. | Use `caldril:console`. | `APPLE` and `PEAR` via `readLine`, stopping at a blank line or the end of the input. |
| [`writeFileSync` from `node:fs`](write-file/original/expected-diagnostics.txt) | `RILL0600` The project lists the files main.ts. | Use `caldril:fs`. | `items=3` read back from the file written through `Fs.writeAllText`. |
| [`readdirSync` from `node:fs`](list-directory/original/expected-diagnostics.txt) | `RILL0600` The project lists the files main.ts. | There is no directory enumeration operation. | Refusal only. The file service has no directory enumeration operation. |
| [`performance.now`](elapsed-time/original/expected-diagnostics.txt) | `RILL0400` OutOfProfile Ambient performance access is not in Caldril at level 4. For performance.now use a granted monotonic timing service. | Use `nowMs` from `caldril:clock` with a clock grant. | `500500 clock-ok=true` via the monotonic `nowMs`. |
| [`fetch`](fetch-url/original/expected-diagnostics.txt) | `RILL0400` OutOfProfile Ambient fetch access is not in Caldril at level 4. Supply the response as input or use a declared, granted network service. | There is no equivalent. | Refusal only. The native runner exposes no HTTP service. |
| [`Buffer.from` and `readUInt16BE`](buffer/original/expected-diagnostics.txt) | `TS2304` Cannot find name 'Buffer'. | Use `Uint8Array` and `caldril:utf8`. | `4660 22136` via `Uint8Array` and `DataView`. |
| [`__dirname`](dirname/original/expected-diagnostics.txt) | `TS2304` Cannot find name '__dirname'. | There is no equivalent. | Refusal only. Profile modules expose no runtime path to their source directory. |
| [`import.meta.url`](module-url/original/expected-diagnostics.txt) | `RILL0600` The project lists the files main.ts. | Supply the asset path as an argument. | `Hello from the asset` via an explicit asset path from `Args.get` and a read through `Fs.readAllText`. |
| [`require('./prices.cjs')`](require-module/original/expected-diagnostics.txt) | `TS2304` Cannot find name 'require'. | Use a static ES module import. | `1300` via a listed `./prices.ts` ES module. |
| [`lodash/kebabCase.js` from `node_modules`](npm-import/original/expected-diagnostics.txt) | `RILL0600` The project lists the files main.ts. | Use a listed project file. | `monthly-sales-report` via a listed ES module that makes slugs from space-separated titles. |
| [`globalThis.process`](global-process/original/expected-diagnostics.txt) | `TS7017` Element implicitly has an 'any' type because type 'typeof globalThis' has no index signature. | Use `caldril:args` for arguments. | `user arguments: 2` via `Args.count`. |
| [`setTimeout` and `setInterval` from `node:timers`](timers/original/expected-diagnostics.txt) | `RILL0600` The project lists the files main.ts. | Use the profile timers with a clock grant. | `ready`, `tick 1`, `tick 2` via the profile's timers and the clock grant. |
| [`structuredClone`](clone-settings/original/expected-diagnostics.txt) | `RILL0400` OutOfProfile Ambient structuredClone access is not in Caldril at level 4. Explicitly copy the values that must be independent. | Build an explicit copy. | `public public,draft` via explicit copying of the settings record and its tag array. |
| [`TextEncoder`](encode-text/original/expected-diagnostics.txt) | `RILL0400` OutOfProfile Ambient TextEncoder access is not in Caldril at level 4. Import encode from caldril:utf8 for supported inputs. | Use `caldril:utf8` and `Uint8Array`. | `5 195 169` via `Utf8.encode`. |
| [`document.title` in a Node DOM test](dom-title/original/expected-diagnostics.txt) | `RILL0400` OutOfProfile Ambient document access is not in Caldril at level 4. Pass page data as text or use a declared page service. | There is no equivalent. | Refusal only. The profile has no DOM service. |

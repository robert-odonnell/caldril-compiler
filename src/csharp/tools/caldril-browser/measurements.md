# Phase B1c browser compiler measurements

Release builds on Linux with .NET SDK 10.0.404, wasm-tools runtime pack 10.0.14 and Node 24.22.3.
The comparison uses an archived copy of main at `4905c8b6` and the implementation in
`b86c99eb`. The package metadata names the clean revisions `4905c8b6` and `04b62939`
respectively. Both build Std from source. The desktop and browser copies of
`Caldril.TypeScript.Runtime.rmod` compare byte for byte. The Phase A performance branch had
a harness but no recorded timing baseline when this comparison ran.

## Compiler package size

All values are bytes. The package is `@caldril/compiler-wasm`, as produced by
`rl run wasm.publish --bundle bin/wasm`. It excludes the C++ VM and example pages.
The raw payload counts each entry in the package manifest once, before compression.
The served column uses the shipped Brotli representation for framework files and
the raw file for everything else. Servers that also compress the remaining files
can use the publisher's all-Brotli estimate.

| Payload | Before | After | Change |
|---|---:|---:|---:|
| Raw | 11,762,686 | 11,920,344 | +157,658 |
| Served with the shipped `.br` files | 3,478,913 | 3,614,007 | +135,094 |
| Publisher's all-Brotli estimate | 3,087,837 | 3,122,813 | +34,976 |
| Framework, raw | 11,276,465 | 11,308,934 | +32,469 |
| Managed assemblies, raw | 9,390,160 | 9,417,296 | +27,136 |

The demo bundle with examples and compiler assets (`wasm.build --skip-runtime`)
grew from 12,250,519 to 12,408,123 bytes. Adding the same 1,918,261 bytes of VM and
host files to both gives 14,168,780 and 14,326,384 bytes respectively for the full
demo. These totals count every file on disk, including the SDK symbol file and
the Std debug sidecar. The npm package on disk, including its manifest and both
encodings, grew from 14,768,528 to 14,936,467 bytes.

The base already carried all three TypeScript-specific assemblies through its project
reference to `caldril-compile`. Their combined raw size is 3,571,011 bytes in both builds.
The added runtime RMOD is 105,703 bytes and the frontend's third-party notices
are 17,367 bytes. The VM's Prelude and Std are common to both languages. The table lists every
managed assembly in the two boot configurations. Brotli sizes are the shipped
quality-11 files. Build identity can affect compressed bytes even at the same raw size.

| Assembly | Raw before | Raw after | Brotli before | Brotli after |
|---|---:|---:|---:|---:|
| Rdpg.Runtime | 41,749 | 41,749 | 15,530 | 15,487 |
| Caldril.Backend | 299,797 | 299,797 | 93,390 | 93,231 |
| Caldril.Compiler.Core | 72,469 | 72,469 | 24,878 | 24,814 |
| Caldril.Compiler.Driver | 128,789 | 135,445 | 45,167 | 47,968 |
| Caldril.Compiler.Emit | 157,973 | 157,973 | 56,891 | 56,865 |
| Caldril.Compiler.Mir | 427,797 | 427,797 | 127,184 | 126,969 |
| Caldril.Compiler.Semantics | 683,285 | 683,285 | 203,165 | 203,247 |
| Caldril.Compiler.Syntax | 353,557 | 353,557 | 88,329 | 88,243 |
| Caldril.Rmod.Assembler | 582,933 | 582,933 | 172,579 | 172,266 |
| System.Collections.Concurrent | 16,149 | 16,149 | 7,273 | 7,273 |
| System.Collections.Immutable | 99,093 | 99,093 | 37,431 | 37,431 |
| System.Collections | 23,829 | 23,829 | 9,552 | 9,552 |
| System.IO.Pipelines | 5,909 | 5,909 | 2,425 | 2,425 |
| System.Linq | 86,805 | 86,805 | 31,158 | 31,158 |
| System.Memory | 15,637 | 15,637 | 6,733 | 6,733 |
| System.Private.CoreLib | 1,358,101 | 1,371,413 | 419,357 | 422,816 |
| System.Private.Uri | 10,005 | 10,005 | 4,132 | 4,132 |
| System.Runtime.InteropServices.JavaScript | 40,725 | 41,749 | 15,684 | 16,108 |
| System.Runtime.Numerics | 80,149 | 80,149 | 28,696 | 28,696 |
| System.Security.Cryptography | 20,757 | 20,757 | 8,150 | 8,150 |
| System.Text.Encodings.Web | 29,461 | 29,461 | 9,509 | 9,509 |
| System.Text.Json | 186,645 | 186,645 | 64,488 | 64,488 |
| System.Text.RegularExpressions | 24,341 | 24,341 | 10,512 | 10,512 |
| Caldril.TypeScript.Frontend | 3,176,217 | 3,176,217 | 726,330 | 726,464 |
| Caldril.TypeScript.Runtime | 94,997 | 94,997 | 30,790 | 30,641 |
| caldril-browser | 19,221 | 20,757 | 7,443 | 8,190 |
| caldril-compile | 67,861 | 72,469 | 23,332 | 24,711 |

## Publish settings

- **Trimming.** Release already publishes with `PublishTrimmed=true` and the SDK's
  full trim mode. A second Release publish with `-p:PublishTrimmed=false` produced
  186 managed assemblies totalling 28,498,254 bytes. Full trimming kept 28 assemblies
  totalling 9,417,296 bytes. Including native and loader files, trimming reduced
  the raw framework from 30,419,251 to 11,308,934 bytes.
- **Lazy loading at the time of measurement.** The wrapper moved the boot records for `Caldril.Backend`,
  `Caldril.TypeScript.Runtime` and `Caldril.TypeScript.Frontend` into the .NET 10 runtime's lazy
  assembly list. The SDK loader retains their URLs and integrity hashes. The registered
  browser test observes the resource requests. The first TypeScript command loads
  3,571,011 raw assembly bytes (850,336 with Brotli) and the 105,703-byte runtime
  RMOD. C2 now loads the shared `Caldril.Backend` eagerly. The TypeScript runtime and frontend
  assemblies and the runtime RMOD still load on the first TypeScript command.
- **AOT.** The existing Release configuration uses the Mono interpreter with its
  optimized native runtime. The SDK relinks that runtime with Emscripten at `-Oz`.
  Managed AOT is off in both releases. The change in AOT payload is zero.

## Node latency

Times are elapsed milliseconds in Node processes reading local files. Startup includes
the JS import, .NET startup, exported entry points and the default prelude and Std.
A compile includes producing the module in the virtual filesystem. The single-source
API also copies the result to JS. Project inputs are staged before timing.

For load times, five fresh processes per configuration ran in alternating order.
The eager control uses the final assemblies and wrapper with the three assemblies
left in the normal SDK boot list. It still fetches the runtime RMOD on first use.
For compile times, one process ran the cases in the order shown, four calls per case.
The first column for each build is the first call on that input. The warm column is
the median of the following three calls. Other verification was running on the
shared Linux host. Local file timings omit network latency.

| Fresh process load | Median | Minimum | Maximum |
|---|---:|---:|---:|
| Base | 700 | 465 | 890 |
| B1c, eager assembly control | 781 | 560 | 1,085 |
| B1c, lazy assemblies | 864 | 481 | 1,020 |

The local load medians overlap in range. The resource trace establishes the startup
byte saving independently of these timings.

| Browser example | Base first | Base warm | B1c first | B1c warm | Outcome in both |
|---|---:|---:|---:|---:|---|
| Playground, Caldril | 14,311 | 2,359 | 11,896 | 1,697 | RMOD |
| Family tree, Caldril | 3,078 | 2,690 | 2,274 | 3,249 | RMOD |
The TypeScript series begins with `console.log("hello".slice(1))` in a fresh
process. The corpus rows use their checked-in manifests. Staging preserves each
file's name and text. All four projects produced desktop-identical RMOD bytes.
The base wrapper rejects the TypeScript language option.

| TypeScript input | Source bytes / files | B1c first | B1c warm | Eager first | Eager warm | RMOD bytes |
|---|---:|---:|---:|---:|---:|---:|
| Single-source string slice | 30 / 1 | 6,072 | 1,080 | 8,613 | 2,430 | 726 |
| blocked-queens | 1,762 / 1 | 3,241 | 1,749 | 4,861 | 1,709 | 28,503 |
| arith-parser | 8,597 / 4 | 2,957 | 2,449 | 4,297 | 5,037 | 74,201 |
| wire-protocol | 22,795 / 5 | 4,780 | 2,370 | 5,302 | 3,533 | 151,975 |
| lisp-eval | 28,564 / 6 | 2,870 | 4,447 | 5,144 | 3,138 | 301,229 |

Reproduce from the worktree root. Run the same measurement script against a
separately built base bundle for the before values. Use a fresh process for each
sample of `load`.

```sh
rl run package.build
rl run wasm.build --test
rl run wasm.test
rl run wasm.publish --bundle bin/wasm
node components/caldril-compiler/src/csharp/tools/caldril-browser/measure.mjs bin/wasm load
node components/caldril-compiler/src/csharp/tools/caldril-browser/measure.mjs bin/wasm examples
node components/caldril-compiler/src/csharp/tools/caldril-browser/measure.mjs bin/wasm typescript
```

For the eager control, use a scratch copy of the final bundle. Change the wrapper
to call `dotnet.create()` directly and omit the `loadLazyAssembly` loop. Keep the
runtime RMOD fetch at first TypeScript use. To reproduce the trimming control,
publish `caldril-browser.csproj` in Release with `-p:PublishTrimmed=false` and a separate
`PublishDir` and `WasmAppDir`. Sum the distinct files named by its boot config
plus the loader and boot config itself.

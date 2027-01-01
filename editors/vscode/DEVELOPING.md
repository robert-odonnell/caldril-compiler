# Developing the extension

The extension is thin on purpose. The compiler is a process that writes
its diagnostics as data, and `caldril-debug` already serves the Debug Adapter
Protocol, so what is left is deciding which tool to run, with which arguments,
and where to put what comes back.

## Building it

From the caldril-system root:

```powershell
rl run vscode.build
```

This runs `npm ci` and `npm run compile` in this directory, which you can also
run yourself.

To run it, open this directory in VS Code and press F5, which starts an
Extension Development Host with the extension loaded. To install it into your
own VS Code, run `rl run vscode.package` and install
`artifacts/packages/caldril-<version>.vsix` through **Extensions: Install from VSIX**.

Build the Caldril toolchain first, from the repository root:

```powershell
pwsh -NoProfile -File .\eng\build-windows.ps1
```

On Linux, run `rl run dev.build`.

## TypeScript server plugin

The extension calls the built-in TypeScript extension's `configurePlugin`
with the compiler path, check setting, saved manifests and library declarations.
It refreshes the configuration when a manifest or `.rhil` file changes, or on
folder or settings changes. Only opening or saving runs a project check.

`src/declarations.ts` runs `caldril-index declarations` for each referenced object
and the runtime. It writes the published signatures to temporary `.d.ts`
files for navigation, reuses them while the object is unchanged and removes
them when the extension closes. Each project sees only its own references
and the five public `caldril:` modules.

A single inferred project can contain both Caldril and ordinary files. Changing
its `noLib`, roots or paths changes them for everyone. Instead, `src/plugin.ts`
creates a separate language service on demand for each Caldril project. It reads
open buffers from tsserver and closed sources from disk. It routes type queries
by filename and leaves the original program intact. Configured projects keep
their own language service. The plugin uses the TypeScript instance that
loaded it, including workspace TypeScript.

The toolchain copies the profile and runtime sources alongside caldril-compile under
`typescript/caldril`. The private npm workspace in `packages/caldril-typescript-plugin`
provides the server entry point. VSIX packaging includes that package under
`node_modules` and the compiled implementation in `out`.

## Tests

```powershell
npm test
```

The tests cover caldril-compile's diagnostics, project lookup, toolchain discovery, launch
arguments and the `.rproj` grammar. The rest run the extension, the compiler and
the debugger against `bin`, and fail if the toolchain has not been built.
The protocol test packages a VSIX, extracts it with `tar.exe` on Windows or
`unzip` on Linux, then starts the locked TypeScript dependency's tsserver
with that extension as its plugin search path. It does not publish anything.

To check library navigation by hand, open the caldril-system `examples` folder
in the Extension Development Host. Run **Caldril: Compile Project** first on
`dispatch/Carriers.rproj`, then on `dispatch.rproj`. With the example workspace
settings, look for `bin/Carriers.rhil` and `bin/dispatch.rmod`. In `dispatch.ts`,
hover over the imported `Carriers` and use Go to Definition. The declaration
should be available from the object even without the library source.

## Publishing

`npm run release` compiles the extension, packages it and publishes that version
under the `publisher` in `package.json`. Raise `version` and add to `CHANGELOG.md`
first: the Marketplace takes each version once. Sign in once with
`npx vsce login <publisher>`. The token stays in vsce's own store, never in this
repository.

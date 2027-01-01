# Caldril for Visual Studio Code

Compile TypeScript programs for the Caldril VM and debug them at their source.

- Errors from the Caldril compiler on the code that caused them, with quick fixes.
- Breakpoints, stepping, the call stack, named variables and watches in `.ts` files.
- Highlighting for `.rproj` project files.

The extension requires an installed Caldril toolchain. It uses `caldril-compile` to compile,
`caldril-index` to read library declarations and `caldril-debug` to debug.

## Quick start

1. Install the Caldril toolchain.
2. Open a folder with a `.ts` program.
3. Set a breakpoint and press F5.

## Finding the toolchain

The extension looks for `caldril-compile`, `caldril-index` and `caldril-debug` in this order.

1. `caldril.toolchainPath`, when you set it.
2. A `bin` directory in each workspace folder, then the folder itself. A
   checkout of the Caldril repository needs no setting once it is built.
3. The system `PATH`. On Windows this also finds what `rl run toolchain.install`
   installed: the `share\caldril\latest` junction beside a `bin` on `PATH`, or else
   under `%LOCALAPPDATA%\Programs\Caldril`.

The compiler reads `std/Caldril.TypeScript.Runtime.rhil` beside the tools and includes
reachable runtime code in each program. The debugger can run the resulting
`.rmod` on its own.

## Editing a Caldril project

Open the project's folder and a TypeScript file listed under `files:` in a
`.rproj`. No `tsconfig.json` or editor settings are needed. With the built-in
TypeScript extension enabled, try hovering over `runIsolated` or following
`nowMs`, imported from `caldril:clock`, to its definition.

Build each library before its consumers. List the `.rhil` files the program
needs under `references:`, including any libraries those objects depend on.
Paths are relative to the project's `.rproj`. For example, the Dispatch project
uses this entry in `examples/dispatch.rproj`.

```text
references:
  bin/Carriers.rhil
```

The import uses the published name `Carriers/carriers.ts`. Hover shows its
exported signatures and Go to Definition opens the published declaration
even when the library sources are unavailable. For other workspace projects,
the extension finds listed sources by their `module:` name. The compiler
checks references when you open or save the project or a source.

Caldril supplies diagnostics for these files. As you type, hover and completion
follow your edits, but new errors and corrections wait for a save. Unlisted
files keep their usual TypeScript behavior. A `tsconfig.json` that includes
your file keeps control of TypeScript, including its diagnostics. TypeScript
also keeps reporting errors if you turn off `caldril.checkProjects` or the
toolchain is missing or predates the `typescript/caldril` directory.

## Compiling

| Command | What it does |
| --- | --- |
| **Caldril: Compile TypeScript File** | Compiles the active `.ts` file. |
| **Caldril: Compile Project** | Compiles the active `.rproj`, or asks which one. |
| **Caldril: Compile Every Project in the Workspace** | Compiles every `.rproj` it can find. |
| **Caldril: Show Compiler Output** | Opens the output channel. |

Every compile, for release or for debugging, is at level 4.

Errors and warnings appear on the code that caused them. A project with a
`main:` entry produces a runnable `.rmod`. A project without one produces a
`.rhil` library for other projects to import. Both are written beside the input
unless `caldril.outputDirectory` says otherwise. On save, `caldril.compileOnSave`
compiles the project that lists the file or the file itself when none does.

Anything the compiler says that is not a diagnostic — a usage error, an
internal compiler error — goes to the **Caldril** output channel.

### Checking a project

Opening or saving a `.rproj` or one of its files checks the project and shows
its errors, without writing a module. `caldril.checkProjects` turns this off. An
error with no place in a source shows on the project file.

An error that caldril-compile has a repair for gets one quick fix, titled with what it
does: the fix, or else the first repair that holds. A repair that may change
what the program does is never the preferred one. Editing a source drops the
quick fixes until the next check.

The extension runs only in a trusted workspace, because the toolchain may come
from the workspace's own `bin`.

## Debugging

Set a breakpoint in a `.ts` file and press F5. With no `launch.json` the
active file is compiled and debugged.

A launch configuration looks like this:

```json
{
  "type": "caldril",
  "request": "launch",
  "name": "Debug the family tree example",
  "program": "${workspaceFolder}/examples/familytree.ts",
  "allow": ["console"],
  "args": []
}
```

Set `program` to a `.ts` source, a `.rproj` with a `main:` entry or an
already compiled `.rmod`. The extension compiles a source or project before
debugging. A failed compile cancels the session and leaves the diagnostics on
your code. To debug a library, launch a program that imports it.

`allow` is the one option worth reading twice. A program holds no
authority unless it is granted some, so a program that prints anything needs
at least `console`. Each entry is one `--allow` value: `all`, a service named
alone, or a service narrowed to rights (`fs:read,write`).

A service carries only the rights that mean something for it, and naming one it
does not carry is refused rather than ignored — the debugger stops before the
program runs and says so in its terminal. Naming a service alone grants
everything in its row:

| Service | Rights it carries |
| --- | --- |
| `console` | `read`, `write`, `delegate` |
| `fs` | `read`, `write`, `delegate` |
| `clock` | `invoke`, `delegate` |
| `args` | `invoke`, `delegate` |
| `spawn` | `invoke`, `delegate` |

So a program that reads the clock wants `"clock"` or `"clock:invoke"`;
`"clock:read"` is refused, because there is nothing to read on a clock.

The rest: `entry` runs a named export instead of `main`, `stopOnEntry` stops
on the entry function, `args` are passed to the program itself, `cwd` is where
it runs, `console` chooses where the program's console lives (below),
`modulePaths` and `sourcePaths` widen the search for referenced modules and for
sources that have moved, and `maxIsolates` / `maxFibers` / `maxQueue` set
budgets.

Breakpoints, stepping, the call stack, named locals, and evaluating a name in
a frame all work. A breakpoint on a line that carries no code resolves to the
next line that does, or is reported unverified rather than moved silently.

Values open in the variables view: a string shows its text, an array its
elements, and an object its fields under the names the
source gave them, each opening in turn. A collapsed value shows its first few
parts on one line, and copying one gives the whole of it. A watch reads a path
into a value the same way — `who.name`, `numbers[2]`, `board.rows[0].width` —
and a name that is not there reads as nothing rather than as its parent.
Nothing here is editable: the debugger reads a stopped program and never
writes to it.

### The program's console

By default the program runs in a VS Code terminal and has a real console:
`Console.readLine()` reads what you type there, output
appears as it is written, and raw key-at-a-time reads behave as they do under
the `caldril-debug` prompt. The debugger acts on a machine in its own address space,
so it and the program are one process with one standard input. The protocol
therefore takes a pipe of its own, so it never competes with the program for
standard input.

The terminal stays open when the program ends, so its output can be read. Press
Enter in it to close it; the next debug session closes it too.

Set `"console": "debugConsole"` to put the program's output in the Debug
Console instead. The protocol then owns standard input, so the program has no
console to read: a console read reports end of input immediately rather than
racing the protocol for its input. That is the
right choice for a program that only writes.

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `caldril.toolchainPath` | `""` | Directory holding `caldril-compile`, `caldril-index` and `caldril-debug`. |
| `caldril.checkProjects` | `true` | Check a project when one of its files is opened or saved. |
| `caldril.compileOnSave` | `false` | Compile the saved file's project, or the file itself, on each save. |
| `caldril.outputDirectory` | `""` | Where programs and libraries are written. Relative to the workspace folder. |
| `caldril.modulePaths` | `[]` | Extra directories searched for referenced modules. |
| `caldril.errorLimit` | `0` | Stop after this many errors. Zero uses the compiler's default. |
| `caldril.trace` | `false` | Log every compiler and debugger invocation. |

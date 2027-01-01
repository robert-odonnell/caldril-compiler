# Changelog

## 0.2.0

- Hover, completion and go to definition use the Caldril profile, runtime and
  workspace modules for sources listed in a `.rproj` without a TypeScript configuration.
- With project checking and a matching toolchain, Caldril reports errors on
  open and save without duplicate TypeScript messages.
- Import completion offers the built-in modules by their `caldril:` names.
- Linux toolchain discovery follows the compiler link on `PATH`.

## 0.1.2

- On Windows, finds an installed toolchain from `PATH` or the installer's default place.
- `stopOnEntry` stops at the first line of the program's source.

## 0.1.1

- The program's terminal stays open when a debug session ends.

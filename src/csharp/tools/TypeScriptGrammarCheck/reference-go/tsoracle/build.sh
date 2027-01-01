#!/usr/bin/env bash
# Builds tsoracle inside a microsoft/TypeScript checkout without writing to that checkout:
# the program imports the module's internal packages, so it is compiled as if it were
# tsc/cmd/tsoracle, through `go build -overlay`.
#
# Usage: build.sh <typescript-checkout> <output-directory>
# Needs Go 1.27 or later on PATH (the checkout's go.mod names the version).
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
TS="$(cd "${1:?path of a microsoft/TypeScript checkout}" && pwd)"
OUT="${2:?output directory}"
mkdir -p "$OUT"
OUT="$(cd "$OUT" && pwd)"
{
    printf '{"Replace": {'
    separator=''
    for file in "$HERE"/*.go; do
        printf '%s"%s/tsc/cmd/tsoracle/%s": "%s"' "$separator" "$TS" "${file##*/}" "$file"
        separator=','
    done
    printf '}}\n'
} > "$OUT/overlay.json"
(cd "$TS/tsc" && CGO_ENABLED=0 go build -overlay "$OUT/overlay.json" -trimpath -o "$OUT/tsoracle" ./cmd/tsoracle)
echo "TypeScript $(git -C "$TS" rev-parse HEAD)"
go version
sha256sum "$OUT/tsoracle"

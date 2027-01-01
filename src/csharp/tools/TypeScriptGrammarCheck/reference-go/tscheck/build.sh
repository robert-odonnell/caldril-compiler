#!/usr/bin/env bash
# Expose the pinned runner, baseline writer and module reference collector.
# The Go overlay leaves the upstream checkout and baselines untouched.
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ts="$(cd "${1:?path of the microsoft/TypeScript checkout}" && pwd)"
out="${2:?output directory}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
revision=502a981024b79219b447ed5f376a529df50118e3
if [[ "$(git -C "$ts" rev-parse HEAD)" != "$revision" ]]; then
    echo "Expected TypeScript $revision" >&2
    exit 1
fi
python3 - "$ts/tsc/internal" "$here" <<'PY' > "$out/overlay.json"
import json, sys
internal, src = sys.argv[1:]
print(json.dumps({"Replace": {
    internal + "/testrunner/rill_host_test.go": src + "/host_test.go",
    internal + "/testrunner/rill_project_test.go": src + "/project_test.go",
    internal + "/testrunner/rill_presentation_test.go": src + "/presentation_test.go",
    internal + "/testrunner/rill_facts_test.go": src + "/facts.go",
    internal + "/parser/rill_declaration.go": src + "/declaration.go",
    internal + "/testutil/tsbaseline/rill_facts.go": src + "/baseline.go",
    internal + "/testutil/harnessutil/rill_isolated.go": src + "/isolated.go",
}}))
PY
# repo.TestDataPath uses runtime.Caller to locate the checkout. Do not trim paths.
(cd "$ts/tsc" && go test -c -vet=off -overlay "$out/overlay.json" -o "$out/tscheck" ./internal/testrunner)
echo "TypeScript $revision"
go version

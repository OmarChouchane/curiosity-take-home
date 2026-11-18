#!/usr/bin/env bash
# Generates the two endpoint files from one engine source, so the ranking logic exists once.
set -euo pipefail
cd "$(dirname "$0")"
out=definitions/code/endpoints
mkdir -p "$out/similar-cases"
cat src/similar-cases.head.cs src/engine.cs src/similar-cases.tail.cs > "$out/similar-cases.cs"
cat src/ids.head.cs src/engine.cs src/ids.tail.cs > "$out/similar-cases/ids.cs"
echo "endpoints generated in $out"

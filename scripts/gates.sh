#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

step() {
  echo
  echo "==> $*"
}

step "Format check (fantomas)"
dotnet fantomas --check src/ tests/ samples/

step "Build (Fenix.slnx, Debug)"
dotnet build Fenix.slnx -c Debug

step "Silk grep gate"
if grep -ri "silk" src/ tests/ samples/ --exclude-dir=bin --exclude-dir=obj; then
  echo "Legacy Silk references found in the tree" >&2
  exit 1
fi

for project in Core Layout Dsl Elmish Controls Designer IDE Platform Ai; do
  step "Tests (Fenix.$project.Tests)"
  dotnet run --project "tests/Fenix.$project.Tests"
done

smoke() {
  local name=$1 project=$2
  step "Smoke: $name (20s timeout)"
  local code=0
  timeout 20s dotnet run --project "$project" || code=$?
  if [[ $code -ne 0 && $code -ne 124 ]]; then
    echo "Smoke $name failed with exit code $code" >&2
    exit 1
  fi
}

smoke "Fenix.IDE" src/Fenix.IDE
smoke "Sample.Counter" samples/Sample.Counter

echo
echo "All gates passed."

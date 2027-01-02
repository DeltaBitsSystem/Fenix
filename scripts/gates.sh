#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

step() {
  echo
  echo "==> $*"
}

step "Format check (fantomas)"
dotnet fantomas --check src/ tests/ samples/ engine/ benchmarks/ tools/

step "Sync command (throwaway repositories)"
scripts/test-sync.sh

step "Build (Fenix.slnx, Debug)"
dotnet build Fenix.slnx -c Debug

step "GPU backend boundary gate"
if grep -rE "Silk\.NET|\bWgpu\.|wgpu_native" src/ tests/ samples/ engine/ tools/ --include='*.fs' --include='*.fsproj' | grep -vE '^(src/Gpu/Fenix.Gpu/|tests/Fenix.Render.Tests/BindingTests.fs)'; then
  echo "The native WebGPU API is used outside Fenix.Gpu" >&2
  exit 1
fi

for project in Core Layout Dsl Elmish Controls Platform Platform.Web Render.Pdf; do
  step "Tests (Fenix.$project.Tests)"
  dotnet run --project "tests/Fenix.$project.Tests"
done

step "Tests (Fenix.Engine.Core.Tests)"
dotnet run --project engine/tests/Fenix.Engine.Core.Tests

step "Tests (Fenix.Engine.Content.Tests)"
dotnet run --project engine/tests/Fenix.Engine.Content.Tests

if [[ "${FENIX_GPU_SMOKE:-0}" == "1" ]]; then
  step "Tests: WebGPU renderer and goldens (GPU required)"
  FENIX_GPU_REQUIRED=1 dotnet run --project tests/Fenix.Render.Tests
  step "Tests: engine render blocks (GPU required)"
  FENIX_GPU_REQUIRED=1 dotnet run --project engine/tests/Fenix.Engine.Render.Tests
  step "Smoke: WebGPU headless capture"
  dotnet run --project engine/samples/Sample.Scene3D -- --capture /tmp/fenix-scene3d.png --time 0.5
fi

smoke() {
  local name=$1 project=$2
  step "Smoke: $name (20s timeout)"
  local code=0
  timeout --foreground -k 5s 20s dotnet run --project "$project" < /dev/null || code=$?
  if [[ $code -ne 0 && $code -ne 124 ]]; then
    echo "Smoke $name failed with exit code $code" >&2
    exit 1
  fi
}

smoke "Sample.Counter" samples/Sample.Counter

echo
echo "All gates passed."

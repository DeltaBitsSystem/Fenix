#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

step() {
  echo
  echo "==> $*"
}

step "Format check (fantomas)"
dotnet fantomas --check src/ tests/ samples/ engine/ benchmarks/

step "Build (Fenix.slnx, Debug)"
dotnet build Fenix.slnx -c Debug

step "GPU backend boundary gate"
silk_allow='^(src/Gpu/|src/Rendering/Fenix.Render.WebGPU/|src/Presentation/Fenix.Presentation.WebGPU.Sdl/|src/Presentation/Fenix.Presentation.WebGPU.Android/|engine/src/Fenix.Engine.Render.WebGPU/|engine/samples/|engine/tests/Fenix.Engine.Render.Tests/|tests/Fenix.Render.Tests/)'

if grep -ri "silk" src/ tests/ samples/ engine/ --exclude-dir=bin --exclude-dir=obj | grep -vE "$silk_allow"; then
  echo "Silk references outside the GPU backend projects" >&2
  exit 1
fi

for project in Core Layout Dsl Elmish Controls Platform; do
  step "Tests (Fenix.$project.Tests)"
  dotnet run --project "tests/Fenix.$project.Tests"
done

step "Tests (Fenix.Engine.Core.Tests)"
dotnet run --project engine/tests/Fenix.Engine.Core.Tests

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

#!/usr/bin/env bash
set -euo pipefail

# ─────────────────────────────────────────────────────────────
# Fenix Performance Profiler
# Uso: ./scripts/profile.sh [sample-name] [duration-seconds]
# Ejemplo: ./scripts/profile.sh Sample.Counter 10
# ─────────────────────────────────────────────────────────────

SAMPLE="${1:-Sample.Counter}"
DURATION="${2:-8}"
BUILD_CONFIG="Release"
TRACE_DIR="/tmp/fenix-profile"
TIMESTAMP=$(date +%Y%m%d_%H%M%S)
REPORT_DIR="${TRACE_DIR}/${TIMESTAMP}"

# Colores
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
CYAN='\033[0;36m'
NC='\033[0m'

echo -e "${CYAN}╔══════════════════════════════════════════╗${NC}"
echo -e "${CYAN}║     Fenix Performance Profiler           ║${NC}"
echo -e "${CYAN}╚══════════════════════════════════════════╝${NC}"
echo ""
echo -e "${YELLOW}Sample: ${SAMPLE}${NC}"
echo -e "${YELLOW}Duration: ${DURATION}s${NC}"
echo -e "${YELLOW}Report: ${REPORT_DIR}${NC}"
echo ""

mkdir -p "${REPORT_DIR}"

# ── Step 1: Build Release ────────────────────────────────────
echo -e "${CYAN}[1/5] Building ${SAMPLE} in Release...${NC}"
dotnet build "samples/${SAMPLE}" -c ${BUILD_CONFIG} -o "/tmp/fenix-build-${SAMPLE}" -v q 2>&1 | tail -3
echo -e "${GREEN}✓ Build complete${NC}"

# ── Step 2: Kill any existing instance ───────────────────────
echo -e "${CYAN}[2/5] Cleaning up old instances...${NC}"
pkill -f "Sample.Counter.dll" 2>/dev/null || true
sleep 1

# ── Step 3: Launch app + trace ──────────────────────────────
echo -e "${CYAN}[3/5] Launching app and capturing trace (${DURATION}s)...${NC}"

# Launch app in background
dotnet "/tmp/fenix-build-${SAMPLE}/${SAMPLE}.dll" &
APP_PID=$!
echo -e "  App PID: ${APP_PID}"

# Wait for app to start
sleep 3

# Check if app is running
if ! kill -0 ${APP_PID} 2>/dev/null; then
    echo -e "${RED}✗ App failed to start${NC}"
    exit 1
fi

# Capture CPU sampling + GC traces
echo -e "  Capturing CPU sampling..."
dotnet-trace collect -p ${APP_PID} \
    --providers "Microsoft-DotNETCore-SampleProfiler,Microsoft-Windows-DotNETRuntime:0x1C:5" \
    -o "${REPORT_DIR}/cpu-sampling.nettrace" \
    --duration 00:00:${DURATION} 2>&1 | grep -v "^$" || true

echo -e "  Capturing GC verbose..."
dotnet-trace collect -p ${APP_PID} \
    --providers "Microsoft-Windows-DotNETRuntime:0x1:5" \
    -o "${REPORT_DIR}/gc-verbose.nettrace" \
    --duration 00:00:05 2>&1 | grep -v "^$" || true

# Kill app
kill ${APP_PID} 2>/dev/null || true
wait ${APP_PID} 2>/dev/null || true
echo -e "${GREEN}✓ Trace captured${NC}"

# ── Step 4: Generate reports ─────────────────────────────────
echo -e "${CYAN}[4/5] Generating reports...${NC}"

echo -e "  CPU Sampling - Inclusive (total time):"
dotnet-trace report "${REPORT_DIR}/cpu-sampling.nettrace" topN -n 20 --inclusive 2>&1 | tee "${REPORT_DIR}/cpu-inclusive.txt"
echo ""

echo -e "  CPU Sampling - Exclusive (self-time):"
dotnet-trace report "${REPORT_DIR}/cpu-sampling.nettrace" topN -n 20 2>&1 | tee "${REPORT_DIR}/cpu-exclusive.txt"
echo ""

echo -e "  GC Verbose - Inclusive:"
dotnet-trace report "${REPORT_DIR}/gc-verbose.nettrace" topN -n 15 --inclusive 2>&1 | tee "${REPORT_DIR}/gc-inclusive.txt"
echo ""

# ── Step 5: Summary ──────────────────────────────────────────
echo -e "${CYAN}[5/5] Summary${NC}"
echo ""

# Extract key metrics from traces
echo -e "${YELLOW}═══ TOP 5 EXCLUSIVE HOTSPOTS ═══${NC}"
head -15 "${REPORT_DIR}/cpu-exclusive.txt" | tail -12
echo ""

echo -e "${YELLOW}═══ FILE SIZES ═══${NC}"
ls -lh "${REPORT_DIR}"/*.nettrace 2>/dev/null
echo ""

echo -e "${GREEN}═══ COMPLETE ═══${NC}"
echo -e "Full report: ${REPORT_DIR}/"
echo -e "  cpu-inclusive.txt  - Total time by function"
echo -e "  cpu-exclusive.txt  - Self-time by function"
echo -e "  gc-inclusive.txt   - GC pressure analysis"
echo -e "  *.nettrace        - Raw traces (open in Speedscope)"
echo ""
echo -e "${CYAN}To view in Speedscope:${NC}"
echo -e "  dotnet-trace convert ${REPORT_DIR}/cpu-sampling.nettrace --format Speedscope -o /tmp/fenix-speedscope.json"
echo -e "  Open https://www.speedscope.app and load the file"

#!/bin/sh
set -eu

usage() {
    cat <<'EOF'
Usage: scripts/ci-smoke.sh [options] -- command [args...]

Run a desktop smoke command with a bounded timeout and require a log pattern.

Options:
  --timeout SECONDS   Hard timeout in seconds (default: 30)
  --pattern REGEX     Log pattern that must be present
                      (default: First frame rendered successfully)
  --log PATH          Write the combined stdout/stderr log to PATH
  -h, --help          Show this help

The command is considered healthy when it exits cleanly or hits the timeout and
the log contains the pattern. A nonzero exit before the timeout fails.
EOF
}

timeout_seconds=30
pattern='First frame rendered successfully'
log_path=''

while [ "$#" -gt 0 ]; do
    case "$1" in
        --timeout)
            [ "$#" -ge 2 ] || {
                echo "Missing value for --timeout" >&2
                exit 2
            }
            timeout_seconds=$2
            shift 2
            ;;
        --pattern)
            [ "$#" -ge 2 ] || {
                echo "Missing value for --pattern" >&2
                exit 2
            }
            pattern=$2
            shift 2
            ;;
        --log)
            [ "$#" -ge 2 ] || {
                echo "Missing value for --log" >&2
                exit 2
            }
            log_path=$2
            shift 2
            ;;
        -h | --help)
            usage
            exit 0
            ;;
        --)
            shift
            break
            ;;
        *)
            echo "Unknown option: $1" >&2
            usage >&2
            exit 2
            ;;
    esac
done

if [ "$#" -eq 0 ]; then
    echo "No command supplied" >&2
    usage >&2
    exit 2
fi

case "$timeout_seconds" in
    '' | *[!0-9]*)
        echo "--timeout must be a positive integer" >&2
        exit 2
        ;;
esac

if [ "$timeout_seconds" -le 0 ]; then
    echo "--timeout must be a positive integer" >&2
    exit 2
fi

temp_log=''
if [ -n "$log_path" ]; then
    mkdir -p "$(dirname "$log_path")"
    combined_log=$log_path
else
    temp_log=$(mktemp "${TMPDIR:-/tmp}/fenix-smoke.XXXXXX")
    combined_log=$temp_log
fi

cleanup() {
    if [ -n "$temp_log" ]; then
        rm -f "$temp_log"
    fi
}

trap cleanup EXIT

status=0
if command -v timeout >/dev/null 2>&1; then
    timeout --signal=TERM --kill-after=5s "${timeout_seconds}s" "$@" >"$combined_log" 2>&1 || status=$?
else
    "$@" >"$combined_log" 2>&1 &
    child=$!
    elapsed=0
    while kill -0 "$child" 2>/dev/null && [ "$elapsed" -lt "$timeout_seconds" ]; do
        sleep 1
        elapsed=$((elapsed + 1))
    done
    if kill -0 "$child" 2>/dev/null; then
        kill -TERM "$child" 2>/dev/null || true
        sleep 2
        kill -KILL "$child" 2>/dev/null || true
        wait "$child" 2>/dev/null || true
        status=124
    else
        wait "$child" || status=$?
    fi
fi

if [ "$status" -ne 0 ] && [ "$status" -ne 124 ] && [ "$status" -ne 137 ]; then
    echo "Smoke command exited with code $status" >&2
    tail -n 120 "$combined_log" >&2 || true
    if [ -n "$log_path" ]; then
        echo "Full log: $log_path" >&2
    fi
    exit "$status"
fi

if ! grep -Eq -- "$pattern" "$combined_log"; then
    echo "Smoke log does not contain pattern: $pattern" >&2
    tail -n 120 "$combined_log" >&2 || true
    if [ -n "$log_path" ]; then
        echo "Full log: $log_path" >&2
    fi
    exit 1
fi

if [ "$status" -eq 0 ]; then
    echo "Smoke command exited cleanly and matched: $pattern"
else
    echo "Smoke command ran for ${timeout_seconds}s and matched: $pattern"
fi

if [ -n "$log_path" ]; then
    echo "Log: $log_path"
fi

grep -Em1 -- "$pattern" "$combined_log" || true

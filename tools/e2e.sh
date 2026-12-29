#!/usr/bin/env bash
# Headless E2E for RELEASE_PLAN 1.3: build gate, settings persistence self-test,
# then two local instances join by ticket only (no mDNS discovery needed), host
# streams a looping programmatic stereo tone on the Music bus, viewer receives
# and plays it. Asserts peer discovery, sustained liveness, nonzero received
# audio counters, nonzero Music-bus/tempo consumption, capture isolation, and
# clean shutdown. Exits non-zero on any failed assertion and only kills PIDs it
# started; every wait has an explicit timeout.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"
GODOT="${GODOT:-godot-mono}"
TMP="$(mktemp -d)"
HOST_PID=""
VIEWER_PID=""
XDG_HOME="$TMP/xdg"
mkdir -p "$XDG_HOME"

stop_pid() { # pid timeout_secs
    local pid="$1" secs="$2" i
    [ -n "$pid" ] || return 0
    kill -0 "$pid" 2>/dev/null || return 0
    kill "$pid" 2>/dev/null || true
    for i in $(seq 1 $((secs * 10))); do
        kill -0 "$pid" 2>/dev/null || return 0
        sleep 0.1
    done
    kill -9 "$pid" 2>/dev/null || true
}

cleanup() {
    stop_pid "$HOST_PID" 5
    stop_pid "$VIEWER_PID" 5
    wait 2>/dev/null || true
    rm -rf "$TMP"
}
trap cleanup EXIT

fail() { echo "E2E FAIL: $*" >&2; exit 1; }

wait_for() { # file pattern timeout_secs
    local f="$1" pat="$2" secs="$3" i
    for i in $(seq 1 $((secs * 4))); do
        grep -qE "$pat" "$f" 2>/dev/null && return 0
        sleep 0.25
    done
    return 1
}

wait_exit() { # pid timeout_secs
    local pid="$1" secs="$2" i
    for i in $(seq 1 $((secs * 10))); do
        kill -0 "$pid" 2>/dev/null || return 0
        sleep 0.1
    done
    return 1
}

if [ ! -d .godot/imported ]; then
    echo "[e2e] godot import"
    timeout 120 env XDG_DATA_HOME="$XDG_HOME" "$GODOT" --headless --path . --import > "$TMP/import.log" 2>&1 || { tail -20 "$TMP/import.log"; fail "godot import"; }
fi

echo "[e2e] build gate"
timeout 180 dotnet build ChangeOfVenue.csproj > "$TMP/dotnet.log" 2>&1 || { tail -20 "$TMP/dotnet.log"; fail "dotnet build"; }
timeout 300 cargo build --release --manifest-path net/Cargo.toml > "$TMP/cargo.log" 2>&1 || { tail -20 "$TMP/cargo.log"; fail "cargo build"; }

echo "[e2e] settings self-test"
timeout 60 env XDG_DATA_HOME="$XDG_HOME" "$GODOT" --headless --path . -- --settings-selftest > "$TMP/settings.log" 2>&1 || fail "settings selftest exit code"
grep -q "settings ok" "$TMP/settings.log" || { tail -20 "$TMP/settings.log"; fail "settings selftest output"; }

echo "[e2e] starting host"
XDG_DATA_HOME="$XDG_HOME" "$GODOT" --headless --path . -- --host > "$TMP/host.log" 2>&1 &
HOST_PID=$!
wait_for "$TMP/host.log" "\[host\] ticket=" 30 || { tail -30 "$TMP/host.log"; fail "host ticket not logged"; }
TICKET="$(grep -m1 "\[host\] ticket=" "$TMP/host.log" | sed 's/.*ticket=//')"
[ -n "$TICKET" ] || fail "empty ticket"

echo "[e2e] starting viewer (ticket join, no mDNS discovery)"
XDG_DATA_HOME="$XDG_HOME" "$GODOT" --headless --path . --script tests/e2e_probe.gd -- --join "$TICKET" --e2e-stop "$TMP/viewer.stop" > "$TMP/viewer.log" 2>&1 &
VIEWER_PID=$!
python3 tests/e2e_checks.py wait-viewer "$TMP/viewer.log" --timeout 30 > "$TMP/viewer.json" \
    || { tail -40 "$TMP/viewer.log"; fail "viewer never received/played show audio"; }
python3 tests/e2e_checks.py wait-host --timeout 30 > "$TMP/host.json" \
    || { tail -40 "$TMP/host.log"; fail "host never reached ready state"; }
python3 tests/e2e_checks.py verify-pair "$TMP/host.json" "$TMP/viewer.json" \
    || fail "peer/audio/capture assertions failed"
grep -q "\[net\] auto-joined show" "$TMP/viewer.log" || fail "viewer did not join by ticket"
if grep -q "show_found" "$TMP/viewer.log"; then
    fail "viewer used mDNS discovery instead of ticket-only join"
fi
if grep -q "\[cov-net\] announce failed" "$TMP/host.log"; then
    echo "[e2e] local mDNS unavailable (host announce failed); ticket join still succeeded"
fi

echo "[e2e] chat round-trip"
python3 tests/e2e_checks.py send-chat e2e-ping || fail "MCP eval SendChat failed"
wait_for "$TMP/viewer.log" "\[chat\].*e2e-ping" 15 || { tail -30 "$TMP/viewer.log"; fail "viewer never saw chat"; }

echo "[e2e] liveness / heartbeat"
python3 tests/e2e_checks.py check-live "$TMP/viewer.json" "$TMP/viewer.log" --timeout 15 \
    || fail "peer/audio liveness check failed"

echo "[e2e] clean shutdown"
python3 tests/e2e_checks.py quit-host || fail "MCP quit-host failed"
wait_exit "$HOST_PID" 10 || { tail -30 "$TMP/host.log"; fail "host did not shut down within 10s"; }
wait "$HOST_PID" || fail "host exited non-zero"
HOST_PID=""
grep -q "McpInteractionServer: Stopped" "$TMP/host.log" || { tail -20 "$TMP/host.log"; fail "host did not shut down cleanly"; }

: > "$TMP/viewer.stop"
wait_exit "$VIEWER_PID" 10 || { tail -40 "$TMP/viewer.log"; fail "viewer did not shut down within 10s"; }
wait "$VIEWER_PID" || fail "viewer exited non-zero"
VIEWER_PID=""
grep -q "\[e2e-probe\] stop requested" "$TMP/viewer.log" || { tail -20 "$TMP/viewer.log"; fail "viewer did not log clean stop"; }

echo "[e2e] ok"

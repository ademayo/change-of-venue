#!/usr/bin/env bash
# Headless E2E: build gate, settings persistence self-test, host + viewer show
# audio source, and chat round-trip via the MCP eval command on localhost:9090.
# Exits non-zero on any failed assertion and only kills PIDs it started.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"
GODOT="${GODOT:-godot-mono}"
TMP="$(mktemp -d)"
HOST_PID=""
VIEWER_PID=""

cleanup() {
    [ -n "$HOST_PID" ] && kill "$HOST_PID" 2>/dev/null || true
    [ -n "$VIEWER_PID" ] && kill "$VIEWER_PID" 2>/dev/null || true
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

echo "[e2e] build gate"
dotnet build ChangeOfVenue.csproj > "$TMP/dotnet.log" 2>&1 || { tail -20 "$TMP/dotnet.log"; fail "dotnet build"; }
cargo build --release --manifest-path net/Cargo.toml > "$TMP/cargo.log" 2>&1 || { tail -20 "$TMP/cargo.log"; fail "cargo build"; }

echo "[e2e] settings self-test"
"$GODOT" --headless --path . -- --settings-selftest > "$TMP/settings.log" 2>&1 || fail "settings selftest exit code"
grep -q "settings ok" "$TMP/settings.log" || { tail -20 "$TMP/settings.log"; fail "settings selftest output"; }

echo "[e2e] starting host"
"$GODOT" --headless --path . -- --host > "$TMP/host.log" 2>&1 &
HOST_PID=$!
wait_for "$TMP/host.log" "\[host\] ticket=" 30 || { tail -30 "$TMP/host.log"; fail "host ticket not logged"; }
TICKET="$(grep -m1 "\[host\] ticket=" "$TMP/host.log" | sed 's/.*ticket=//')"
[ -n "$TICKET" ] || fail "empty ticket"

echo "[e2e] starting viewer"
"$GODOT" --headless --path . -- --join "$TICKET" > "$TMP/viewer.log" 2>&1 &
VIEWER_PID=$!
wait_for "$TMP/viewer.log" "show=True" 30 || { tail -30 "$TMP/viewer.log"; fail "viewer never received show audio source"; }

echo "[e2e] chat round-trip"
python3 - <<'PY' || fail "MCP eval SendChat failed"
import json, socket, sys

s = socket.create_connection(("127.0.0.1", 9090), timeout=10)
code = 'var sc = get_tree().root.get_node("Main/StageController")\nsc.SendChat("e2e-ping")'
s.sendall((json.dumps({"id": 1, "command": "eval", "params": {"code": code}}) + "\n").encode())
data = b""
while not data.endswith(b"\n"):
    chunk = s.recv(4096)
    if not chunk:
        break
    data += chunk
s.close()
if b'"success":true' not in data:
    print(data.decode(errors="replace"), file=sys.stderr)
    sys.exit(1)
PY
wait_for "$TMP/viewer.log" "\[chat\].*e2e-ping" 15 || { tail -30 "$TMP/viewer.log"; fail "viewer never saw chat"; }

echo "[e2e] ok"

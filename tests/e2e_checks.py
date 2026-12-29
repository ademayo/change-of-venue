"""Host/viewer assertions for the two-instance vertical slice (RELEASE_PLAN 1.3).

Used by tools/e2e.sh. Host state comes through the MCP eval port (9090); the
viewer prints bounded `[e2e-probe]` status lines from tests/e2e_probe.gd because
the host owns the MCP port. Pure parsing/verification helpers are unit-tested in
tests/test_e2e_checks.py.
"""

from __future__ import annotations

import argparse
import json
import re
import socket
import sys
import time
from pathlib import Path

MCP_ADDR = ("127.0.0.1", 9090)

PROBE_RE = re.compile(r"\[e2e-probe\] (?P<body>.*)$")
KV_RE = re.compile(r"(\w+)=([^\s]+)")
SOURCE_RE = re.compile(r"\[net\] source slot=\d+ .*show=True")
LISTENER_RE = re.compile(r"LIVE.*?(\d+)\s+LISTENER")

HOST_STATUS_CODE = """
var sc = get_tree().root.get_node("Main/StageController")
var labels = []
for n in sc.find_children("*", "Label", true, false):
	if "LISTENER" in n.text:
		labels.append(n.text)
var captures = []
var pid = OS.get_process_id()
for b in range(AudioServer.get_bus_count()):
	var bn = AudioServer.get_bus_name(b)
	for i in range(AudioServer.get_bus_effect_count(b)):
		var eff = AudioServer.get_bus_effect(b, i)
		if eff is AudioEffectCapture:
			captures.append("%d:%s:%d" % [pid, bn, eff.get_instance_id()])
captures.sort()
var music = AudioServer.get_bus_index("Music")
var peak = -999.0
if music >= 0:
	peak = max(AudioServer.get_bus_peak_volume_left_db(music, 0), AudioServer.get_bus_peak_volume_right_db(music, 0))
var tone = false
for n in sc.find_children("*", "AudioStreamPlayer", true, false):
	if n.bus == "Music" and n.playing and n.stream is AudioStreamGenerator:
		tone = true
return {
	"pid": pid,
	"ticket": str(sc.get("ActiveTicket")),
	"bpm": float(sc.get("CurrentBpm")),
	"conf": float(sc.get("TempoConfidence")),
	"tempo_updates": int(sc.get("TempoUpdates")),
	"labels": labels,
	"captures": captures,
	"music_peak_db": peak,
	"tone_playing": tone,
}
"""


def mcp_eval(code: str, timeout: float = 5.0) -> object:
    with socket.create_connection(MCP_ADDR, timeout=timeout) as s:
        s.settimeout(timeout)
        req = {"id": 1, "command": "eval", "params": {"code": code}}
        s.sendall((json.dumps(req) + "\n").encode())
        data = b""
        while not data.endswith(b"\n"):
            chunk = s.recv(4096)
            if not chunk:
                break
            data += chunk
    if not data:
        return None
    resp = json.loads(data.decode())
    if resp.get("error"):
        raise RuntimeError(f"MCP eval error: {resp['error']}")
    if not resp.get("success"):
        raise RuntimeError(f"MCP eval failed: {resp}")
    return resp.get("result")


def parse_probe_line(line: str) -> dict | None:
    m = PROBE_RE.search(line)
    if not m:
        return None
    sample: dict = {}
    for key, value in KV_RE.findall(m.group("body")):
        if key in ("pid", "show_frames", "total_frames", "tempo_updates", "source_players", "voice_players"):
            sample[key] = int(value)
        elif key in ("peak_db", "bpm", "conf"):
            try:
                sample[key] = float(value)
            except ValueError:
                sample[key] = 0.0
        elif key == "show_playing":
            sample[key] = value == "true"
        else:
            sample[key] = value
    return sample if "pid" in sample else None


def probe_samples(text: str) -> list[dict]:
    out = []
    for line in text.splitlines():
        s = parse_probe_line(line)
        if s is not None:
            out.append(s)
    return out


def captures_for_bus(captures: list[str], bus: str) -> list[str]:
    return [c for c in captures if f":{bus}:" in c]


def listener_count(status: dict) -> int:
    count = 0
    for label in status.get("labels", []):
        m = LISTENER_RE.search(label)
        if m:
            count = max(count, int(m.group(1)))
    return count


def host_problems(status: dict) -> list[str]:
    problems = []
    if not status.get("ticket"):
        problems.append("host ticket is empty")
    if listener_count(status) < 1:
        problems.append("host has no listener")
    if not status.get("tone_playing"):
        problems.append("host Music tone player is not playing")
    if float(status.get("music_peak_db", -999.0)) <= -60.0:
        problems.append(f"host Music bus silent ({status.get('music_peak_db')} dB)")
    if float(status.get("conf", 0.0)) <= 0.0:
        problems.append("host tempo confidence is zero (no Music-bus consumption)")
    if int(status.get("tempo_updates", 0)) < 1:
        problems.append("host tempo never updated stage animation")
    host_music = captures_for_bus(status.get("captures", []), "Music")
    if len(host_music) != 2 or len(set(host_music)) != 2:
        problems.append(f"host Music captures != 2 distinct (got {host_music})")
    return problems


def viewer_problems(sample: dict) -> list[str]:
    problems = []
    if sample.get("show_frames", 0) <= 0:
        problems.append("viewer show_frames is zero")
    if sample.get("source_players", 0) < 1:
        problems.append("viewer has no show AudioStreamPlayer")
    if sample.get("voice_players", 0) != 0:
        problems.append("viewer show audio was routed to a 3D voice player")
    if not sample.get("show_playing"):
        problems.append("viewer show player is not playing")
    if float(sample.get("peak_db", -999.0)) <= -60.0:
        problems.append(f"viewer Music bus silent ({sample.get('peak_db')} dB)")
    if float(sample.get("conf", 0.0)) <= 0.0:
        problems.append("viewer tempo confidence is zero (no Music-bus consumption)")
    if int(sample.get("tempo_updates", 0)) < 1:
        problems.append("viewer tempo never updated stage animation")
    viewer_music = captures_for_bus(sample.get("captures", "").split(","), "Music")
    if len(viewer_music) != 1:
        problems.append(f"viewer Music captures != 1 (got {viewer_music})")
    return problems


def pair_problems(host: dict, viewer: dict) -> list[str]:
    problems = host_problems(host)
    problems += viewer_problems(viewer.get("last", {}))
    if not viewer.get("elapsed_s", 0.0) >= 1.0:
        problems.append(f"viewer audio window too short ({viewer.get('elapsed_s')}s)")
    if viewer.get("last", {}).get("show_frames", 0) <= viewer.get("start", {}).get("show_frames", 0):
        problems.append("viewer show_frames did not increase")

    if host.get("pid") == viewer.get("pid"):
        problems.append("host and viewer report the same pid")
    host_caps = host.get("captures", [])
    viewer_caps = [c for c in viewer.get("last", {}).get("captures", "").split(",") if c]
    for name, caps, pid in (("host", host_caps, host.get("pid")), ("viewer", viewer_caps, viewer.get("pid"))):
        for cap in caps:
            if not cap.startswith(f"{pid}:"):
                problems.append(f"{name} capture {cap} not owned by {name} pid {pid}")
    if set(host_caps) & set(viewer_caps):
        problems.append("AudioEffectCapture instance shared between peers")
    return problems


def read_last_probe(path: Path) -> dict | None:
    try:
        samples = probe_samples(path.read_text(encoding="utf-8", errors="replace"))
    except FileNotFoundError:
        return None
    return samples[-1] if samples else None


def wait_host(timeout: float) -> dict:
    deadline = time.monotonic() + timeout
    last_error = ""
    last_status: dict = {}
    while time.monotonic() < deadline:
        try:
            status = mcp_eval(HOST_STATUS_CODE)
            if isinstance(status, dict):
                last_status = status
                problems = host_problems(status)
                if not problems:
                    status["elapsed_s"] = timeout - (deadline - time.monotonic())
                    return status
                last_error = "; ".join(problems)
        except (OSError, RuntimeError, json.JSONDecodeError) as e:
            last_error = str(e)
        time.sleep(0.5)
    raise SystemExit(f"host never became ready within {timeout}s: {last_error}; last={json.dumps(last_status)}")


def wait_viewer(log_path: Path, timeout: float) -> dict:
    deadline = time.monotonic() + timeout
    start_sample: dict | None = None
    start_time = 0.0
    last_error = ""
    while time.monotonic() < deadline:
        text = log_path.read_text(encoding="utf-8", errors="replace") if log_path.exists() else ""
        samples = probe_samples(text)
        last = samples[-1] if samples else None
        if "[net] auto-joined show" not in text:
            last_error = "viewer never logged [net] auto-joined show"
        elif not SOURCE_RE.search(text):
            last_error = "viewer never logged show=True source"
        elif last is None:
            last_error = "viewer probe has not logged status yet"
        else:
            if start_sample is None and last.get("show_frames", 0) > 0 and viewer_problems(last) == []:
                start_sample = last
                start_time = time.monotonic()
            if start_sample is not None:
                last_error = "; ".join(viewer_problems(last))
                if (
                    not last_error
                    and last["show_frames"] >= start_sample["show_frames"] + 4800
                    and time.monotonic() - start_time >= 1.0
                ):
                    return {
                        "pid": last["pid"],
                        "start": start_sample,
                        "last": last,
                        "elapsed_s": time.monotonic() - start_time,
                    }
        time.sleep(0.2)
    raise SystemExit(f"viewer never showed received/audible audio within {timeout}s: {last_error}")


def check_live(viewer_summary: dict, log_path: Path, timeout: float) -> None:
    deadline = time.monotonic() + timeout
    start = time.monotonic()
    target_frames = viewer_summary["last"]["show_frames"] + 4800
    last_error = "no samples"
    while time.monotonic() < deadline:
        try:
            host = mcp_eval(HOST_STATUS_CODE)
        except (OSError, RuntimeError, json.JSONDecodeError) as e:
            host = None
            last_error = f"host MCP: {e}"
        last = read_last_probe(log_path)
        if isinstance(host, dict) and last is not None:
            problems = host_problems(host)
            if last.get("show_frames", 0) < target_frames:
                problems.append(f"viewer frames {last.get('show_frames')} < {target_frames}")
            if not last.get("show_playing"):
                problems.append("viewer show player stopped")
            if float(last.get("peak_db", -999.0)) <= -60.0:
                problems.append("viewer Music bus silent after liveness window")
            if float(last.get("conf", 0.0)) <= 0.0:
                problems.append("viewer tempo confidence dropped to zero")
            if not problems and time.monotonic() - start >= 1.0:
                print(
                    f"[e2e] liveness ok: host_pid={host.get('pid')} listeners={listener_count(host)} "
                    f"viewer_frames={last.get('show_frames')} viewer_peak_db={last.get('peak_db')}"
                )
                return
            last_error = "; ".join(problems)
        time.sleep(0.5)
    raise SystemExit(f"liveness check failed within {timeout}s: {last_error}")


def main(argv: list[str]) -> int:
    p = argparse.ArgumentParser()
    sub = p.add_subparsers(dest="cmd", required=True)

    sub.add_parser("host-status")
    s = sub.add_parser("send-chat")
    s.add_argument("text")
    sub.add_parser("quit-host")
    s = sub.add_parser("wait-host")
    s.add_argument("--timeout", type=float, default=30.0)
    s = sub.add_parser("wait-viewer")
    s.add_argument("log")
    s.add_argument("--timeout", type=float, default=30.0)
    s = sub.add_parser("verify-pair")
    s.add_argument("host")
    s.add_argument("viewer")
    s = sub.add_parser("check-live")
    s.add_argument("viewer")
    s.add_argument("log")
    s.add_argument("--timeout", type=float, default=15.0)

    args = p.parse_args(argv)
    if args.cmd == "host-status":
        print(json.dumps(mcp_eval(HOST_STATUS_CODE)))
    elif args.cmd == "send-chat":
        code = 'var sc = get_tree().root.get_node("Main/StageController")\nsc.SendChat(' + json.dumps(args.text) + ')'
        mcp_eval(code)
    elif args.cmd == "quit-host":
        try:
            mcp_eval("get_tree().quit(0)", timeout=2.0)
        except (OSError, RuntimeError, json.JSONDecodeError, TimeoutError):
            pass
    elif args.cmd == "wait-host":
        print(json.dumps(wait_host(args.timeout)))
    elif args.cmd == "wait-viewer":
        print(json.dumps(wait_viewer(Path(args.log), args.timeout)))
    elif args.cmd == "verify-pair":
        host = json.loads(Path(args.host).read_text(encoding="utf-8"))
        viewer = json.loads(Path(args.viewer).read_text(encoding="utf-8"))
        problems = pair_problems(host, viewer)
        if problems:
            print("E2E FAIL: " + "; ".join(problems), file=sys.stderr)
            return 1
        print(
            f"[e2e] pair ok: host_pid={host['pid']} viewer_pid={viewer['pid']} "
            f"listeners={listener_count(host)} host_caps={len(host['captures'])} "
            f"viewer_caps={len([c for c in viewer['last']['captures'].split(',') if c])} "
            f"viewer_frames={viewer['last']['show_frames']}"
        )
    elif args.cmd == "check-live":
        viewer = json.loads(Path(args.viewer).read_text(encoding="utf-8"))
        check_live(viewer, Path(args.log), args.timeout)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

"""Unit tests for tests/e2e_checks.py parsing/assertion logic (package 1.3).

Run directly with `python3 tests/test_e2e_checks.py` (pytest also works).
"""

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import e2e_checks as checks


PROBE = (
    "[e2e-probe] pid=22 show_frames=9600 total_frames=9600 bpm=120.0 conf=0.013 tempo_updates=3 "
    "peak_db=-0.01 source_players=1 show_playing=true voice_players=0 "
    "captures=22:Music:-111,22:CovMic:-222"
)


def _host():
    return {
        "pid": 11,
        "ticket": "TICKET",
        "bpm": 120.0,
        "conf": 0.012,
        "tempo_updates": 3,
        "labels": ["LIVE  ·  1 LISTENER  ·  HOLD T FOR VOICE"],
        "captures": ["11:Music:-333", "11:Music:-444", "11:CovMic:-555"],
        "music_peak_db": -0.02,
        "tone_playing": True,
    }


def _viewer(start=4800, last=9600, elapsed=1.5):
    sample = checks.parse_probe_line(PROBE)
    assert sample is not None
    sample["show_frames"] = last
    first = dict(sample, show_frames=start)
    return {"pid": 22, "start": first, "last": sample, "elapsed_s": elapsed}


def test_parse_probe_line():
    s = checks.parse_probe_line(PROBE)
    assert s["pid"] == 22
    assert s["show_frames"] == 9600
    assert s["peak_db"] == -0.01
    assert s["conf"] == 0.013
    assert s["tempo_updates"] == 3
    assert s["show_playing"] is True
    assert s["captures"] == "22:Music:-111,22:CovMic:-222"
    assert checks.parse_probe_line("no probe here") is None


def test_host_and_viewer_ready():
    host = _host()
    assert checks.host_problems(host) == []
    assert checks.listener_count(host) == 1
    viewer = _viewer()
    assert checks.viewer_problems(viewer["last"]) == []
    assert checks.pair_problems(host, viewer) == []


def test_host_requires_listener_audio_tempo_and_two_captures():
    host = _host()
    host["labels"] = []
    host["music_peak_db"] = -80.0
    host["conf"] = 0.0
    host["tempo_updates"] = 0
    host["captures"] = ["11:Music:-333"]
    problems = checks.host_problems(host)
    assert any("listener" in p for p in problems)
    assert any("silent" in p for p in problems)
    assert any("tempo" in p for p in problems)
    assert any("captures != 2" in p for p in problems)


def test_viewer_requires_received_frames_audible_and_tempo():
    sample = checks.parse_probe_line(PROBE)
    assert sample is not None
    sample.update(show_frames=0, peak_db=-80.0, conf=0.0, tempo_updates=0, show_playing=False, captures="22:Music:-1")
    problems = checks.viewer_problems(sample)
    assert any("show_frames" in p for p in problems)
    assert any("silent" in p for p in problems)
    assert any("tempo" in p for p in problems)
    assert any("not playing" in p for p in problems)


def test_pair_rejects_shared_capture_between_peers():
    host = _host()
    viewer = _viewer()
    viewer["last"]["captures"] = "11:Music:-333"
    problems = checks.pair_problems(host, viewer)
    assert any("shared between peers" in p for p in problems)
    assert any("not owned by viewer pid" in p for p in problems)


def test_pair_rejects_non_increasing_frames_and_short_window():
    host = _host()
    viewer = _viewer(start=9600, last=9600, elapsed=0.2)
    problems = checks.pair_problems(host, viewer)
    assert any("did not increase" in p for p in problems)
    assert any("too short" in p for p in problems)


if __name__ == "__main__":
    for name, fn in sorted(globals().items()):
        if name.startswith("test_") and callable(fn):
            fn()
            print("ok", name)

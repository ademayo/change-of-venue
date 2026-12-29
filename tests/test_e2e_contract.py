"""Source-contract checks for the package 1.3 two-instance E2E wiring."""

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from test_netaudio_fixes import _method, _read as _read_netaudio


ROOT = Path(__file__).resolve().parents[1]


def _read(rel: str) -> str:
    return (ROOT / rel).read_text(encoding="utf-8")


def test_netaudio_counts_received_show_frames_and_resets_on_leave():
    src = _read_netaudio()
    assert "public long ReceivedFrames { get; private set; }" in src
    assert "public long ShowReceivedFrames { get; private set; }" in src
    sync = _method(src, "private void SyncSources()")
    assert sync.index("CovNet.PopAudio") < sync.index("ShowReceivedFrames += n")
    assert "ReceivedFrames += n;" in sync
    assert "if (isShow && ShowReceivedFrames == 0)" in sync
    leave = _method(src, "public void Leave()")
    assert "ReceivedFrames = 0;" in leave
    assert "ShowReceivedFrames = 0;" in leave


def test_probe_observes_audio_counters_playback_peak_and_captures():
    probe = _read("tests/e2e_probe.gd")
    for token in [
        "[e2e-probe]",
        'ShowReceivedFrames',
        'AudioEffectCapture',
        'get_bus_peak_volume',
        'show_playing',
        '--e2e-stop',
        'quit(0)',
    ]:
        assert token in probe, token


def test_e2e_script_keeps_old_checks_and_adds_1_3_assertions():
    sh = _read("tools/e2e.sh")
    for token in [
        'trap cleanup EXIT',
        '--settings-selftest',
        'settings ok',
        '--host',
        '--join "$TICKET"',
        'send-chat e2e-ping',
        'wait-viewer',
        'wait-host',
        'verify-pair',
        'check-live',
        'quit-host',
        'wait_exit',
        'viewer.stop',
    ]:
        assert token in sh, token


if __name__ == "__main__":
    for name, fn in sorted(globals().items()):
        if name.startswith("test_") and callable(fn):
            fn()
            print("ok", name)

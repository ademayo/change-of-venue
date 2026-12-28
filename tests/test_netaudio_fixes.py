"""Source-contract tests for the 4 bug fixes in scripts/NetAudio.cs (task 1.2).

NetAudio.cs depends on Godot runtime types (AudioEffectCapture, Node,
AudioStreamPlayer*), so its behavior cannot be exercised outside the engine.
These tests pin the exact fix semantics in the source so the old bugs cannot
regress silently. Runtime behavior is covered by the two-instance E2E (task 1.4).
"""

from pathlib import Path

SRC = Path(__file__).resolve().parents[1] / "scripts" / "NetAudio.cs"


def _read() -> str:
    return SRC.read_text(encoding="utf-8")


def _method(body: str, name: str) -> str:
    """Extract a method body by brace matching from its signature line."""
    start = body.index(name)
    open_brace = body.index("{", start)
    depth, i = 0, open_brace
    while True:
        if body[i] == "{":
            depth += 1
        elif body[i] == "}":
            depth -= 1
            if depth == 0:
                return body[open_brace : i + 1]
        i += 1


# --- Fix 1: PollEvents() must re-poll CovNet.PollEvent() every iteration ---

def test_poll_events_re_polls_in_while_condition():
    src = _read()
    poll = _method(src, "private void PollEvents()")
    # The call must be the loop condition itself: every iteration fetches a new
    # event (old code fetched once before the loop -> never re-polled -> hung).
    assert "while (CovNet.PollEvent() is { } ev)" in poll


def test_poll_events_old_infinite_loop_pattern_absent():
    src = _read()
    poll = _method(src, "private void PollEvents()")
    # Old bug: event fetched once outside the loop, condition never re-evaluates.
    assert "var ev = CovNet.PollEvent();" not in poll
    assert "while (ev != null)" not in poll
    assert "while (ev is not null)" not in poll


def test_poll_events_drains_until_null_and_still_forwards_events():
    src = _read()
    poll = _method(src, "private void PollEvents()")
    # Queue is drained to completion; each raw line is forwarded exactly once
    # per iteration regardless of parse success.
    assert "EventReceived?.Invoke(ev);" in poll
    assert poll.index("while (CovNet.PollEvent()") < poll.index("EventReceived?.Invoke(ev);")


# --- Fix 2: Downmix() treats each Vector2 as one stereo frame (X=L, Y=R) ---

def test_downmix_averages_per_element_not_interleaved():
    src = _read()
    down = _method(src, "private int Downmix(AudioEffectCapture cap)")
    # Per-element average of L/R of the same frame (old bug indexed buffer as
    # interleaved float pairs, reading X of frame i and Y of frame i+1).
    assert "_mono[i] = 0.5f * (buffer[i].X + buffer[i].Y);" in down
    assert "buffer[i + 1]" not in down
    assert "buffer[i * 2]" not in down and "buffer[i*2]" not in down


def test_downmix_returns_frame_count_and_clamps_to_mono_capacity():
    src = _read()
    down = _method(src, "private int Downmix(AudioEffectCapture cap)")
    # Returns one value per stereo frame, never more than _mono holds
    # (old bug could write past _mono when frames exceeded 2048).
    assert "return buffer.Length;" in down
    # GetBuffer is only ever asked for as many frames as _mono can hold.
    assert "cap.GetBuffer((int)Math.Min(cap.GetFramesAvailable(), (uint)_mono.Length))" in down
    assert "if (buffer.Length == 0) return 0;" in down


def test_downmix_callers_guard_on_frame_count():
    src = _read()
    # Host path: only push when frames arrived. Mic path: break on 0 to avoid
    # an infinite while(GetFramesAvailable() > 0) if GetBuffer returns empty.
    assert "if (frames > 0) CovNet.PushAudio(_mono, frames);" in src
    assert "if (frames <= 0) break;" in src


# --- Fix 3: GetStreamPlayback() pattern-matches both player types ---

def test_stream_playback_handles_both_player_types():
    src = _read()
    # Old code cast (AudioStreamPlayer) unconditionally -> InvalidCastException
    # (Godot throws) for 3D voice players. Both arms must exist.
    assert "AudioStreamPlayer a => (AudioStreamGeneratorPlayback)a.GetStreamPlayback()," in src
    assert "AudioStreamPlayer3D b => (AudioStreamGeneratorPlayback)b.GetStreamPlayback()," in src
    # Unreachable-in-practice default still throws loudly rather than returning null.
    assert "throw new InvalidOperationException" in src


# --- Fix 4: Leave() iterates as Node, safe with AudioStreamPlayer3D values ---

def test_leave_iterates_players_as_node():
    src = _read()
    leave = _method(src, "public void Leave()")
    # Dictionary values are Node (mixed AudioStreamPlayer / AudioStreamPlayer3D).
    # foreach (AudioStreamPlayer ...) would throw on 3D entries.
    assert "foreach (Node p in _players.Values) p.QueueFree();" in leave
    assert "foreach (AudioStreamPlayer" not in leave


# --- Sanity: file under test is the real one, methods all present ---

def test_source_file_exists_and_has_all_fix_sites():
    src = _read()
    assert src.count("private void PollEvents()") == 1
    assert src.count("private int Downmix(AudioEffectCapture cap)") == 1
    assert src.count("public void Leave()") == 1

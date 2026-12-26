using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Bridges Godot audio <-> the cov-net P2P layer.
/// Host: captures the "Music" bus and broadcasts it to every connected viewer.
/// Viewer: plays each received audio source (show + other peers' voices).
/// Everyone: push-to-talk voice (hold T) and chat.
/// shortcut: one flat AudioStreamPlayer per source; add AudioStreamPlayer3D + distance
/// attenuation once viewers can walk around.
/// </summary>
public partial class NetAudio : Node
{
    public event Action<string>? EventReceived;

    private AudioEffectCapture? _musicCap;
    private AudioEffectCapture? _micCap;
    private AudioStreamPlayer? _micPlayer;
    private float[] _mono = new float[2048];

    // source slot -> playback chain
    private readonly Dictionary<int, Node> _players = new();
    private readonly Dictionary<int, AudioStreamGeneratorPlayback> _playbacks = new();
    private readonly HashSet<int> _primed = new();
    private string _showHost = ""; // host endpoint id once joined
    private Vector3 _localPos;
    private double _posTimer;
    private readonly HashSet<int> _alive = new();
    private float[] _popBuf = Array.Empty<float>();
    private Vector2[] _stereoBuf = Array.Empty<Vector2>();
    private readonly List<int> _dead = new();

    /// Set by StageController when the viewer moves.
    public Vector3 LocalPosition { set => _localPos = value; }

    public bool IsHost { get; private set; }

    public override void _Ready() => CovNet.Init();

    public string? StartHost(string showName)
    {
        var ticket = CovNet.Host(showName);
        if (ticket == null) return null;
        IsHost = true;
        CaptureMusicBus();
        return ticket;
    }

    public bool Join(string ticket, string name)
    {
        if (!CovNet.Join(ticket, name)) return false;
        CovNet.Discover(false);
        return true;
    }

    public void Leave()
    {
        CovNet.Leave();
        IsHost = false;
        foreach (Node p in _players.Values) p.QueueFree();
        _players.Clear();
        _playbacks.Clear();
        _primed.Clear();
    }

    public override void _Process(double delta)
    {
        PollEvents();
        SyncSources();

        if (IsHost && _musicCap != null)
        {
            while (_musicCap.GetFramesAvailable() > 0)
            {
                var frames = Downmix(_musicCap);
                if (frames > 0) CovNet.PushAudio(_mono, frames);
            }
        }

        // push-to-talk voice
        if (Input.IsKeyPressed(Key.T))
        {
            _micCap ??= StartMic();
            if (_micCap != null)
            {
                while (_micCap.GetFramesAvailable() > 0)
                {
                    var frames = Downmix(_micCap);
                    if (frames > 0) CovNet.PushVoice(_mono, frames);
                }
            }
        }
        else if (_micPlayer != null)
        {
            _micPlayer.Stop();
            _micPlayer = null;
            _micCap = null;
        }

        // Periodically broadcast local position
        if (!IsHost)
        {
            _posTimer += delta;
            if (_posTimer >= 0.2)
            {
                _posTimer = 0.0;
                CovNet.PushPosition(_localPos);
            }
        }
    }

    private void PollEvents()
    {
        while (CovNet.PollEvent() is { } ev)
        {
            EventReceived?.Invoke(ev);
            if (ev.Contains("\"joined\""))
            {
                var info = ev.Split("\"info\":")[^1];
                _showHost = info.Split("\"host\":\"")[^1].Split('"')[0];
            }
        }
    }

    private void SyncSources()
    {
        var count = CovNet.SourceCount();
        _alive.Clear();
        for (var slot = 0; slot < count; slot++)
        {
            (string peer, uint rate)? info = CovNet.SourceInfo(slot);
            if (info == null) continue;
            _alive.Add(slot);

            // Update AudioStreamPlayer3D position from received peer position
            if (_players.TryGetValue(slot, out Node? p) && p is AudioStreamPlayer3D asp)
            {
                Vector3? peerPos = CovNet.PeerPosition(slot);
                if (peerPos.HasValue)
                    asp.GlobalPosition = peerPos.Value;
            }

            if (!_players.TryGetValue(slot, out Node? player))
            {
                var gen = new AudioStreamGenerator
                {
                    MixRate = (int)info.Value.rate,
                    BufferLength = 0.5f,
                };
                // The host's stream is the show: feed it to the "Music" bus so
                // AudioTempo keeps local performers synced to the broadcast.
                // Everyone else is a voice, played 3D in front of the stage so
                // distance attenuation can do proximity.
                // shortcut: fixed position; move speakers where viewers walk later.
                if (info.Value.peer == _showHost)
                {
                    player = new AudioStreamPlayer { Stream = gen, Bus = "Music" };
                }
                else
                {
                    var angle = slot * 2.4f;
                    player = new AudioStreamPlayer3D
                    {
                        Stream = gen,
                        UnitSize = 2f,
                        MaxDistance = 40f,
                        VolumeDb = 10f,
                    };
                }
                AddChild(player);
                if (player is AudioStreamPlayer3D sp)
                    sp.GlobalPosition = new Vector3(Mathf.Sin(slot * 2.4f) * 2.2f, 1.0f, 2.5f + Mathf.Cos(slot * 2.4f) * 1.2f);
                if (player is AudioStreamPlayer flat) flat.Play();
                if (player is AudioStreamPlayer3D spatial) spatial.Play();
                _players[slot] = player;
                _playbacks[slot] = player switch
                {
                    AudioStreamPlayer a => (AudioStreamGeneratorPlayback)a.GetStreamPlayback(),
                    AudioStreamPlayer3D b => (AudioStreamGeneratorPlayback)b.GetStreamPlayback(),
                    _ => throw new InvalidOperationException($"unexpected player type {player?.GetType()}")
                };
            }

            AudioStreamGeneratorPlayback pb = _playbacks[slot];
            if (!_primed.Contains(slot))
            {
                // ~120ms of silence so the generator never starves on the first burst
                var warm = (int)(info.Value.rate * 0.12f);
                if (pb.CanPushBuffer(warm))
                {
                    if (_stereoBuf.Length < warm) _stereoBuf = new Vector2[warm];
                    pb.PushBuffer(_stereoBuf[..warm]);
                }
                _primed.Add(slot);
            }

            var room = pb.GetFramesAvailable();
            if (room <= 0) continue;
            if (_popBuf.Length < room) _popBuf = new float[room];
            var n = CovNet.PopAudio(slot, _popBuf);
            if (n > 0)
            {
                if (_stereoBuf.Length < n) _stereoBuf = new Vector2[n];
                for (var i = 0; i < n; i++)
                {
                    var v = Math.Clamp(_popBuf[i], -1f, 1f);
                    _stereoBuf[i] = new Vector2(v, v);
                }
                if (pb.CanPushBuffer(n)) pb.PushBuffer(_stereoBuf[..n]);
            }
        }

        // drop players whose source vanished
        _dead.Clear();
        foreach (var slot in _players.Keys)
            if (!_alive.Contains(slot)) _dead.Add(slot);
        foreach (var slot in _dead)
        {
            _players[slot].QueueFree();
            _players.Remove(slot);
            _playbacks.Remove(slot);
            _primed.Remove(slot);
        }
    }

    private void CaptureMusicBus()
    {
        // StageController keeps its own capture on this bus for tempo; add ours at
        // the end and hold the instance so the two never share a buffer.
        var bus = AudioServer.GetBusIndex("Music");
        if (bus < 0) return;
        var cap = new AudioEffectCapture { BufferLength = 0.5f };
        AudioServer.AddBusEffect(bus, cap, -1);
        _musicCap = cap;
    }

    private AudioEffectCapture? StartMic()
    {
        var bus = AudioServer.GetBusIndex("CovMic");
        if (bus < 0)
        {
            AudioServer.AddBus();
            bus = AudioServer.BusCount - 1;
            AudioServer.SetBusName(bus, "CovMic");
            AudioServer.SetBusMute(bus, true); // mic audio goes to the network, not the speakers
            AudioServer.AddBusEffect(bus, new AudioEffectCapture { BufferLength = 0.5f }, 0);
        }
        _micPlayer = new AudioStreamPlayer { Stream = new AudioStreamMicrophone(), Bus = "CovMic" };
        AddChild(_micPlayer);
        _micPlayer.Play();
        return (AudioEffectCapture)AudioServer.GetBusEffect(bus, 0);
    }

    /// Downmixes available capture frames into _mono; returns frame count.
    private int Downmix(AudioEffectCapture cap)
    {
        Vector2[] buffer = cap.GetBuffer((int)Math.Min(cap.GetFramesAvailable(), (uint)_mono.Length));
        if (buffer.Length == 0) return 0;
        for (var i = 0; i < buffer.Length; i++)
        {
            _mono[i] = 0.5f * (buffer[i].X + buffer[i].Y);
        }
        return buffer.Length;
    }

    public override void _ExitTree() => CovNet.Leave();
}

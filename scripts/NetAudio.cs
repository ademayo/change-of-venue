using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Bridges Godot audio <-> the cov-net P2P layer.
/// Host: captures the "Music" bus and broadcasts it to every connected viewer.
/// Viewer: plays the host/DAW show stream flat on "Music" and peer voices 3D on "Voice".
/// Everyone: push-to-talk voice (PTT key from Settings) and chat.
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
    private readonly HashSet<string> _pluginPeers = new();
    private Vector3 _localPos;
    private double _posTimer;
    private readonly HashSet<int> _alive = new();
    private float[] _popBuf = Array.Empty<float>();
    private Vector2[] _stereoBuf = Array.Empty<Vector2>();
    private readonly List<int> _dead = new();
    private readonly Dictionary<string, float> _voiceActivity = new();
    private float _voiceRadius = 20f;

    /// Set by StageController when the viewer moves.
    public Vector3 LocalPosition { set => _localPos = value; }
    public Vector3 ListenerPosition => _localPos;

    public bool IsHost { get; private set; }
    public long ReceivedFrames { get; private set; }
    public long ShowReceivedFrames { get; private set; }
    public float MicLevel { get; private set; }
    public string LastJoinError { get; private set; } = "";

    public float VoiceRadius
    {
        get => _voiceRadius;
        set
        {
            _voiceRadius = Mathf.Clamp(value, 1f, 200f);
            CovNet.SetVoiceRadius(_voiceRadius);
        }
    }

    public float GetVoiceActivity(string peer) =>
        _voiceActivity.TryGetValue(peer, out var v) ? v : 0f;

    public override void _Ready()
    {
        CovNet.Init();
        SettingsData.Current.ApplyAudio();
        VoiceRadius = SettingsData.Current.VoiceRadiusM;
        StartMic();
    }

    public string? StartHost(string showName)
    {
        var ticket = CovNet.Host(showName);
        if (ticket == null) return null;
        IsHost = true;
        VoiceRadius = SettingsData.Current.VoiceRadiusM;
        CaptureMusicBus();
        return ticket;
    }

    public bool Join(string ticket, string name)
    {
        var code = CovNet.JoinCode(ticket, name);
        if (code != 0)
        {
            LastJoinError = code switch
            {
                -1 => "bad code",
                -3 => "timeout",
                -4 => "relay unreachable",
                _ => "host unreachable",
            };
            GD.Print($"[net] join failed: {LastJoinError}");
            return false;
        }
        LastJoinError = "";
        CovNet.Discover(true);
        VoiceRadius = SettingsData.Current.VoiceRadiusM;
        return true;
    }

    public void Leave()
    {
        CovNet.Leave();
        IsHost = false;
        ReceivedFrames = 0;
        ShowReceivedFrames = 0;
        foreach (Node p in _players.Values) p.QueueFree();
        _players.Clear();
        _playbacks.Clear();
        _primed.Clear();
        _voiceActivity.Clear();
        _pluginPeers.Clear();
    }

    public override void _Process(double delta)
    {
        PollEvents();
        SyncSources();
        SettingsData settings = SettingsData.Current;

        if (IsHost && _musicCap != null)
        {
            while (_musicCap.GetFramesAvailable() > 0)
            {
                var frames = Downmix(_musicCap);
                if (frames > 0) CovNet.PushAudio(_mono, frames);
            }
        }

        // Mic is captured continuously so the settings meter stays live; voice
        // is only pushed while the PTT key is held.
        if (_micCap != null)
        {
            var peak = 0f;
            Key key = Enum.TryParse<Key>(settings.PttKey, true, out Key ptt) ? ptt : Key.T;
            var talking = Input.IsKeyPressed(key);
            var gain = Mathf.DbToLinear(settings.MicGainDb);
            while (_micCap.GetFramesAvailable() > 0)
            {
                var frames = Downmix(_micCap);
                if (frames <= 0) break;
                for (var i = 0; i < frames; i++)
                {
                    peak = Mathf.Max(peak, Mathf.Abs(_mono[i]));
                    _mono[i] *= gain;
                }
                if (talking) CovNet.PushVoice(_mono, frames);
            }
            MicLevel = Mathf.Lerp(MicLevel, peak, 0.35f);
        }

        // Decay voice-activity meters for the crowd monitor.
        _decayKeys.Clear();
        foreach (var k in _voiceActivity.Keys) _decayKeys.Add(k);
        foreach (var k in _decayKeys)
        {
            var v = _voiceActivity[k] * (float)Math.Pow(0.05, delta);
            if (v < 0.001f) _voiceActivity.Remove(k);
            else _voiceActivity[k] = v;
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

    private readonly List<string> _decayKeys = new();

    private void PollEvents()
    {
        while (CovNet.PollEvent() is { } ev)
        {
            try
            {
                Variant json = Json.ParseString(ev);
                if (json.VariantType == Variant.Type.Dictionary)
                {
                    Godot.Collections.Dictionary d = json.AsGodotDictionary();
                    var type = d.ContainsKey("type") ? d["type"].AsString() : "";
                    switch (type)
                    {
                        case "joined":
                            {
                                var info = d.ContainsKey("info") ? d["info"].AsString() : "";
                                Variant metaJson = Json.ParseString(info);
                                if (metaJson.VariantType == Variant.Type.Dictionary)
                                {
                                    Godot.Collections.Dictionary meta = metaJson.AsGodotDictionary();
                                    if (meta.ContainsKey("host")) _showHost = meta["host"].AsString();
                                }
                                break;
                            }
                        case "peer_meta":
                            {
                                var peer = d["peer"].AsString();
                                var info = d.ContainsKey("info") ? d["info"].AsString() : "";
                                Variant metaJson = Json.ParseString(info);
                                if (metaJson.VariantType == Variant.Type.Dictionary)
                                {
                                    Godot.Collections.Dictionary meta = metaJson.AsGodotDictionary();
                                    if (meta.ContainsKey("plugin") && meta["plugin"].AsBool()) _pluginPeers.Add(peer);
                                }
                                break;
                            }
                        case "peer_left":
                            _pluginPeers.Remove(d["peer"].AsString());
                            break;
                    }
                }
            }
            catch (Exception)
            {
                // Malformed event JSON is non-fatal; forward the raw line anyway.
            }
            EventReceived?.Invoke(ev);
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
            Vector3? peerPos = CovNet.PeerPosition(slot);

            // Update AudioStreamPlayer3D position from received peer position
            if (_players.TryGetValue(slot, out Node? existing) && existing is AudioStreamPlayer3D asp && peerPos.HasValue)
                asp.GlobalPosition = peerPos.Value;

            var isShow = info.Value.peer == _showHost || _pluginPeers.Contains(info.Value.peer);
            if (!_players.TryGetValue(slot, out Node? player))
            {
                var gen = new AudioStreamGenerator
                {
                    MixRate = (int)info.Value.rate,
                    BufferLength = 0.5f,
                };
                if (isShow)
                {
                    player = new AudioStreamPlayer { Stream = gen, Bus = "Music" };
                }
                else
                {
                    player = new AudioStreamPlayer3D
                    {
                        Stream = gen,
                        Bus = "Voice",
                        UnitSize = 1f,
                        MaxDistance = _voiceRadius,
                        AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
                        VolumeDb = 0f,
                    };
                }
                AddChild(player);
                if (player is AudioStreamPlayer3D spatial)
                    spatial.GlobalPosition = peerPos ?? new Vector3(0f, 1f, 4f);
                if (player is AudioStreamPlayer flat) flat.Play();
                if (player is AudioStreamPlayer3D sp3) sp3.Play();
                _players[slot] = player;
                GD.Print($"[net] source slot={slot} peer={info.Value.peer} show={isShow}");
                _playbacks[slot] = player switch
                {
                    AudioStreamPlayer a => (AudioStreamGeneratorPlayback)a.GetStreamPlayback(),
                    AudioStreamPlayer3D b => (AudioStreamGeneratorPlayback)b.GetStreamPlayback(),
                    _ => throw new InvalidOperationException($"unexpected player type {player?.GetType()}")
                };
            }

            // Whisper/shout falloff: volume = clamp(1 - distance / MaxVoiceRadius, 0, 1)^2
            if (!isShow && player is AudioStreamPlayer3D voicePlayer)
            {
                var falloff = 1f;
                if (peerPos.HasValue)
                {
                    var dist = _localPos.DistanceTo(peerPos.Value);
                    var g = Mathf.Clamp(1f - dist / _voiceRadius, 0f, 1f);
                    falloff = g * g;
                }
                voicePlayer.VolumeDb = falloff <= 0.0001f ? -80f : Mathf.LinearToDb(falloff);
                voicePlayer.MaxDistance = _voiceRadius;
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
                var sumSq = 0f;
                var peak = 0f;
                if (_stereoBuf.Length < n) _stereoBuf = new Vector2[n];
                for (var i = 0; i < n; i++)
                {
                    var v = Math.Clamp(_popBuf[i], -1f, 1f);
                    sumSq += v * v;
                    peak = Mathf.Max(peak, Mathf.Abs(v));
                    _stereoBuf[i] = new Vector2(v, v);
                }
                if (!isShow)
                {
                    var rms = Mathf.Sqrt(sumSq / n) + peak * 0.25f;
                    _voiceActivity[info.Value.peer] = Mathf.Max(GetVoiceActivity(info.Value.peer), rms);
                }
                if (isShow && ShowReceivedFrames == 0)
                    GD.Print($"[net] show audio slot={slot} peer={info.Value.peer} frames={n} peak={peak:0.000}");
                ReceivedFrames += n;
                if (isShow) ShowReceivedFrames += n;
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

    private void StartMic()
    {
        if (_micPlayer != null) return;
        var bus = SettingsData.EnsureBus("CovMic");
        AudioServer.SetBusMute(bus, true); // mic audio goes to the network, not the speakers
        for (var i = 0; i < AudioServer.GetBusEffectCount(bus); i++)
        {
            if (AudioServer.GetBusEffect(bus, i) is AudioEffectCapture existing)
                _micCap = existing;
        }
        if (_micCap == null)
        {
            var cap = new AudioEffectCapture { BufferLength = 0.5f };
            AudioServer.AddBusEffect(bus, cap, -1);
            _micCap = cap;
        }
        _micPlayer = new AudioStreamPlayer { Stream = new AudioStreamMicrophone(), Bus = "CovMic" };
        AddChild(_micPlayer);
        _micPlayer.Play();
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

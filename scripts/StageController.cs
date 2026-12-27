using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Local showcase flow: pick Performer or Viewer, configure a lineup and venue,
/// then run the performers on a stage whose animation clock follows a roughly
/// auto-detected tempo from the "Music" audio bus.
/// </summary>
public partial class StageController : Node3D
{
    private enum Screen { Modes, Setup, Stage, Viewer, EditLook }

    private readonly CharacterCustomizer _host;
    private readonly Camera3D _cam;
    private readonly FontFile _sans = GD.Load<FontFile>("res://assets/fonts/FiraSans-Regular.ttf");
    private readonly FontFile _type = GD.Load<FontFile>("res://assets/fonts/AlfaSlabOne-Regular.ttf");
    private readonly FontFile _label = GD.Load<FontFile>("res://assets/fonts/FiraSans-SemiBold.ttf");

    private readonly Color _ink = new("#0F211C");
    private readonly Color _black = new("#17332B");
    private readonly Color _bone = new("#F2E9D8");
    private readonly Color _amber = new("#F47049");
    private readonly Color _teal = new("#8FC7E8");
    private readonly Color _dusk = new("#9FB5A9");
    private readonly Color _hairline = new("#355F50");

    private static readonly string[] InstrumentNames = { "SINGER", "ELECTRIC", "ACOUSTIC", "BASS", "DRUMS", "KEYS", "DJ" };
    private static readonly int[] DefaultInstruments = { 0, 1, 4, 2, 3, 5 };
    private static readonly string[] VenueTypes = { "DIVE BAR", "CLUB", "THEATER", "ARENA", "FESTIVAL" };
    private static readonly string[] VenueFiles = { "DiveBar", "Club", "Theater", "Arena", "Festival" };
    private const float VenueRefHalfW = 2.5f;
    private static readonly string[] VenueDefaultNames = { "The Rusty Tap", "The Blue Room", "The Orpheum", "Central Arena", "Sunset Fields" };
    private static readonly Color[] VenueBg =
    {
        new("#100c09"), new("#0a0d15"), new("#130c15"), new("#09111a"), new("#0f0b1b"),
    };
    private static readonly Color[] VenueFloor =
    {
        new("#2e1c11"), new("#171b25"), new("#2d1522"), new("#141d2a"), new("#211633"),
    };
    private static readonly Color[] VenueAccent =
    {
        new("#e0a23c"), new("#34a6a0"), new("#d0567a"), new("#63a0ee"), new("#b06bf0"),
    };
    private static readonly float[] VenueRadius = { 1.9f, 2.4f, 3.0f, 3.7f, 4.5f };
    // Per-venue physical scale: min half stage width, deck radius, backdrop depth shift, camera framing.
    private static readonly float[] VenueHalfW = { 2.35f, 2.85f, 3.55f, 4.75f, 6.3f };
    private static readonly float[] VenueDeckRadius = { 2.25f, 2.95f, 3.6f, 4.5f, 4.9f };
    private static readonly float[] VenueZOffset = { 0.2f, 0.05f, -0.2f, -0.65f, 0f };
    private static readonly float[] VenueCamHalfH = { 1.28f, 1.38f, 1.52f, 1.7f, 2.05f };
    private static readonly float[] VenueCamTargetY = { 0.98f, 1.02f, 1.08f, 1.42f, 1.5f };
    private static readonly float[] VenueCamHeight = { 0.36f, 0.4f, 0.42f, 0.46f, 0.52f };

    private CanvasLayer _layer = null!;
    private Control _root = null!;
    private Control _modesPanel = null!;
    private Control _setupPanel = null!;
    private Control _stageHud = null!;
    private Control _editorHud = null!;
    private Button _changeModeBtn = null!;
    private Label _venueTitle = null!, _stageSub = null!, _beatLabel = null!;
    private Label _netStatus = null!, _ticketLabel = null!, _chatLog = null!;
    private LineEdit _joinEdit = null!, _chatEdit = null!;
    private VBoxContainer _showsList = null!;
    private Button _broadcastBtn = null!, _findShowsBtn = null!, _toneBtn = null!;
    private NetAudio _net = null!;
    private string _ticket = "";
    private int _netPeers;
    private readonly List<string> _chatLines = new();
    private Label _bandOverlayTitle = null!, _bandOverlaySub = null!, _previewBadgeLabel = null!;
    private Label _instrumentLabel = null!, _bodyStyleLabel = null!, _editorBadge = null!;
    private LineEdit _venueEdit = null!;
    private Button _editLookBtn = null!;
    private Button[] _countBtns = Array.Empty<Button>();
    private Button[] _instrumentBtns = Array.Empty<Button>();
    private VBoxContainer _bodyStyleSection = null!, _guitarStyleHost = null!, _bassStyleHost = null!;
    private VBoxContainer _playStyleSection = null!, _playStyleHost = null!;
    private Label _playStyleLabel = null!;
    private Button[] _guitarStyleBtns = Array.Empty<Button>(), _bassStyleBtns = Array.Empty<Button>(), _playStyleBtns = Array.Empty<Button>();
    private Button[] _venueBtns = Array.Empty<Button>();
    private readonly Panel[] _cards = new Panel[6];
    private readonly Label[] _cardSlot = new Label[6];
    private readonly Label[] _cardName = new Label[6];
    private readonly Label[] _cardInst = new Label[6];
    private readonly ColorRect[] _cardBar = new ColorRect[6];

    private readonly CharacterAppearance[] _looks = new CharacterAppearance[6];
    private readonly string[] _names = new string[6];
    private readonly bool[] _lookEdited = new bool[6];
    private bool _looksInit;
    private int _editIndex = -1;
    private MeshInstance3D? _selectionRing;
    private string _previewVenueName = "";

    private bool _isViewer;
    private int _count = 3;
    private readonly int[] _instruments = (int[])DefaultInstruments.Clone();
    private readonly int[] _instrumentStyles = new int[6];
    private readonly bool[] _electricLeads = new bool[6];
    private readonly int[] _mics = { 1, 0, 0, 0, 0, 0 };
    private readonly int[] _instrumentColours = new int[6];
    private int _selectedPerformer;
    private int _venue = 1;
    private float _bpm = TempoEstimator.DefaultBpm;
    private string _venueName = VenueDefaultNames[1];

    private readonly TempoEstimator _tempo = new();
    private AudioEffectCapture? _capture;
    private ulong _lastAudioMs;

    private Node3D? _stageRoot;
    private readonly List<StagePerformer> _actors = new();
    private Screen _screen;
    private float _beatTime;
    private Vector2 _lastViewSize;

    // ---- performer first-person stage camera ----
    private Camera3D? _performerCam;

    // ---- viewer first-person controller ----
    private CharacterBody3D? _walker;
    private Camera3D? _viewerCam;
    private float _yaw;
    private float _pitch;
    private bool _mouseCaptured;
    private float _walkHalfX = 8f;
    private float _walkZMin = 4f;
    private float _walkZMax = 16f;
    private double _crowdTimer;

    // ---- settings + crowd monitor ----
    private SettingsScreen? _settingsScreen;
    private Button? _crowdBtn;
    private Control? _crowdPanel;
    private Label? _crowdCount;
    private Control? _crowdMap;
    private VBoxContainer? _crowdList;
    private Button? _nearbyChatBtn;
    private bool _nearbyChat;
    private Control? _viewerPanel;
    private LineEdit? _viewerJoinEdit;
    private Label? _viewerStatus;
    private VBoxContainer? _viewerShowsList;
    private string _joinedHostId = "";
    private string _lastJoinedTicket = "";
    private bool _autoLeaveRejoin;
    private double _leaveTimer;

    private sealed class ViewerProxy
    {
        public string Peer = "";
        public string Name = "";
        public Vector3 Position;
        public float VoiceActivity;
        public bool IsPlugin;
    }

    private readonly Dictionary<string, ViewerProxy> _viewerProxies = new();
    private readonly Dictionary<string, List<Button>> _showButtons = new();

    public StageController(CharacterCustomizer host)
    {
        _host = host;
        _cam = host.ViewCamera;
    }

    public float CurrentBpm => _bpm;
    public float TempoConfidence => _tempo.Confidence;

    public override void _Ready()
    {
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--settings-selftest") >= 0)
        {
            RunSettingsSelfTest();
            return;
        }
        EnsureAudioBus();
        SettingsData.Load();
        BuildUi();
        _net = new NetAudio();
        AddChild(_net);
        _net.EventReceived += OnNetEvent;
        _settingsScreen = new SettingsScreen();
        _root.AddChild(_settingsScreen);
        _settingsScreen.Init(this, _net);
        // CLI join/host for headless/E2E testing: --join <ticket> or --host
        var args = OS.GetCmdlineUserArgs();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--join" && i + 1 < args.Length)
            {
                _autoJoinTicket = args[i + 1];
            }
            if (args[i] == "--host")
            {
                _autoHost = true;
            }
            if (args[i] == "--leave")
            {
                _autoLeaveRejoin = true;
            }
        }
        ShowModes();
        // CLI quality override: godot-mono --path . -- --quality low|medium|high
        _quality = SettingsData.Current.Quality;
        var qArgs = OS.GetCmdlineUserArgs();
        for (var i = 0; i < qArgs.Length - 1; i++)
        {
            if (qArgs[i] == "--quality")
                _quality = qArgs[i + 1].ToLower();
        }
        SettingsData.Current.ApplyDisplay();
        ApplyQualityPreset(_quality);
        SettingsData.Current.ApplyAudio();
        CovNet.SetVoiceRadius(SettingsData.Current.VoiceRadiusM);
    }

    private string _autoJoinTicket = "";
    private bool _autoHost;
    private string _quality = "medium";

    public override void _Input(InputEvent @event)
    {
        if (_settingsScreen is { Visible: true })
        {
            if (@event is InputEventKey esc && esc.Pressed && !esc.Echo && esc.Keycode == Key.Escape && !_settingsScreen.CapturingKey)
            {
                _settingsScreen.CloseOverlay();
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (_screen != Screen.Stage || !_isViewer) return;
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.Escape)
            {
                _settingsScreen?.Open();
                Input.MouseMode = Input.MouseModeEnum.Visible;
                _mouseCaptured = false;
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (@event is InputEventMouseMotion motion && _mouseCaptured && _viewerCam != null)
        {
            SettingsData s = SettingsData.Current;
            var sens = 0.003f * s.MouseSensitivity;
            _yaw -= motion.Relative.X * sens;
            _pitch -= motion.Relative.Y * sens * (s.InvertY ? -1f : 1f);
            _pitch = Mathf.Clamp(_pitch, -1.4f, 1.4f);
            _viewerCam.Rotation = new Vector3(_pitch, _yaw, 0f);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_screen != Screen.Stage || !_isViewer || _walker is null || _viewerCam is null) return;
        var dt = (float)delta;
        SettingsData s = SettingsData.Current;
        Vector2 input = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W)) input.Y += 1f;
        if (Input.IsKeyPressed(Key.S)) input.Y -= 1f;
        if (Input.IsKeyPressed(Key.A)) input.X -= 1f;
        if (Input.IsKeyPressed(Key.D)) input.X += 1f;
        if (input.LengthSquared() > 0f)
        {
            input = input.Normalized();
            Basis basis = _viewerCam.GlobalTransform.Basis;
            Vector3 dir = basis.X * input.X - basis.Z * input.Y;
            dir.Y = 0f;
            dir = dir.Normalized();
            var speed = s.WalkSpeed * (Input.IsKeyPressed(Key.Shift) ? 0.45f : 1f);
            _walker.Velocity = new Vector3(dir.X * speed, _walker.Velocity.Y, dir.Z * speed);
        }
        else
        {
            _walker.Velocity = new Vector3(0f, _walker.Velocity.Y, 0f);
        }
        if (_walker.IsOnFloor())
        {
            if (Input.IsKeyPressed(Key.Space)) _walker.Velocity = new Vector3(_walker.Velocity.X, 3.6f, _walker.Velocity.Z);
            else if (_walker.Velocity.Y < 0f) _walker.Velocity = new Vector3(_walker.Velocity.X, 0f, _walker.Velocity.Z);
        }
        else
        {
            _walker.Velocity = new Vector3(_walker.Velocity.X, _walker.Velocity.Y - 9.8f * dt, _walker.Velocity.Z);
        }
        _walker.MoveAndSlide();
        // Hard venue bounds: stay off the stage deck and inside the audience area.
        Vector3 pos = _walker.Position;
        pos.X = Mathf.Clamp(pos.X, -_walkHalfX, _walkHalfX);
        pos.Z = Mathf.Clamp(pos.Z, _walkZMin, _walkZMax);
        if (pos.Y < 0.5f) pos.Y = 0.9f;
        _walker.Position = pos;
        _net.LocalPosition = pos;
    }

    public override void _Process(double delta)
    {
        // Feed test tone generator if active
        if (_tonePb != null)
        {
            var available = _tonePb.GetFramesAvailable();
            if (available > 0)
            {
                var stereo = new Vector2[available];
                for (var i = 0; i < available; i++)
                {
                    var s = Mathf.Sin(_tonePhase * Mathf.Pi * 2f);
                    _tonePhase = (_tonePhase + 440.0f / 48000.0f) % 1f;
                    stereo[i] = new Vector2(s, s);
                }
                _tonePb.PushBuffer(stereo);
            }
        }

        if (_autoHost)
        {
            _autoHost = false;
            StartShow();
            PlayTestTone();
            OnBroadcastPressed();
            GD.Print($"[host] ticket={_ticket}");
        }
        if (_autoJoinTicket.Length > 0)
        {
            var ticket = _autoJoinTicket;
            _autoJoinTicket = "";
            _lastJoinedTicket = ticket;
            if (_net.Join(ticket, "Viewer"))
            {
                GD.Print("[net] auto-joined show");
                _isViewer = true;
                StartShow();
                if (_autoLeaveRejoin) _leaveTimer = 1.5;
            }
            else
            {
                GD.Print($"[net] auto-join failed: {_net.LastJoinError}");
            }
        }
        if (_autoLeaveRejoin && _screen == Screen.Stage && _isViewer && _leaveTimer > 0)
        {
            _leaveTimer -= delta;
            if (_leaveTimer <= 0)
            {
                _autoLeaveRejoin = false;
                DisconnectShow();
                GD.Print("[net] left show");
                if (_net.Join(_lastJoinedTicket, "Viewer"))
                {
                    _isViewer = true;
                    StartShow();
                    GD.Print("[net] rejoined show");
                }
                else
                {
                    GD.Print($"[net] rejoin failed: {_net.LastJoinError}");
                }
            }
        }
        if (_screen == Screen.EditLook && _editIndex >= 0)
        {
            var current = Mathf.Clamp(_host.EditedInstrument, 0, InstrumentNames.Length - 1);
            _editorBadge.Text = $"EDITING P{_editIndex + 1}  ·  {InstrumentNames[current]}";
            return;
        }
        if (_screen == Screen.Setup)
        {
            var pdt = (float)delta;
            foreach (StagePerformer actor in _actors) actor.Update(pdt);
            if (GetViewport().GetVisibleRect().Size != _lastViewSize) FrameStage();
            return;
        }
        if (_screen != Screen.Stage) return;
        var dt = (float)delta;
        PollAudio();
        foreach (StagePerformer actor in _actors) actor.Update(dt);
        _beatTime += dt * _bpm / 60f;
        var bar = (int)(_beatTime / 4f) + 1;
        var beat = (int)_beatTime % 4 + 1;
        _beatLabel.Text = $"AUTO ~{Mathf.RoundToInt(_bpm)} BPM   ·   BAR {bar}   ·   BEAT {beat}";
        if (GetViewport().GetVisibleRect().Size != _lastViewSize) FrameStage();
        UpdateCrowdMonitor(delta);
    }

    private void UpdateCrowdMonitor(double delta)
    {
        foreach (ViewerProxy p in _viewerProxies.Values)
            p.VoiceActivity = _net != null ? _net.GetVoiceActivity(p.Peer) : 0f;
        if (_crowdPanel is not { Visible: true }) return;
        _crowdTimer += delta;
        if (_crowdTimer < 0.15) return;
        _crowdTimer = 0;
        RefreshCrowdPanel();
    }

    private void RefreshCrowdPanel()
    {
        if (_crowdPanel is null || _crowdCount is null || _crowdList is null) return;
        _crowdCount.Text = $"{_viewerProxies.Count} IN THE CROWD";
        foreach (Node child in _crowdList.GetChildren()) child.QueueFree();
        foreach (ViewerProxy p in _viewerProxies.Values)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            Label name = BodyLabel(p.IsPlugin ? $"STREAM  ·  {p.Name}" : p.Name, 12, p.IsPlugin ? _teal : _bone);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.ClipText = true;
            row.AddChild(name);
            var bars = Mathf.Clamp(Mathf.RoundToInt(p.VoiceActivity * 12f), 0, 8);
            Label meter = BodyLabel(new string('|', bars).PadRight(8, '·'), 11, p.VoiceActivity > 0.01f ? _amber : _hairline);
            row.AddChild(meter);
            _crowdList.AddChild(row);
        }
        _crowdMap?.QueueRedraw();
    }

    private void DrawCrowdMap()
    {
        if (_crowdMap is null) return;
        Vector2 size = _crowdMap.Size;
        var rect = new Rect2(Vector2.Zero, size);
        _crowdMap.DrawRect(rect, new Color(_ink.R, _ink.G, _ink.B, 0.85f));
        _crowdMap.DrawRect(rect, _hairline, false, 1f);
        // Stage deck at the top (negative Z is up on the map)
        var stageCenter = new Vector2(size.X * 0.5f, 18f);
        _crowdMap.DrawCircle(stageCenter, Mathf.Min(size.X * 0.28f, 46f), new Color(_amber.R, _amber.G, _amber.B, 0.35f));
        _crowdMap.DrawArc(stageCenter, Mathf.Min(size.X * 0.28f, 46f), 0f, Mathf.Tau, 24, _amber, 2f);
        var zSpan = Mathf.Max(0.1f, _walkZMax - _walkZMin);
        foreach (ViewerProxy p in _viewerProxies.Values)
        {
            var nx = Mathf.Clamp((p.Position.X + _walkHalfX) / (2f * _walkHalfX), 0f, 1f);
            var nz = Mathf.Clamp((p.Position.Z - _walkZMin) / zSpan, 0f, 1f);
            var dot = new Vector2(nx * size.X, 52f + nz * Mathf.Max(1f, size.Y - 64f));
            var active = p.VoiceActivity > 0.01f;
            _crowdMap.DrawCircle(dot, active ? 6f : 4f, active ? _teal : _dusk);
            if (!string.IsNullOrEmpty(p.Name))
                _crowdMap.DrawString(_sans, dot + new Vector2(8f, 4f), p.Name.Length > 10 ? p.Name[..10] : p.Name, HorizontalAlignment.Left, -1, 11, _bone);
        }
    }

    public void OnSettingsClosed()
    {
        if (_screen == Screen.Stage && _isViewer && _walker != null)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            _mouseCaptured = true;
        }
    }

    public string ActiveTicket => _net is { IsHost: true } ? _ticket : "";

    public void DisconnectShow()
    {
        if (_net is null) return;
        _net.Leave();
        _ticket = "";
        _netPeers = 0;
        _viewerProxies.Clear();
        _joinedHostId = "";
        if (_broadcastBtn != null) _broadcastBtn.Text = "BROADCAST";
        if (_ticketLabel != null)
        {
            _ticketLabel.Visible = false;
            _ticketLabel.Text = "";
        }
        if (_isViewer)
        {
            _isViewer = false;
            ShowViewer();
            if (_viewerStatus != null) _viewerStatus.Text = "Disconnected.";
            return;
        }
        if (_netStatus != null) _netStatus.Text = "Disconnected.";
    }

    // ---- navigation -------------------------------------------------------

    private void CloseEditorIfOpen()
    {
        if (_screen == Screen.EditLook)
        {
            _host.EndPerformerEdit();
            _editIndex = -1;
        }
        if (_editorHud is not null) _editorHud.Visible = false;
    }

    public void ShowModes()
    {
        CloseEditorIfOpen();
        if (_settingsScreen != null) _settingsScreen.Visible = false;
        LeaveStage();
        _host.ResetBackdrop();
        _host.SetPlatformMode(false);
        _host.SetViewerPresentation(false);
        _host.SetWardrobeOnly(false);
        _host.ShowCustomizer(true);
        _screen = Screen.Modes;
        _isViewer = false;
        _modesPanel.Visible = true;
        _setupPanel.Visible = false;
        _stageHud.Visible = false;
        _changeModeBtn.Visible = false;
        _editorHud.Visible = false;
        if (_viewerPanel != null) _viewerPanel.Visible = false;
    }

    public void ShowViewer()
    {
        CloseEditorIfOpen();
        if (_settingsScreen != null) _settingsScreen.Visible = false;
        LeaveStage();
        _host.ResetBackdrop();
        _host.SetPlatformMode(false);
        _host.SetViewerPresentation(true);
        _host.SetWardrobeOnly(true);
        _host.ShowCustomizer(true);
        _screen = Screen.Viewer;
        _modesPanel.Visible = false;
        _setupPanel.Visible = false;
        _stageHud.Visible = false;
        _changeModeBtn.Visible = true;
        _editorHud.Visible = false;
        if (_viewerPanel != null) _viewerPanel.Visible = true;
        if (_viewerStatus != null) _viewerStatus.Text = "Paste a show code or find a show on the local network.";
        if (_viewerShowsList != null)
        {
            foreach (Node child in _viewerShowsList.GetChildren()) child.QueueFree();
        }
        _showButtons.Clear();
    }

    public void ShowSetup()
    {
        CloseEditorIfOpen();
        if (_settingsScreen != null) _settingsScreen.Visible = false;
        LeaveStage();
        _host.ResetBackdrop();
        _host.SetPlatformMode(false);
        _host.SetViewerPresentation(false);
        _isViewer = false;
        if (_viewerPanel != null) _viewerPanel.Visible = false;
        EnsureLooks(true);
        _screen = Screen.Setup;
        _modesPanel.Visible = false;
        _stageHud.Visible = false;
        _changeModeBtn.Visible = false;
        _editorHud.Visible = false;
        _setupPanel.Visible = true;
        RefreshSetup();
        BuildStageScene(false);
    }

    public void SetPerformerCount(int count)
    {
        _count = Mathf.Clamp(count, 1, 6);
        _selectedPerformer = Mathf.Clamp(_selectedPerformer, 0, _count - 1);
        RefreshSetup();
        if (_screen == Screen.Setup) BuildStageScene(false);
    }

    public void SelectPerformer(int index)
    {
        _selectedPerformer = Mathf.Clamp(index, 0, _count - 1);
        RefreshSetup();
        UpdateSelectionRing();
    }

    public void SelectPerformerInstrument(int instrument)
    {
        _instruments[_selectedPerformer] = Mathf.Clamp(instrument, 0, InstrumentNames.Length - 1);
        if (_instruments[_selectedPerformer] == 0 && _mics[_selectedPerformer] == 0) _mics[_selectedPerformer] = 1;
        _instrumentStyles[_selectedPerformer] = InstrumentCatalog.Clamp(_instruments[_selectedPerformer], _instrumentStyles[_selectedPerformer]);
        RefreshSetup();
        if (_screen == Screen.Setup) BuildStageScene(false);
    }

    public void SelectPerformerInstrumentStyle(int style)
    {
        _instrumentStyles[_selectedPerformer] = InstrumentCatalog.Clamp(_instruments[_selectedPerformer], style);
        RefreshSetup();
        if (_screen == Screen.Setup) BuildStageScene(false);
    }

    public void SelectPerformerElectricLead(int lead)
    {
        _electricLeads[_selectedPerformer] = Mathf.Clamp(lead, 0, 1) == 1;
        RefreshSetup();
        if (_screen == Screen.Setup) BuildStageScene(false);
    }

    public void SelectVenue(int venue)
    {
        var old = _venue;
        _venue = Mathf.Clamp(venue, 0, VenueTypes.Length - 1);
        var current = _venueEdit.Text.Trim();
        var custom = current.Length > 0 && Array.IndexOf(VenueDefaultNames, current) < 0 && current != VenueDefaultNames[old];
        if (!custom) _venueEdit.Text = VenueDefaultNames[_venue];
        RefreshSetup();
        if (_screen == Screen.Setup) BuildStageScene(false);
    }

    public void SetVenueName(string name)
    {
        _venueEdit.Text = name;
        _venueName = name.Trim();
        RefreshSetup();
        if (_screen == Screen.Setup) BuildStageScene(false);
    }

    private void OnVenueNameCommitted()
    {
        _venueName = _venueEdit.Text.Trim();
        if (_venueName.Length == 0) _venueName = VenueDefaultNames[_venue];
        RefreshSetup();
        if (_screen == Screen.Setup && _venueName != _previewVenueName) BuildStageScene(false);
    }

    public void OpenLookEditor()
    {
        if (_screen != Screen.Setup) return;
        EnsureLooks(false);
        _editIndex = Mathf.Clamp(_selectedPerformer, 0, _count - 1);
        LeaveStage();
        _host.ResetBackdrop();
        _host.SetPlatformMode(false);
        _host.SetStageLights(false);
        _host.SetViewerPresentation(false);
        _host.ShowCustomizer(true);
        _host.BeginPerformerEdit(_looks[_editIndex], _names[_editIndex], _instruments[_editIndex], _instrumentStyles[_editIndex], _mics[_editIndex], _instrumentColours[_editIndex], _electricLeads[_editIndex]);
        _screen = Screen.EditLook;
        _modesPanel.Visible = false;
        _setupPanel.Visible = false;
        _stageHud.Visible = false;
        _changeModeBtn.Visible = false;
        _editorHud.Visible = true;
        _editorBadge.Text = $"EDITING P{_editIndex + 1}  ·  {InstrumentNames[_instruments[_editIndex]]}";
    }

    public void ApplyLookEdit()
    {
        if (_screen != Screen.EditLook || _editIndex < 0) return;
        var editedInstrument = _host.EditedInstrument;
        _looks[_editIndex] = _host.EditedAppearance;
        _names[_editIndex] = _host.EditedName;
        _instruments[_editIndex] = editedInstrument;
        _instrumentStyles[_editIndex] = InstrumentCatalog.Clamp(editedInstrument, _host.EditedInstrumentStyle);
        _mics[_editIndex] = _host.EditedMic;
        _instrumentColours[_editIndex] = _host.EditedInstrumentColour;
        _electricLeads[_editIndex] = _host.EditedElectricLead;
        _lookEdited[_editIndex] = true;
        _host.EndPerformerEdit();
        _editorHud.Visible = false;
        _editIndex = -1;
        ShowSetup();
    }

    public void CancelLookEdit()
    {
        if (_screen != Screen.EditLook) return;
        _host.EndPerformerEdit();
        _editorHud.Visible = false;
        _editIndex = -1;
        ShowSetup();
    }

    // ---- UI construction --------------------------------------------------

    private void BuildUi()
    {
        _layer = new CanvasLayer { Layer = 10 };
        AddChild(_layer);
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _layer.AddChild(_root);

        BuildModesPanel();
        BuildSetupPanel();
        BuildStageHud();
        BuildViewerPanel();
        BuildEditorHud();

        _changeModeBtn = new Button { Text = "CHANGE MODE" };
        StylePillButton(_changeModeBtn, 12, 12);
        _changeModeBtn.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _changeModeBtn.OffsetLeft = -190;
        _changeModeBtn.OffsetRight = -24;
        _changeModeBtn.OffsetTop = 22;
        _changeModeBtn.OffsetBottom = 60;
        _changeModeBtn.Pressed += ShowModes;
        _root.AddChild(_changeModeBtn);
    }

    private void BuildModesPanel()
    {
        _modesPanel = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        _modesPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_modesPanel);
        _modesPanel.AddChild(FullRect(new ColorRect { Color = _ink, MouseFilter = Control.MouseFilterEnum.Stop }));

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _modesPanel.AddChild(center);

        var col = new VBoxContainer { CustomMinimumSize = new Vector2(760, 0) };
        col.AddThemeConstantOverride("separation", 10);
        center.AddChild(col);

        Label kicker = Kicker("CHANGE OF VENUE");
        col.AddChild(kicker);
        col.AddChild(Spacer(24));

        var cards = new HBoxContainer();
        cards.AddThemeConstantOverride("separation", 22);
        col.AddChild(cards);
        Button performer = MakeBigButton("PERFORMER", true);
        performer.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        performer.Pressed += ShowSetup;
        cards.AddChild(performer);
        Button viewer = MakeBigButton("VIEWER", false);
        viewer.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        viewer.Pressed += ShowViewer;
        cards.AddChild(viewer);

        col.AddChild(Spacer(26));
        var settings = new Button { Text = "SETTINGS", CustomMinimumSize = new Vector2(0, 38) };
        StylePillButton(settings, 12, 12);
        settings.Pressed += () => _settingsScreen?.Open();
        col.AddChild(settings);
        col.AddChild(Spacer(12));
        Label foot = BodyLabel("CHANGE OF VENUE  ·  LOCAL SHOWCASE BUILD", 11, _dusk);
        col.AddChild(foot);
    }

    private static void Place(Control c, float al, float at, float ar, float ab, float ol, float ot, float or, float ob)
    {
        c.AnchorLeft = al; c.AnchorTop = at; c.AnchorRight = ar; c.AnchorBottom = ab;
        c.OffsetLeft = ol; c.OffsetTop = ot; c.OffsetRight = or; c.OffsetBottom = ob;
    }

    private static TextureRect MakeScrim(bool top)
    {
        var grad = new Gradient
        {
            Offsets = new[] { 0f, 1f },
            Colors = top
                ? new[] { new Color(0.03f, 0.04f, 0.04f, 0.82f), new Color(0.03f, 0.04f, 0.04f, 0f) }
                : new[] { new Color(0.03f, 0.04f, 0.04f, 0f), new Color(0.03f, 0.04f, 0.04f, 0.93f) },
        };
        var tex = new GradientTexture2D
        {
            Gradient = grad,
            Width = 8,
            Height = 128,
            Fill = GradientTexture2D.FillEnum.Linear,
            FillFrom = new Vector2(0f, 0f),
            FillTo = new Vector2(0f, 1f),
        };
        return new TextureRect
        {
            Texture = tex,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    private PanelContainer MakeBadge(out Label label, Color dotColor)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.045f, 0.045f, 0.78f),
            BorderColor = new Color(_bone.R, _bone.G, _bone.B, 0.2f),
            ContentMarginLeft = 12,
            ContentMarginRight = 14,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
        };
        sb.SetBorderWidthAll(1);
        sb.CornerRadiusTopLeft = 16; sb.CornerRadiusTopRight = 16;
        sb.CornerRadiusBottomLeft = 16; sb.CornerRadiusBottomRight = 16;
        panel.AddThemeStyleboxOverride("panel", sb);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        panel.AddChild(row);
        row.AddChild(new ColorRect
        {
            Color = dotColor,
            CustomMinimumSize = new Vector2(7, 7),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        label = BodyLabel("LIVE PREVIEW", 11, _bone);
        row.AddChild(label);
        return panel;
    }

    private VBoxContainer PillGrid(string[] labels, int selected, Action<int> onPick, int columns, out Button[] buttons, int fontSize = 12, int padding = 6, int separation = 6)
    {
        var grid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("separation", separation);
        var group = new ButtonGroup();
        buttons = new Button[labels.Length];
        HBoxContainer? row = null;
        for (var i = 0; i < labels.Length; i++)
        {
            if (i % columns == 0)
            {
                row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                row.AddThemeConstantOverride("separation", separation);
                grid.AddChild(row);
            }
            var idx = i;
            var b = new Button
            {
                Text = labels[i].ToUpperInvariant(),
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = idx == selected,
                CustomMinimumSize = new Vector2(0, 36),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                FocusMode = Control.FocusModeEnum.All,
            };
            StylePillButton(b, fontSize, padding);
            b.Pressed += () => onPick(idx);
            row!.AddChild(b);
            buttons[i] = b;
        }
        return grid;
    }

    private void BuildSetupPanel()
    {
        _setupPanel = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _setupPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_setupPanel);

        // left booking rail (kept 440px so venue preview gets the remaining pane)
        var sidebar = new ColorRect
        {
            Color = new Color(_black.R, _black.G, _black.B, 0.97f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        Place(sidebar, 0f, 0f, 0f, 1f, 0f, 0f, 440f, 0f);
        _setupPanel.AddChild(sidebar);
        var edge = new ColorRect { Color = _hairline, MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(edge, 0f, 0f, 0f, 1f, 440f, 0f, 441f, 0f);
        _setupPanel.AddChild(edge);

        var vbox = new VBoxContainer();
        vbox.Theme = new Theme { DefaultFont = _sans, DefaultFontSize = 13 };
        Place(vbox, 0f, 0f, 0f, 1f, 20f, 26f, 420f, -20f);
        vbox.AddThemeConstantOverride("separation", 5);
        _setupPanel.AddChild(vbox);

        Label kicker = Kicker("CHANGE OF VENUE  //  SETUP");
        kicker.AddThemeColorOverride("font_color", _teal);
        vbox.AddChild(kicker);
        vbox.AddChild(TypeLabel("PERFORMER SETUP", 24, _bone));
        vbox.AddChild(Spacer(2));

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true,
        };
        vbox.AddChild(scroll);
        VScrollBar bar = scroll.GetVScrollBar();
        bar.CustomMinimumSize = new Vector2(8, 0);
        var track = new StyleBoxFlat { BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.04f) };
        var grabber = new StyleBoxFlat { BgColor = _hairline, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };
        bar.AddThemeStyleboxOverride("scroll", track);
        bar.AddThemeStyleboxOverride("grabber", grabber);
        bar.AddThemeStyleboxOverride("grabber_highlight", grabber);
        bar.AddThemeStyleboxOverride("grabber_pressed", grabber);

        var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(body);

        Label sec1 = RowLabel("1  ·  VENUE");
        sec1.AddThemeColorOverride("font_color", _teal);
        body.AddChild(sec1);
        _venueBtns = PillButtons(VenueTypes, _venue, SelectVenue, out HBoxContainer venueRow, 11, 4, 5);
        body.AddChild(rowBox(venueRow));

        _venueEdit = new LineEdit
        {
            Text = _venueName,
            MaxLength = 28,
            PlaceholderText = VenueDefaultNames[_venue],
            CustomMinimumSize = new Vector2(0, 40),
        };
        StyleField(_venueEdit);
        _venueEdit.AddThemeFontSizeOverride("font_size", 15);
        _venueEdit.TextChanged += text =>
        {
            _venueName = text;
            if (_bandOverlayTitle is not null)
            {
                var trimmed = _venueName.Trim();
                _bandOverlayTitle.Text = (trimmed.Length == 0 ? VenueDefaultNames[_venue] : trimmed).ToUpperInvariant();
                _bandOverlayTitle.Modulate = new Color(1f, 1f, 1f, trimmed.Length == 0 ? 0.55f : 1f);
            }
        };
        _venueEdit.TextSubmitted += _ => OnVenueNameCommitted();
        _venueEdit.FocusExited += OnVenueNameCommitted;
        body.AddChild(Labeled("VENUE NAME", _venueEdit));
        Divider(body);

        Label sec2 = RowLabel("2  ·  LINEUP");
        sec2.AddThemeColorOverride("font_color", _teal);
        body.AddChild(sec2);
        _countBtns = PillButtons(new[] { "1", "2", "3", "4", "5", "6" }, _count - 1, i => SetPerformerCount(i + 1), out HBoxContainer countRow, 12, 4, 5);
        body.AddChild(InlineRow("PLAYERS", rowBox(countRow)));
        _instrumentLabel = RowLabel("INSTRUMENT · P1");
        _instrumentLabel.AddThemeColorOverride("font_color", _dusk);
        body.AddChild(_instrumentLabel);
        body.AddChild(PillGrid(InstrumentNames, 0, SelectPerformerInstrument, 4, out _instrumentBtns, 11, 6, 6));
        _instrumentBtns[6].TooltipText = "Turntablist";
        _bodyStyleSection = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _bodyStyleSection.AddThemeConstantOverride("separation", 5);
        body.AddChild(_bodyStyleSection);
        _bodyStyleLabel = RowLabel("BODY STYLE · P1");
        _bodyStyleLabel.AddThemeColorOverride("font_color", _dusk);
        _bodyStyleSection.AddChild(_bodyStyleLabel);
        _guitarStyleHost = PillGrid(InstrumentCatalog.GuitarNames, 0, SelectPerformerInstrumentStyle, 4, out _guitarStyleBtns, 10, 5, 5);
        _bodyStyleSection.AddChild(_guitarStyleHost);
        _bassStyleHost = PillGrid(InstrumentCatalog.BassNames, 0, SelectPerformerInstrumentStyle, 4, out _bassStyleBtns, 10, 5, 5);
        _bodyStyleSection.AddChild(_bassStyleHost);
        _playStyleSection = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _playStyleSection.AddThemeConstantOverride("separation", 5);
        body.AddChild(_playStyleSection);
        _playStyleLabel = RowLabel("PLAYING STYLE · P1");
        _playStyleLabel.AddThemeColorOverride("font_color", _dusk);
        _playStyleSection.AddChild(_playStyleLabel);
        _playStyleHost = PillGrid(new[] { "RHYTHM", "LEAD" }, 0, SelectPerformerElectricLead, 2, out _playStyleBtns, 10, 5, 5);
        _playStyleSection.AddChild(_playStyleHost);
        Label hint = BodyLabel("Select a player below, then Edit Look to change their face, outfit, hair and accessories.", 11, _dusk);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(Spacer(4));
        body.AddChild(hint);

        // pinned footer actions
        Button start = new()
        {
            Text = "START SHOW",
            CustomMinimumSize = new Vector2(0, 50),
            FocusMode = Control.FocusModeEnum.All,
        };
        StylePrimaryButton(start);
        start.AddThemeFontSizeOverride("font_size", 14);
        start.Pressed += StartShow;
        vbox.AddChild(start);
        Button back = new()
        {
            Text = "BACK TO MODES",
            CustomMinimumSize = new Vector2(0, 34),
            FocusMode = Control.FocusModeEnum.All,
        };
        StyleGhostButton(back);
        back.Pressed += ShowModes;
        vbox.AddChild(back);

        // preview scrims (right pane only, stopping above the lineup tray)
        TextureRect topScrim = MakeScrim(true);
        Place(topScrim, 0f, 0f, 1f, 0f, 441f, 0f, 0f, 104f);
        _setupPanel.AddChild(topScrim);
        TextureRect bottomScrim = MakeScrim(false);
        Place(bottomScrim, 0f, 1f, 1f, 1f, 441f, -472f, 0f, -250f);
        _setupPanel.AddChild(bottomScrim);

        PanelContainer badge = MakeBadge(out _previewBadgeLabel, new Color(_teal));
        Place(badge, 1f, 0f, 1f, 0f, -218f, 24f, -24f, 58f);
        _setupPanel.AddChild(badge);

        var overlay = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(overlay, 0f, 1f, 1f, 1f, 474f, -366f, -24f, -278f);
        overlay.AddThemeConstantOverride("separation", 2);
        _setupPanel.AddChild(overlay);
        _bandOverlaySub = BodyLabel("", 11, _teal);
        overlay.AddChild(_bandOverlaySub);
        _bandOverlayTitle = TypeLabel("", 36, _bone);
        _bandOverlayTitle.ClipText = true;
        _bandOverlayTitle.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        overlay.AddChild(_bandOverlayTitle);

        // lineup tray
        var tray = new Panel { MouseFilter = Control.MouseFilterEnum.Stop };
        var trayStyle = new StyleBoxFlat
        {
            BgColor = new Color("#17332B"),
            BorderColor = new Color(_bone.R, _bone.G, _bone.B, 0.1f),
            BorderWidthTop = 1,
        };
        tray.AddThemeStyleboxOverride("panel", trayStyle);
        Place(tray, 0f, 1f, 1f, 1f, 441f, -250f, 0f, 0f);
        _setupPanel.AddChild(tray);

        var trayMargin = new MarginContainer();
        Place(trayMargin, 0f, 0f, 1f, 1f, 22f, 12f, -22f, -14f);
        tray.AddChild(trayMargin);
        var trayCol = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        trayCol.AddThemeConstantOverride("separation", 10);
        trayMargin.AddChild(trayCol);

        var trayHeader = new HBoxContainer();
        trayHeader.AddThemeConstantOverride("separation", 10);
        trayCol.AddChild(trayHeader);
        Label lineKick = Kicker("YOUR LINEUP");
        lineKick.AddThemeColorOverride("font_color", _teal);
        lineKick.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        trayHeader.AddChild(lineKick);
        trayHeader.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _editLookBtn = new Button { Text = "EDIT LOOK — P1", CustomMinimumSize = new Vector2(0, 36) };
        StyleOutlineAmberButton(_editLookBtn);
        _editLookBtn.Pressed += OpenLookEditor;
        trayHeader.AddChild(_editLookBtn);

        var cardsRow = new HBoxContainer();
        cardsRow.AddThemeConstantOverride("separation", 8);
        trayCol.AddChild(cardsRow);
        for (var i = 0; i < 6; i++)
        {
            var idx = i;
            var card = new Panel { CustomMinimumSize = new Vector2(118, 132), MouseFilter = Control.MouseFilterEnum.Stop };
            cardsRow.AddChild(card);
            _cards[i] = card;
            var inner = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            Place(inner, 0f, 0f, 1f, 1f, 12f, 12f, -12f, -10f);
            inner.AddThemeConstantOverride("separation", 4);
            card.AddChild(inner);
            _cardSlot[i] = BodyLabel("P1", 10, _dusk);
            inner.AddChild(_cardSlot[i]);
            inner.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
            _cardName[i] = BodyLabel("", 13, _bone);
            _cardName[i].ClipText = true;
            _cardName[i].TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            inner.AddChild(_cardName[i]);
            _cardInst[i] = BodyLabel("", 10, _dusk);
            _cardInst[i].ClipText = true;
            _cardInst[i].TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            inner.AddChild(_cardInst[i]);
            var barRect = new ColorRect { Color = _amber, MouseFilter = Control.MouseFilterEnum.Ignore };
            Place(barRect, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 3f);
            card.AddChild(barRect);
            _cardBar[i] = barRect;
            var hit = new Button
            {
                Text = "",
                FocusMode = Control.FocusModeEnum.All,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            };
            var empty = new StyleBoxEmpty();
            hit.AddThemeStyleboxOverride("normal", empty);
            hit.AddThemeStyleboxOverride("hover", empty);
            hit.AddThemeStyleboxOverride("pressed", empty);
            var focus = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = _teal };
            focus.SetBorderWidthAll(2);
            hit.AddThemeStyleboxOverride("focus", focus);
            Place(hit, 0f, 0f, 1f, 1f, 0f, 0f, 0f, 0f);
            hit.Pressed += () => SelectPerformer(idx);
            card.AddChild(hit);
        }
    }

    private void BuildEditorHud()
    {
        _editorHud = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _editorHud.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_editorHud);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        Place(row, 1f, 0f, 1f, 0f, -640f, 22f, -24f, 62f);
        row.AddThemeConstantOverride("separation", 10);
        _editorHud.AddChild(row);
        PanelContainer badge = MakeBadge(out _editorBadge, new Color(_amber));
        badge.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(badge);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        var cancel = new Button { Text = "CANCEL", CustomMinimumSize = new Vector2(108, 40) };
        StylePillButton(cancel, 12, 12);
        cancel.Pressed += CancelLookEdit;
        row.AddChild(cancel);
        var done = new Button { Text = "DONE — USE THIS LOOK", CustomMinimumSize = new Vector2(210, 40) };
        StylePrimaryButton(done);
        done.AddThemeFontSizeOverride("font_size", 13);
        done.Pressed += ApplyLookEdit;
        row.AddChild(done);
        _editorHud.Visible = false;
    }

    private void BuildViewerPanel()
    {
        _viewerPanel = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _viewerPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_viewerPanel);

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        Place(panel, 0f, 1f, 0f, 1f, 28f, -190f, 440f, -24f);
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(_black.R, _black.G, _black.B, 0.94f),
            BorderColor = _hairline,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
        sb.SetBorderWidthAll(1);
        sb.CornerRadiusTopLeft = 3; sb.CornerRadiusTopRight = 3;
        sb.CornerRadiusBottomLeft = 3; sb.CornerRadiusBottomRight = 3;
        panel.AddThemeStyleboxOverride("panel", sb);
        _viewerPanel.AddChild(panel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        panel.AddChild(col);
        col.AddChild(Kicker("VIEWER  //  JOIN A SHOW"));

        var joinRow = new HBoxContainer();
        joinRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(joinRow);
        _viewerJoinEdit = new LineEdit { PlaceholderText = "PASTE SHOW CODE", CustomMinimumSize = new Vector2(0, 34), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        StyleField(_viewerJoinEdit);
        _viewerJoinEdit.AddThemeFontSizeOverride("font_size", 12);
        _viewerJoinEdit.TextSubmitted += _ => OnViewerJoinPressed();
        joinRow.AddChild(_viewerJoinEdit);
        var join = new Button { Text = "JOIN", CustomMinimumSize = new Vector2(90, 34) };
        StylePillButton(join, 12, 12);
        join.Pressed += OnViewerJoinPressed;
        joinRow.AddChild(join);

        var find = new Button { Text = "FIND SHOWS ON LOCAL NETWORK", CustomMinimumSize = new Vector2(0, 32) };
        StylePillButton(find, 11, 10);
        find.Pressed += () =>
        {
            CovNet.Discover(true);
            _viewerStatus!.Text = "Searching the local network...";
        };
        col.AddChild(find);

        _viewerShowsList = new VBoxContainer { Visible = false };
        _viewerShowsList.AddThemeConstantOverride("separation", 4);
        col.AddChild(_viewerShowsList);

        _viewerStatus = BodyLabel("", 11, _teal);
        col.AddChild(_viewerStatus);
    }

    private void OnViewerJoinPressed()
    {
        var ticket = _viewerJoinEdit?.Text.Trim() ?? "";
        if (ticket.Length == 0) return;
        JoinAsViewer(ticket, "Connecting...");
    }

    private void JoinAsViewer(string ticket, string connectingText)
    {
        if (_viewerStatus != null) _viewerStatus.Text = connectingText;
        if (!_net.Join(ticket, string.IsNullOrWhiteSpace(_host.SavedName) ? "Viewer" : _host.SavedName))
        {
            if (_viewerStatus != null) _viewerStatus.Text = $"Join failed — {_net.LastJoinError}.";
            return;
        }
        _lastJoinedTicket = ticket;
        _isViewer = true;
        if (_viewerJoinEdit != null) _viewerJoinEdit.Text = "";
        if (_viewerShowsList != null) _viewerShowsList.Visible = false;
        StartShow();
    }

    private void BuildStageHud()
    {
        _stageHud = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _stageHud.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_stageHud);

        var info = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        info.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        info.OffsetLeft = 28;
        info.OffsetTop = 22;
        info.OffsetRight = 620;
        info.OffsetBottom = 130;
        info.AddThemeConstantOverride("separation", 2);
        _stageHud.AddChild(info);
        info.AddChild(Kicker("CHANGE OF VENUE  //  LIVE ON STAGE"));
        _venueTitle = TypeLabel("", 26, _bone);
        info.AddChild(_venueTitle);
        _stageSub = BodyLabel("", 12, _dusk);
        info.AddChild(_stageSub);

        var buttons = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        buttons.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        buttons.OffsetLeft = -620;
        buttons.OffsetRight = -24;
        buttons.OffsetTop = 22;
        buttons.OffsetBottom = 60;
        buttons.AddThemeConstantOverride("separation", 8);
        _stageHud.AddChild(buttons);
        var edit = new Button { Text = "EDIT LINEUP" };
        StylePillButton(edit, 12, 12);
        edit.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        edit.Pressed += ShowSetup;
        buttons.AddChild(edit);
        var mode = new Button { Text = "MODE" };
        StylePillButton(mode, 12, 12);
        mode.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        mode.Pressed += ShowModes;
        buttons.AddChild(mode);

        _toneBtn = new Button { Text = "TEST TONE", CustomMinimumSize = new Vector2(0, 34) };
        StylePillButton(_toneBtn, 12, 12);
        _toneBtn.Pressed += PlayTestTone;
        buttons.AddChild(_toneBtn);

        _crowdBtn = new Button { Text = "CROWD", CustomMinimumSize = new Vector2(0, 34) };
        StylePillButton(_crowdBtn, 12, 12);
        _crowdBtn.Pressed += () =>
        {
            if (_crowdPanel == null) return;
            _crowdPanel.Visible = !_crowdPanel.Visible;
            if (_crowdPanel.Visible) RefreshCrowdPanel();
        };
        buttons.AddChild(_crowdBtn);

        var settingsBtn = new Button { Text = "SETTINGS", CustomMinimumSize = new Vector2(0, 34) };
        StylePillButton(settingsBtn, 12, 12);
        settingsBtn.Pressed += () =>
        {
            if (_screen == Screen.Stage && _isViewer)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
                _mouseCaptured = false;
            }
            _settingsScreen?.Open();
        };
        buttons.AddChild(settingsBtn);
        BuildCrowdPanel();

        _beatLabel = BodyLabel("", 13, _amber);
        _beatLabel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _beatLabel.OffsetLeft = -240;
        _beatLabel.OffsetRight = 240;
        _beatLabel.OffsetTop = -54;
        _beatLabel.OffsetBottom = -22;
        _beatLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _stageHud.AddChild(_beatLabel);

        // ---- live net panel (broadcast / join / chat) ----
        var net = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        net.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        net.OffsetLeft = 28;
        net.OffsetTop = -270;
        net.OffsetRight = 420;
        net.OffsetBottom = -24;
        net.AddThemeConstantOverride("separation", 6);
        _stageHud.AddChild(net);

        var netRow = new HBoxContainer();
        netRow.AddThemeConstantOverride("separation", 8);
        net.AddChild(netRow);
        _broadcastBtn = new Button { Text = "BROADCAST", CustomMinimumSize = new Vector2(0, 34) };
        StylePillButton(_broadcastBtn, 12, 12);
        _broadcastBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _broadcastBtn.Pressed += OnBroadcastPressed;
        netRow.AddChild(_broadcastBtn);
        _findShowsBtn = new Button { Text = "FIND SHOWS", CustomMinimumSize = new Vector2(0, 34) };
        StylePillButton(_findShowsBtn, 12, 12);
        _findShowsBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _findShowsBtn.Pressed += () =>
        {
            CovNet.Discover(true);
            _findShowsBtn.Disabled = true;
            _netStatus.Text = "Searching the local network...";
        };
        netRow.AddChild(_findShowsBtn);

        var joinRow = new HBoxContainer();
        joinRow.AddThemeConstantOverride("separation", 8);
        net.AddChild(joinRow);
        _joinEdit = new LineEdit { PlaceholderText = "PASTE SHOW CODE", CustomMinimumSize = new Vector2(0, 34), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        StyleField(_joinEdit);
        _joinEdit.AddThemeFontSizeOverride("font_size", 12);
        joinRow.AddChild(_joinEdit);
        var join = new Button { Text = "JOIN", CustomMinimumSize = new Vector2(90, 34) };
        StylePillButton(join, 12, 12);
        join.Pressed += OnJoinPressed;
        joinRow.AddChild(join);

        _showsList = new VBoxContainer { Visible = false };
        _showsList.AddThemeConstantOverride("separation", 4);
        net.AddChild(_showsList);

        _netStatus = BodyLabel("", 11, _teal);
        net.AddChild(_netStatus);

        _ticketLabel = BodyLabel("", 10, _amber);
        _ticketLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _ticketLabel.Visible = false;
        net.AddChild(_ticketLabel);

        _chatLog = BodyLabel("", 11, _dusk);
        _chatLog.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _chatLog.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        net.AddChild(_chatLog);

        _chatEdit = new LineEdit { PlaceholderText = "CHAT — T FOR VOICE", CustomMinimumSize = new Vector2(0, 34) };
        StyleField(_chatEdit);
        _chatEdit.AddThemeFontSizeOverride("font_size", 12);
        _chatEdit.TextSubmitted += text =>
        {
            if (text.Trim().Length > 0)
            {
                SendChat(text);
                ChatLine((_nearbyChat ? "NEARBY  " : "") + "YOU  " + text.Trim());
            }
            _chatEdit.Text = "";
            _chatEdit.ReleaseFocus();
        };
        var chatRow = new HBoxContainer();
        chatRow.AddThemeConstantOverride("separation", 6);
        _chatEdit.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        chatRow.AddChild(_chatEdit);
        _nearbyChatBtn = new Button { Text = "GLOBAL", CustomMinimumSize = new Vector2(78, 34) };
        StylePillButton(_nearbyChatBtn, 11, 10);
        _nearbyChatBtn.Pressed += () =>
        {
            _nearbyChat = !_nearbyChat;
            _nearbyChatBtn.Text = _nearbyChat ? "NEARBY" : "GLOBAL";
            _nearbyChatBtn.ButtonPressed = _nearbyChat;
        };
        chatRow.AddChild(_nearbyChatBtn);
        net.AddChild(chatRow);
    }

    private void BuildCrowdPanel()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        panel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        panel.OffsetLeft = -360;
        panel.OffsetRight = -24;
        panel.OffsetTop = 76;
        panel.OffsetBottom = -80;
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(_panelColor(_ink), 0.92f),
            BorderColor = _hairline,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
        sb.SetBorderWidthAll(1);
        sb.CornerRadiusTopLeft = 3; sb.CornerRadiusTopRight = 3;
        sb.CornerRadiusBottomLeft = 3; sb.CornerRadiusBottomRight = 3;
        panel.AddThemeStyleboxOverride("panel", sb);
        _stageHud.AddChild(panel);
        _crowdPanel = panel;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);
        col.AddChild(Kicker("CROWD MONITOR"));
        _crowdCount = BodyLabel("0 IN THE CROWD", 12, _bone);
        col.AddChild(_crowdCount);
        _crowdMap = new Control { CustomMinimumSize = new Vector2(0, 190), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _crowdMap.Draw += DrawCrowdMap;
        col.AddChild(_crowdMap);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        col.AddChild(scroll);
        _crowdList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _crowdList.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_crowdList);
    }

    private static Color _panelColor(Color c) => new(c.R * 0.7f, c.G * 0.7f, c.B * 0.7f);

    private void OnBroadcastPressed()
    {
        if (_net.IsHost)
        {
            _net.Leave();
            _broadcastBtn.Text = "BROADCAST";
            _netStatus.Text = "";
            _ticketLabel.Visible = false;
            _ticketLabel.Text = "";
            _netPeers = 0;
            return;
        }
        var showName = $"{_venueName}  ·  {VenueTypes[_venue]}";
        if (_net.StartHost(showName) is { } ticket)
        {
            _ticket = ticket;
            _broadcastBtn.Text = "STOP";
            _netStatus.Text = "Broadcasting. Hold T for voice. Show code copied to clipboard.";
            _ticketLabel.Text = $"CODE: {_ticket}";
            _ticketLabel.Visible = true;
            DisplayServer.ClipboardSet(_ticket);
        }
        else
        {
            _netStatus.Text = "Could not start broadcast.";
        }
    }

    private void OnJoinPressed()
    {
        var ticket = _joinEdit.Text.Trim();
        if (ticket.Length == 0) return;
        if (_net.Join(ticket, string.IsNullOrWhiteSpace(_host.SavedName) ? "Viewer" : _host.SavedName))
        {
            _netStatus.Text = "Connected. Hold T for voice.";
            _joinEdit.Text = "";
            _lastJoinedTicket = ticket;
        }
        else
        {
            _netStatus.Text = $"Join failed — {_net.LastJoinError}.";
        }
    }

    private void OnNetEvent(string ev)
    {
        Variant json = Json.ParseString(ev);
        if (json.VariantType == Variant.Type.Nil) return;
        Godot.Collections.Dictionary d = json.AsGodotDictionary();
        var type = d["type"].AsString();
        switch (type)
        {
            case "show_found":
                {
                    _showsList.Visible = true;
                    var peer = d.ContainsKey("peer") ? d["peer"].AsString() : "";
                    var name = d["name"].AsString();
                    var ticket = d["ticket"].AsString();
                    // TXT/name updates re-emit show_found; replace the old button.
                    if (_showButtons.TryGetValue(peer, out List<Button>? old))
                    {
                        foreach (Button b in old) b.QueueFree();
                        old.Clear();
                    }
                    else
                    {
                        old = new List<Button>();
                        _showButtons[peer] = old;
                    }
                    var show = new Button { Text = $"JOIN  ·  {name}", CustomMinimumSize = new Vector2(0, 34) };
                    StylePillButton(show, 12, 12);
                    show.Pressed += () =>
                    {
                        if (_net.Join(ticket, string.IsNullOrWhiteSpace(_host.SavedName) ? "Viewer" : _host.SavedName))
                        {
                            _netStatus.Text = $"Connected to {name}. Hold T for voice.";
                            _showsList.Visible = false;
                            _lastJoinedTicket = ticket;
                        }
                        else
                        {
                            _netStatus.Text = $"Join failed — {_net.LastJoinError}.";
                        }
                    };
                    _showsList.AddChild(show);
                    old.Add(show);
                    if (_viewerShowsList != null)
                    {
                        _viewerShowsList.Visible = true;
                        var viewerShow = new Button { Text = $"JOIN  ·  {name}", CustomMinimumSize = new Vector2(0, 34) };
                        StylePillButton(viewerShow, 12, 12);
                        viewerShow.Pressed += () => JoinAsViewer(ticket, $"Connecting to {name}...");
                        _viewerShowsList.AddChild(viewerShow);
                        old.Add(viewerShow);
                    }
                    break;
                }
            case "show_lost":
                {
                    var lostPeer = d.ContainsKey("peer") ? d["peer"].AsString() : "";
                    if (_showButtons.TryGetValue(lostPeer, out List<Button>? lostBtns))
                    {
                        foreach (Button b in lostBtns) b.QueueFree();
                        _showButtons.Remove(lostPeer);
                    }
                    if (_showsList.GetChildCount() == 0) _showsList.Visible = false;
                    if (_viewerShowsList != null && _viewerShowsList.GetChildCount() == 0)
                        _viewerShowsList.Visible = false;
                    // The show we are watching stopped broadcasting: back to viewer panel.
                    if (_isViewer && lostPeer.Length > 0 && _joinedHostId.StartsWith(lostPeer))
                    {
                        DisconnectShow();
                        if (_viewerStatus != null) _viewerStatus.Text = "Host stopped broadcasting.";
                    }
                    break;
                }
            case "peer_joined":
                _netPeers++;
                {
                    var peer = d.ContainsKey("peer") ? d["peer"].AsString() : "";
                    if (peer.Length > 0 && !_viewerProxies.ContainsKey(peer))
                        _viewerProxies[peer] = new ViewerProxy { Peer = peer, Name = peer.Length > 8 ? peer[..8] : peer };
                }
                RefreshNetStatus();
                break;
            case "peer_left":
                _netPeers = Mathf.Max(0, _netPeers - 1);
                if (d.ContainsKey("peer")) _viewerProxies.Remove(d["peer"].AsString());
                RefreshNetStatus();
                break;
            case "peer_meta":
                {
                    var peer = d["peer"].AsString();
                    var info = d.ContainsKey("info") ? d["info"].AsString() : "";
                    if (!_viewerProxies.TryGetValue(peer, out ViewerProxy? proxy))
                    {
                        proxy = new ViewerProxy { Peer = peer, Name = peer.Length > 8 ? peer[..8] : peer };
                        _viewerProxies[peer] = proxy;
                    }
                    Variant metaJson = Json.ParseString(info);
                    if (metaJson.VariantType == Variant.Type.Dictionary)
                    {
                        Godot.Collections.Dictionary meta = metaJson.AsGodotDictionary();
                        if (meta.ContainsKey("name") && meta["name"].AsString().Length > 0)
                            proxy.Name = meta["name"].AsString();
                        proxy.IsPlugin = meta.ContainsKey("plugin") && meta["plugin"].AsBool();
                    }
                    break;
                }
            case "position":
                {
                    var peer = d["peer"].AsString();
                    if (!_viewerProxies.TryGetValue(peer, out ViewerProxy? proxy))
                    {
                        proxy = new ViewerProxy { Peer = peer, Name = peer.Length > 8 ? peer[..8] : peer };
                        _viewerProxies[peer] = proxy;
                    }
                    proxy.Position = new Vector3((float)d["x"].AsDouble(), (float)d["y"].AsDouble(), (float)d["z"].AsDouble());
                    break;
                }
            case "peer_list":
                {
                    var info = d.ContainsKey("info") ? d["info"].AsString() : "";
                    Variant parsed = Json.ParseString(info);
                    if (parsed.VariantType == Variant.Type.Dictionary)
                    {
                        Godot.Collections.Dictionary list = parsed.AsGodotDictionary();
                        if (list.ContainsKey("peers") && list["peers"].VariantType == Variant.Type.Array)
                        {
                            foreach (Variant item in list["peers"].AsGodotArray())
                            {
                                Godot.Collections.Dictionary pd = item.AsGodotDictionary();
                                var peer = pd["id"].AsString();
                                if (!_viewerProxies.TryGetValue(peer, out ViewerProxy? proxy))
                                {
                                    proxy = new ViewerProxy { Peer = peer, Name = peer.Length > 8 ? peer[..8] : peer };
                                    _viewerProxies[peer] = proxy;
                                }
                                proxy.Position = new Vector3((float)pd["x"].AsDouble(), (float)pd["y"].AsDouble(), (float)pd["z"].AsDouble());
                            }
                        }
                    }
                    break;
                }
            case "joined":
                _netPeers = 1;
                if (d.ContainsKey("info"))
                {
                    Variant infoJson = Json.ParseString(d["info"].AsString());
                    if (infoJson.VariantType == Variant.Type.Dictionary)
                    {
                        Godot.Collections.Dictionary info = infoJson.AsGodotDictionary();
                        if (info.ContainsKey("host")) _joinedHostId = info["host"].AsString();
                    }
                }
                break;
            case "chat":
                {
                    var who = d.ContainsKey("name") && d["name"].AsString().Length > 0 ? d["name"].AsString() : d["peer"].AsString()[..8];
                    var nearby = d.ContainsKey("nearby") && d["nearby"].AsBool();
                    ChatLine((nearby ? "NEARBY  " : "") + $"{who.ToUpper()}  {d["text"].AsString()}");
                    break;
                }
        }
    }

    private void RefreshNetStatus()
    {
        if (_net.IsHost)
        {
            _netStatus.Text = _netPeers > 0
                ? $"LIVE  ·  {_netPeers} LISTENER{(_netPeers == 1 ? "" : "S")}  ·  HOLD T FOR VOICE"
                : "Broadcasting. Share your show code (in clipboard).";
        }
    }

    /// Sends chat to the show; public so MCP/e2e automation can drive it.
    public void SendChat(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return;
        if (_nearbyChat) CovNet.SendChatNearby(trimmed);
        else CovNet.SendChat(trimmed);
    }

    private void ChatLine(string line)
    {
        GD.Print($"[chat] {line}");
        _chatLines.Add(line);
        while (_chatLines.Count > 6) _chatLines.RemoveAt(0);
        _chatLog.Text = string.Join("\n", _chatLines);
    }

    private void RefreshSetup()
    {
        if (_setupPanel is null || _countBtns.Length == 0) return;
        for (var i = 0; i < _venueBtns.Length; i++) _venueBtns[i].ButtonPressed = i == _venue;
        for (var i = 0; i < _countBtns.Length; i++) _countBtns[i].ButtonPressed = i == _count - 1;
        for (var i = 0; i < _instrumentBtns.Length; i++)
            _instrumentBtns[i].ButtonPressed = i == _instruments[_selectedPerformer];
        var selectedInstrument = _instruments[_selectedPerformer];
        var hasStyles = selectedInstrument == 1 || selectedInstrument == 3;
        _bodyStyleSection.Visible = hasStyles;
        if (hasStyles)
        {
            _guitarStyleHost.Visible = selectedInstrument == 1;
            _bassStyleHost.Visible = selectedInstrument == 3;
            _bodyStyleLabel.Text = $"BODY STYLE · P{_selectedPerformer + 1}";
            Button[] styleBtns = selectedInstrument == 1 ? _guitarStyleBtns : _bassStyleBtns;
            for (var i = 0; i < styleBtns.Length; i++) styleBtns[i].ButtonPressed = i == _instrumentStyles[_selectedPerformer];
        }
        var isElectric = selectedInstrument == 1;
        _playStyleSection.Visible = isElectric;
        if (isElectric)
        {
            _playStyleLabel.Text = $"PLAYING STYLE · P{_selectedPerformer + 1}";
            for (var i = 0; i < _playStyleBtns.Length; i++)
                _playStyleBtns[i].ButtonPressed = (i == 1) == _electricLeads[_selectedPerformer];
        }

        _venueName = _venueEdit.Text.Trim();
        if (_venueName.Length == 0) _venueName = VenueDefaultNames[_venue];
        _instrumentLabel.Text = $"INSTRUMENT · P{_selectedPerformer + 1}";
        _editLookBtn.Text = $"EDIT LOOK — P{_selectedPerformer + 1}";
        _bandOverlaySub.Text = $"{VenueTypes[_venue]}  ·  AUTO TEMPO  ·  {_count} PLAYER{(_count == 1 ? "" : "S")}";
        var trimmed = _venueEdit.Text.Trim();
        _bandOverlayTitle.Text = (trimmed.Length == 0 ? VenueDefaultNames[_venue] : trimmed).ToUpperInvariant();
        _bandOverlayTitle.Modulate = new Color(1f, 1f, 1f, trimmed.Length == 0 ? 0.55f : 1f);
        _previewBadgeLabel.Text = "LIVE PREVIEW";

        for (var i = 0; i < 6; i++)
        {
            var active = i < _count;
            _cards[i].Visible = active;
            if (!active) continue;
            var selected = i == _selectedPerformer;
            _cardSlot[i].Text = i == 0 ? "P1 · YOU" : _lookEdited[i] ? $"P{i + 1} · CUSTOM" : $"P{i + 1} · DEFAULT";
            _cardSlot[i].AddThemeColorOverride("font_color", selected ? _amber : _dusk);
            _cardName[i].Text = string.IsNullOrWhiteSpace(_names[i]) ? (i == 0 ? "Player 1" : $"Performer {i + 1}") : _names[i];
            _cardInst[i].Text = InstrumentNames[Mathf.Clamp(_instruments[i], 0, InstrumentNames.Length - 1)];
            _cardInst[i].AddThemeColorOverride("font_color", selected ? new Color(_bone.R, _bone.G, _bone.B, 0.78f) : _dusk);
            var sb = new StyleBoxFlat
            {
                BgColor = selected ? new Color(_bone.R, _bone.G, _bone.B, 0.07f) : new Color(_bone.R, _bone.G, _bone.B, 0.03f),
                BorderColor = selected ? _amber : new Color(_bone.R, _bone.G, _bone.B, 0.12f),
            };
            sb.SetBorderWidthAll(selected ? 2 : 1);
            sb.CornerRadiusTopLeft = 4; sb.CornerRadiusTopRight = 4;
            sb.CornerRadiusBottomLeft = 4; sb.CornerRadiusBottomRight = 4;
            _cards[i].AddThemeStyleboxOverride("panel", sb);
            _cardBar[i].Visible = selected;
        }
    }

    private static VBoxContainer rowBox(HBoxContainer row)
    {
        // PillButtons already expands horizontally; wrapping in a column keeps the row full width.
        var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        col.AddChild(row);
        return col;
    }

    // ---- stage show -------------------------------------------------------

    public void StartShow()
    {
        _venueName = _venueEdit.Text.Trim();
        if (_venueName.Length == 0) _venueName = VenueDefaultNames[_venue];
        EnsureLooks(false);
        LeaveStage();
        _modesPanel.Visible = false;
        _setupPanel.Visible = false;
        _changeModeBtn.Visible = false;
        _editorHud.Visible = false;
        _stageHud.Visible = true;
        if (_viewerPanel != null) _viewerPanel.Visible = false;
        _screen = Screen.Stage;
        BuildStageScene(true);
        // viewer mode: hide host-only UI
        if (_isViewer)
        {
            _broadcastBtn.Visible = false;
            _findShowsBtn.Visible = false;
            _toneBtn.Visible = false;
            _joinEdit.Visible = false;
            _showsList.Visible = false;
            if (_crowdPanel != null) _crowdPanel.Visible = false;
            if (_walker != null && _viewerCam != null)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
                _mouseCaptured = true;
                _viewerCam.MakeCurrent();
            }
        }
        else
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _mouseCaptured = false;
            (_performerCam ?? _cam).MakeCurrent();
        }
        if (_netStatus != null)
            _netStatus.Text = _isViewer ? "WASD move  ·  mouse look  ·  ESC settings  ·  hold PTT for voice" : _netStatus.Text;
    }

    private void BuildStageScene(bool live)
    {
        LeaveStage();
        _host.SetPlatformMode(true);
        _host.ShowCustomizer(false);
        Color accent = VenueAccent[_venue];
        Color bg = VenueBg[_venue];

        var spacing = StageSpacing();
        var totalWidth = (_count - 1) * spacing;
        var halfW = StageHalfWidth();
        var radius = Mathf.Max(VenueDeckRadius[_venue], (_count - 1) * spacing * 0.5f + 0.65f);
        _stageRoot = new Node3D { Name = "StageShow" };
        AddChild(_stageRoot);

        _host.ApplyStageBackdrop(bg, AmbientFor(_venue, accent), AmbientEnergy(_venue));
        _host.SetStageLights(true);

        BuildShell(halfW, radius, accent);
        SpawnVenueSet(halfW);
        BuildStageLights(halfW, accent);
        if (_isViewer && live) BuildViewerController(halfW, radius);

        _tempo.Reset();
        _bpm = TempoEstimator.DefaultBpm;
        _lastAudioMs = 0;
        _capture?.ClearBuffer();
        _previewVenueName = _venueName;
        for (var i = 0; i < _count; i++)
        {
            var x = _count == 1 ? 0f : -totalWidth * 0.5f + i * spacing;
            var actor = new StagePerformer(_stageRoot, LookFor(i), PerformerName(i), _instruments[i], _instrumentStyles[i], _mics[i], _instrumentColours[i], _electricLeads[i]);
            actor.Root.Position = new Vector3(x, 0f, i % 2 == 1 ? -0.16f : 0.04f);
            actor.Root.RotationDegrees = new Vector3(0f, -x * 5.5f, 0f);
            actor.SetTempo(live ? _bpm : 120f);
            _actors.Add(actor);
        }

        if (live && !_isViewer && _actors.Count > 0)
        {
            SpawnAudience(halfW);
            StagePerformer focus = _actors[Mathf.Clamp(_selectedPerformer, 0, _actors.Count - 1)];
            _performerCam = new Camera3D { Near = 0.05f, Far = 300f, Fov = 68f };
            _stageRoot.AddChild(_performerCam);
            _performerCam.Position = focus.Root.Position + new Vector3(0f, 1.62f, 0.35f);
            _performerCam.Rotation = new Vector3(-0.16f, Mathf.Pi, 0f);
        }

        _venueTitle.Text = _venueName.ToUpperInvariant();
        _stageSub.Text = $"{VenueTypes[_venue]}  ·  {_count} PLAYER{(_count == 1 ? "" : "S")}  ·  LIVE";
        _beatTime = 0f;
        _beatLabel.Text = $"AUTO ~{Mathf.RoundToInt(_bpm)} BPM   ·   BAR 1   ·   BEAT 1";
        if (!live)
        {
            var ringMat = new StandardMaterial3D
            {
                AlbedoColor = new Color("#ffb347"),
                EmissionEnabled = true,
                Emission = new Color("#ffb347"),
                EmissionEnergyMultiplier = 1.5f,
                Roughness = 0.4f,
            };
            _selectionRing = new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.33f, OuterRadius = 0.39f, Rings = 40, RingSegments = 8 },
                MaterialOverride = ringMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _stageRoot.AddChild(_selectionRing);
            UpdateSelectionRing();
        }
        FrameStage();
    }

    /// <summary>Dim audience silhouettes so the stage POV looks out over a crowd, not an empty room.</summary>
    private void SpawnAudience(float halfW)
    {
        var mat = new StandardMaterial3D { AlbedoColor = new Color("#161a1c"), Roughness = 0.95f };
        var body = new CapsuleMesh { Radius = 0.2f, Height = 1.45f };
        var head = new SphereMesh { Radius = 0.14f, Height = 0.28f };
        var rng = new RandomNumberGenerator { Seed = 20261226 };
        for (var row = 0; row < 3; row++)
        {
            for (var x = -halfW + 0.5f; x <= halfW - 0.5f; x += 0.72f)
            {
                var jitterX = rng.RandfRange(-0.18f, 0.18f);
                var z = 2.5f + row * 0.9f + rng.RandfRange(-0.15f, 0.15f);
                var scale = rng.RandfRange(0.92f, 1.05f);
                _stageRoot!.AddChild(new MeshInstance3D { Mesh = body, MaterialOverride = mat, Position = new Vector3(x + jitterX, 0.72f * scale, z), Scale = new Vector3(1f, scale, 1f) });
                _stageRoot.AddChild(new MeshInstance3D { Mesh = head, MaterialOverride = mat, Position = new Vector3(x + jitterX, 1.5f * scale, z) });
            }
        }
    }

    private void UpdateSelectionRing()
    {
        if (_selectionRing is null || _selectedPerformer < 0 || _selectedPerformer >= _actors.Count) return;
        Vector3 p = _actors[_selectedPerformer].Root.Position;
        _selectionRing.Position = new Vector3(p.X, 0.03f, p.Z);
    }

    private static float AmbientEnergy(int venue) => venue switch
    {
        0 => 0.19f,
        1 => 0.18f,
        2 => 0.19f,
        3 => 0.18f,
        _ => 0.22f,
    };

    private static Color FloorTint(int venue) => venue switch
    {
        0 => new Color(0.98f, 0.88f, 0.76f),
        1 => new Color(0.86f, 0.9f, 1.0f),
        2 => new Color(0.92f, 0.82f, 0.74f),
        3 => new Color(0.84f, 0.88f, 0.98f),
        _ => new Color(1.0f, 0.9f, 0.74f),
    };

    private static Color AmbientFor(int venue, Color accent) => venue switch
    {
        0 => new Color(0.62f, 0.4f, 0.24f),
        1 => new Color(0.3f, 0.4f, 0.55f),
        2 => new Color(0.58f, 0.36f, 0.3f),
        3 => new Color(0.34f, 0.48f, 0.72f),
        _ => new Color(0.42f, 0.48f, 0.68f),
    };

    private StandardMaterial3D TexMaterial(string file, Color tint, float rough, float metal, Vector3 uvScale)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = tint,
            Roughness = rough,
            Metallic = metal,
            Uv1Scale = uvScale,
            TextureRepeat = true,
        };
        Texture2D? tex = GD.Load<Texture2D>($"res://assets/venues/textures/{file}");
        if (tex is not null) mat.AlbedoTexture = tex;
        return mat;
    }

    private MeshInstance3D AddBox(Vector3 size, Vector3 pos, Material mat, Node3D? parent = null)
    {
        var mesh = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = mat };
        (parent ?? _stageRoot!).AddChild(mesh);
        return mesh;
    }

    private void BuildShell(float halfW, float radius, Color accent)
    {
        if (_stageRoot is null) return;
        var festival = _venue == 4;

        // stage deck: worn boards with clearer plank scale, readable skirt + rim
        var floorTile = Mathf.Max(1f, radius * 2f / 1.25f);
        StandardMaterial3D floorMat = TexMaterial("vb_stage_boards.png", FloorTint(_venue), 0.5f, 0.03f, new Vector3(floorTile, floorTile, 1f));
        var skirtMat = new StandardMaterial3D
        {
            AlbedoColor = VenueFloor[_venue].Darkened(0.25f).Lerp(new Color("#3c424c"), 0.35f),
            Roughness = 0.56f,
            Metallic = 0.24f,
        };
        Color rimColor = _venue == 2 ? new Color("#6a5228") : new Color("#2b2e35");
        var rimMat = new StandardMaterial3D { AlbedoColor = rimColor, Roughness = 0.36f, Metallic = 0.7f };

        if (_venue == 3)
        {
            var deckW = Mathf.Max(11.5f, halfW * 2f + 3.2f);
            const float deckD = 5.4f;
            const float deckZ = -0.7f;
            _stageRoot.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(deckW, 0.14f, deckD) },
                Position = new Vector3(0f, -0.07f, deckZ),
                MaterialOverride = floorMat,
            });
            var fasciaMat = new StandardMaterial3D { AlbedoColor = new Color("#2f3540"), Roughness = 0.58f, Metallic = 0.2f };
            var noseMat = new StandardMaterial3D { AlbedoColor = new Color("#76808e"), Roughness = 0.32f, Metallic = 0.82f };
            AddBox(new Vector3(deckW, 0.34f, 0.12f), new Vector3(0f, -0.2f, 2.02f), fasciaMat);
            AddBox(new Vector3(deckW, 0.07f, 0.16f), new Vector3(0f, -0.005f, 2.01f), noseMat);
            for (var i = -5; i <= 5; i++)
            {
                if (i == 0) continue;
                AddBox(new Vector3(0.035f, 0.34f, 0.025f), new Vector3(i * 1.25f, -0.2f, 2.085f), new StandardMaterial3D { AlbedoColor = new Color("#1b2029"), Roughness = 0.6f });
            }
            AddBox(new Vector3(0.12f, 0.34f, deckD), new Vector3(-deckW * 0.5f, -0.2f, deckZ), fasciaMat);
            AddBox(new Vector3(0.12f, 0.34f, deckD), new Vector3(deckW * 0.5f, -0.2f, deckZ), fasciaMat);
        }
        else
        {
            _stageRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius + 0.04f, Height = 0.12f, RadialSegments = 72 },
                Position = new Vector3(0f, -0.06f, 0f),
                MaterialOverride = floorMat,
            });
            _stageRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = radius + 0.05f, BottomRadius = radius + 0.09f, Height = 0.24f, RadialSegments = 72 },
                Position = new Vector3(0f, -0.22f, 0f),
                MaterialOverride = skirtMat,
            });
            _stageRoot.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = radius - 0.025f, OuterRadius = radius + 0.03f, Rings = 72, RingSegments = 8 },
                Position = new Vector3(0f, -0.005f, 0f),
                MaterialOverride = rimMat,
            });
        }

        if (festival)
        {
            StandardMaterial3D groundMat = TexMaterial("vb_grass.png", new Color(1.0f, 1.02f, 0.96f), 0.94f, 0f, new Vector3(30f, 30f, 1f));
            _stageRoot.AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(70f, 70f) },
                Position = new Vector3(0f, -0.11f, 0f),
                MaterialOverride = groundMat,
            });
            BuildFestivalSky();
            BuildFestivalSign(accent);
            return;
        }

        // dim room floor below/around the stage deck so the bottom of frame never reads as void
        StandardMaterial3D roomFloor = TexMaterial("vb_concrete.png", _venue switch
        {
            0 => new Color(0.34f, 0.28f, 0.22f),
            1 => new Color(0.3f, 0.34f, 0.42f),
            2 => new Color(0.34f, 0.26f, 0.24f),
            _ => new Color(0.3f, 0.35f, 0.44f),
        }, 0.82f, 0.05f, new Vector3(22f, 22f, 1f));
        _stageRoot.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(60f, 60f) },
            Position = new Vector3(0f, -0.3f, 0f),
            MaterialOverride = roomFloor,
        });

        var wallZ = -1.85f + VenueZOffset[_venue];
        var wallW = Mathf.Max(14f, halfW * 2f + 9f);
        var wallH = 5.6f;
        var wallUv = new Vector3(wallW / 2.6f, wallH / 2.6f, 1f);
        StandardMaterial3D wallMat;
        switch (_venue)
        {
            case 0:
                wallUv = new Vector3(wallW / 1.75f, wallH / 1.75f, 1f);
                wallMat = TexMaterial("vb_brick.png", new Color(0.7f, 0.63f, 0.56f), 0.92f, 0f, wallUv);
                _stageRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(wallW, 1.15f, 0.1f) },
                    Position = new Vector3(0f, 0.575f, wallZ + 0.07f),
                    MaterialOverride = TexMaterial("vb_wood_planks.png", new Color(0.46f, 0.36f, 0.29f), 0.82f, 0f, new Vector3(wallW / 1.5f, 0.8f, 1f)),
                });
                AddBox(new Vector3(wallW, 0.09f, 0.13f), new Vector3(0f, 1.17f, wallZ + 0.1f), new StandardMaterial3D { AlbedoColor = new Color("#2a1c12"), Roughness = 0.72f });
                break;
            case 1:
                wallMat = TexMaterial("vb_concrete.png", new Color(0.58f, 0.66f, 0.78f), 0.8f, 0.05f, wallUv);
                break;
            case 2:
                wallMat = TexMaterial("vb_concrete.png", new Color(0.55f, 0.36f, 0.36f), 0.86f, 0.02f, wallUv);
                _stageRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(wallW, 1.0f, 0.1f) },
                    Position = new Vector3(0f, 0.5f, wallZ + 0.08f),
                    MaterialOverride = TexMaterial("vb_wood_planks.png", new Color(0.36f, 0.28f, 0.24f), 0.66f, 0.02f, new Vector3(wallW / 1.5f, 0.75f, 1f)),
                });
                AddBox(new Vector3(wallW, 0.1f, 0.12f), new Vector3(0f, 1.02f, wallZ + 0.13f), new StandardMaterial3D { AlbedoColor = new Color("#5a4535"), Roughness = 0.5f, Metallic = 0.08f });
                break;
            default:
                wallMat = TexMaterial("vb_concrete.png", new Color(0.44f, 0.52f, 0.68f), 0.7f, 0.1f, wallUv);
                break;
        }
        _stageRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(wallW, wallH, 0.12f) },
            Position = new Vector3(0f, wallH * 0.5f, wallZ),
            MaterialOverride = wallMat,
        });

        // House side: back and side walls + house lights so the stage POV reads as a venue room, not a void.
        _stageRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(wallW, wallH, 0.12f) },
            Position = new Vector3(0f, wallH * 0.5f, 8f),
            MaterialOverride = wallMat,
        });
        foreach (var sx in new[] { -1f, 1f })
        {
            _stageRoot.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.12f, wallH, 16f) },
                Position = new Vector3(sx * wallW * 0.5f, wallH * 0.5f, 0f),
                MaterialOverride = wallMat,
            });
            _stageRoot.AddChild(new OmniLight3D
            {
                LightColor = new Color("#ffd9b0"),
                LightEnergy = 0.85f,
                OmniRange = 9f,
                Position = new Vector3(sx * halfW * 0.6f, 2.7f, 4.5f),
            });
        }

        if (_venue == 3)
        {
            var seamMat = new StandardMaterial3D { AlbedoColor = new Color("#1a2330"), Roughness = 0.6f, Metallic = 0.2f };
            for (var i = -5; i <= 5; i++)
            {
                if (i == 0) continue;
                AddBox(new Vector3(0.035f, wallH, 0.025f), new Vector3(i * 1.35f, wallH * 0.5f, wallZ + 0.07f), seamMat);
            }
            AddBox(new Vector3(wallW, 0.035f, 0.025f), new Vector3(0f, 1.05f, wallZ + 0.07f), seamMat);
            AddBox(new Vector3(wallW, 0.03f, 0.025f), new Vector3(0f, 2.92f, wallZ + 0.07f), seamMat);
        }

        if (_venue == 1 || _venue == 3)
        {
            var neonMat = new StandardMaterial3D
            {
                AlbedoColor = accent,
                EmissionEnabled = true,
                Emission = accent,
                EmissionEnergyMultiplier = 2.4f,
            };
            var tubeLen = wallW * 0.68f;
            AddBox(new Vector3(tubeLen, 0.028f, 0.028f), new Vector3(0f, 2.76f, wallZ + 0.085f), neonMat);
            for (var i = 0; i < 7; i++)
            {
                var x = Mathf.Lerp(-tubeLen * 0.46f, tubeLen * 0.46f, i / 6f);
                AddBox(new Vector3(0.03f, 0.07f, 0.06f), new Vector3(x, 2.76f, wallZ + 0.05f), rimMat);
            }
            foreach (var sx in new[] { -1f, 1f })
                AddBox(new Vector3(0.05f, 0.07f, 0.07f), new Vector3(sx * tubeLen * 0.5f, 2.76f, wallZ + 0.085f), rimMat);
        }

        BuildSignBoard(halfW, accent, wallZ);
    }

    private void BuildSignBoard(float halfW, Color accent, float wallZ)
    {
        var signX = _venue == 0 ? 0.46f : 0f;
        var signW = Mathf.Clamp(_venueName.Length * 0.135f + 0.72f, 2.0f, Mathf.Max(2.0f, halfW * 2f - 0.5f));
        var signY = _venue == 2 ? 2.16f : 2.32f;
        Color boardColor = _venue switch
        {
            0 => new Color("#23150c"),
            1 => new Color("#10141b"),
            2 => new Color("#260c13"),
            3 => new Color("#0b1018"),
            _ => new Color("#181222"),
        };
        StandardMaterial3D boardMat = _venue == 0 || _venue == 4
            ? TexMaterial("vb_wood_planks.png", new Color(0.55f, 0.45f, 0.38f), 0.72f, 0f, new Vector3(signW / 1.2f, 0.5f, 1f))
            : _venue == 2
                ? TexMaterial("vb_velvet.png", new Color(0.42f, 0.3f, 0.32f), 0.84f, 0f, new Vector3(signW / 1.4f, 0.55f, 1f))
                : new StandardMaterial3D { AlbedoColor = boardColor, Roughness = 0.55f, Metallic = 0.15f };
        AddBox(new Vector3(signW, 0.58f, 0.07f), new Vector3(signX, signY, wallZ + 0.06f), boardMat);
        Color trim = _venue switch
        {
            0 => new Color("#c9954e"),
            1 => accent,
            2 => new Color("#c9a24a"),
            3 => accent,
            _ => new Color("#e0a23c"),
        };
        var outerMat = new StandardMaterial3D
        {
            AlbedoColor = trim.Darkened(_venue == 2 ? 0.55f : 0.35f),
            Roughness = 0.48f,
            Metallic = 0.5f,
        };
        var trimMat = new StandardMaterial3D
        {
            AlbedoColor = trim,
            Roughness = 0.3f,
            Metallic = 0.76f,
            EmissionEnabled = true,
            Emission = trim,
            EmissionEnergyMultiplier = 0.35f,
        };
        foreach (var sy in new[] { -1f, 1f })
        {
            AddBox(new Vector3(signW + 0.16f, 0.06f, 0.1f), new Vector3(signX, signY + sy * 0.33f, wallZ + 0.065f), outerMat);
            AddBox(new Vector3(signW + 0.07f, 0.035f, 0.11f), new Vector3(signX, signY + sy * 0.29f, wallZ + 0.075f), trimMat);
            AddBox(new Vector3(signW - 0.12f, 0.014f, 0.095f), new Vector3(signX, signY + sy * 0.245f, wallZ + 0.098f), trimMat);
        }
        foreach (var sx in new[] { -1f, 1f })
        {
            AddBox(new Vector3(0.06f, 0.66f, 0.1f), new Vector3(signX + sx * (signW * 0.5f + 0.05f), signY, wallZ + 0.065f), outerMat);
            AddBox(new Vector3(0.035f, 0.6f, 0.11f), new Vector3(signX + sx * (signW * 0.5f + 0.015f), signY, wallZ + 0.075f), trimMat);
            AddBox(new Vector3(0.014f, signW * 0.16f, 0.095f), new Vector3(signX + sx * (signW * 0.5f - 0.08f), signY, wallZ + 0.098f), trimMat);
            foreach (var sy in new[] { -1f, 1f })
            {
                var rose = new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = 0.05f, Height = 0.1f, RadialSegments = 12, Rings = 6 },
                    MaterialOverride = trimMat,
                    Position = new Vector3(signX + sx * (signW * 0.5f + 0.05f), signY + sy * 0.33f, wallZ + 0.12f),
                    Scale = new Vector3(1f, 1f, 0.55f),
                };
                _stageRoot!.AddChild(rose);
            }
        }
        foreach (var sx in new[] { -1f, 1f })
            AddBox(new Vector3(0.045f, 0.045f, 0.22f), new Vector3(signX + sx * signW * 0.34f, signY + 0.34f, wallZ - 0.03f), rimMat());
        FontFile font = _venue == 3 ? _sans : _type;
        Color textColor = _venue == 2 ? new Color("#f0cc84") : _venue == 4 ? new Color("#ffe3b0") : _bone;
        var fontSize = _venue == 3 ? 58 : 64;
        _stageRoot!.AddChild(new Label3D
        {
            Text = _venueName.ToUpperInvariant(),
            Font = font,
            FontSize = fontSize,
            PixelSize = 0.004f,
            Modulate = new Color(0.05f, 0.03f, 0.02f),
            OutlineSize = 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector3(signX + 0.012f, signY - 0.018f, wallZ + 0.102f),
        });
        _stageRoot.AddChild(new Label3D
        {
            Text = _venueName.ToUpperInvariant(),
            Font = font,
            FontSize = fontSize,
            PixelSize = 0.004f,
            Modulate = textColor,
            OutlineSize = 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector3(signX, signY, wallZ + 0.115f),
        });
    }

    private static StandardMaterial3D rimMat() => new StandardMaterial3D { AlbedoColor = new Color("#2a2d34"), Roughness = 0.4f, Metallic = 0.62f };

    private void BuildFestivalSign(Color accent)
    {
        var signW = Mathf.Clamp(_venueName.Length * 0.165f + 0.9f, 2.5f, 4.9f);
        const float signY = 2.32f;
        var boardMat = new StandardMaterial3D { AlbedoColor = new Color("#2a2140"), Roughness = 0.82f };
        AddBox(new Vector3(signW, 0.68f, 0.05f), new Vector3(0f, signY, -1.8f), boardMat);
        foreach (var sx in new[] { -1f, 1f })
        {
            AddBox(new Vector3(0.07f, 0.84f, 0.08f), new Vector3(sx * (signW * 0.5f + 0.035f), signY, -1.78f), new StandardMaterial3D { AlbedoColor = new Color("#2b2118"), Roughness = 0.85f });
            AddBox(new Vector3(0.035f, 0.82f, 0.03f), new Vector3(sx * signW * 0.32f, signY + 0.56f, -1.8f), new StandardMaterial3D { AlbedoColor = new Color("#2b2118"), Roughness = 0.85f });
        }
        _stageRoot!.AddChild(new Label3D
        {
            Text = _venueName.ToUpperInvariant(),
            Font = _type,
            FontSize = 72,
            PixelSize = 0.0042f,
            Modulate = new Color(0.06f, 0.04f, 0.03f),
            OutlineSize = 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector3(0.014f, signY - 0.02f, -1.742f),
        });
        _stageRoot.AddChild(new Label3D
        {
            Text = _venueName.ToUpperInvariant(),
            Font = _type,
            FontSize = 72,
            PixelSize = 0.0042f,
            Modulate = new Color("#ffe3b0"),
            OutlineSize = 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector3(0f, signY, -1.75f),
        });
    }

    private void BuildFestivalSky()
    {
        var grad = new Gradient
        {
            Offsets = new[] { 0f, 0.4f, 0.56f, 0.66f, 0.72f, 0.78f, 1f },
            Colors = new[]
            {
                new Color("#0b1330"), new Color("#1d2148"), new Color("#3a2f58"),
                new Color("#8a4f62"), new Color("#c97a4e"), new Color("#3a2735"), new Color("#0c0c14"),
            },
        };
        var tex = new GradientTexture2D
        {
            Gradient = grad,
            Width = 32,
            Height = 512,
            Fill = GradientTexture2D.FillEnum.Linear,
            FillFrom = new Vector2(0.5f, 0f),
            FillTo = new Vector2(0.5f, 1f),
        };
        var skyMat = new StandardMaterial3D
        {
            AlbedoTexture = tex,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _stageRoot!.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(64f, 28f) },
            Position = new Vector3(0f, 7.5f, -24f),
            MaterialOverride = skyMat,
        });

        Texture2D? starTex = GD.Load<Texture2D>("res://assets/venues/textures/vb_star.png");
        if (starTex is null) return;
        var starMat = new StandardMaterial3D
        {
            AlbedoTexture = starTex,
            AlbedoColor = new Color(0.85f, 0.9f, 1f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false,
        };
        var starMesh = new QuadMesh { Size = new Vector2(0.085f, 0.085f) };
        var rng = new RandomNumberGenerator { Seed = 20261219 };
        var stars = new Node3D { Name = "Stars" };
        _stageRoot.AddChild(stars);
        for (var i = 0; i < 28; i++)
        {
            var x = rng.RandfRange(-11f, 11f);
            var y = rng.RandfRange(4.6f, 9.5f);
            var scale = rng.RandfRange(0.7f, 1.9f);
            stars.AddChild(new MeshInstance3D
            {
                Mesh = starMesh,
                MaterialOverride = starMat,
                Position = new Vector3(x, y, -21f + i * 0.04f),
                Scale = new Vector3(scale, scale, 1f),
            });
        }
    }

    private void BuildStageLights(float halfW, Color accent)
    {
        if (_stageRoot is null) return;
        var span = Mathf.Max(12f, halfW * 2f + 8f);
        void SpotAt(Vector3 pos, Vector3 target, Color col, float energy, float angle, bool shadow = false)
        {
            var l = new SpotLight3D
            {
                LightColor = col,
                LightEnergy = energy,
                SpotRange = span + 6f,
                SpotAngle = angle,
                SpotAttenuation = 1.05f,
                ShadowEnabled = shadow,
                ShadowBias = 0.06f,
                Position = pos,
            };
            _stageRoot.AddChild(l);
            l.LookAt(target);
        }
        void Spot(Vector3 pos, Color col, float energy, float angle, bool shadow = false) =>
            SpotAt(pos, new Vector3(0f, 0.95f, 0.05f), col, energy, angle, shadow);
        void Omni(Vector3 pos, Color col, float energy, float range)
        {
            _stageRoot.AddChild(new OmniLight3D { LightColor = col, LightEnergy = energy, OmniRange = range, Position = pos });
        }
        switch (_venue)
        {
            case 0:
                Spot(new Vector3(-halfW * 0.45f, 3.25f, 2.7f), new Color("#ffbe7a"), 4.6f, 44f, true);
                Spot(new Vector3(halfW * 0.65f, 2.7f, -0.5f), new Color("#ff9a55"), 1.8f, 38f);
                SpotAt(new Vector3(halfW * 0.5f, 2.6f, 1.8f), new Vector3(1.2f, 1.2f, -1.4f), new Color("#ffbe82"), 1.0f, 42f);
                Omni(new Vector3(-1.2f, 2.25f, -0.9f), new Color("#ffb066"), 1.2f, 3.4f);
                Omni(new Vector3(0.2f, 2.45f, -0.35f), new Color("#ffb870"), 0.8f, 3.2f);
                Omni(new Vector3(0f, 1.7f, 3.1f), new Color("#ffd2a8"), 0.9f, 5.5f);
                Omni(new Vector3(2.0f, 1.6f, 2.2f), new Color("#ffc890"), 0.6f, 4.0f);
                break;
            case 1:
                Spot(new Vector3(-halfW * 0.4f, 3.4f, 2.7f), new Color("#ffd2a0"), 3.4f, 44f, true);
                Spot(new Vector3(-halfW * 0.9f, 2.85f, -0.45f), accent, 4.2f, 38f);
                Spot(new Vector3(halfW * 0.95f, 2.85f, -0.45f), new Color("#ff3f8f"), 3.8f, 38f);
                SpotAt(new Vector3(0f, 3.0f, 2.0f), new Vector3(0f, 2.2f, -1.8f), accent, 1.1f, 64f);
                SpotAt(new Vector3(halfW * 1.2f, 3.0f, 1.5f), new Vector3(-0.8f, 2.0f, -1.8f), new Color("#ff3f8f"), 0.6f, 64f);
                Omni(new Vector3(0f, 1.8f, 2.8f), new Color("#6f96d8"), 0.85f, 5.0f);
                Omni(new Vector3(0f, 2.45f, -0.4f), new Color("#bfe9ff"), 0.5f, 2.8f);
                Omni(new Vector3(1.95f, 2.4f, -0.25f), new Color("#e6fbff"), 1.2f, 2.2f);
                Omni(new Vector3(0f, 1.7f, 3.1f), new Color("#d8e2f4"), 1.15f, 5.8f);
                Omni(new Vector3(-halfW * 0.65f, 2.7f, -1.55f), accent, 0.55f, 1.7f);
                Omni(new Vector3(halfW * 0.65f, 2.7f, -1.55f), accent, 0.55f, 1.7f);
                break;
            case 2:
                Spot(new Vector3(-halfW * 0.3f, 3.35f, 2.5f), new Color("#ffc78a"), 4.3f, 48f, true);
                Spot(new Vector3(halfW * 0.42f, 3.35f, 2.55f), new Color("#ffc080"), 2.2f, 46f);
                Spot(new Vector3(0f, 2.8f, -0.5f), new Color("#ff8a4a"), 1.5f, 38f);
                SpotAt(new Vector3(0f, 2.9f, 1.8f), new Vector3(0f, 2.2f, -1.8f), new Color("#ffb47a"), 1.1f, 56f);
                Omni(new Vector3(-0.9f, 0.42f, 0.7f), new Color("#ffb066"), 0.2f, 1.4f);
                Omni(new Vector3(0.9f, 0.42f, 0.7f), new Color("#ffb066"), 0.2f, 1.4f);
                Omni(new Vector3(-halfW * 0.62f, 2.15f, -1.5f), new Color("#ffc080"), 0.9f, 2.2f);
                Omni(new Vector3(halfW * 0.62f, 2.15f, -1.5f), new Color("#ffc080"), 0.9f, 2.2f);
                Omni(new Vector3(0f, 1.7f, 3.1f), new Color("#ffe0c0"), 0.95f, 5.8f);
                break;
            case 3:
                Spot(new Vector3(-halfW * 0.4f, 3.55f, 2.75f), new Color("#bcd4ff"), 3.4f, 46f, true);
                Spot(new Vector3(-halfW * 0.95f, 3.0f, -0.45f), new Color("#3f8dff"), 4.8f, 40f);
                Spot(new Vector3(halfW * 0.95f, 3.0f, -0.45f), new Color("#ff3aa8"), 4.2f, 40f);
                SpotAt(new Vector3(-halfW * 0.8f, 3.1f, 1.4f), new Vector3(-1.0f, 2.0f, -1.8f), new Color("#3f8dff"), 1.2f, 60f);
                SpotAt(new Vector3(halfW * 0.8f, 3.1f, 1.4f), new Vector3(1.0f, 2.0f, -1.8f), new Color("#ff3aa8"), 0.85f, 60f);
                Omni(new Vector3(-1.95f, 1.7f, -1.3f), new Color("#5fa8ff"), 1.4f, 3.6f);
                Omni(new Vector3(1.95f, 1.7f, -1.3f), new Color("#ff4fa8"), 1.2f, 3.6f);
                Omni(new Vector3(0f, 1.7f, 3.1f), new Color("#cfe0ff"), 1.15f, 6.0f);
                break;
            default:
                Spot(new Vector3(halfW * 0.45f, 3.4f, 2.4f), new Color("#ffb066"), 4.4f, 44f, true);
                Spot(new Vector3(-halfW * 0.5f, 2.8f, 2.6f), new Color("#5a78d8"), 1.4f, 46f);
                Spot(new Vector3(-halfW * 0.85f, 2.85f, -0.4f), new Color("#ff4f9e"), 3.0f, 34f);
                Omni(new Vector3(0f, 2.62f, -0.5f), new Color("#ffb066"), 0.85f, 4.4f);
                Omni(new Vector3(-1.9f, 1.3f, 0.3f), new Color("#ffc890"), 0.75f, 2.4f);
                Omni(new Vector3(0f, 1.5f, 2.7f), new Color("#ffc890"), 0.55f, 4.8f);
                Omni(new Vector3(0f, 1.7f, 3.1f), new Color("#ffd6b0"), 0.9f, 6.2f);
                _stageRoot.AddChild(new DirectionalLight3D
                {
                    LightColor = new Color("#7184c8"),
                    LightEnergy = 0.42f,
                    RotationDegrees = new Vector3(-34f, 28f, 0f),
                });
                Omni(new Vector3(0f, 2.2f, -8.5f), new Color("#ffbe82"), 1.1f, 11f);
                break;
        }
    }

    private void BuildViewerController(float halfW, float radius)
    {
        if (_stageRoot is null) return;
        _walkHalfX = Mathf.Max(halfW + 2.5f, 4.5f);
        _walkZMin = radius + 0.7f;
        _walkZMax = radius + 9f;
        var depth = _walkZMax - _walkZMin + 2f;
        var centerZ = (_walkZMin + _walkZMax) * 0.5f;

        // Walkable floor collider spanning the audience area (venues' glb meshes
        // are visual-only; this keeps the CharacterBody3D on solid ground).
        var floor = new StaticBody3D { Name = "Floor_Collision" };
        floor.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(_walkHalfX * 2f + 2f, 0.2f, depth) },
        });
        floor.Position = new Vector3(0f, -0.1f, centerZ);
        _stageRoot.AddChild(floor);

        // Low barrier around the audience area edges.
        var bounds = new StaticBody3D { Name = "VenueBounds" };
        bounds.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(_walkHalfX * 2f + 2f, 2f, 0.2f) },
            Position = new Vector3(0f, 1f, _walkZMax + 0.1f),
        });
        bounds.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(_walkHalfX * 2f + 2f, 2f, 0.2f) },
            Position = new Vector3(0f, 1f, _walkZMin - 0.1f),
        });
        bounds.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(0.2f, 2f, depth) },
            Position = new Vector3(-_walkHalfX - 0.1f, 1f, centerZ),
        });
        bounds.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(0.2f, 2f, depth) },
            Position = new Vector3(_walkHalfX + 0.1f, 1f, centerZ),
        });
        _stageRoot.AddChild(bounds);

        _walker = new CharacterBody3D { Name = "ViewerWalker" };
        _walker.AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.7f },
        });
        _viewerCam = new Camera3D { Near = 0.05f, Far = 300f, Fov = 70f, Current = true };
        _viewerCam.Position = new Vector3(0f, 0.65f, 0f);
        _walker.AddChild(_viewerCam);
        _walker.Position = new Vector3(0f, 0.9f, Mathf.Min(_walkZMax, _walkZMin + 2.2f));
        _yaw = 0f; // face the stage (-Z)
        _pitch = 0f;
        _viewerCam.Rotation = new Vector3(0f, _yaw, 0f);
        _stageRoot.AddChild(_walker);
    }

    /// <summary>Audience-area centre, used by the crowd monitor and spawn clamping.</summary>
    public float WalkZMin => _walkZMin;
    public float WalkHalfX => _walkHalfX;

    private void FrameStage()
    {
        Vector2 view = GetViewport().GetVisibleRect().Size;
        _lastViewSize = view;
        var aspect = view.X / Mathf.Max(view.Y, 1f);
        var halfW = StageHalfWidth();
        var targetY = VenueCamTargetY[_venue];
        var halfH = VenueCamHalfH[_venue];
        var camHeight = VenueCamHeight[_venue];
        var fov = 34f;
        var tanV = Mathf.Tan(Mathf.DegToRad(fov * 0.5f));
        var tanH = tanV * aspect;
        var dist = Mathf.Max(halfH / tanV, halfW / tanH) * 1.08f;
        var camX = 0f;
        var lookX = 0f;
        var lookY = targetY;
        var camY = targetY + camHeight;
        if (_screen == Screen.Setup)
        {
            // Audience perspective while picking the venue/lineup; the performer POV
            // looking out at the crowd only kicks in once the show starts.
            var vw = Mathf.Max(view.X, 1f);
            var vh = Mathf.Max(view.Y, 1f);
            var panel = Mathf.Clamp(440f / vw, 0f, 0.6f);
            var tray = Mathf.Clamp(250f / vh, 0f, 0.6f);
            var radius = Mathf.Max(VenueDeckRadius[_venue], (_count - 1) * StageSpacing() * 0.5f + 0.65f);
            fov = 70f;
            tanV = Mathf.Tan(Mathf.DegToRad(fov * 0.5f));
            tanH = tanV * aspect;
            // Same seat as the viewer spawn; keep the camera inside the house back wall (z=8).
            dist = radius + 2.9f;
            if (_venue < 4) dist = Mathf.Min(dist, 7.3f);
            camX = -panel * tanH * dist;
            lookX = camX;
            lookY = targetY - tray * tanV * dist;
            camY = 1.55f;
        }
        _cam.Fov = fov;
        _cam.Position = new Vector3(camX, camY, dist);
        _cam.LookAt(new Vector3(lookX, lookY, 0f));
    }

    private void SpawnVenueSet(float halfW)
    {
        if (_stageRoot is null) return;
        PackedScene? packed = GD.Load<PackedScene>($"res://assets/venues/{VenueFiles[_venue]}.glb");
        if (packed is null)
        {
            GD.PushError($"Missing venue model: {VenueFiles[_venue]}.glb");
            return;
        }
        Node3D set = packed.Instantiate<Node3D>();
        set.Name = "VenueSet";
        set.Position = new Vector3(0f, 0f, VenueZOffset[_venue]);
        _stageRoot.AddChild(set);
        var delta = halfW - VenueRefHalfW;
        var topScale = Mathf.Max(0.45f, halfW / VenueRefHalfW);
        foreach (Node child in set.GetChildren())
        {
            if (child is not Node3D node) continue;
            var n = node.Name.ToString();
            if (n.EndsWith("_left", StringComparison.Ordinal))
                node.Position += new Vector3(-delta, 0f, 0f);
            else if (n.EndsWith("_right", StringComparison.Ordinal))
                node.Position += new Vector3(delta, 0f, 0f);
            else if (n.EndsWith("_top", StringComparison.Ordinal))
                node.Scale = new Vector3(topScale, 1f, 1f);
            else if (n.EndsWith("_core", StringComparison.Ordinal) && _venue == 3)
                node.Scale = new Vector3(1.55f, 1f, 1f);
        }
    }

    private float StageSpacing() => _count <= 4 ? 1.36f : _count == 5 ? 1.2f : 1.1f;

    private float PerformerHalfWidth() => (_count - 1) * StageSpacing() * 0.5f + 1.12f;

    private float StageHalfWidth() => Mathf.Max(VenueHalfW[_venue], PerformerHalfWidth());

    private void EnsureAudioBus()
    {
        const string busName = "Music";
        var bus = AudioServer.GetBusIndex(busName);
        if (bus < 0)
        {
            AudioServer.AddBus();
            bus = AudioServer.GetBusCount() - 1;
            AudioServer.SetBusName(bus, busName);
        }
        for (var i = 0; i < AudioServer.GetBusEffectCount(bus); i++)
        {
            if (AudioServer.GetBusEffect(bus, i) is AudioEffectCapture existing)
            {
                _capture = existing;
                return;
            }
        }
        var capture = new AudioEffectCapture { BufferLength = 6f };
        AudioServer.AddBusEffect(bus, capture, -1);
        _capture = capture;
    }

    private AudioStreamGeneratorPlayback? _tonePb;
    private float _tonePhase;
    private float[] _monoBuf = Array.Empty<float>();

    private void PlayTestTone()
    {
        var gen = new AudioStreamGenerator { MixRate = 48000, BufferLength = 2f };
        var player = new AudioStreamPlayer { Stream = gen, Bus = "Music", Autoplay = true };
        AddChild(player);
        _tonePb = (AudioStreamGeneratorPlayback)player.GetStreamPlayback();
        _tonePhase = 0f;
    }

    private void PollAudio()
    {
        if (_capture is not null)
        {
            var frames = _capture.GetFramesAvailable();
            if (frames > 0)
            {
                Vector2[] data = _capture.GetBuffer(frames);
                if (data.Length > 0)
                {
                    if (_monoBuf.Length < data.Length)
                        _monoBuf = new float[data.Length];
                    for (var i = 0; i < data.Length; i++) _monoBuf[i] = (data[i].X + data[i].Y) * 0.5f;
                    _tempo.Push(_monoBuf[..data.Length], (float)AudioServer.GetMixRate());
                    _lastAudioMs = Time.GetTicksMsec();
                }
            }
        }
        if (_tempo.Confidence > 0.08f && Time.GetTicksMsec() - _lastAudioMs < 4000)
        {
            var next = Mathf.Lerp(_bpm, _tempo.Bpm, 0.08f);
            if (Mathf.Abs(next - _bpm) > 0.02f)
            {
                _bpm = next;
                foreach (StagePerformer actor in _actors) actor.SetTempo(_bpm);
            }
        }
    }

    public void ApplyQualityPreset(string preset)
    {
        var low = preset == "low";
        var medium = preset == "medium";
        Viewport viewport = GetViewport();
        // Resolution scaling
        var scale = low ? 0.67f : medium ? 0.75f : 1.0f;
        RenderingServer.ViewportSetScaling3DScale(viewport.GetViewportRid(), scale);
        RenderingServer.ViewportSetScaling3DMode(viewport.GetViewportRid(),
            low ? RenderingServer.ViewportScaling3DMode.Bilinear :
            RenderingServer.ViewportScaling3DMode.Fsr);
        // MSAA: off on Low, 2x MSAA on High
        viewport.Msaa3D = low ? Viewport.Msaa.Disabled : medium ? Viewport.Msaa.Disabled : Viewport.Msaa.Msaa2X;
        // FXAA on Medium
        viewport.ScreenSpaceAA = medium ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        // Shadow atlas size
        RenderingServer.DirectionalShadowAtlasSetSize(low ? 512 : medium ? 1024 : 2048, false);
        // Environment effects
        if (_host?.ViewEnvironment is Godot.Environment env)
        {
            env.SsrEnabled = !low && !medium;
            env.SsaoEnabled = !low;
            env.GlowEnabled = !low;
        }
        // Disable shadow casting on Low (key light only has shadows)
        if (_host?.ViewKeyLight is DirectionalLight3D kl)
            kl.ShadowEnabled = !low;
        GD.Print($"[quality] preset={preset} scale={scale} msaa={viewport.Msaa3D}");
    }

    private void RunSettingsSelfTest()
    {
        const float probe = -7.25f;
        SettingsData.Load();
        var original = SettingsData.Current.MicGainDb;
        SettingsData.Current.MicGainDb = probe;
        SettingsData.Current.Save();
        SettingsData.Load();
        var ok = Mathf.IsEqualApprox(SettingsData.Current.MicGainDb, probe);
        SettingsData.Current.MicGainDb = original;
        SettingsData.Current.Save();
        GD.Print(ok ? "settings ok" : "settings failed");
        GetTree().Quit(ok ? 0 : 1);
    }

    private void LeaveStage()
    {
        if (_walker != null && GodotObject.IsInstanceValid(_walker))
        {
            _walker.QueueFree();
        }
        _walker = null;
        _viewerCam = null;
        _performerCam = null;
        _mouseCaptured = false;
        if (_cam != null && GodotObject.IsInstanceValid(_cam)) _cam.MakeCurrent();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        if (_stageRoot is not null && GodotObject.IsInstanceValid(_stageRoot))
        {
            _stageRoot.QueueFree();
            _stageRoot = null;
        }
        _selectionRing = null;
        _actors.Clear();
    }

    private void EnsureLooks(bool refreshSaved)
    {
        if (!_looksInit)
        {
            _looks[0] = new CharacterAppearance(0, 0, 1, 0, 0, 0, 0, 0);
            _names[0] = "Player 1";
            for (var i = 1; i < 6; i++)
            {
                var gender = (byte)(i % 2);
                var body = (byte)((i + 1) % 3);
                var outfit = (byte)((i * 2 + 1) % 6);
                var hair = (byte)((i + 1) % 3);
                var hairColor = (byte)((i * 2 + 2) % HairPalette.Colors.Length);
                var skin = (byte)(i % CharacterAppearance.SkinCount);
                var colour = (byte)((i * 3 + 2) % CharacterAppearance.PaletteSize);
                var accessory = (byte)(i % 4);
                _looks[i] = new CharacterAppearance(gender, body, outfit, hair, hairColor, skin, colour, accessory);
                _names[i] = $"Bandmate {i + 1}";
            }
            _looksInit = true;
        }
        if (refreshSaved && !_lookEdited[0])
        {
            CharacterAppearance saved = _host.SavedAppearance;
            _looks[0] = saved.IsValid ? saved : new CharacterAppearance(0, 0, 1, 0, 0, 0, 0, 0);
            _names[0] = string.IsNullOrWhiteSpace(_host.SavedName) ? "Player 1" : _host.SavedName;
        }
    }

    private CharacterAppearance LookFor(int i) => _looks[Mathf.Clamp(i, 0, 5)];

    private string PerformerName(int i)
    {
        var n = _names[Mathf.Clamp(i, 0, 5)];
        return string.IsNullOrWhiteSpace(n) ? (i == 0 ? "Player 1" : $"Performer {i + 1}") : n;
    }

    // ---- style helpers ----------------------------------------------------

    private Label Kicker(string text)
    {
        var l = new Label { Text = text };
        l.AddThemeFontOverride("font", _label);
        l.AddThemeFontSizeOverride("font_size", 12);
        l.AddThemeColorOverride("font_color", _amber);
        return l;
    }

    private Label TypeLabel(string text, int size, Color color)
    {
        var l = new Label { Text = text };
        l.AddThemeFontOverride("font", _type);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private Label BodyLabel(string text, int size, Color color)
    {
        var l = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontOverride("font", _sans);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private Label RowLabel(string text)
    {
        var l = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontOverride("font", _label);
        l.AddThemeFontSizeOverride("font_size", 12);
        l.AddThemeColorOverride("font_color", _dusk);
        return l;
    }

    private static Control Spacer(int h) => new Control { CustomMinimumSize = new Vector2(0, h), MouseFilter = Control.MouseFilterEnum.Ignore };

    private static Control FullRect(Control c)
    {
        c.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return c;
    }

    private void Divider(VBoxContainer parent) =>
        parent.AddChild(new ColorRect { Color = _hairline, CustomMinimumSize = new Vector2(0, 1) });

    private HBoxContainer InlineRow(string title, Control control)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        Label label = RowLabel(title);
        label.CustomMinimumSize = new Vector2(92, 0);
        row.AddChild(label);
        control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(control);
        return row;
    }

    private VBoxContainer Labeled(string title, Control control)
    {
        var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 2);
        col.AddChild(RowLabel(title));
        control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        col.AddChild(control);
        return col;
    }

    private Button[] PillButtons(string[] labels, int selected, Action<int> onPick, out HBoxContainer row, int fontSize = 12, int padding = 6, int separation = 4)
    {
        row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", separation);
        var group = new ButtonGroup();
        var buttons = new Button[labels.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            var idx = i;
            var b = new Button
            {
                Text = labels[i].ToUpperInvariant(),
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = idx == selected,
                CustomMinimumSize = new Vector2(0, 32),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                FocusMode = Control.FocusModeEnum.All,
            };
            StylePillButton(b, fontSize, padding);
            b.Pressed += () => onPick(idx);
            row.AddChild(b);
            buttons[i] = b;
        }
        return buttons;
    }

    private Button MakeBigButton(string text, bool primary)
    {
        var b = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 68),
            FocusMode = Control.FocusModeEnum.All,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        if (primary)
        {
            StylePrimaryButton(b);
            b.AddThemeFontSizeOverride("font_size", 20);
        }
        else
        {
            StylePillButton(b, 20, 14);
        }
        return b;
    }

    private void StyleField(LineEdit edit)
    {
        var normal = new StyleBoxFlat
        {
            BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.03f),
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
        };
        normal.CornerRadiusTopLeft = 2; normal.CornerRadiusTopRight = 2;
        normal.CornerRadiusBottomLeft = 2; normal.CornerRadiusBottomRight = 2;
        normal.SetBorderWidthAll(1);
        normal.BorderColor = _hairline;
        var focus = (StyleBoxFlat)normal.Duplicate();
        focus.BorderColor = _amber;
        edit.AddThemeStyleboxOverride("normal", normal);
        edit.AddThemeStyleboxOverride("focus", focus);
        edit.AddThemeFontOverride("font", _sans);
        edit.AddThemeColorOverride("font_color", _bone);
        edit.AddThemeColorOverride("font_placeholder_color", _dusk);
        edit.AddThemeColorOverride("caret_color", _amber);
        edit.AddThemeColorOverride("selection_color", new Color(_amber.R, _amber.G, _amber.B, 0.35f));
    }

    private void StylePrimaryButton(Button b)
    {
        var normal = new StyleBoxFlat { BgColor = _amber, ContentMarginLeft = 18, ContentMarginRight = 18 };
        normal.CornerRadiusTopLeft = 2; normal.CornerRadiusTopRight = 2;
        normal.CornerRadiusBottomLeft = 2; normal.CornerRadiusBottomRight = 2;
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = _teal;
        var focus = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = _teal };
        focus.CornerRadiusTopLeft = 2; focus.CornerRadiusTopRight = 2;
        focus.CornerRadiusBottomLeft = 2; focus.CornerRadiusBottomRight = 2;
        focus.SetBorderWidthAll(2);
        var disabled = (StyleBoxFlat)normal.Duplicate();
        disabled.BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.08f);
        disabled.BorderColor = _hairline;
        disabled.SetBorderWidthAll(1);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", hover);
        b.AddThemeStyleboxOverride("focus", focus);
        b.AddThemeStyleboxOverride("disabled", disabled);
        b.AddThemeColorOverride("font_color", _ink);
        b.AddThemeColorOverride("font_hover_color", _ink);
        b.AddThemeColorOverride("font_pressed_color", _ink);
        b.AddThemeColorOverride("font_focus_color", _ink);
        b.AddThemeColorOverride("font_disabled_color", _dusk);
    }

    private void StylePillButton(Button b, int fontSize = 15, int padding = 12)
    {
        var normal = new StyleBoxFlat
        {
            BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.03f),
            ContentMarginLeft = padding,
            ContentMarginRight = padding,
        };
        normal.CornerRadiusTopLeft = 2; normal.CornerRadiusTopRight = 2;
        normal.CornerRadiusBottomLeft = 2; normal.CornerRadiusBottomRight = 2;
        normal.SetBorderWidthAll(1);
        normal.BorderColor = _hairline;
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.07f);
        hover.BorderColor = _amber;
        var focus = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = _teal };
        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = _amber;
        pressed.BorderColor = _amber;
        focus.CornerRadiusTopLeft = 2; focus.CornerRadiusTopRight = 2;
        focus.CornerRadiusBottomLeft = 2; focus.CornerRadiusBottomRight = 2;
        focus.SetBorderWidthAll(2);
        var disabled = (StyleBoxFlat)normal.Duplicate();
        disabled.BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.02f);
        disabled.BorderColor = new Color(_bone.R, _bone.G, _bone.B, 0.08f);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("focus", focus);
        b.AddThemeStyleboxOverride("disabled", disabled);
        b.AddThemeFontOverride("font", _sans);
        b.AddThemeFontSizeOverride("font_size", fontSize);
        b.AddThemeColorOverride("font_color", _bone);
        b.AddThemeColorOverride("font_hover_color", _bone);
        b.AddThemeColorOverride("font_pressed_color", _ink);
        b.AddThemeColorOverride("font_focus_color", _bone);
        b.AddThemeColorOverride("font_disabled_color", _dusk);
    }

    private void StyleOutlineAmberButton(Button b)
    {
        var normal = new StyleBoxFlat
        {
            BgColor = new Color(_amber.R, _amber.G, _amber.B, 0f),
            BorderColor = _amber,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
        };
        normal.SetBorderWidthAll(2);
        normal.CornerRadiusTopLeft = 3; normal.CornerRadiusTopRight = 3;
        normal.CornerRadiusBottomLeft = 3; normal.CornerRadiusBottomRight = 3;
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = _amber;
        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = new Color(_amber.R, _amber.G, _amber.B, 0.8f);
        var focus = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = _teal };
        focus.SetBorderWidthAll(2);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("focus", focus);
        b.AddThemeFontOverride("font", _sans);
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeColorOverride("font_color", _amber);
        b.AddThemeColorOverride("font_hover_color", _ink);
        b.AddThemeColorOverride("font_pressed_color", _ink);
        b.AddThemeColorOverride("font_focus_color", _amber);
    }

    private void StyleGhostButton(Button b)
    {
        var empty = new StyleBoxEmpty();
        var hover = new StyleBoxFlat { BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.06f) };
        hover.CornerRadiusTopLeft = 3; hover.CornerRadiusTopRight = 3;
        hover.CornerRadiusBottomLeft = 3; hover.CornerRadiusBottomRight = 3;
        var focus = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = _teal };
        focus.SetBorderWidthAll(2);
        b.AddThemeStyleboxOverride("normal", empty);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", hover);
        b.AddThemeStyleboxOverride("focus", focus);
        b.AddThemeFontOverride("font", _sans);
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeColorOverride("font_color", new Color(_bone.R, _bone.G, _bone.B, 0.62f));
        b.AddThemeColorOverride("font_hover_color", _bone);
        b.AddThemeColorOverride("font_pressed_color", _bone);
        b.AddThemeColorOverride("font_focus_color", _bone);
    }
}

using System;
using System.Collections.Generic;
using Godot;
using FileAccess = Godot.FileAccess;

/// <summary>User settings persisted to user://settings.json (the schema from the swarm prompt).</summary>
public sealed class SettingsData
{
    public const string Path = "user://settings.json";

    public string Resolution = "1280x800";
    public bool Fullscreen;
    public bool Borderless;
    public bool Vsync = true;
    public string Quality = "medium";
    public string OutputDevice = "";
    public string InputDevice = "";
    public float MasterDb;
    public float ShowDb;
    public float VoiceDb;
    public float ChatDb;
    public float MicGainDb;
    public string PttKey = "T";
    public float VoiceRadiusM = 20f;
    public float MouseSensitivity = 0.5f;
    public bool InvertY;
    public float WalkSpeed = 4f;

    public static SettingsData Current { get; private set; } = new();

    public static SettingsData Load()
    {
        var data = new SettingsData();
        if (FileAccess.FileExists(Path))
        {
            using var f = FileAccess.Open(Path, FileAccess.ModeFlags.Read);
            if (f != null)
            {
                Variant parsed = Json.ParseString(f.GetAsText());
                if (parsed.VariantType == Variant.Type.Dictionary)
                {
                    Godot.Collections.Dictionary d = parsed.AsGodotDictionary();
                    Godot.Collections.Dictionary display = Sub(d, "display");
                    Godot.Collections.Dictionary audio = Sub(d, "audio");
                    Godot.Collections.Dictionary controls = Sub(d, "controls");
                    data.Resolution = Str(display, "resolution", data.Resolution);
                    data.Fullscreen = Bool(display, "fullscreen", data.Fullscreen);
                    data.Borderless = Bool(display, "borderless", data.Borderless);
                    data.Vsync = Bool(display, "vsync", data.Vsync);
                    data.Quality = Str(display, "quality", data.Quality);
                    data.OutputDevice = Str(audio, "output_device", data.OutputDevice);
                    data.InputDevice = Str(audio, "input_device", data.InputDevice);
                    data.MasterDb = Num(audio, "master_db", data.MasterDb);
                    data.ShowDb = Num(audio, "show_db", data.ShowDb);
                    data.VoiceDb = Num(audio, "voice_db", data.VoiceDb);
                    data.ChatDb = Num(audio, "chat_db", data.ChatDb);
                    data.MicGainDb = Num(audio, "mic_gain_db", data.MicGainDb);
                    data.PttKey = Str(audio, "ptt_key", data.PttKey);
                    data.VoiceRadiusM = Num(audio, "voice_radius_m", data.VoiceRadiusM);
                    data.MouseSensitivity = Num(controls, "mouse_sensitivity", data.MouseSensitivity);
                    data.InvertY = Bool(controls, "invert_y", data.InvertY);
                    data.WalkSpeed = Num(controls, "walk_speed", data.WalkSpeed);
                }
            }
        }
        Current = data;
        return data;
    }

    private static Godot.Collections.Dictionary Sub(Godot.Collections.Dictionary d, string key) =>
        d.ContainsKey(key) && d[key].VariantType == Variant.Type.Dictionary
            ? d[key].AsGodotDictionary()
            : new Godot.Collections.Dictionary();

    private static string Str(Godot.Collections.Dictionary d, string key, string fallback) =>
        d.ContainsKey(key) && d[key].VariantType == Variant.Type.String ? d[key].AsString() : fallback;

    private static bool Bool(Godot.Collections.Dictionary d, string key, bool fallback) =>
        d.ContainsKey(key) && d[key].VariantType == Variant.Type.Bool ? d[key].AsBool() : fallback;

    private static float Num(Godot.Collections.Dictionary d, string key, float fallback) =>
        d.ContainsKey(key) && d[key].VariantType is Variant.Type.Float or Variant.Type.Int
            ? (float)d[key].AsDouble()
            : fallback;

    public void Save()
    {
        var d = new Godot.Collections.Dictionary
        {
            ["display"] = new Godot.Collections.Dictionary
            {
                ["resolution"] = Resolution,
                ["fullscreen"] = Fullscreen,
                ["borderless"] = Borderless,
                ["vsync"] = Vsync,
                ["quality"] = Quality,
            },
            ["audio"] = new Godot.Collections.Dictionary
            {
                ["output_device"] = OutputDevice,
                ["input_device"] = InputDevice,
                ["master_db"] = MasterDb,
                ["show_db"] = ShowDb,
                ["voice_db"] = VoiceDb,
                ["chat_db"] = ChatDb,
                ["mic_gain_db"] = MicGainDb,
                ["ptt_key"] = PttKey,
                ["voice_radius_m"] = VoiceRadiusM,
            },
            ["controls"] = new Godot.Collections.Dictionary
            {
                ["mouse_sensitivity"] = MouseSensitivity,
                ["invert_y"] = InvertY,
                ["walk_speed"] = WalkSpeed,
            },
        };
        using var f = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
        if (f != null) f.StoreString(Json.Stringify(d));
    }

    public static int EnsureBus(string name)
    {
        var idx = AudioServer.GetBusIndex(name);
        if (idx >= 0) return idx;
        AudioServer.AddBus();
        idx = AudioServer.BusCount - 1;
        AudioServer.SetBusName(idx, name);
        return idx;
    }

    /// Pushes volume settings onto the audio buses in real time.
    public void ApplyAudio()
    {
        var master = AudioServer.GetBusIndex("Master");
        if (master >= 0) AudioServer.SetBusVolumeDb(master, MasterDb);
        var show = EnsureBus("Music");
        AudioServer.SetBusVolumeDb(show, ShowDb);
        var voice = EnsureBus("Voice");
        AudioServer.SetBusVolumeDb(voice, VoiceDb);
        var chat = EnsureBus("Chat");
        AudioServer.SetBusVolumeDb(chat, ChatDb);
        EnsureBus("CovMic");
        if (!string.IsNullOrEmpty(OutputDevice))
            AudioServer.SetOutputDevice(OutputDevice);
        if (!string.IsNullOrEmpty(InputDevice))
            AudioServer.SetInputDevice(InputDevice);
    }

    public void ApplyDisplay()
    {
        if (Fullscreen)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
        }
        else
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, Borderless);
            var parts = Resolution.Split('x');
            if (parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h))
                DisplayServer.WindowSetSize(new Vector2I(w, h));
        }
        DisplayServer.WindowSetVsyncMode(Vsync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
    }
}

/// <summary>Settings overlay: Display / Audio / Network / Controls. House Lights palette.</summary>
public partial class SettingsScreen : Control
{
    private readonly Color _ink = new("#0F211C");
    private readonly Color _panel = new("#17332B");
    private readonly Color _bone = new("#F2E9D8");
    private readonly Color _amber = new("#F47049");
    private readonly Color _teal = new("#8FC7E8");
    private readonly Color _dusk = new("#9FB5A9");
    private readonly Color _hairline = new("#355F50");
    private readonly FontFile _sans = GD.Load<FontFile>("res://assets/fonts/FiraSans-Regular.ttf");
    private readonly FontFile _label = GD.Load<FontFile>("res://assets/fonts/FiraSans-SemiBold.ttf");

    private StageController? _stage;
    private NetAudio? _net;
    private VBoxContainer _body = null!;
    private Label _netInfo = null!;
    private Label _micMeter = null!;
    private Button _pttBtn = null!;
    private bool _capturingKey;
    private bool _built;

    public bool CapturingKey => _capturingKey;

    public void Init(StageController stage, NetAudio net)
    {
        _stage = stage;
        _net = net;
        if (_built) return;
        _built = true;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var backdrop = new ColorRect { Color = new Color(_ink.R, _ink.G, _ink.B, 1f), MouseFilter = MouseFilterEnum.Stop };
        AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var col = new VBoxContainer { CustomMinimumSize = new Vector2(760, 0) };
        col.AddThemeConstantOverride("separation", 12);
        center.AddChild(col);

        var head = new HBoxContainer();
        col.AddChild(head);
        head.AddChild(Title("SETTINGS", 34, _bone));
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var close = new Button { Text = "CLOSE" };
        StyleButton(close);
        close.Pressed += CloseOverlay;
        head.AddChild(close);
        col.AddChild(new ColorRect { Color = _hairline, CustomMinimumSize = new Vector2(0, 1) });

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 520),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        col.AddChild(scroll);
        _body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _body.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(_body);
        BuildSections();
        Visible = false;
    }

    public void Open()
    {
        if (!_built) return;
        RefreshDynamic();
        Visible = true;
        _capturingKey = false;
    }

    public void CloseOverlay()
    {
        _capturingKey = false;
        Visible = false;
        _stage?.OnSettingsClosed();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (_net != null)
            _micMeter.Text = $"MIC LEVEL  {new string('|', Mathf.Clamp((int)(_net.MicLevel * 24f), 0, 24)).PadRight(24, '.')}";
        RefreshNetInfo();
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || !_capturingKey) return;
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            SettingsData s = SettingsData.Current;
            s.PttKey = key.Keycode.ToString();
            s.Save();
            _capturingKey = false;
            _pttBtn.Text = $"PTT KEY  ·  {s.PttKey.ToUpperInvariant()}";
            GetViewport().SetInputAsHandled();
        }
    }

    private void Apply(SettingsData s)
    {
        s.Save();
        s.ApplyAudio();
        CovNet.SetVoiceRadius(s.VoiceRadiusM);
        HeadLightsApply?.Invoke();
    }

    private void ApplyDisplaySettings(SettingsData s)
    {
        s.Save();
        s.ApplyDisplay();
    }

    public Action? HeadLightsApply;

    private void BuildSections()
    {
        SettingsData s = SettingsData.Current;

        Section("DISPLAY");
        Option("RESOLUTION", ResolutionOptions(s.Resolution), s.Resolution, v => { s.Resolution = v; ApplyDisplaySettings(s); });
        Toggle("FULLSCREEN", s.Fullscreen, v => { s.Fullscreen = v; s.Borderless = false; ApplyDisplaySettings(s); });
        Toggle("BORDERLESS", s.Borderless, v => { s.Borderless = v; s.Fullscreen = false; ApplyDisplaySettings(s); });
        Toggle("V-SYNC", s.Vsync, v => { s.Vsync = v; ApplyDisplaySettings(s); });
        Option("QUALITY", new[] { "low", "medium", "high" }, s.Quality, v =>
        {
            s.Quality = v;
            Apply(s);
            _stage?.ApplyQualityPreset(v);
        });

        Section("AUDIO");
        Option("OUTPUT DEVICE", Prepend("Default", AudioServer.GetOutputDeviceList()), s.OutputDevice, v => { s.OutputDevice = v == "Default" ? "" : v; Apply(s); }, noneLabel: "Default");
        Option("INPUT DEVICE", Prepend("Default", AudioServer.GetInputDeviceList()), s.InputDevice, v => { s.InputDevice = v == "Default" ? "" : v; Apply(s); }, noneLabel: "Default");
        Slider("MASTER VOLUME", -40f, 6f, 0.5f, s.MasterDb, v => { s.MasterDb = v; Apply(s); });
        Slider("SHOW VOLUME", -40f, 6f, 0.5f, s.ShowDb, v => { s.ShowDb = v; Apply(s); });
        Slider("VOICE VOLUME", -40f, 6f, 0.5f, s.VoiceDb, v => { s.VoiceDb = v; Apply(s); });
        Slider("CHAT VOLUME", -40f, 6f, 0.5f, s.ChatDb, v => { s.ChatDb = v; Apply(s); });
        Slider("MIC GAIN", -20f, 20f, 0.5f, s.MicGainDb, v => { s.MicGainDb = v; Apply(s); });
        _micMeter = Body("MIC LEVEL  ........................");
        _body.AddChild(_micMeter);
        _pttBtn = new Button { Text = $"PTT KEY  ·  {s.PttKey.ToUpperInvariant()}", CustomMinimumSize = new Vector2(0, 36) };
        StyleButton(_pttBtn);
        _pttBtn.Pressed += () =>
        {
            _capturingKey = true;
            _pttBtn.Text = "PRESS A KEY...";
        };
        _body.AddChild(_pttBtn);
        Slider("VOICE RADIUS (M)", 5f, 60f, 1f, s.VoiceRadiusM, v => { s.VoiceRadiusM = v; Apply(s); });

        Section("NETWORK");
        _netInfo = Body("", 13, _dusk);
        _body.AddChild(_netInfo);
        var netRow = new HBoxContainer();
        netRow.AddThemeConstantOverride("separation", 8);
        _body.AddChild(netRow);
        var copy = new Button { Text = "COPY SHOW CODE" };
        StyleButton(copy);
        copy.Pressed += () =>
        {
            var ticket = _stage?.ActiveTicket ?? "";
            if (ticket.Length > 0) DisplayServer.ClipboardSet(ticket);
        };
        netRow.AddChild(copy);
        var disconnect = new Button { Text = "DISCONNECT" };
        StyleButton(disconnect);
        disconnect.Pressed += () => _stage?.DisconnectShow();
        netRow.AddChild(disconnect);

        Section("CONTROLS");
        Toggle("INVERT MOUSE LOOK", s.InvertY, v => { s.InvertY = v; Apply(s); });
        Slider("MOUSE SENSITIVITY", 0.1f, 2f, 0.05f, s.MouseSensitivity, v => { s.MouseSensitivity = v; Apply(s); });
        Slider("WALK SPEED", 2f, 8f, 0.5f, s.WalkSpeed, v => { s.WalkSpeed = v; Apply(s); });
    }

    private static string[] Prepend(string first, string[] rest)
    {
        var list = new List<string> { first };
        foreach (var r in rest)
            if (!string.IsNullOrWhiteSpace(r) && r != first) list.Add(r);
        return list.ToArray();
    }

    private static string[] ResolutionOptions(string current)
    {
        var opts = new List<string> { "1280x800", "1600x900", "1920x1080", "2560x1440" };
        Vector2I screen = DisplayServer.ScreenGetSize();
        var native = $"{screen.X}x{screen.Y}";
        if (!opts.Contains(native)) opts.Insert(0, native);
        if (!opts.Contains(current)) opts.Insert(0, current);
        return opts.ToArray();
    }

    private void Section(string title)
    {
        Label l = Title(title, 13, _teal);
        l.AddThemeConstantOverride("outline_size", 0);
        _body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        _body.AddChild(l);
        _body.AddChild(new ColorRect { Color = new Color(_hairline.R, _hairline.G, _hairline.B, 0.6f), CustomMinimumSize = new Vector2(0, 1) });
    }

    private void Slider(string title, float min, float max, float step, float value, Action<float> onChanged)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        _body.AddChild(row);
        Label label = Body(title, 12, _dusk);
        label.CustomMinimumSize = new Vector2(210, 0);
        row.AddChild(label);
        Label valLabel = Body(step < 1f ? value.ToString("0.00") : value.ToString("0"), 12, _bone);
        valLabel.CustomMinimumSize = new Vector2(64, 0);
        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 24),
        };
        slider.ValueChanged += v =>
        {
            valLabel.Text = step < 1f ? v.ToString("0.00") : v.ToString("0");
            onChanged((float)v);
        };
        row.AddChild(slider);
        row.AddChild(valLabel);
    }

    private void Toggle(string title, bool value, Action<bool> onChanged)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        _body.AddChild(row);
        Label label = Body(title, 12, _dusk);
        label.CustomMinimumSize = new Vector2(210, 0);
        row.AddChild(label);
        var check = new CheckButton { ButtonPressed = value };
        check.Toggled += v => onChanged(v);
        row.AddChild(check);
    }

    private void Option(string title, string[] options, string value, Action<string> onChanged, string? noneLabel = null)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        _body.AddChild(row);
        Label label = Body(title, 12, _dusk);
        label.CustomMinimumSize = new Vector2(210, 0);
        row.AddChild(label);
        var opt = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 34) };
        var selected = -1;
        for (var i = 0; i < options.Length; i++)
        {
            opt.AddItem(options[i]);
            if (options[i] == value || (string.IsNullOrEmpty(value) && options[i] == (noneLabel ?? ""))) selected = i;
        }
        if (selected >= 0) opt.Selected = selected;
        opt.ItemSelected += idx =>
        {
            var v = options[(int)idx];
            onChanged(v == (noneLabel ?? "") ? "" : v);
        };
        row.AddChild(opt);
    }

    private void RefreshDynamic() => RefreshNetInfo();

    private void RefreshNetInfo()
    {
        if (_netInfo == null || _stage == null) return;
        var status = CovNet.Status();
        var node = "";
        var peers = 0;
        if (!string.IsNullOrEmpty(status))
        {
            Variant parsed = Json.ParseString(status);
            if (parsed.VariantType == Variant.Type.Dictionary)
            {
                Godot.Collections.Dictionary d = parsed.AsGodotDictionary();
                if (d.ContainsKey("me")) node = d["me"].AsString();
                if (d.ContainsKey("peers")) peers = d["peers"].AsInt32();
            }
        }
        var ticket = _stage.ActiveTicket;
        _netInfo.Text =
            $"NODE  {Trunc(node, 16)}\n" +
            $"PEERS  {Mathf.Max(peers, CovNet.PeerCount())}\n" +
            $"SHOW CODE  {(ticket.Length > 0 ? Trunc(ticket, 32) + "  (HOST)" : "not hosting")}";
    }

    private static string Trunc(string s, int n) => s.Length <= n ? s : s[..n] + "…";

    private Label Title(string text, int size, Color color)
    {
        var l = new Label { Text = text };
        l.AddThemeFontOverride("font", _label);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private Label Body(string text, int size = 13, Color? color = null)
    {
        var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        l.AddThemeFontOverride("font", _sans);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? _bone);
        return l;
    }

    private void StyleButton(Button b)
    {
        var normal = new StyleBoxFlat { BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.03f), ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8 };
        normal.SetBorderWidthAll(1);
        normal.BorderColor = _hairline;
        normal.CornerRadiusTopLeft = 2; normal.CornerRadiusTopRight = 2;
        normal.CornerRadiusBottomLeft = 2; normal.CornerRadiusBottomRight = 2;
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.07f);
        hover.BorderColor = _amber;
        var focus = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = _teal };
        focus.SetBorderWidthAll(2);
        focus.CornerRadiusTopLeft = 2; focus.CornerRadiusTopRight = 2;
        focus.CornerRadiusBottomLeft = 2; focus.CornerRadiusBottomRight = 2;
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", hover);
        b.AddThemeStyleboxOverride("focus", focus);
        b.AddThemeFontOverride("font", _label);
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeColorOverride("font_color", _bone);
        b.AddThemeColorOverride("font_hover_color", _amber);
        b.AddThemeColorOverride("font_pressed_color", _amber);
        b.AddThemeColorOverride("font_focus_color", _bone);
    }
}

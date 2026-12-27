using System;
using System.Collections.Generic;
using Godot;

public partial class CharacterCustomizer : Node3D
{
    // ---- state ------------------------------------------------------------
    private Node3D? _characterRoot;
    private Node3D? _character;
    private CanvasLayer _uiLayer = null!;
    private Label _wordLabel = null!;
    private VBoxContainer _performerSection = null!;
    private Godot.Environment _env = null!;
    private bool _platformMode;
    private MeshInstance3D? _disc;
    private DirectionalLight3D _keyLight = null!;
    private DirectionalLight3D _fillLight = null!;
    private DirectionalLight3D _rimLight = null!;
    private readonly Dictionary<string, MeshInstance3D> _meshes = new();

    private PlayerIdentity _identity = new();

    private string _gender = "male";
    private string _body = "thin";
    private int _outfit = 1;
    private int _hair;
    private int _hairColor;
    private int _skin;
    private int _jaw = CharacterAppearance.FaceNeutral;
    private int _chin = CharacterAppearance.FaceNeutral;
    private int _cheeks = CharacterAppearance.FaceNeutral;
    private int _noseWidth = CharacterAppearance.FaceNeutral;
    private int _noseLength = CharacterAppearance.FaceNeutral;
    private int _lips = CharacterAppearance.FaceNeutral;
    private Color _clothColor = Colors.White;

    private static readonly Color[] ClothPalette =
    {
        new("#f4f1ea"), new("#2b2b30"), new("#b4532a"),
        new("#2f4a7a"), new("#5c7a5a"), new("#c9a97a"),
        new("#7a3040"), new("#6b3f6b"), new("#2e6f6c"), new("#e0a23c"),
    };

    private static readonly string[] Skins = { "Fair", "Olive", "Medium", "Dark" };
    private static readonly string[] SkinFiles = { "fair", "olive", "medium", "dark" };
    private static readonly string[] HairsMale = { "Short", "Parted", "Swept", "Long" };
    private static readonly string[] HairsFemale = { "Long", "Ponytail", "Bob" };
    private static readonly string[] AccessoryNames = { "None", "Glasses", "Shades", "Headphones" };
    private static readonly string[] AccessoryFiles = { "", "Glasses", "Sunglasses", "Headphones" };

    private readonly Color _ink = new("#0F211C");
    private readonly Color _black = new("#17332B");
    private readonly Color _bone = new("#F2E9D8");
    private readonly Color _amber = new("#F47049");
    private readonly Color _teal = new("#8FC7E8");
    private readonly Color _dusk = new("#9FB5A9");
    private readonly Color _hairline = new("#355F50");

    private FontFile _sans, _type, _label;
    private Camera3D? _cam;

    private Button[] _genderBtns, _bodyBtns, _outfitBtns, _accessoryBtns, _hairBtns, _hairColorBtns, _skinBtns, _instrumentBtns, _micBtns, _instColourBtns;
    private HSlider[] _faceSliders = Array.Empty<HSlider>();
    private Label[] _faceValueLabels = Array.Empty<Label>();
    private VBoxContainer _bodySection = null!, _guitarStyleHost = null!, _bassStyleHost = null!;
    private VBoxContainer _playStyleSection = null!, _playStyleHost = null!;
    private Button[] _guitarStyleBtns = Array.Empty<Button>(), _bassStyleBtns = Array.Empty<Button>(), _playStyleBtns = Array.Empty<Button>();
    private Button[]? _clothBtns;
    private InstrumentPerformance _performance = null!;
    private int _instrument;
    private int _instrumentStyle;
    private bool _electricLead;
    private int _mic;
    private int _instColour;
    private int _accessory;
    private Skeleton3D? _skeleton;
    private int _headBone = -1;
    private readonly List<(Node3D Node, Transform3D Local)> _accessoryNodes = new();
    private readonly Color[] _instSwatchColors = new Color[6];
    private static readonly string[] InstrumentNames = { "SINGER", "ELECTRIC", "ACOUSTIC", "BASS", "DRUMS", "KEYS", "DJ" };
    private static readonly string[] MicNames = { "NO MIC", "MIC" };
    private LineEdit? _nameEdit;
    private string _playerName = "Player 1";
    private Label _summary, _saveStatus;
    private Button _saveButton = null!;
    private bool _performerEdit;
    private bool _viewerPresentation;
    private int _savedViewerInstrument = -1;
    private int _savedViewerMic;
    private int _savedEditInstrument = -1;
    private int _savedEditStyle, _savedEditMic, _savedEditColour;
    private bool _savedEditLead;

    private bool _dragging;
    private float _yaw = 0.35f;
    private float _autoSpin = 0.08f;

    // ---- bootstrap --------------------------------------------------------

    public override void _Ready()
    {
        _sans = GD.Load<FontFile>("res://assets/fonts/FiraSans-Regular.ttf");
        _type = GD.Load<FontFile>("res://assets/fonts/AlfaSlabOne-Regular.ttf");
        _label = GD.Load<FontFile>("res://assets/fonts/FiraSans-SemiBold.ttf");

        _identity = PlayerIdentity.Load();
        ApplyIdentity();

        RefreshInstrumentSwatches();
        BuildEnvironment();
        BuildUi();
        LoadCharacter();
        ApplyAll();
        RefreshUi();
        FrameCustomizer();
        if (_instrument == 0 && _mic == 0) SelectMic(1);
        var stage = new StageController(this) { Name = "StageController" };
        AddChild(stage);
    }

    // ---- 3D ---------------------------------------------------------------

    private void BuildEnvironment()
    {
        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = _ink,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.45f, 0.58f, 0.58f),
            AmbientLightEnergy = 0.28f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.0f,
            TonemapWhite = 6f,
        };
        AddChild(new WorldEnvironment { Environment = _env });

        _keyLight = new DirectionalLight3D
        {
            LightEnergy = 1.2f,
            LightColor = new Color(1f, 0.82f, 0.58f),
            ShadowEnabled = true,
            ShadowBias = 0.25f,
            ShadowNormalBias = 3.5f,
        };
        _keyLight.RotationDegrees = new Vector3(-32, 28, 0);
        AddChild(_keyLight);

        _fillLight = new DirectionalLight3D
        {
            LightEnergy = 0.45f,
            LightColor = new Color(0.35f, 0.72f, 0.75f),
        };
        _fillLight.RotationDegrees = new Vector3(-12, -40, 0);
        AddChild(_fillLight);

        _rimLight = new DirectionalLight3D
        {
            LightEnergy = 0.5f,
            LightColor = new Color(0.45f, 0.9f, 0.85f),
        };
        _rimLight.RotationDegrees = new Vector3(-22, 168, 0);
        AddChild(_rimLight);

        _cam = new Camera3D { Fov = 32f };
        AddChild(_cam);

        _disc = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = 0.74f,
                BottomRadius = 0.8f,
                Height = 0.04f,
                RadialSegments = 64,
            },
            Position = new Vector3(0f, -0.02f, 0f),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.012f, 0.016f, 0.016f),
                Roughness = 1f,
                Metallic = 0f,
            },
        };
        AddChild(_disc);

        _characterRoot = new Node3D();
        AddChild(_characterRoot);
        _performance = new InstrumentPerformance(_characterRoot);
        _performance.SetInstrumentColor(_instColour);
    }

    private void RefreshInstrumentSwatches()
    {
        for (var i = 0; i < _instSwatchColors.Length; i++)
            _instSwatchColors[i] = InstrumentTint.Swatch(_instrument, i);
    }

    private Vector2 _lastViewSize;

    private void FrameCustomizer()
    {
        Vector2 view = GetViewport().GetVisibleRect().Size;
        _lastViewSize = view;
        var aspect = view.X / Mathf.Max(view.Y, 1f);
        var tanV = Mathf.Tan(Mathf.DegToRad(_cam.Fov * 0.5f));
        var tanH = tanV * aspect;
        var panel = 452f / Mathf.Max(view.X, 1f);
        var drums = _instrument == 4;
        var centerX = drums ? 0f : 0.22f;
        var targetY = drums ? 0.74f : 0.86f;
        var halfW = drums ? 0.86f : 0.80f;
        var halfH = drums ? 0.82f : 1.0f;
        var dist = Mathf.Max(halfH / tanV, halfW / ((1f - panel) * tanH)) * 1.04f;
        var lookX = centerX - panel * tanH * dist;
        _cam.Position = new Vector3(lookX, targetY + 0.16f, dist);
        _cam.LookAt(new Vector3(lookX, targetY, 0f));
    }

    // ---- UI ---------------------------------------------------------------

    private void BuildUi()
    {
        var layer = new CanvasLayer();
        _uiLayer = layer;
        AddChild(layer);

        var root = new Control { MouseFilter = Control.MouseFilterEnum.Pass };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(root);

        // solid sidebar panel with a hairline edge
        var panel = new ColorRect
        {
            Color = new Color(_black.R, _black.G, _black.B, 0.98f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        panel.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        panel.OffsetRight = 452;
        root.AddChild(panel);

        var edge = new ColorRect { Color = _hairline, MouseFilter = Control.MouseFilterEnum.Ignore };
        edge.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        edge.OffsetLeft = 452;
        edge.OffsetRight = 453;
        root.AddChild(edge);

        var vbox = new VBoxContainer();
        vbox.Theme = new Theme { DefaultFont = _sans, DefaultFontSize = 13 };
        vbox.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        // The panel is 452 wide: 18 of gutter on each side centres the content
        // in the background. OffsetLeft must not be 0 - anchored at the edge the
        // label glyphs are clipped and the sidebar reads as pushed off-screen.
        vbox.OffsetLeft = 18;
        vbox.OffsetRight = 434;
        vbox.OffsetTop = 40;
        vbox.OffsetBottom = -34;
        vbox.AddThemeConstantOverride("separation", 4);
        root.AddChild(vbox);

        var kicker = new Label { Text = "CHANGE OF VENUE" };
        kicker.AddThemeFontOverride("font", _label);
        kicker.AddThemeFontSizeOverride("font_size", 12);
        kicker.AddThemeColorOverride("font_color", _teal);
        vbox.AddChild(kicker);

        _wordLabel = new Label { Text = "CHARACTER CUSTOMIZER" };
        _wordLabel.AddThemeFontOverride("font", _type);
        _wordLabel.AddThemeFontSizeOverride("font_size", 24);
        _wordLabel.AddThemeColorOverride("font_color", _bone);
        vbox.AddChild(_wordLabel);
        vbox.AddChild(Spacer(4));

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true,
        };
        vbox.AddChild(scroll);
        VScrollBar scrollBar = scroll.GetVScrollBar();
        scrollBar.CustomMinimumSize = new Vector2(8, 0);
        var track = new StyleBoxFlat { BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.04f) };
        var grabber = new StyleBoxFlat { BgColor = _hairline, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };
        scrollBar.AddThemeStyleboxOverride("scroll", track);
        scrollBar.AddThemeStyleboxOverride("grabber", grabber);
        scrollBar.AddThemeStyleboxOverride("grabber_highlight", grabber);
        scrollBar.AddThemeStyleboxOverride("grabber_pressed", grabber);

        var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(body);

        _nameEdit = new LineEdit
        {
            Text = _playerName,
            MaxLength = 18,
            SelectAllOnFocus = !DisplayServer.IsTouchscreenAvailable(),
            CustomMinimumSize = new Vector2(0, 38),
        };
        StyleField(_nameEdit);
        _nameEdit.AddThemeFontSizeOverride("font_size", 15);
        _nameEdit.TextChanged += text => _playerName = text;
        _nameEdit.TextSubmitted += _ => ConfirmIdentity();
        body.AddChild(InlineRow("NAME", _nameEdit));
        Divider(body);

        var identity = new HBoxContainer();
        identity.AddThemeConstantOverride("separation", 12);
        identity.AddChild(PillColumn("GENDER", new[] { "MALE", "FEMALE" }, 0, i =>
        {
            _gender = i == 0 ? "male" : "female";
            _outfit = 1;
            LoadCharacter();
            ApplyAll();
            RefreshUi();
        }, out _genderBtns));
        identity.AddChild(PillColumn("BODY", new[] { "THIN", "BUILT", "BIG" }, 0, i =>
        {
            _body = i == 0 ? "thin" : i == 1 ? "built" : "big";
            LoadCharacter();
            ApplyAll();
            RefreshUi();
        }, out _bodyBtns));
        body.AddChild(identity);
        Divider(body);

        VBoxContainer outfitGrid = PillGrid(
            _gender == "male" ? OutfitCatalog.Male : OutfitCatalog.Female, _outfit, i =>
            {
                _outfit = i;
                ApplyAll();
                RefreshUi();
            }, 4, out _outfitBtns, 11, 4, 4);
        body.AddChild(InlineRow("OUTFIT", outfitGrid));
        Divider(body);

        body.AddChild(SwatchColumn("CLOTHES COLOUR", ClothPalette, ColourIndex(), i =>
        {
            _clothColor = ClothPalette[i];
            ApplyAll();
            RefreshUi();
        }, out _clothBtns));
        Divider(body);

        _accessoryBtns = PillRow(body, "ACCESSORY", AccessoryNames, _accessory, SelectAccessory);
        Divider(body);

        _hairBtns = PillRow(body, "HAIR", HairsMale, 0, i =>
        {
            _hair = i;
            ApplySelections();
            ApplyHairColor();
            RefreshUi();
        });
        Divider(body);

        var tones = new HBoxContainer();
        tones.AddThemeConstantOverride("separation", 12);
        tones.AddChild(SwatchColumn("HAIR COLOUR", HairPalette.Colors, 0, i =>
        {
            _hairColor = i;
            ApplyHairColor();
            RefreshUi();
        }, out _hairColorBtns));
        tones.AddChild(SwatchColumn("SKIN TONE", new[]
        {
            new Color("#e9c4a8"), new Color("#c8a776"), new Color("#c08a63"), new Color("#6f4a35"),
        }, 0, i =>
        {
            _skin = i;
            ApplySkin();
            RefreshUi();
        }, out _skinBtns));
        body.AddChild(tones);
        Divider(body);

        body.AddChild(RowLabel("FACE"));
        string[] faceNames = { "JAW", "CHIN", "CHEEKS", "NOSE WIDTH", "NOSE LENGTH", "LIPS" };
        string[] faceTips =
        {
            "Jaw width — narrow to wide",
            "Chin — short to long",
            "Cheeks — lean to full",
            "Nose width — narrow to wide",
            "Nose length — short to long",
            "Lips — thin to full",
        };
        int[] faceValues = { _jaw, _chin, _cheeks, _noseWidth, _noseLength, _lips };
        _faceSliders = new HSlider[faceNames.Length];
        _faceValueLabels = new Label[faceNames.Length];
        for (var i = 0; i < faceNames.Length; i++)
        {
            var idx = i;
            body.AddChild(SliderRow(faceNames[i], faceValues[i], value =>
            {
                SetFaceValue(idx, value);
                ApplyFace();
            }, out _faceSliders[i], out _faceValueLabels[i]));
            _faceSliders[i].TooltipText = faceTips[i];
        }
        Divider(body);

        _performerSection = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _performerSection.AddThemeConstantOverride("separation", 4);
        body.AddChild(_performerSection);

        _performerSection.AddChild(RowLabel("INSTRUMENT"));
        _performerSection.AddChild(PillGrid(InstrumentNames, 0, SelectInstrument, 4, out _instrumentBtns, 12, 6, 4));
        Divider(_performerSection);

        _bodySection = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _bodySection.AddThemeConstantOverride("separation", 2);
        _performerSection.AddChild(_bodySection);
        _bodySection.AddChild(RowLabel("BODY STYLE"));
        _guitarStyleHost = PillGrid(InstrumentCatalog.GuitarNames, 0, SelectInstrumentStyle, 4, out _guitarStyleBtns, 11, 4, 4);
        _guitarStyleHost.Visible = false;
        _bodySection.AddChild(_guitarStyleHost);
        _bassStyleHost = PillGrid(InstrumentCatalog.BassNames, 0, SelectInstrumentStyle, 4, out _bassStyleBtns, 11, 4, 4);
        _bassStyleHost.Visible = false;
        _bodySection.AddChild(_bassStyleHost);
        _playStyleSection = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _playStyleSection.AddThemeConstantOverride("separation", 2);
        _playStyleSection.AddChild(RowLabel("PLAYING STYLE"));
        _playStyleHost = PillGrid(new[] { "RHYTHM", "LEAD" }, 0, SelectElectricLead, 2, out _playStyleBtns, 11, 4, 4);
        _playStyleSection.AddChild(_playStyleHost);
        _playStyleSection.Visible = false;
        _bodySection.AddChild(_playStyleSection);
        Divider(_bodySection);

        _instrumentBtns[5].TooltipText = "Keyboard";
        _instrumentBtns[6].TooltipText = "Turntablist";
        _micBtns = PillRow(_performerSection, "MIC", MicNames, 0, SelectMic);
        Divider(_performerSection);

        VBoxContainer instColourCol = SwatchColumn("INSTRUMENT COLOUR", _instSwatchColors, _instColour, SelectInstrumentColour, out _instColourBtns);
        var colourNames = new[] { "Original", "Amber", "Teal", "Cherry", "Ivory", "Midnight" };
        for (var i = 0; i < _instColourBtns.Length; i++) _instColourBtns[i].TooltipText = colourNames[i];
        _performerSection.AddChild(instColourCol);

        var rndBtn = new Button
        {
            Text = "RANDOMISE",
            CustomMinimumSize = new Vector2(0, 36),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.All,
        };
        StylePillButton(rndBtn, 14, 10);
        rndBtn.Pressed += Randomise;
        vbox.AddChild(rndBtn);

        _saveButton = new Button
        {
            Text = "SAVE CHARACTER",
            CustomMinimumSize = new Vector2(0, 48),
            FocusMode = Control.FocusModeEnum.All,
        };
        StylePrimaryButton(_saveButton);
        _saveButton.AddThemeFontSizeOverride("font_size", 16);
        _saveButton.Pressed += ConfirmIdentity;
        vbox.AddChild(_saveButton);

        _summary = new Label { Text = "" };
        _summary.AddThemeFontSizeOverride("font_size", 12);
        _summary.AddThemeColorOverride("font_color", _dusk);
        vbox.AddChild(_summary);

        _saveStatus = new Label { Text = "" };
        _saveStatus.AddThemeFontSizeOverride("font_size", 12);
        _saveStatus.AddThemeColorOverride("font_color", _amber);
        vbox.AddChild(_saveStatus);

        var hint = new Label { Text = "DRAG TO ROTATE" };
        hint.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        hint.OffsetLeft = -220;
        hint.OffsetTop = -46;
        hint.OffsetRight = -52;
        hint.AddThemeFontSizeOverride("font_size", 12);
        hint.AddThemeColorOverride("font_color", _dusk);
        root.AddChild(hint);
    }

    private void ConfirmIdentity()
    {
        _playerName = _nameEdit.Text.Trim();
        if (_playerName.Length == 0)
        {
            _playerName = "Player 1";
            _nameEdit.Text = _playerName;
        }

        if (_performerEdit)
        {
            RefreshSummary();
            return;
        }

        _identity.Name = DisplayName();
        _identity.Appearance = CurrentAppearance();
        _identity.Save();
        _saveStatus.Text = "SAVED";
    }

    private string DisplayName() =>
        string.IsNullOrWhiteSpace(_playerName) ? "Player 1" : _playerName.Trim();

    private void ApplyIdentity()
    {
        CharacterAppearance appearance = _identity.Appearance.IsValid ? _identity.Appearance : new CharacterAppearance(0, 0, 1, 0, 0, 0, 0, 0);
        ApplyAppearance(appearance, string.IsNullOrWhiteSpace(_identity.Name) ? "Player 1" : _identity.Name.Trim());
    }

    private void ApplyAppearance(CharacterAppearance appearance, string name)
    {
        _playerName = string.IsNullOrWhiteSpace(name) ? "Player 1" : name.Trim();
        _gender = appearance.Gender == 0 ? "male" : "female";
        _body = appearance.Body == 0 ? "thin" : appearance.Body == 1 ? "built" : "big";
        _outfit = Mathf.Clamp((int)appearance.Outfit, 0, (appearance.Gender == 0 ? OutfitCatalog.Male : OutfitCatalog.Female).Length - 1);
        _hair = Mathf.Clamp((int)appearance.Hair, 0, _gender == "male" ? HairsMale.Length - 1 : HairsFemale.Length - 1);
        _hairColor = Mathf.Clamp((int)appearance.HairColor, 0, HairPalette.Colors.Length - 1);
        _skin = Mathf.Clamp((int)appearance.Skin, 0, CharacterAppearance.SkinCount - 1);
        _clothColor = ClothPalette[Mathf.Clamp((int)appearance.ColourIndex, 0, ClothPalette.Length - 1)];
        _accessory = Mathf.Clamp((int)appearance.Accessory, 0, AccessoryNames.Length - 1);
        var maxFace = CharacterAppearance.FaceSteps - 1;
        _jaw = Mathf.Clamp((int)appearance.Jaw, 0, maxFace);
        _chin = Mathf.Clamp((int)appearance.Chin, 0, maxFace);
        _cheeks = Mathf.Clamp((int)appearance.Cheeks, 0, maxFace);
        _noseWidth = Mathf.Clamp((int)appearance.NoseWidth, 0, maxFace);
        _noseLength = Mathf.Clamp((int)appearance.NoseLength, 0, maxFace);
        _lips = Mathf.Clamp((int)appearance.Lips, 0, maxFace);
    }

    private void RefreshSummary()
    {
        var outfits = _gender == "male" ? OutfitCatalog.Male : OutfitCatalog.Female;
        _summary.Text = $"{DisplayName()}   ·   {_gender.ToUpper()}   ·   {_body.ToUpper()}   ·   {outfits[_outfit].ToUpper()}   ·   {Skins[_skin].ToUpper()} SKIN";
    }

    // ---- viewer presentation ----------------------------------------------

    public void SetViewerPresentation(bool on)
    {
        if (on == _viewerPresentation) return;
        _viewerPresentation = on;
        if (on)
        {
            _savedViewerInstrument = _instrument;
            _savedViewerMic = _mic;
            _instrument = 0;
            _mic = 0;
            _performance.SetInstrument(0);
            _performance.SetMic(false);
            return;
        }
        if (_savedViewerInstrument < 0) return;
        _instrument = _savedViewerInstrument;
        _mic = _savedViewerMic;
        _savedViewerInstrument = -1;
        _performance.SetCharacter(_gender, BodyIndex(), _outfit);
        _performance.SetElectricLead(_electricLead);
        _performance.SetInstrumentStyle(_instrumentStyle);
        _performance.SetInstrument(_instrument);
        _performance.SetMic(_mic == 1);
        _performance.SetInstrumentColor(_instColour);
        RefreshUi();
    }

    // ---- per-performer look editing ---------------------------------------

    public string EditedName => DisplayName();
    public CharacterAppearance EditedAppearance => CurrentAppearance();
    public int EditedInstrument => _instrument;
    public int EditedInstrumentStyle => _instrumentStyle;
    public int EditedMic => _mic;
    public int EditedInstrumentColour => _instColour;
    public bool EditedElectricLead => _electricLead;

    public void BeginPerformerEdit(CharacterAppearance look, string name, int instrument, int instrumentStyle, int mic, int instrumentColour, bool electricLead = false)
    {
        _performerEdit = true;
        _saveButton.Visible = false;
        _saveStatus.Text = "";
        _dragging = false;
        _platformMode = false;
        _wordLabel.Text = "PERFORMER LOOK";
        _performerSection.Visible = true;
        _savedEditInstrument = _instrument;
        _savedEditStyle = _instrumentStyle;
        _savedEditMic = _mic;
        _savedEditColour = _instColour;
        _savedEditLead = _electricLead;
        CharacterAppearance valid = look.IsValid ? look : new CharacterAppearance(0, 0, 1, 0, 0, 0, 0, 0);
        ApplyAppearance(valid, name);
        _instrument = Mathf.Clamp(instrument, 0, InstrumentPerformance.InstrumentCount - 1);
        _instrumentStyle = InstrumentCatalog.Clamp(_instrument, instrumentStyle);
        _electricLead = electricLead;
        _mic = Mathf.Clamp(mic, 0, 1);
        _instColour = Mathf.Clamp(instrumentColour, 0, 5);
        if (_nameEdit is not null) _nameEdit.Text = _playerName;
        LoadCharacter();
        _performance.SetCharacter(_gender, BodyIndex(), _outfit);
        _performance.SetElectricLead(_electricLead);
        _performance.SetInstrumentStyle(_instrumentStyle);
        _performance.SetInstrument(_instrument);
        _performance.SetMic(_mic == 1);
        _performance.SetInstrumentColor(_instColour);
        ApplyAll();
        RefreshUi();
        FrameCustomizer();
    }

    public void EndPerformerEdit()
    {
        _performerEdit = false;
        _saveButton.Visible = true;
        _saveStatus.Text = "";
        _wordLabel.Text = "CHARACTER CUSTOMIZER";
        _performerSection.Visible = true;
        if (_savedEditInstrument >= 0)
        {
            _instrument = _savedEditInstrument;
            _instrumentStyle = _savedEditStyle;
            _mic = _savedEditMic;
            _instColour = _savedEditColour;
            _electricLead = _savedEditLead;
            _savedEditInstrument = -1;
        }
        ApplyIdentity();
        if (_nameEdit is not null) _nameEdit.Text = _playerName;
        LoadCharacter();
        _performance.SetCharacter(_gender, BodyIndex(), _outfit);
        _performance.SetElectricLead(_electricLead);
        _performance.SetInstrumentStyle(_instrumentStyle);
        _performance.SetInstrument(_instrument);
        _performance.SetMic(_mic == 1);
        _performance.SetInstrumentColor(_instColour);
        ApplyAll();
        RefreshUi();
        FrameCustomizer();
    }

    private CharacterAppearance CurrentAppearance() => new(
        (byte)(_gender == "male" ? 0 : 1),
        (byte)(_body == "thin" ? 0 : _body == "built" ? 1 : 2),
        (byte)_outfit,
        (byte)_hair,
        (byte)_hairColor,
        (byte)_skin,
        (byte)ColourIndex(),
        (byte)_accessory,
        (byte)_jaw,
        (byte)_chin,
        (byte)_cheeks,
        (byte)_noseWidth,
        (byte)_noseLength,
        (byte)_lips);

    private int ColourIndex()
    {
        for (var i = 0; i < ClothPalette.Length; i++)
            if (ClothPalette[i] == _clothColor) return i;
        return 0;
    }

    private static Control Spacer(int h) => new Control { CustomMinimumSize = new Vector2(0, h) };

    private Label RowLabel(string text)
    {
        var l = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontOverride("font", _label);
        l.AddThemeFontSizeOverride("font_size", 12);
        l.AddThemeColorOverride("font_color", _dusk);
        return l;
    }

    private HBoxContainer InlineRow(string title, Control control)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        Label label = RowLabel(title);
        label.CustomMinimumSize = new Vector2(56, 0);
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

    private void Divider(VBoxContainer parent) =>
        parent.AddChild(new ColorRect { Color = _hairline, CustomMinimumSize = new Vector2(0, 1) });

    private HBoxContainer PillButtons(string[] labels, int selected, Action<int> onPick, out Button[] buttons, int fontSize = 13, int padding = 8, int separation = 6)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", separation);
        var group = new ButtonGroup();
        buttons = new Button[labels.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            var idx = i;
            Button b = MakePill(labels[i], idx == selected, fontSize, padding);
            b.ButtonGroup = group;
            b.Pressed += () => onPick(idx);
            row.AddChild(b);
            buttons[i] = b;
        }
        return row;
    }

    private VBoxContainer PillGrid(string[] labels, int selected, Action<int> onPick, int columns, out Button[] buttons, int fontSize = 13, int padding = 8, int separation = 6)
    {
        var grid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("separation", 4);
        var group = new ButtonGroup();
        buttons = new Button[labels.Length];
        HBoxContainer row = null!;
        for (var i = 0; i < labels.Length; i++)
        {
            if (i % columns == 0)
            {
                row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                row.AddThemeConstantOverride("separation", separation);
                grid.AddChild(row);
            }
            var idx = i;
            Button b = MakePill(labels[i], idx == selected, fontSize, padding);
            b.ButtonGroup = group;
            b.Pressed += () => onPick(idx);
            row.AddChild(b);
            buttons[i] = b;
        }
        return grid;
    }

    private Button[] PillRow(VBoxContainer parent, string title, string[] labels, int selected, Action<int> onPick, int fontSize = 13, int padding = 8, int separation = 6)
    {
        HBoxContainer row = PillButtons(labels, selected, onPick, out Button[] buttons, fontSize, padding, separation);
        parent.AddChild(InlineRow(title, row));
        return buttons;
    }

    private VBoxContainer PillColumn(string title, string[] labels, int selected, Action<int> onPick, out Button[] buttons)
    {
        HBoxContainer row = PillButtons(labels, selected, onPick, out buttons);
        return Labeled(title, row);
    }

    private HBoxContainer SliderRow(string title, int value, Action<int> onPick, out HSlider slider, out Label valueLabel)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 8);
        Label label = RowLabel(title);
        label.CustomMinimumSize = new Vector2(96, 0);
        row.AddChild(label);

        slider = new HSlider
        {
            MinValue = 0,
            MaxValue = CharacterAppearance.FaceSteps - 1,
            Step = 1,
            Value = value,
            TickCount = CharacterAppearance.FaceSteps,
            TicksOnBorders = true,
            CustomMinimumSize = new Vector2(0, 26),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.All,
        };
        var track = new StyleBoxFlat { BgColor = _hairline, CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2, CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2 };
        track.ContentMarginTop = 3;
        track.ContentMarginBottom = 3;
        var fill = new StyleBoxFlat { BgColor = _amber, CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2, CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2 };
        fill.ContentMarginTop = 3;
        fill.ContentMarginBottom = 3;
        slider.AddThemeStyleboxOverride("slider", track);
        slider.AddThemeStyleboxOverride("grabber_area", fill);
        slider.AddThemeStyleboxOverride("grabber_area_highlight", fill);
        slider.AddThemeIconOverride("grabber", GrabberIcon(_bone));
        slider.AddThemeIconOverride("grabber_highlight", GrabberIcon(_amber));
        slider.AddThemeIconOverride("grabber_disabled", GrabberIcon(_hairline));
        row.AddChild(slider);

        var readout = new Label
        {
            Text = FormatFaceValue(value),
            CustomMinimumSize = new Vector2(26, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        readout.AddThemeFontSizeOverride("font_size", 12);
        readout.AddThemeColorOverride("font_color", _dusk);
        valueLabel = readout;
        row.AddChild(readout);

        slider.ValueChanged += v =>
        {
            var step = Mathf.RoundToInt((float)v);
            onPick(step);
            SetFaceReadout(readout, step);
        };
        return row;
    }

    private static string FormatFaceValue(int value)
    {
        var offset = value - CharacterAppearance.FaceNeutral;
        return offset > 0 ? $"+{offset}" : offset.ToString();
    }

    private void SetFaceReadout(Label readout, int value)
    {
        readout.Text = FormatFaceValue(value);
        readout.AddThemeColorOverride("font_color", value == CharacterAppearance.FaceNeutral ? _dusk : _amber);
    }

    private static Texture2D GrabberIcon(Color color)
    {
        var image = Image.Create(16, 16, false, Image.Format.Rgba8);
        image.Fill(Colors.Transparent);
        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 16; x++)
            {
                var dx = x - 7.5f;
                var dy = y - 7.5f;
                if (dx * dx + dy * dy <= 30f) image.SetPixel(x, y, color);
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    private void SetFaceValue(int index, int value)
    {
        value = Mathf.Clamp(value, 0, CharacterAppearance.FaceSteps - 1);
        switch (index)
        {
            case 0: _jaw = value; break;
            case 1: _chin = value; break;
            case 2: _cheeks = value; break;
            case 3: _noseWidth = value; break;
            case 4: _noseLength = value; break;
            case 5: _lips = value; break;
        }
    }

    private HBoxContainer SwatchButtons(Color[] colors, int selected, Action<int> onPick, bool round, out Button[] buttons)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        var group = new ButtonGroup();
        buttons = new Button[colors.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            var idx = i;
            var b = new Button
            {
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = idx == selected,
                CustomMinimumSize = new Vector2(32, 32),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                FocusMode = Control.FocusModeEnum.All,
            };
            var sb = new StyleBoxFlat { BgColor = colors[i] };
            var r = round ? 16 : 6;
            sb.CornerRadiusTopLeft = r; sb.CornerRadiusTopRight = r;
            sb.CornerRadiusBottomLeft = r; sb.CornerRadiusBottomRight = r;
            sb.BorderColor = new Color(1, 1, 1, 0.35f);
            sb.SetBorderWidthAll(2);
            b.AddThemeStyleboxOverride("normal", sb);
            b.AddThemeStyleboxOverride("hover", sb);
            var pressed = (StyleBoxFlat)sb.Duplicate();
            pressed.SetBorderWidthAll(2);
            pressed.BorderColor = _amber;
            var focus = (StyleBoxFlat)sb.Duplicate();
            focus.SetBorderWidthAll(2);
            focus.BorderColor = _teal;
            b.AddThemeStyleboxOverride("pressed", pressed);
            b.AddThemeStyleboxOverride("focus", focus);
            b.Pressed += () => onPick(idx);
            row.AddChild(b);
            buttons[i] = b;
        }
        return row;
    }

    private VBoxContainer SwatchColumn(string title, Color[] colors, int selected, Action<int> onPick, out Button[] buttons)
    {
        HBoxContainer row = SwatchButtons(colors, selected, onPick, true, out buttons);
        return Labeled(title, row);
    }

    private Button MakePill(string text, bool selected, int fontSize = 13, int padding = 8)
    {
        var b = new Button
        {
            Text = text.ToUpperInvariant(),
            ToggleMode = true,
            ButtonPressed = selected,
            CustomMinimumSize = new Vector2(0, 34),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.All,
        };
        StylePillButton(b, fontSize, padding);
        return b;
    }

    private void StyleField(LineEdit edit)
    {
        var normal = new StyleBoxFlat
        {
            BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.03f),
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
        };
        normal.SetBorderWidthAll(1);
        normal.BorderColor = _hairline;
        var focus = (StyleBoxFlat)normal.Duplicate();
        focus.BorderColor = _teal;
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
        var normal = new StyleBoxFlat
        {
            BgColor = _amber,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 18,
            ContentMarginRight = 18,
        };
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = _teal;
        var focus = new StyleBoxFlat
        {
            BgColor = new Color(0, 0, 0, 0),
            BorderColor = _teal,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
        };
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
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = padding,
            ContentMarginRight = padding,
        };
        normal.SetBorderWidthAll(1);
        normal.BorderColor = _hairline;

        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(_bone.R, _bone.G, _bone.B, 0.07f);
        hover.BorderColor = _amber;

        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = _amber;
        pressed.BorderColor = _amber;

        var focus = new StyleBoxFlat
        {
            BgColor = new Color(0, 0, 0, 0),
            BorderColor = _teal,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
        };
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

    // ---- state sync -------------------------------------------------------

    private void RestyleSwatch(Button b, Color color)
    {
        var sb = new StyleBoxFlat { BgColor = color };
        sb.CornerRadiusTopLeft = 16; sb.CornerRadiusTopRight = 16;
        sb.CornerRadiusBottomLeft = 16; sb.CornerRadiusBottomRight = 16;
        sb.BorderColor = new Color(1, 1, 1, 0.35f);
        sb.SetBorderWidthAll(2);
        b.AddThemeStyleboxOverride("normal", sb);
        b.AddThemeStyleboxOverride("hover", sb);
        var pressed = (StyleBoxFlat)sb.Duplicate();
        pressed.BorderColor = _amber;
        b.AddThemeStyleboxOverride("pressed", pressed);
        var focus = (StyleBoxFlat)sb.Duplicate();
        focus.BorderColor = _teal;
        b.AddThemeStyleboxOverride("focus", focus);
    }

    private void RefreshUi()
    {
        var male = _gender == "male";
        var hairs = male ? HairsMale : HairsFemale;
        for (var i = 0; i < _hairBtns.Length; i++)
        {
            var show = i < hairs.Length;
            _hairBtns[i].Visible = show;
            if (show) _hairBtns[i].Text = hairs[i].ToUpperInvariant();
        }

        var subs = male ? OutfitCatalog.SubMale : OutfitCatalog.SubFemale;
        var names = male ? OutfitCatalog.Male : OutfitCatalog.Female;
        for (var i = 0; i < _outfitBtns.Length; i++)
        {
            var show = i < names.Length;
            _outfitBtns[i].Visible = show;
            if (show) { _outfitBtns[i].Text = names[i].ToUpperInvariant(); _outfitBtns[i].TooltipText = subs[i]; }
        }

        _genderBtns[0].ButtonPressed = male;
        _genderBtns[1].ButtonPressed = !male;
        _bodyBtns[0].ButtonPressed = _body == "thin";
        _bodyBtns[1].ButtonPressed = _body == "built";
        _bodyBtns[2].ButtonPressed = _body == "big";
        for (var i = 0; i < _outfitBtns.Length; i++) _outfitBtns[i].ButtonPressed = i == _outfit && _outfitBtns[i].Visible;
        for (var i = 0; i < _accessoryBtns.Length; i++) _accessoryBtns[i].ButtonPressed = i == _accessory;
        for (var i = 0; i < _hairBtns.Length; i++) _hairBtns[i].ButtonPressed = i == _hair;
        for (var i = 0; i < _hairColorBtns.Length; i++) _hairColorBtns[i].ButtonPressed = i == _hairColor;
        for (var i = 0; i < _skinBtns.Length; i++) _skinBtns[i].ButtonPressed = i == _skin;
        int[] faceValues = { _jaw, _chin, _cheeks, _noseWidth, _noseLength, _lips };
        for (var i = 0; i < faceValues.Length; i++)
        {
            _faceSliders[i].SetValueNoSignal(faceValues[i]);
            SetFaceReadout(_faceValueLabels[i], faceValues[i]);
        }
        for (var i = 0; i < _instrumentBtns.Length; i++) _instrumentBtns[i].ButtonPressed = i == _instrument;
        var hasStyles = _instrument == 1 || _instrument == 3;
        _bodySection.Visible = hasStyles;
        if (hasStyles)
        {
            _guitarStyleHost.Visible = _instrument == 1;
            _bassStyleHost.Visible = _instrument == 3;
            _playStyleSection.Visible = _instrument == 1;
            Button[] styleBtns = _instrument == 1 ? _guitarStyleBtns : _bassStyleBtns;
            for (var i = 0; i < styleBtns.Length; i++) styleBtns[i].ButtonPressed = i == _instrumentStyle;
            for (var i = 0; i < _playStyleBtns.Length; i++) _playStyleBtns[i].ButtonPressed = (i == 1) == _electricLead;
        }
        for (var i = 0; i < _micBtns.Length; i++) _micBtns[i].ButtonPressed = i == _mic;
        _instSwatchColors[0] = InstrumentTint.Swatch(_instrument, 0);
        if (_instColourBtns is not null)
        {
            RestyleSwatch(_instColourBtns[0], _instSwatchColors[0]);
            for (var i = 0; i < _instColourBtns.Length; i++) _instColourBtns[i].ButtonPressed = i == _instColour;
        }
        if (_clothBtns is not null)
        {
            var colour = ColourIndex();
            for (var i = 0; i < _clothBtns.Length; i++)
                _clothBtns[i].ButtonPressed = i == colour;
        }

        var outfits = male ? OutfitCatalog.Male : OutfitCatalog.Female;
        _summary.Text = $"{DisplayName()}   ·   {_gender.ToUpper()}   ·   {_body.ToUpper()}   ·   {outfits[_outfit].ToUpper()}   ·   {Skins[_skin].ToUpper()} SKIN";
    }

    private void ApplyAll()
    {
        ApplySelections();
        ApplyHairColor();
        ApplySkin();
        ApplyFace();
        ApplyClothesColor();
        ApplyAccessory();
    }

    private void ApplyFace()
    {
        if (_character == null) return;
        if (!_meshes.TryGetValue("Body", out MeshInstance3D? body)) return;
        FaceMorph.Apply(body, _jaw, _chin, _cheeks, _noseWidth, _noseLength, _lips);
    }

    private void ApplyHairColor()
    {
        foreach (var name in new[] { "Hair01", "Hair02", "Hair03" })
            if (_meshes.TryGetValue(name, out MeshInstance3D? mesh)) HairTint.Apply(mesh, _hairColor);
        if (_maleLongHair is not null && GodotObject.IsInstanceValid(_maleLongHair) && _maleLongHair.Visible)
            HairTint.Apply(_maleLongHair, _hairColor);
    }

    public override void _Process(double delta)
    {
        if (!_platformMode)
        {
            if (!_dragging) _yaw += _autoSpin * (float)delta;
            _characterRoot.Rotation = new Vector3(0f, _yaw, 0f);
            if (GetViewport().GetVisibleRect().Size != _lastViewSize) FrameCustomizer();
        }
        _performance.Update((float)delta);
        UpdateAccessories();
    }

    // ---- platform hooks ---------------------------------------------------

    public Camera3D ViewCamera => _cam;
    public Godot.Environment ViewEnvironment => _env;
    public DirectionalLight3D ViewKeyLight => _keyLight;
    public CharacterAppearance SavedAppearance => _identity.Appearance;
    public string SavedName => DisplayName();

    public void SetPlatformMode(bool on)
    {
        _platformMode = on;
        if (!on) FrameCustomizer();
    }

    public void ShowCustomizer(bool visible)
    {
        _characterRoot.Visible = visible;
        if (_disc is not null) _disc.Visible = visible;
        _uiLayer.Visible = visible;
    }

    public void SetWardrobeOnly(bool on)
    {
        _performerSection.Visible = !on;
        _wordLabel.Text = on ? "VIEWER · WARDROBE" : "CHARACTER CUSTOMIZER";
    }

    public void SetStageLights(bool on)
    {
        _keyLight.Visible = !on;
        _fillLight.Visible = !on;
        _rimLight.Visible = !on;
    }

    public void ApplyStageBackdrop(Color background, Color ambient, float energy)
    {
        _env.BackgroundMode = Godot.Environment.BGMode.Color;
        _env.Sky = null;
        _env.BackgroundColor = background;
        _env.AmbientLightColor = ambient;
        _env.AmbientLightEnergy = energy;
        _env.GlowEnabled = true;
        _env.GlowIntensity = 0.7f;
        _env.GlowStrength = 0.9f;
        _env.GlowBloom = 0.22f;
        _env.GlowHdrThreshold = 0.9f;
        _env.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight;
    }

    public void ApplyDuskSky(Color ambient, float energy)
    {
        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color("#121a3c"),
            SkyHorizonColor = new Color("#d08052"),
            SkyCurve = 0.18f,
            SkyEnergyMultiplier = 0.9f,
            GroundBottomColor = new Color("#14110f"),
            GroundHorizonColor = new Color("#4a3340"),
            GroundCurve = 0.12f,
            SunAngleMax = 18f,
            SunCurve = 0.1f,
        };
        _env.BackgroundMode = Godot.Environment.BGMode.Sky;
        _env.Sky = new Sky { SkyMaterial = skyMat };
        _env.AmbientLightColor = ambient;
        _env.AmbientLightEnergy = energy;
        _env.GlowEnabled = true;
        _env.GlowIntensity = 0.7f;
        _env.GlowStrength = 0.9f;
        _env.GlowBloom = 0.22f;
        _env.GlowHdrThreshold = 0.9f;
        _env.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight;
    }

    public void ResetBackdrop()
    {
        _env.BackgroundMode = Godot.Environment.BGMode.Color;
        _env.Sky = null;
        _env.BackgroundColor = _ink;
        _env.AmbientLightColor = new Color(0.45f, 0.58f, 0.58f);
        _env.AmbientLightEnergy = 0.28f;
        _env.GlowEnabled = false;
        SetStageLights(false);
    }

    private int BodyIndex() => _body == "thin" ? 0 : _body == "built" ? 1 : 2;

    public void SelectInstrumentColour(int index)
    {
        _instColour = Mathf.Clamp(index, 0, 5);
        _performance.SetInstrumentColor(_instColour);
        RefreshUi();
    }

    public void SelectMic(int index)
    {
        _mic = Mathf.Clamp(index, 0, 1);
        _performance.SetMic(_mic == 1);
        RefreshUi();
    }

    public void SelectAccessory(int index)
    {
        _accessory = Mathf.Clamp(index, 0, AccessoryNames.Length - 1);
        ApplyAccessory();
        RefreshUi();
    }

    public void SelectInstrument(int index)
    {
        if (index == 0 && _mic == 0) SelectMic(1);
        _instrument = Mathf.Clamp(index, 0, InstrumentPerformance.InstrumentCount - 1);
        _instrumentStyle = InstrumentCatalog.Clamp(_instrument, _instrumentStyle);
        _performance.SetCharacter(_gender, BodyIndex(), _outfit);
        _performance.SetElectricLead(_electricLead);
        _performance.SetInstrumentStyle(_instrumentStyle);
        _performance.SetInstrument(_instrument);
        _performance.SetMic(_mic == 1);
        FrameCustomizer();
        RefreshUi();
    }

    public void SelectInstrumentStyle(int index)
    {
        if (_instrument != 1 && _instrument != 3) return;
        _instrumentStyle = InstrumentCatalog.Clamp(_instrument, index);
        _performance.SetInstrumentStyle(_instrumentStyle);
        RefreshUi();
    }

    public void SelectElectricLead(int index)
    {
        _electricLead = Mathf.Clamp(index, 0, 1) == 1;
        if (_instrument == 1) _performance.SetElectricLead(_electricLead);
        RefreshUi();
    }


    // ---- character --------------------------------------------------------

    private MeshInstance3D? _maleLongHair;

    private void LoadCharacter()
    {
        if (_character != null)
        {
            _character.QueueFree();
            _character = null;
        }
        _meshes.Clear();
        _accessoryNodes.Clear();
        _maleLongHair = null;
        _skeleton = null;
        _headBone = -1;

        var path = $"res://assets/characters/{_gender}_{_body}.glb";
        PackedScene packed = GD.Load<PackedScene>(path);
        if (packed == null)
        {
            GD.PushError($"Missing character: {path}");
            return;
        }
        _character = packed.Instantiate<Node3D>();
        _characterRoot.AddChild(_character);
        CollectNodes(_character);
        foreach (MeshInstance3D mesh in _meshes.Values) CharacterMaterials.UseAlphaScissor(mesh);
        if (_gender == "male")
            _maleLongHair = LongHair.AttachMaleLongHair(_character, _meshes, _body);
        _performance.SetCharacter(_gender, BodyIndex(), _outfit);
        _performance.AttachCharacter(_character);
        LoadAccessories();

        var outfits = _gender == "male" ? OutfitCatalog.Male : OutfitCatalog.Female;
        if (_outfit >= outfits.Length) _outfit = 0;
    }

    private void CollectNodes(Node node)
    {
        if (node is MeshInstance3D mi) _meshes[mi.Name] = mi;
        foreach (Node? child in node.GetChildren()) CollectNodes(child);
    }

    private static Skeleton3D? FindSkeleton(Node node)
    {
        if (node is Skeleton3D skeleton) return skeleton;
        foreach (Node child in node.GetChildren())
        {
            Skeleton3D? found = FindSkeleton(child);
            if (found is not null) return found;
        }
        return null;
    }

    private void LoadAccessories()
    {
        _accessoryNodes.Clear();
        _skeleton = _character is null ? null : FindSkeleton(_character);
        _headBone = -1;
        if (_skeleton is null) return;
        _headBone = _skeleton.FindBone("DEF-spine.006");
        var eyeL = _skeleton.FindBone("DEF-eye.L");
        var eyeR = _skeleton.FindBone("DEF-eye.R");
        if (_headBone < 0 || eyeL < 0 || eyeR < 0) return;
        Vector3 eyeLeft = _skeleton.GetBoneGlobalRest(eyeL).Origin;
        Vector3 eyeRight = _skeleton.GetBoneGlobalRest(eyeR).Origin;
        Vector3 eyeMid = (eyeLeft + eyeRight) * 0.5f;
        var s = eyeLeft.DistanceTo(eyeRight) / 0.0576f;
        var scale = new Basis(new Vector3(s, 0, 0), new Vector3(0, s, 0), new Vector3(0, 0, s));
        Transform3D rest = new(scale, eyeMid);
        Transform3D local = _skeleton.GetBoneGlobalRest(_headBone).AffineInverse() * rest;
        for (var i = 1; i < AccessoryFiles.Length; i++)
        {
            PackedScene? packed = GD.Load<PackedScene>($"res://assets/accessories/{AccessoryFiles[i]}.glb");
            if (packed is null) continue;
            Node3D node = packed.Instantiate<Node3D>();
            _skeleton.AddChild(node);
            node.Transform = local;
            node.Visible = false;
            SetupAccessoryMaterials(node);
            _accessoryNodes.Add((node, local));
        }
        UpdateAccessories();
    }

    private static void SetupAccessoryMaterials(Node node)
    {
        if (node is MeshInstance3D mi && mi.Mesh is not null)
        {
            for (var s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                if (mi.GetActiveMaterial(s) is not StandardMaterial3D src) continue;
                var name = src.ResourceName ?? "";
                if (!name.Contains("lens")) continue;
                var mat = (StandardMaterial3D)src.Duplicate();
                var dark = name.Contains("dark");
                mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                mat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                mat.Roughness = dark ? 0.07f : 0.04f;
                mat.Metallic = dark ? 0.15f : 0.05f;
                Color c = mat.AlbedoColor;
                c.A = dark ? 0.86f : 0.20f;
                mat.AlbedoColor = c;
                mi.SetSurfaceOverrideMaterial(s, mat);
            }
        }
        foreach (Node child in node.GetChildren()) SetupAccessoryMaterials(child);
    }

    private void ApplyAccessory()
    {
        for (var i = 0; i < _accessoryNodes.Count; i++)
            _accessoryNodes[i].Node.Visible = _accessory == i + 1;
        UpdateAccessories();
    }

    private void UpdateAccessories()
    {
        if (_skeleton is null || _headBone < 0 || _accessoryNodes.Count == 0) return;
        Transform3D head = _skeleton.GetBoneGlobalPose(_headBone);
        foreach ((Node3D node, Transform3D local) in _accessoryNodes)
            node.Transform = head * local;
    }

    private void SetVisible(string name, bool visible)
    {
        if (_meshes.TryGetValue(name, out MeshInstance3D? mi)) mi.Visible = visible;
    }

    private void ApplySelections()
    {
        if (_character == null) return;

        foreach (var m in new[] { "Tee", "Jeans", "JeansTucked", "SuitTop", "SuitBottom", "Shoes", "Shorts", "Sweater", "Dress" })
            SetVisible(m, false);

        OutfitCatalog.ApplyVisibility(_gender == "male" ? 0 : 1, _outfit, SetVisible);

        SetVisible("Shoes", true);
        var hairMax = (_gender == "male" ? HairsMale.Length : HairsFemale.Length) - 1;
        _hair = Mathf.Clamp(_hair, 0, hairMax);
        SetVisible("Hair01", _hair == 0 || (_gender == "male" && _hair == LongHair.StyleIndex));
        SetVisible("Hair02", _hair == 1);
        SetVisible("Hair03", _hair == 2);
        if (_maleLongHair is not null && GodotObject.IsInstanceValid(_maleLongHair))
            _maleLongHair.Visible = _gender == "male" && _hair == LongHair.StyleIndex;

        var outfits = _gender == "male" ? OutfitCatalog.Male : OutfitCatalog.Female;
        _summary.Text = $"{DisplayName()}   ·   {_gender.ToUpper()}   ·   {_body.ToUpper()}   ·   {outfits[_outfit].ToUpper()}   ·   {Skins[_skin].ToUpper()} SKIN";
    }

    private void ApplySkin()
    {
        if (_character == null) return;
        if (!_meshes.TryGetValue("Body", out MeshInstance3D? body)) return;

        Texture2D tex = GD.Load<Texture2D>($"res://assets/characters/skin/{_gender}_{SkinFiles[Math.Clamp(_skin, 0, CharacterAppearance.SkinCount - 1)]}.png");
        if (tex == null) return;

        var surfaces = body.Mesh.GetSurfaceCount();
        for (var i = 0; i < surfaces; i++)
        {
            var src = body.GetActiveMaterial(i) as StandardMaterial3D;
            var mat = (StandardMaterial3D)(src?.Duplicate() ?? new StandardMaterial3D());
            mat.AlbedoTexture = tex;
            body.SetSurfaceOverrideMaterial(i, mat);
        }
    }

    private void ApplyClothesColor()
    {
        if (_character == null) return;
        if (_meshes.TryGetValue("Tee", out MeshInstance3D? tee))
        {
            OutfitCatalog.ResetTee(tee);
            if (OutfitCatalog.UsesPrintedTee(_outfit)) OutfitCatalog.ApplyTeePrint(tee, _outfit);
        }
        Vector2? printLuma = OutfitCatalog.PrintLumaRange(_outfit);
        foreach (var name in OutfitCatalog.Tintable(_gender == "male" ? 0 : 1))
        {
            if (!_meshes.TryGetValue(name, out MeshInstance3D? mi)) continue;
            GarmentTint.Apply(mi, _clothColor, name == "Tee" ? printLuma : null, name == "Tee" ? GarmentTint.TeeInflation : 0.008f);
        }
    }

    public void SelectOutfit(int index)
    {
        _outfit = OutfitCatalog.Clamp(index);
        ApplyAll();
        _performance.SetCharacter(_gender, BodyIndex(), _outfit);
        RefreshUi();
    }

    private void Randomise()
    {
        var rnd = new RandomNumberGenerator();
        rnd.Randomize();
        _gender = rnd.Randf() > 0.5f ? "male" : "female";
        _body = new[] { "thin", "built", "big" }[rnd.RandiRange(0, 2)];
        _hair = rnd.RandiRange(0, (_gender == "male" ? HairsMale.Length : HairsFemale.Length) - 1);
        _hairColor = rnd.RandiRange(0, HairPalette.Colors.Length - 1);
        _skin = rnd.RandiRange(0, CharacterAppearance.SkinCount - 1);
        _jaw = rnd.RandiRange(2, 6);
        _chin = rnd.RandiRange(2, 6);
        _cheeks = rnd.RandiRange(2, 6);
        _noseWidth = rnd.RandiRange(2, 6);
        _noseLength = rnd.RandiRange(2, 6);
        _lips = rnd.RandiRange(2, 6);
        _outfit = rnd.RandiRange(0, (_gender == "male" ? OutfitCatalog.Male : OutfitCatalog.Female).Length - 1);
        _accessory = rnd.RandiRange(0, AccessoryNames.Length - 1);
        _clothColor = ClothPalette[rnd.RandiRange(0, ClothPalette.Length - 1)];
        LoadCharacter();
        ApplyAll();
        RefreshUi();
    }

    // ---- input ------------------------------------------------------------

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            _dragging = mb.Pressed;
        else if (@event is InputEventMouseMotion mm && _dragging)
            _yaw -= mm.Relative.X * 0.01f;
    }
}

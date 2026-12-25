#pragma warning disable IDE0007, IDE0008, IDE0011, IDE0022, IDE0044, IDE0047, IDE0054, IDE0059, IDE0060, IDE0074, IDE0290, IDE0305
using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Loads a selected instrument and procedurally poses the character rig around
/// it. Works on every body/gender variation because every pose is solved in
/// character space from the loaded skeleton and the instrument transform.
/// </summary>
public sealed class InstrumentPerformance
{
    public const int InstrumentCount = 7; // none + 6

    private Node3D? _holder;
    private string _instrumentFile = "";
    private static Dictionary<string, Vector3>? ContactMap;
    private Node3D? _skeletonHost; // character root returned by LoadCharacter
    private Skeleton3D? _sk;
    private readonly Dictionary<string, PackedScene> _packed = new();
    private Node3D? _instrument;

    private int _kind;
    private string _gender = "male";
    private int _body = 0;
    private int _outfit = 1;
    private float _time;
    private float _poseTime;

    private readonly Dictionary<string, int> _idx = new();
    private Transform3D[] _rest = Array.Empty<Transform3D>();
    private Transform3D[] _restLocal = Array.Empty<Transform3D>();
    private readonly Dictionary<int, Transform3D> _over = new();
    private readonly FingerRig[,] _fingerRigs = new FingerRig[2, 5];
    private readonly bool[,] _hasFinger = new bool[2, 5];
    private readonly int[] _armUpper = new int[2];
    private readonly int[] _armFore = new int[2];
    private readonly int[] _armHand = new int[2];
    private readonly int[] _handMid = new int[2];
    private readonly int[] _handIndex = new int[2];
    private readonly int[] _handPinky = new int[2];
    private readonly int[] _legThigh = new int[2];
    private readonly int[] _legShin = new int[2];
    private readonly int[] _legFoot = new int[2];
    private readonly Vector3[] _restHandF = new Vector3[2];
    private readonly Vector3[] _restHandP = new Vector3[2];
    private readonly Vector3[] _restHandT = new Vector3[2];
    private readonly HashSet<int> _posed = new();

    private Node3D? _stickL, _stickR;
    private MeshInstance3D? _pick;
    private ImmediateMesh? _strapMesh;
    private MeshInstance3D? _strapNode;
    private MeshInstance3D[]? _strapRivets;
    private bool _micOn;
    private int _instrumentColor;
    private int _style;
    private Vector3 _strapUpperLocal = new(-0.104f, 0.016f, -0.222f);
    private Vector3 _strapTailLocal = new(0f, 0.016f, 0.236f);
    private float _jawOpen;
    private Node3D? _micStand, _micBoom;
    private Node3D? _kickPedal, _kickBeater;
    private Node3D? _platterL, _platterR, _crossfader;

    private const float DjDeckX = 0.31f;
    private const float DjDeckZ = -0.015f;
    private const float DjPlatterZ = 0.015f;
    private const float DjRecordTopY = 0.941f;
    private const float DjMixerTopY = 0.9385f;
    private const float DjCrossfaderY = 0.956f;
    private const float DjCrossfaderZ = DjDeckZ + 0.12f;
    private readonly Dictionary<string, PackedScene> _micPacked = new();
    private Vector3 _micMouth;
    private bool _micMouthValid;
    private bool _leftGripReady;
    private int _leftGripVariant;
    private Vector3 _leftGripFit;
    private readonly float[] _leftA1 = new float[4];
    private readonly float[] _leftA2 = new float[4];
    private readonly float[] _leftSplay = new float[4];
    private Vector3 _leftMidContact;
    private Vector3 _leftMidOff;
    private float _leftThumbTt = 40f;
    private readonly Dictionary<int, float> _torsoFront = new();
    private string _torsoKey = "";
    private bool _guitarShiftValid;
    private float _guitarShiftZ;
    private const float TorsoCell = 0.01f;

    // Lead-only state and grip cache (never shares the Rhythm _left* cache).
    private bool _electricLead;
    private bool _leadGripReady;
    private int _leadGripVariant;
    private Vector3 _leadGripFit;
    private Quaternion _leadHandL;
    private Quaternion _leadHandR;
    private readonly float[] _leadA1 = new float[4];
    private readonly float[] _leadA2 = new float[4];
    private readonly float[] _leadSplay = new float[4];
    private readonly float[] _leadHoverA1 = new float[4];
    private readonly float[] _leadHoverA2 = new float[4];
    private readonly float[] _leadHoverSplay = new float[4];
    private readonly float[] _leadCurA1 = new float[4];
    private readonly float[] _leadCurA2 = new float[4];
    private readonly float[] _leadCurSplay = new float[4];
    private readonly Vector3[] _leadNomOff = new Vector3[4];
    private readonly Vector3[] _leadNoteWrist = new Vector3[21];
    private Vector3 _leadThumbTipOff;
    private readonly Vector3 _leadPickTipDir = new Vector3(0f, -0.55f, -0.84f).Normalized();

    private readonly struct FingerRig
    {
        public readonly int B1, B2, B3;
        public readonly Vector3 Axis;
        public FingerRig(int b1, int b2, int b3, Vector3 axis) { B1 = b1; B2 = b2; B3 = b3; Axis = axis; }
    }

    private static readonly string[] Files =
    {
        "", "ElectricGuitar", "AcousticGuitar", "ElectricBass", "DrumSet", "Keyboard",
    };

    public InstrumentPerformance(Node3D holder) => _holder = holder;

    /// <summary>Scales performance time so 120 BPM matches the authored timing.</summary>
    public float TempoScale { get; set; } = 1f;

    public void SetCharacter(string gender, int body, int outfit)
    {
        if (gender == _gender && body == _body && outfit == _outfit) return;
        _gender = gender;
        _body = body;
        _outfit = outfit;
        _torsoKey = "";
        _guitarShiftValid = false;
    }

    public void AttachCharacter(Node3D characterRoot)
    {
        if (_sk is not null) _sk.ResetBonePoses();
        _skeletonHost = characterRoot;
        _sk = FindSkeleton(characterRoot);
        _micMouthValid = false;
        _torsoKey = "";
        _guitarShiftValid = false;
        _posed.Clear();
        _over.Clear();
        if (_sk is null) return;
        _idx.Clear();
        _leftGripReady = false;
        _leadGripReady = false;
        _rest = new Transform3D[_sk.GetBoneCount()];
        _restLocal = new Transform3D[_sk.GetBoneCount()];
        for (var i = 0; i < _rest.Length; i++)
        {
            _rest[i] = _sk.GetBoneGlobalRest(i);
            var parent = _sk.GetBoneParent(i);
            _restLocal[i] = parent >= 0 ? _rest[parent].AffineInverse() * _rest[i] : _rest[i];
            _idx[_sk.GetBoneName(i)] = i;
        }
        CacheBoneRefs();
        BuildFingers();
        if (_kind != 0)
        {
            EnsureAttachments();
            if (_kind == 4) ShowSticks(); else HideSticks();
            if (_kind >= 1 && _kind <= 3) { EnsureStrap(); if (_strapNode is not null) _strapNode.Visible = true; } else HideStrap();
            RebuildPose();
        }
    }

    private static Skeleton3D? FindSkeleton(Node node)
    {
        if (node is Skeleton3D sk) return sk;
        foreach (Node child in node.GetChildren())
        {
            Skeleton3D? found = FindSkeleton(child);
            if (found is not null) return found;
        }
        return null;
    }

    public void SetInstrumentStyle(int style)
    {
        _leadGripReady = false;
        if (_kind == 1 || _kind == 3) style = InstrumentCatalog.Clamp(_kind, style);
        style = Mathf.Max(0, style);
        if (style == _style) return;
        _style = style;
        _guitarShiftValid = false;
        if ((_kind == 1 || _kind == 3) && _instrument is not null && GodotObject.IsInstanceValid(_instrument)) LoadInstrument();
    }

    public void SetElectricLead(bool lead)
    {
        if (_electricLead == lead) return;
        _electricLead = lead;
        _leadGripReady = false;
        if (_sk is not null) _sk.ResetBonePoses();
        _over.Clear();
        _poseTime = 0f;
        if (_pick is not null && GodotObject.IsInstanceValid(_pick)) _pick.Visible = _kind == 1 || _kind == 2;
        if (_kind >= 1 && _kind <= 3)
        {
            EnsureStrap();
            if (_strapNode is not null && GodotObject.IsInstanceValid(_strapNode)) _strapNode.Visible = true;
        }
        else HideStrap();
        if (_kind != 0 && _sk is not null) RebuildPose();
    }

    public void SetInstrument(int kind)
    {
        _leadGripReady = false;
        kind = Mathf.Clamp(kind, 0, InstrumentCount - 1);
        if (kind == _kind) return;
        if (_sk is not null) _sk.ResetBonePoses();
        _over.Clear();
        _kind = kind;
        if (_pick is not null) _pick.Visible = false;
        if (kind == 1 || kind == 3) _style = InstrumentCatalog.Clamp(kind, _style);
        _poseTime = 0f;
        _micMouthValid = false;
        _guitarShiftValid = false;
        _kickPedal = null;
        _kickBeater = null;
        _platterL = null;
        _platterR = null;
        _crossfader = null;
        if (_instrument is not null)
        {
            _instrument.QueueFree();
            _instrument = null;
        }
        HideSticks();
        if (kind >= 1 && kind <= 3) EnsureStrap(); else HideStrap();
        if (kind == 0 || _holder is null || _sk is null) return;
        LoadInstrument();
    }

    private void LoadInstrument()
    {
        if (_instrument is not null)
        {
            _instrument.QueueFree();
            _instrument = null;
        }
        _platterL = null;
        _platterR = null;
        _crossfader = null;
        if (_kind == 0 || _holder is null || _sk is null) return;
        if (_kind == 6)
        {
            _instrument = BuildTurntables();
            _holder.AddChild(_instrument);
            InstrumentTint.Apply(_instrument, _kind, _instrumentColor);
            EnsureAttachments();
            HideSticks();
            EnsurePick();
            if (_pick is not null) _pick.Visible = false;
            RebuildPose();
            return;
        }
        var file = _kind == 1 || _kind == 3 ? InstrumentCatalog.FileFor(_kind, _style) : Files[_kind];
        _instrumentFile = file;
        _guitarShiftValid = false;
        if (!_packed.TryGetValue(file, out PackedScene? packed))
        {
            packed = GD.Load<PackedScene>($"res://assets/instruments/{file}.glb");
            if (packed is null) { GD.PushError($"Missing instrument: {file}"); _kind = 0; return; }
            _packed[file] = packed;
        }
        _instrument = packed.Instantiate<Node3D>();
        _holder.AddChild(_instrument);
        if (_kind == 4)
        {
            _kickPedal = _instrument.FindChild("KickPedal", true, false) as Node3D;
            _kickBeater = _instrument.FindChild("KickBeater", true, false) as Node3D;
        }
        ReadStrapAnchors();
        InstrumentTint.Apply(_instrument, _kind, _instrumentColor);
        EnsureAttachments();
        if (_kind == 4) ShowSticks(); else HideSticks();
        EnsurePick();
        if (_pick is not null) _pick.Visible = _kind == 1 || _kind == 2;
        RebuildPose();
    }

    private static StandardMaterial3D PropMaterial(string name, Color color, float roughness, float metallic = 0f, bool emissive = false)
    {
        var mat = new StandardMaterial3D
        {
            ResourceName = name,
            AlbedoColor = color,
            Roughness = roughness,
            Metallic = metallic,
        };
        if (emissive)
        {
            mat.EmissionEnabled = true;
            mat.Emission = color;
            mat.EmissionEnergyMultiplier = 2.2f;
        }
        return mat;
    }

    private static MeshInstance3D BoxPart(Node3D parent, string name, Vector3 size, Vector3 position, Material material, Vector3? rotationDeg = null)
    {
        var mesh = new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = size, Material = material },
            Position = position,
        };
        if (rotationDeg.HasValue) mesh.RotationDegrees = rotationDeg.Value;
        parent.AddChild(mesh);
        return mesh;
    }

    private static MeshInstance3D CylPart(Node3D parent, string name, float radius, float height, Vector3 position, Material material, int segments = 32, float topRadius = -1f)
    {
        var mesh = new MeshInstance3D
        {
            Name = name,
            Mesh = new CylinderMesh
            {
                TopRadius = topRadius >= 0f ? topRadius : radius,
                BottomRadius = radius,
                Height = height,
                RadialSegments = segments,
                Rings = 1,
                Material = material,
            },
            Position = position,
        };
        parent.AddChild(mesh);
        return mesh;
    }

    private Node3D BuildTurntables()
    {
        var root = new Node3D { Name = "Turntables" };
        var matBody = PropMaterial("TT_body", new Color("#2f3642"), 0.45f, 0.18f);
        var matPanel = PropMaterial("TT_panel", new Color("#1c2029"), 0.35f, 0.25f);
        var matVinyl = PropMaterial("TT_vinyl", new Color("#090a0d"), 0.28f, 0.05f);
        var matMetal = PropMaterial("TT_metal", new Color("#c4c9cf"), 0.25f, 0.9f);
        var matDark = PropMaterial("TT_dark", new Color("#111318"), 0.62f, 0.08f);
        var matLabelL = PropMaterial("TT_label_l", new Color("#d9792f"), 0.5f, 0f);
        var matLabelR = PropMaterial("TT_label_r", new Color("#2f8a86"), 0.5f, 0f);
        var matLed = PropMaterial("TT_led", new Color("#e8a23a"), 0.4f, 0f, true);

        // Booth: table top over side and front panels keeps the DJ's legs hidden from the crowd.
        BoxPart(root, "BoothTop", new Vector3(1.06f, 0.045f, 0.44f), new Vector3(0f, 0.865f, 0f), matBody);
        BoxPart(root, "BoothFront", new Vector3(0.92f, 0.80f, 0.03f), new Vector3(0f, 0.45f, 0.195f), matBody);
        BoxPart(root, "BoothPanel", new Vector3(0.64f, 0.30f, 0.012f), new Vector3(0f, 0.48f, 0.211f), matPanel);
        BoxPart(root, "BoothSideL", new Vector3(0.04f, 0.82f, 0.36f), new Vector3(0.48f, 0.45f, 0f), matBody);
        BoxPart(root, "BoothSideR", new Vector3(0.04f, 0.82f, 0.36f), new Vector3(-0.48f, 0.45f, 0f), matBody);

        // Two decks with spinning platters, labels and tonearms.
        foreach (var sign in new[] { 1f, -1f })
        {
            string side = sign > 0f ? "L" : "R";
            float x = sign * DjDeckX;
            BoxPart(root, $"DeckBase{side}", new Vector3(0.31f, 0.038f, 0.36f), new Vector3(x, 0.9065f, DjDeckZ), matBody);
            BoxPart(root, $"DeckPlate{side}", new Vector3(0.29f, 0.008f, 0.34f), new Vector3(x, 0.9295f, DjDeckZ), matPanel);

            var platter = new Node3D { Name = $"Platter{side}", Position = new Vector3(x, 0.9335f, DjPlatterZ) };
            root.AddChild(platter);
            CylPart(platter, "Record", 0.128f, 0.014f, new Vector3(0f, 0.007f, 0f), matVinyl, 48);
            CylPart(platter, "RecordLabel", 0.044f, 0.0018f, new Vector3(0f, 0.0149f, 0f), sign > 0f ? matLabelL : matLabelR, 32);
            BoxPart(platter, "RecordMark", new Vector3(0.014f, 0.0012f, 0.010f), new Vector3(0f, 0.0162f, 0.028f), matMetal);
            CylPart(platter, "Spindle", 0.0035f, 0.016f, new Vector3(0f, 0.021f, 0f), matMetal, 12);
            if (sign > 0f) _platterL = platter; else _platterR = platter;

            CylPart(root, $"TonearmBase{side}", 0.020f, 0.022f, new Vector3(x + sign * 0.118f, 0.9445f, DjDeckZ - 0.15f), matMetal, 20);
            var arm = new Node3D
            {
                Name = $"Tonearm{side}",
                Position = new Vector3(x + sign * 0.118f, 0.959f, DjDeckZ - 0.15f),
                RotationDegrees = new Vector3(0f, -sign * 32f, 0f),
            };
            root.AddChild(arm);
            BoxPart(arm, "ArmTube", new Vector3(0.008f, 0.010f, 0.21f), new Vector3(0f, 0f, 0.105f), matMetal);
            BoxPart(arm, "Headshell", new Vector3(0.022f, 0.012f, 0.035f), new Vector3(0f, -0.004f, 0.205f), matDark);
            BoxPart(arm, "Counterweight", new Vector3(0.024f, 0.018f, 0.024f), new Vector3(0f, 0f, -0.02f), matDark);
        }

        // Centre mixer with EQ knobs, channel faders, crossfader and status LEDs.
        BoxPart(root, "MixerBody", new Vector3(0.17f, 0.045f, 0.32f), new Vector3(0f, 0.910f, DjDeckZ), matBody);
        BoxPart(root, "MixerPanel", new Vector3(0.155f, 0.006f, 0.30f), new Vector3(0f, 0.9355f, DjDeckZ), matPanel);
        foreach (var z in new[] { -0.10f, -0.065f, -0.03f })
        {
            foreach (var x in new[] { -0.05f, 0.05f })
                CylPart(root, "MixerKnob", 0.010f, 0.012f, new Vector3(x, DjMixerTopY + 0.006f, DjDeckZ + z), matMetal, 16, 0.008f);
        }
        foreach (var x in new[] { -0.032f, 0.032f })
        {
            BoxPart(root, "FaderSlot", new Vector3(0.010f, 0.004f, 0.095f), new Vector3(x, DjMixerTopY + 0.002f, DjDeckZ + 0.055f), matDark);
            BoxPart(root, "FaderCap", new Vector3(0.026f, 0.014f, 0.016f), new Vector3(x, DjCrossfaderY - 0.006f, DjDeckZ + 0.055f + (x > 0f ? 0.015f : -0.01f)), matMetal);
        }
        BoxPart(root, "CrossfaderSlot", new Vector3(0.105f, 0.004f, 0.012f), new Vector3(0f, DjMixerTopY + 0.002f, DjCrossfaderZ), matDark);
        _crossfader = BoxPart(root, "Crossfader", new Vector3(0.024f, 0.014f, 0.020f), new Vector3(0f, DjCrossfaderY - 0.007f, DjCrossfaderZ), matMetal);
        BoxPart(root, "LedL", new Vector3(0.016f, 0.003f, 0.008f), new Vector3(0.065f, DjMixerTopY + 0.004f, DjDeckZ - 0.135f), matLed);
        BoxPart(root, "LedR", new Vector3(0.016f, 0.003f, 0.008f), new Vector3(-0.065f, DjMixerTopY + 0.004f, DjDeckZ - 0.135f), matLed);
        return root;
    }

    private void ReadStrapAnchors()
    {
        _strapUpperLocal = _kind == 1 ? new Vector3(-0.104f, 0.016f, -0.222f) : _kind == 2 ? new Vector3(-0.112f, 0.062f, -0.212f) : new Vector3(-0.106f, 0.016f, -0.232f);
        _strapTailLocal = _kind == 1 ? new Vector3(0f, 0.016f, 0.236f) : _kind == 2 ? new Vector3(0f, 0.027f, 0.303f) : new Vector3(0f, 0.016f, 0.268f);
        if (_instrument is null) return;
        Transform3D inv = _instrument.GlobalTransform.AffineInverse();
        if (_instrument.FindChild("StrapUpper", true, false) is Node3D upper) _strapUpperLocal = inv * upper.GlobalTransform.Origin;
        if (_instrument.FindChild("StrapTail", true, false) is Node3D tail) _strapTailLocal = inv * tail.GlobalTransform.Origin;
    }

    private void EnsureAttachments()
    {
        if (_sk is null) return;
        if (_stickL is not null && GodotObject.IsInstanceValid(_stickL)) return;
        _stickL = MakeStick("DrumStickL");
        _stickR = MakeStick("DrumStickR");
    }

    private Node3D? MakeStick(string name)
    {
        if (_holder is null) return null;
        var root = new Node3D { Name = name };
        _holder.AddChild(root);
        var mesh = new MeshInstance3D
        {
            Name = name + "Mesh",
            Mesh = new CylinderMesh
            {
                TopRadius = 0.0048f,
                BottomRadius = 0.0072f,
                Height = 0.40f,
                RadialSegments = 10,
                Rings = 1,
            },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.82f, 0.67f, 0.45f),
                Roughness = 0.55f,
            },
            Position = new Vector3(0f, 0.20f, 0f),
        };
        root.AddChild(mesh);
        var tip = new MeshInstance3D
        {
            Name = name + "Tip",
            Mesh = new SphereMesh { Radius = 0.0052f, Height = 0.0104f, RadialSegments = 8, Rings = 4 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.74f, 0.53f), Roughness = 0.5f },
            Position = new Vector3(0f, 0.40f, 0f),
        };
        root.AddChild(tip);
        root.Visible = false;
        return root;
    }

    // String plane and neck span per instrument, measured from the GLB meshes
    // in baku and written to contacts.json.
    private Vector3 Contact()
    {
        ContactMap ??= LoadContacts();
        string key = _instrumentFile.Length > 0 ? _instrumentFile
            : _kind == 2 ? "AcousticGuitar" : _kind == 3 ? "ElectricBass" : "ElectricGuitar";
        if (ContactMap.Count > 0 && ContactMap.TryGetValue(key, out Vector3 c)) return c;
        return _kind == 2 ? new Vector3(0.084f, 0.585f, 0.040f)
            : _kind == 3 ? new Vector3(0.052f, 0.700f, 0.130f)
            : new Vector3(0.047f, 0.600f, 0.150f);
    }

    private static Dictionary<string, Vector3> LoadContacts()
    {
        var map = new Dictionary<string, Vector3>();
        const string path = "res://assets/instruments/contacts.json";
        if (!FileAccess.FileExists(path)) return map;
        Variant parsed = Json.ParseString(FileAccess.GetFileAsString(path));
        if (parsed.VariantType != Variant.Type.Dictionary) return map;
        foreach (var pair in parsed.AsGodotDictionary())
        {
            Godot.Collections.Dictionary d = pair.Value.AsGodotDictionary();
            map[pair.Key.AsString()] = new Vector3(d["plane"].AsSingle(), d["nut"].AsSingle(), d["body"].AsSingle());
        }
        return map;
    }

    // Pushes a guitar-family body in front of the character torso so it rests
    // against the clothing instead of sinking into it. The torso front profile
    // is sampled from the character mesh for the current body and outfit; the
    // instrument body is tested in the same orientation the pose will use.
    private float GuitarClearanceShift(int variant)
    {
        if (_guitarShiftValid) return _guitarShiftZ;
        _guitarShiftValid = true;
        _guitarShiftZ = 0f;
        if (_instrument is null || _sk is null || _skeletonHost is null) return 0f;
        EnsureTorsoFront();
        if (_torsoFront.Count == 0) return 0f;

        Vector3 pg = variant switch
        {
            0 => new Vector3(-0.105f, 1.030f, 0.175f),
            1 => new Vector3(-0.108f, 1.010f, 0.160f),
            _ => new Vector3(-0.110f, 1.000f, 0.175f),
        };
        pg.Y *= ShoulderScale();
        pg.Z += _body switch { 1 => 0.014f, 2 => 0.032f, _ => 0f };
        float neckUp = variant switch { 0 => 25f, 1 => 23f, _ => 22f };
        float tilt = variant switch { 0 => 13f, 1 => 14f, _ => 12f };
        float a = Mathf.DegToRad(neckUp);
        Vector3 U = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f).Normalized();
        float tr = Mathf.DegToRad(tilt);
        Vector3 N = new Vector3(0f, Mathf.Sin(tr), Mathf.Cos(tr)).Normalized();
        Vector3 V = U.Cross(N).Normalized();
        Basis gBasis = new(V, N, -U);

        float maxPen = float.NegativeInfinity;
        foreach (Node child in _instrument.GetChildren())
            MeasureTorsoPenetration(child, Transform3D.Identity, gBasis, pg, ref maxPen);
        if (float.IsNegativeInfinity(maxPen)) return 0f;
        float margin = 0.004f + (variant == 1 ? 0.030f : 0.015f);
        _guitarShiftZ = Mathf.Max(0f, maxPen + margin);
        return _guitarShiftZ;
    }

    private void EnsureTorsoFront()
    {
        string key = $"{_gender}/{_body}/{_outfit}";
        if (_torsoKey == key && _torsoFront.Count > 0) return;
        _torsoFront.Clear();
        _torsoKey = key;
        if (_skeletonHost is null) return;
        var wanted = new HashSet<string> { "Body" };
        OutfitCatalog.ApplyVisibility(_gender == "male" ? 0 : 1, _outfit, (name, visible) =>
        {
            if (visible) wanted.Add(name);
        });
        CollectTorsoFront(_skeletonHost, Transform3D.Identity, wanted);
    }

    private void CollectTorsoFront(Node node, Transform3D parentXf, HashSet<string> wanted)
    {
        Transform3D xf = node is Node3D n3 ? parentXf * n3.Transform : parentXf;
        if (node is MeshInstance3D mi && mi.Mesh is not null && wanted.Contains(mi.Name.ToString()))
        {
            for (var s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                Vector3[] verts = mi.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                foreach (Vector3 v in verts)
                {
                    Vector3 p = xf * v;
                    if (Mathf.Abs(p.X) > 0.26f || p.Y < 0.72f || p.Y > 1.42f) continue;
                    int ix = Mathf.FloorToInt((p.X + 0.4f) / TorsoCell);
                    int iy = Mathf.FloorToInt((p.Y - 0.7f) / TorsoCell);
                    int cell = (ix << 16) | (iy & 0xffff);
                    if (!_torsoFront.TryGetValue(cell, out float z) || p.Z > z) _torsoFront[cell] = p.Z;
                }
            }
        }
        foreach (Node child in node.GetChildren()) CollectTorsoFront(child, xf, wanted);
    }

    private void MeasureTorsoPenetration(Node node, Transform3D parentXf, Basis gBasis, Vector3 pg, ref float maxPen)
    {
        Transform3D xf = node is Node3D n3 ? parentXf * n3.Transform : parentXf;
        if (node is MeshInstance3D mi && mi.Mesh is not null)
        {
            for (var s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                Vector3[] verts = mi.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                foreach (Vector3 v in verts)
                {
                    Vector3 l = xf * v;
                    // Body only: neck and headstock sit along local -Z.
                    if (l.Z < -0.33f || l.Z > 0.36f) continue;
                    Vector3 w = pg + gBasis * l;
                    int ix = Mathf.FloorToInt((w.X + 0.4f) / TorsoCell);
                    int iy = Mathf.FloorToInt((w.Y - 0.7f) / TorsoCell);
                    float front = float.NegativeInfinity;
                    for (var dx = -1; dx <= 1; dx++)
                        for (var dy = -1; dy <= 1; dy++)
                        {
                            int cell = ((ix + dx) << 16) | ((iy + dy) & 0xffff);
                            if (_torsoFront.TryGetValue(cell, out float fz)) front = Mathf.Max(front, fz);
                        }
                    if (!float.IsNegativeInfinity(front)) maxPen = Mathf.Max(maxPen, front - w.Z);
                }
            }
        }
        foreach (Node child in node.GetChildren()) MeasureTorsoPenetration(child, xf, gBasis, pg, ref maxPen);
    }

    private void EnsurePick()
    {
        if (_holder is null) return;
        if (_pick is not null && GodotObject.IsInstanceValid(_pick)) return;
        _pick = new MeshInstance3D
        {
            Name = "GuitarPick",
            Mesh = new CylinderMesh
            {
                TopRadius = 0.0135f,
                BottomRadius = 0.0118f,
                Height = 0.0024f,
                RadialSegments = 3,
                Rings = 1,
            },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.52f, 0.11f, 0.04f),
                Roughness = 0.34f,
                Metallic = 0.0f,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _holder.AddChild(_pick);
        _pick.Visible = false;
    }

    private void ShowSticks()
    {
        if (_stickL is not null)
        {
            _stickL.Visible = true;
            _stickR!.Visible = true;
        }
    }

    private void HideSticks()
    {
        if (_stickL is not null)
        {
            _stickL.Visible = false;
            _stickR!.Visible = false;
        }
    }

    private void EnsureStrap()
    {
        if (_holder is null) return;
        if (_strapNode is not null && GodotObject.IsInstanceValid(_strapNode)) return;
        _strapMesh = new ImmediateMesh();
        _strapNode = new MeshInstance3D
        {
            Name = "GuitarStrap",
            Mesh = _strapMesh,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = MakeStrapTexture(),
                AlbedoColor = Colors.White,
                Roughness = 0.5f,
                Metallic = 0.05f,
                MetallicSpecular = 0.45f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
                TextureRepeat = true,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
        };
        _holder.AddChild(_strapNode);
        _strapRivets = new MeshInstance3D[2];
        var rivetMat = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.84f, 0.86f), Metallic = 1f, Roughness = 0.2f };
        for (var i = 0; i < 2; i++)
        {
            _strapRivets[i] = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.009f, BottomRadius = 0.009f, Height = 0.008f, RadialSegments = 16 },
                MaterialOverride = rivetMat,
            };
            _strapNode.AddChild(_strapRivets[i]);
        }
    }

    [Obsolete]
    private static ImageTexture MakeStrapTexture()
    {
        const int w = 64, h = 256;
        var img = Image.Create(w, h, false, Image.Format.Rgb8);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1), v = y / (float)(h - 1);
                float grain = 0.5f + 0.5f * Mathf.Sin(x * 1.3f + y * 0.21f + Mathf.Sin(y * 0.09f) * 2.2f);
                float edge = 1f - 0.30f * Mathf.Pow(Mathf.Abs(u - 0.5f) * 2f, 6f);
                Color c = new Color(0.105f, 0.082f, 0.070f) * ((0.82f + 0.24f * grain) * edge);
                bool nearStitch = Mathf.Abs(u - 0.11f) < 0.024f || Mathf.Abs(u - 0.89f) < 0.024f;
                if (nearStitch && (y / 7) % 2 == 0)
                {
                    c = c.Lerp(new Color(0.72f, 0.62f, 0.45f), 0.85f);
                }
                img.SetPixel(x, y, new Color(c.R, c.G, c.B, 1f));
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    private void HideStrap()
    {
        if (_strapNode is not null && GodotObject.IsInstanceValid(_strapNode)) _strapNode.Visible = false;
    }

    private void UpdateStrap(Transform3D gx, int variant, float scale, Vector3 shL, float extraZ)
    {
        if (_strapMesh is null || _strapNode is null) return;
        _strapNode.Visible = true;
        Vector3 upper = gx * _strapUpperLocal;
        Vector3 tail = gx * _strapTailLocal;

        bool thickOutfit = _outfit == 1 || _outfit == 4 || (_gender == "male" && (_outfit == 3 || _outfit == 10)) || (_gender == "female" && (_outfit == 2 || _outfit == 5));
        float padFront = extraZ + (thickOutfit ? 0f : -0.007f) + (_gender == "female" ? 0.003f : 0f);
        float padBack = extraZ + (thickOutfit ? 0f : -0.012f) + (_gender == "female" ? 0.003f : 0f);
        float padSide = extraZ * 0.65f + (thickOutfit ? 0f : -0.010f);
        float s = scale;

        Vector3[] pts =
        {
            upper,
            new Vector3(0.085f * s, 1.245f * s, 0.143f * s + padFront * 0.8f),
            new Vector3(0.112f * s, 1.295f * s, 0.130f * s + padFront * 0.85f),
            new Vector3(0.132f * s, 1.335f * s, 0.114f * s + padFront * 0.9f),
            new Vector3(0.150f * s, 1.362f * s, 0.105f * s + padFront * 0.9f),
            new Vector3(0.160f * s, 1.386f * s, 0.022f * s),
            new Vector3(0.148f * s, 1.375f * s, -0.064f * s - padBack * 0.5f),
            new Vector3(0.125f * s, 1.340f * s, -0.085f * s - padBack * 0.8f),
            new Vector3(0.095f * s, 1.292f * s, -0.102f * s - padBack * 0.95f),
            new Vector3(0.045f * s, 1.210f * s, -0.106f * s - padBack),
            new Vector3(-0.020f * s, 1.120f * s, -0.104f * s - padBack),
            new Vector3(-0.085f * s, 1.030f * s, -0.089f * s - padBack),
            new Vector3(-0.140f * s, 0.965f * s, -0.060f * s - padBack * 0.8f),
            new Vector3(-(0.184f * s + padSide), 0.940f * s, -0.005f),
            new Vector3(-(0.160f * s + padSide * 0.2f), 0.930f * s, 0.112f * s + padFront * 0.7f),
            new Vector3(-0.240f * s, 0.925f * s, 0.150f * s),
            tail,
        };
        if (_sk is not null)
        {
            var chestBone = B("DEF-spine.004");
            if (chestBone >= 0)
            {
                var chestXf = GlobalNow(chestBone) * _rest[chestBone].AffineInverse();
                for (var ci = 1; ci <= 9 && ci < pts.Length; ci++)
                    pts[ci] = chestXf * pts[ci] + new Vector3(0f, 0f, pts[ci].Z >= 0f ? 0.008f : -0.006f);
            }
        }
        Vector3[] nr =
        {
            new(0.05f, 0.15f, 1f),
            new(0.05f, 0.2f, 1f),
            new(0.1f, 0.35f, 0.95f),
            new(0.15f, 0.6f, 0.8f),
            new(0.05f, 0.9f, 0.45f),
            new(0f, 1f, 0.05f),
            new(0f, 0.85f, -0.5f),
            new(0.05f, 0.45f, -0.9f),
            new(0f, 0.15f, -1f),
            new(0f, 0f, -1f),
            new(0f, 0f, -1f),
            new(0f, 0f, -1f),
            new(-0.5f, -0.05f, -0.88f),
            new(-1f, 0f, -0.1f),
            new(-0.7f, 0f, 0.7f),
            new(-0.35f, 0f, 0.95f),
            new(0.05f, 0.1f, 1f),
        };

        const int sub = 6;
        const float halfW = 0.023f;
        const float thick = 0.0055f;
        const float lift = 0.004f;
        int segs = pts.Length - 1;
        int rings = segs * sub + 1;
        Vector3[] rp = new Vector3[rings];
        Vector3[] rn = new Vector3[rings];
        int k = 0;
        for (var i = 0; i < segs; i++)
        {
            Vector3 p0 = pts[Mathf.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Mathf.Min(i + 2, segs)];
            Vector3 n0 = nr[Mathf.Max(i - 1, 0)], n1 = nr[i], n2 = nr[i + 1], n3 = nr[Mathf.Min(i + 2, segs)];
            for (var j = 0; j < sub; j++)
            {
                float t = j / (float)sub;
                rp[k] = Catmull(p0, p1, p2, p3, t);
                rn[k] = Catmull(n0, n1, n2, n3, t).Normalized();
                k++;
            }
        }
        rp[k] = pts[segs];
        rn[k] = nr[segs].Normalized();

        // ring frame: width axis W = tangent x normal
        Vector3[] ww = new Vector3[rings];
        float[] vv = new float[rings];
        float dist = 0f;
        for (var i = 0; i < rings; i++)
        {
            Vector3 t = (rp[Mathf.Min(i + 1, rings - 1)] - rp[Mathf.Max(i - 1, 0)]).Normalized();
            Vector3 w = t.Cross(rn[i]);
            ww[i] = w.LengthSquared() > 1e-8f ? w.Normalized() : new Vector3(1, 0, 0);
            if (i > 0) dist += (rp[i] - rp[i - 1]).Length();
            vv[i] = dist / 0.10f;
        }

        _strapMesh.ClearSurfaces();
        _strapMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < rings - 1; i++)
        {
            Vector3 n0 = rn[i], n1 = rn[i + 1], w0 = ww[i], w1 = ww[i + 1];
            Vector3 oA0 = rp[i] + n0 * (lift + thick) + w0 * halfW;
            Vector3 oB0 = rp[i] + n0 * (lift + thick) - w0 * halfW;
            Vector3 iA0 = rp[i] + n0 * lift + w0 * halfW;
            Vector3 iB0 = rp[i] + n0 * lift - w0 * halfW;
            Vector3 oA1 = rp[i + 1] + n1 * (lift + thick) + w1 * halfW;
            Vector3 oB1 = rp[i + 1] + n1 * (lift + thick) - w1 * halfW;
            Vector3 iA1 = rp[i + 1] + n1 * lift + w1 * halfW;
            Vector3 iB1 = rp[i + 1] + n1 * lift - w1 * halfW;
            float v0 = vv[i], v1 = vv[i + 1];
            // outer leather face
            StrapQuad(oA0, oB0, oB1, oA1, n0, n1, 0f, 1f, v0, v1);
            // inner face
            StrapQuad(iA0, iA1, iB1, iB0, -n0, -n1, 0f, 1f, v0, v1);
            // side walls
            StrapQuad(iA0, oA0, oA1, iA1, w0, w1, 0f, 0f, v0, v1);
            StrapQuad(iB0, iB1, oB1, oB0, -w0, -w1, 1f, 1f, v0, v1);
        }
        // end caps
        {
            Vector3 n = rn[0], w = ww[0];
            Vector3 tdir = (rp[1] - rp[0]).Normalized();
            StrapQuad(rp[0] + n * lift - w * halfW, rp[0] + n * lift + w * halfW, rp[0] + n * (lift + thick) + w * halfW, rp[0] + n * (lift + thick) - w * halfW, -tdir, -tdir, 0f, 1f, 0f, 0f);
            int e = rings - 1;
            n = rn[e]; w = ww[e];
            tdir = (rp[e] - rp[e - 1]).Normalized();
            StrapQuad(rp[e] + n * lift - w * halfW, rp[e] + n * lift + w * halfW, rp[e] + n * (lift + thick) + w * halfW, rp[e] + n * (lift + thick) - w * halfW, tdir, tdir, 0f, 1f, 0f, 0f);
        }
        _strapMesh.SurfaceEnd();
        _strapNode.Transform = Transform3D.Identity;

        if (_strapRivets is not null)
        {
            Vector3 instN = gx.Basis.Y.Normalized();
            Basis rb = new Basis(new Quaternion(Vector3.Up, instN));
            _strapRivets[0].Transform = new Transform3D(rb, upper + instN * (lift + thick + 0.004f));
            _strapRivets[1].Transform = new Transform3D(rb, tail + instN * (lift + thick + 0.004f));
        }
    }

    private void StrapQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, float ua, float ub, float v0, float v1)
    {
        AddStrapVert(a, na, ua, v0);
        AddStrapVert(b, nb, ub, v0);
        AddStrapVert(c, nb, ub, v1);
        AddStrapVert(a, na, ua, v0);
        AddStrapVert(c, nb, ub, v1);
        AddStrapVert(d, na, ua, v1);
    }

    private void AddStrapVert(Vector3 p, Vector3 n, float u, float v)
    {
        _strapMesh!.SurfaceSetNormal(n);
        _strapMesh.SurfaceSetUV(new Vector2(u, v));
        _strapMesh.SurfaceAddVertex(p);
    }

    private static Vector3 Catmull(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    public void SetInstrumentColor(int index)
    {
        _instrumentColor = Mathf.Clamp(index, 0, 5);
        if (_instrument is not null && GodotObject.IsInstanceValid(_instrument) && _kind >= 1 && _kind <= 6)
            InstrumentTint.Apply(_instrument, _kind, _instrumentColor);
    }

    public void SetMic(bool on)
    {
        _micOn = on;
        if (on) EnsureMic();
        UpdateMic();
    }

    private void EnsureMic()
    {
        if (_holder is null) return;
        if (_micStand is null || !GodotObject.IsInstanceValid(_micStand))
        {
            _micStand = LoadMic("MicrophoneStand");
            if (_micStand is not null) { _holder.AddChild(_micStand); _micStand.Visible = false; }
        }
        if (_micBoom is null || !GodotObject.IsInstanceValid(_micBoom))
        {
            _micBoom = LoadMic("MicBoomStand");
            if (_micBoom is not null) { _holder.AddChild(_micBoom); _micBoom.Visible = false; }
        }
        _micMouthValid = false;
    }

    private Node3D? LoadMic(string file)
    {
        if (!_micPacked.TryGetValue(file, out PackedScene? packed))
        {
            packed = GD.Load<PackedScene>($"res://assets/instruments/{file}.glb");
            if (packed is null) { GD.PushError($"Missing microphone asset: {file}"); return null; }
            _micPacked[file] = packed;
        }
        return packed.Instantiate<Node3D>();
    }

    private void UpdateMic()
    {
        bool show = _micOn;
        bool drums = _kind == 4;
        if (_micStand is not null && GodotObject.IsInstanceValid(_micStand)) _micStand.Visible = show && !drums;
        if (_micBoom is not null && GodotObject.IsInstanceValid(_micBoom)) _micBoom.Visible = show && drums;
        if (!show || _sk is null) return;
        if (_micStand is null || _micBoom is null) EnsureMic();
        if ((!drums && (_micStand is null || !GodotObject.IsInstanceValid(_micStand))) ||
            (drums && (_micBoom is null || !GodotObject.IsInstanceValid(_micBoom)))) return;

        if (!_micMouthValid)
        {
            int l = B("DEF-lip.T.L"), r = B("DEF-lip.T.R");
            if (l >= 0 && r >= 0)
                _micMouth = (_rest[l].Origin + _rest[r].Origin) * 0.5f;
            else
                _micMouth = new Vector3(0f, 1.455f, 0.14f);
            _micMouthValid = true;
        }

        if (drums)
        {
            float s = Mathf.Clamp(_micMouth.Y / 1.19f, 0.78f, 1.15f);
            Vector3 pos = new Vector3(_micMouth.X + 0.47f * s, 0f, _micMouth.Z + 0.105f * s - 0.435f * s);
            _micBoom!.Transform = new Transform3D(new Basis(new Vector3(s, 0, 0), new Vector3(0, s, 0), new Vector3(0, 0, s)), pos);
        }
        else
        {
            float s = Mathf.Clamp(_micMouth.Y / 1.455f, 0.80f, 1.12f);
            Vector3 pos = new Vector3(_micMouth.X * 0.9f, 0f, _micMouth.Z + 0.105f * s + 0.070f * s + 0.050f * s);
            _micStand!.Transform = new Transform3D(new Basis(new Vector3(s, 0, 0), new Vector3(0, s, 0), new Vector3(0, 0, s)), pos);
        }
    }

    private Vector3 OriginOf(int b) => GlobalNow(b).Origin;

    private int Idx(string name) => _idx.TryGetValue(name, out int i) ? i : -1;

    private static int SideSlot(string side) => side == "L" ? 0 : 1;

    private static int FingerSlot(string key) => key switch
    {
        "f_index" => 0,
        "f_middle" => 1,
        "f_ring" => 2,
        "f_pinky" => 3,
        "thumb" => 4,
        _ => -1,
    };

    private bool TryFinger(string key, string side, out FingerRig rig)
    {
        int si = SideSlot(side);
        int fi = FingerSlot(key);
        if (fi >= 0 && _hasFinger[si, fi]) { rig = _fingerRigs[si, fi]; return true; }
        rig = default;
        return false;
    }

    private void CacheBoneRefs()
    {
        for (var si = 0; si < 2; si++)
        {
            string s = si == 0 ? "L" : "R";
            _armUpper[si] = Idx($"DEF-upper_arm.{s}");
            _armFore[si] = Idx($"DEF-forearm.{s}");
            _armHand[si] = Idx($"DEF-hand.{s}");
            _handMid[si] = Idx($"DEF-f_middle.01.{s}");
            _handIndex[si] = Idx($"DEF-f_index.01.{s}");
            _handPinky[si] = Idx($"DEF-f_pinky.01.{s}");
            _legThigh[si] = Idx($"DEF-thigh.{s}");
            _legShin[si] = Idx($"DEF-shin.{s}");
            _legFoot[si] = Idx($"DEF-foot.{s}");
            _restHandF[si] = Vector3.Right;
            _restHandP[si] = Vector3.Down;
            _restHandT[si] = Vector3.Back;
            int h = _armHand[si], mid = _handMid[si], idx = _handIndex[si], pnk = _handPinky[si];
            if (h < 0 || mid < 0 || idx < 0 || pnk < 0) continue;
            Vector3 wrist = _rest[h].Origin;
            Vector3 f = (_rest[mid].Origin - wrist).Normalized();
            Vector3 across = (_rest[pnk].Origin - _rest[idx].Origin).Normalized();
            Vector3 p = (si == 0 ? -1f : 1f) * f.Cross(across);
            p = (p - f * p.Dot(f)).Normalized();
            _restHandF[si] = f;
            _restHandP[si] = p;
            _restHandT[si] = f.Cross(p);
        }
    }

    private void BuildFingers()
    {
        for (var si = 0; si < 2; si++)
            for (var fi = 0; fi < 5; fi++) { _hasFinger[si, fi] = false; _fingerRigs[si, fi] = default; }
        if (_sk is null) return;
        foreach (var side in new[] { "L", "R" })
        {
            foreach (var f in new[] { "f_index", "f_middle", "f_ring", "f_pinky" })
            {
                string p = $"DEF-{f}";
                if (!_idx.TryGetValue($"{p}.01.{side}", out int b1) ||
                    !_idx.TryGetValue($"{p}.02.{side}", out int b2) ||
                    !_idx.TryGetValue($"{p}.03.{side}", out int b3)) continue;
                Vector3 baseP = _rest[b1].Origin, midP = _rest[b2].Origin, tipP = _rest[b3].Origin;
                Vector3 palm = Vector3.Zero; int n = 0;
                foreach (var pn in new[] { "palm.01", "palm.02", "palm.03", "palm.04" })
                    if (_idx.TryGetValue($"DEF-{pn}.{side}", out int pi)) { palm += _rest[pi].Origin; n++; }
                if (n == 0) palm = _rest[_idx[$"DEF-hand.{side}"]].Origin;
                palm /= n;
                Vector3 dir = (tipP - baseP).Normalized();
                Vector3 toPalm = palm - midP;
                Vector3 axis = dir.Cross(toPalm);
                axis = axis.LengthSquared() > 1e-10f ? axis.Normalized() : new Vector3(1, 0, 0);
                int si = SideSlot(side), fi = FingerSlot(f);
                _fingerRigs[si, fi] = new FingerRig(b1, b2, b3, axis);
                _hasFinger[si, fi] = true;
            }
            if (_idx.TryGetValue($"DEF-thumb.01.{side}", out int t1) &&
                _idx.TryGetValue($"DEF-thumb.02.{side}", out int t2) &&
                _idx.TryGetValue($"DEF-thumb.03.{side}", out int t3))
            {
                Vector3 baseP = _rest[t1].Origin, midP = _rest[t2].Origin, tipP = _rest[t3].Origin;
                Vector3 wristP = _rest[_idx[$"DEF-hand.{side}"]].Origin;
                Vector3 dir = (tipP - baseP).Normalized();
                Vector3 toPalm = (wristP + new Vector3(0, -0.06f, 0.05f)) - midP;
                Vector3 axis = dir.Cross(toPalm);
                axis = axis.LengthSquared() > 1e-10f ? axis.Normalized() : new Vector3(0, 1, 0);
                int si = SideSlot(side);
                _fingerRigs[si, 4] = new FingerRig(t1, t2, t3, axis);
                _hasFinger[si, 4] = true;
            }
        }
    }

    // ---- pose math --------------------------------------------------------

    private int B(string name) => _idx.TryGetValue(name, out int i) ? i : -1;

    private Transform3D GlobalNow(int b)
    {
        if (b < 0) return Transform3D.Identity;
        if (_over.TryGetValue(b, out Transform3D g)) return g;
        return GlobalNow(_sk!.GetBoneParent(b)) * _restLocal[b];
    }

    private Transform3D GlobalNow(string name) => GlobalNow(B(name));

    private Vector3 OriginOf(string name) => GlobalNow(name).Origin;

    private void SetRoot(string name, Quaternion q, Vector3 offset)
    {
        int b = B(name);
        if (b < 0) return;
        _posed.Add(b);
        _over[b] = new Transform3D(new Basis(q) * _rest[b].Basis, _rest[b].Origin + offset);
    }

    private void SetDelta(string name, Quaternion q)
    {
        int b = B(name);
        if (b < 0) return;
        _posed.Add(b);
        Vector3 origin = GlobalNow(_sk!.GetBoneParent(b)) * _restLocal[b].Origin;
        _over[b] = new Transform3D(new Basis(q) * _rest[b].Basis, origin);
    }

    private static Quaternion Rot(Vector3 axis, float deg) => new(axis.Normalized(), Mathf.DegToRad(deg));

    private static Quaternion Between(Vector3 from, Vector3 to) => new(from.Normalized(), to.Normalized());

    private void AimArm(string side, Vector3 shoulder, Vector3 target, Vector3 pole, float rollUpper = 0f, float rollFore = 0f, Vector3? palmDesired = null)
    {
        int si = SideSlot(side);
        int bu = _armUpper[si], be = _armFore[si], bh = _armHand[si];
        if (bu < 0 || be < 0 || bh < 0) return;

        Vector3 restS = _rest[bu].Origin;
        Vector3 restE = _rest[be].Origin;
        Vector3 restW = _rest[bh].Origin;
        float l1 = (restE - restS).Length();
        float l2 = (restW - restE).Length();
        Vector3 toTarget = target - shoulder;
        float d = Mathf.Clamp(toTarget.Length(), Mathf.Abs(l1 - l2) + 0.005f, l1 + l2 - 0.004f);
        Vector3 dir = toTarget.LengthSquared() > 1e-9f ? toTarget.Normalized() : new Vector3(0, -1, 0);
        Vector3 wrist = shoulder + dir * d;
        float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(l1 * l1 - a * a, 0f));
        Vector3 poleVec = pole - shoulder;
        Vector3 perp = poleVec - dir * poleVec.Dot(dir);
        if (perp.LengthSquared() < 1e-8f) perp = new Vector3(0, 0, 1);
        perp = perp.Normalized();
        Vector3 elbow = shoulder + dir * a + perp * h;

        Vector3 restDirU = (restE - restS).Normalized();
        Quaternion q1 = Between(restDirU, (elbow - shoulder).Normalized());
        if (Mathf.Abs(rollUpper) > 1e-4f) q1 = Rot((elbow - shoulder).Normalized(), rollUpper) * q1;
        _posed.Add(bu);
        _over[bu] = new Transform3D(new Basis(q1) * _rest[bu].Basis, shoulder);

        Vector3 elbowNow = GlobalNow(be).Origin;
        Vector3 restDirF = (restW - restE).Normalized();
        Vector3 foreDir = (wrist - elbowNow).Normalized();
        Quaternion q2 = Between(restDirF, foreDir);
        if (palmDesired.HasValue)
        {
            Vector3 pa = new Basis(q2) * RestPalmNormal(side);
            Vector3 pb = palmDesired.Value;
            pa -= foreDir * pa.Dot(foreDir);
            pb -= foreDir * pb.Dot(foreDir);
            if (pa.LengthSquared() > 1e-8f && pb.LengthSquared() > 1e-8f)
            {
                pa = pa.Normalized();
                pb = pb.Normalized();
                q2 = new Quaternion(foreDir, Mathf.Atan2(foreDir.Dot(pa.Cross(pb)), pa.Dot(pb))) * q2;
            }
        }
        else if (Mathf.Abs(rollFore) > 1e-4f) q2 = Rot(foreDir, rollFore) * q2;
        _posed.Add(be);
        _over[be] = new Transform3D(new Basis(q2) * _rest[be].Basis, elbowNow);

        Vector3 wristNow = GlobalNow(bh).Origin;
        _over[bh] = new Transform3D(new Basis(Quaternion.Identity) * _rest[bh].Basis, wristNow);
        _posed.Add(bh);
    }

    private Quaternion HandFrame(string side, Vector3 fingersDesired, Vector3 palmDesired)
    {
        int si = SideSlot(side);
        int h = _armHand[si], mid = _handMid[si], idx = _handIndex[si], pnk = _handPinky[si];
        if (h < 0 || mid < 0 || idx < 0 || pnk < 0) return Quaternion.Identity;
        Vector3 wrist = _rest[h].Origin;
        Vector3 f = (_rest[mid].Origin - wrist).Normalized();
        Vector3 across = (_rest[pnk].Origin - _rest[idx].Origin).Normalized();
        // Mirrored rest hands flip the cross product: the left palm normal is
        // -f x across, the right palm normal is +f x across.
        Vector3 p = (side == "L" ? -1f : 1f) * f.Cross(across);
        p = (p - f * p.Dot(f)).Normalized();
        Basis restFrame = new(f, p, f.Cross(p));
        Vector3 fd = fingersDesired.Normalized();
        Vector3 pd = palmDesired - fd * palmDesired.Dot(fd);
        if (pd.LengthSquared() < 1e-8f) return Quaternion.Identity;
        pd = pd.Normalized();
        Basis desFrame = new(fd, pd, fd.Cross(pd));
        return (desFrame * restFrame.Transposed()).GetRotationQuaternion();
    }

    private Vector3 FingerTipOffset(string side, Quaternion handDelta, string key, float a1, float a2, float a3, float splayDeg = 0f)
    {
        if (!TryFinger(key, side, out FingerRig f)) return Vector3.Zero;
        Quaternion abd = Mathf.Abs(splayDeg) < 1e-3f
            ? Quaternion.Identity
            : new Quaternion((handDelta * RestPalmNormal(side)).Normalized(), Mathf.DegToRad(splayDeg));
        Quaternion baseDelta = abd * handDelta;
        Vector3 axis = (baseDelta * f.Axis).Normalized();
        Quaternion c1 = new Quaternion(axis, Mathf.DegToRad(a1)) * baseDelta;
        Quaternion c2 = new Quaternion(axis, Mathf.DegToRad(a2)) * c1;
        Quaternion c3 = new Quaternion(axis, Mathf.DegToRad(a3)) * c2;
        int bh = _armHand[SideSlot(side)];
        if (bh < 0) return Vector3.Zero;
        Vector3 wristRest = _rest[bh].Origin;
        Vector3 o1 = new Basis(handDelta) * (_rest[f.B1].Origin - wristRest);
        Vector3 d12 = _rest[f.B2].Origin - _rest[f.B1].Origin;
        Vector3 o2 = o1 + new Basis(c1) * d12;
        Vector3 d23 = _rest[f.B3].Origin - _rest[f.B2].Origin;
        Vector3 o3 = o2 + new Basis(c2) * d23;
        Vector3 tip = o3 + new Basis(c3) * _rest[f.B3].Basis.Y.Normalized() * 0.02f;
        return tip;
    }

    private Vector3 ThumbTipOffset(string side, Quaternion handDelta, float ftDeg, float ptDeg, float ttDeg,
        float c1, float c2, float c3)
    {
        if (!TryFinger("thumb", side, out FingerRig f)) return Vector3.Zero;
        int bh = _armHand[SideSlot(side)];
        if (bh < 0) return Vector3.Zero;
        RestHandAxes(side, out Vector3 rf, out Vector3 rp, out Vector3 rt);
        Quaternion extra = new Quaternion(rt, Mathf.DegToRad(ttDeg))
            * new Quaternion(rp, Mathf.DegToRad(ptDeg))
            * new Quaternion(rf, Mathf.DegToRad(ftDeg));
        Quaternion baseDelta = handDelta * extra;
        Vector3 axis = (baseDelta * f.Axis).Normalized();
        Quaternion c1Q = new Quaternion(axis, Mathf.DegToRad(c1)) * baseDelta;
        Quaternion c2Q = new Quaternion(axis, Mathf.DegToRad(c2)) * c1Q;
        Quaternion c3Q = new Quaternion(axis, Mathf.DegToRad(c3)) * c2Q;
        Vector3 wristRest = _rest[bh].Origin;
        Vector3 o1 = new Basis(handDelta) * (_rest[f.B1].Origin - wristRest);
        Vector3 o2 = o1 + new Basis(c1Q) * (_rest[f.B2].Origin - _rest[f.B1].Origin);
        Vector3 o3 = o2 + new Basis(c2Q) * (_rest[f.B3].Origin - _rest[f.B2].Origin);
        return o3 + new Basis(c3Q) * _rest[f.B3].Basis.Y.Normalized() * 0.02f;
    }

    private static readonly Vector3 LocalUp = new(0f, 1f, 0f);

    private void SolveLocalFinger(Quaternion q, string key, float a3, Vector3 want,
        out float a1, out float a2, out float splay)
    {
        float lo1 = 0f, hi1 = 115f, lo2 = 5f, hi2 = 115f, lo3 = -75f, hi3 = 75f;
        a1 = 30f; a2 = 55f; splay = 0f;
        float bestErr = float.MaxValue;
        for (var pass = 0; pass < 4; pass++)
        {
            int steps = pass == 0 ? 8 : 6;
            for (var i = 0; i <= steps; i++)
            {
                float c1 = lo1 + (hi1 - lo1) * i / steps;
                for (var j = 0; j <= steps; j++)
                {
                    float c2 = lo2 + (hi2 - lo2) * j / steps;
                    for (var k = 0; k <= steps; k++)
                    {
                        float c3 = lo3 + (hi3 - lo3) * k / steps;
                        Vector3 off = FingerTipOffset("L", q, key, c1, c2, a3, c3);
                        float err = (off - want).LengthSquared();
                        if (err < bestErr) { bestErr = err; a1 = c1; a2 = c2; splay = c3; }
                    }
                }
            }
            float s1 = (hi1 - lo1) / steps, s2 = (hi2 - lo2) / steps, s3 = (hi3 - lo3) / steps;
            lo1 = Mathf.Max(0f, a1 - s1); hi1 = Mathf.Min(120f, a1 + s1);
            lo2 = Mathf.Max(0f, a2 - s2); hi2 = Mathf.Min(120f, a2 + s2);
            lo3 = Mathf.Max(-80f, splay - s3); hi3 = Mathf.Min(80f, splay + s3);
        }
    }

    private void SolveLeftGrip(int variant, Vector3 fit)
    {
        // shortcut: angles depend on hand size; _leftGripReady resets on attach/rebuild.
        if (_leftGripReady && _leftGripVariant == variant && _leftGripFit == fit) return;
        _leftGripReady = true;
        _leftGripVariant = variant;
        _leftGripFit = fit;
        Quaternion q = HandFrame("L", LocalUp, new Vector3(-1f, 0f, 0f));
        float fretZ = Mathf.Lerp(-fit.Y, -fit.Z, 0.36f);
        float half = variant == 2 ? 0.0186f : variant == 1 ? 0.0210f : 0.0202f;
        float spacing = variant == 2 ? half * 2f / 3f : half * 2f / 5f;
        float[] tx, tz;
        if (variant == 2)
        {
            tx = new[] { spacing * 1.5f, spacing * 0.5f, spacing * 1.5f, spacing * 1.5f };
            tz = new[] { fretZ - 0.028f, fretZ - 0.010f, fretZ + 0.008f, fretZ + 0.044f };
        }
        else
        {
            tx = new[] { spacing * 0.5f, -spacing * 0.5f, spacing * 1.5f, spacing * 2.5f };
            tz = new[] { fretZ - 0.022f, fretZ - 0.004f, fretZ + 0.014f, fretZ + 0.032f };
        }
        const float a3 = 28f;
        _leftA1[1] = 26f;
        _leftA2[1] = 46f;
        _leftSplay[1] = 0f;
        _leftMidOff = FingerTipOffset("L", q, "f_middle", _leftA1[1], _leftA2[1], a3, _leftSplay[1]);
        _leftMidContact = new Vector3(tx[1], fit.X, tz[1]);
        Vector3 wristLocal = _leftMidContact - _leftMidOff;
        string[] keys = { "f_index", "f_middle", "f_ring", "f_pinky" };
        for (var i = 0; i < 4; i++)
        {
            if (i == 1) continue;
            Vector3 want = new Vector3(tx[i], fit.X, tz[i]) - wristLocal;
            SolveLocalFinger(q, keys[i], a3, want, out _leftA1[i], out _leftA2[i], out _leftSplay[i]);
        }
        // Thumb pad rests on the back of the neck (bevel radius ~8 mm).
        float neckBack = variant == 1 ? 0.020f : variant == 2 ? 0.012f : 0.006f;
        float wantThumbY = neckBack - 0.008f;
        float loTt = 5f, hiTt = 80f;
        for (var i = 0; i < 14; i++)
        {
            float mid = (loTt + hiTt) * 0.5f;
            float tipY = wristLocal.Y + ThumbTipOffset("L", q, 0f, -60f, mid, 8f, 18f, 12f).Y;
            if (tipY > wantThumbY) loTt = mid; else hiTt = mid;
        }
        _leftThumbTt = (loTt + hiTt) * 0.5f;
    }

    private Vector3 GripOffset(string side, Quaternion handDelta, float[] a1, float[] a2, float[] a3)
    {
        string[] keys = { "f_index", "f_middle", "f_ring", "f_pinky" };
        Vector3 sum = Vector3.Zero;
        int n = 0;
        int bh = _armHand[SideSlot(side)];
        if (bh < 0) return sum;
        Vector3 wristRest = _rest[bh].Origin;
        for (var i = 0; i < keys.Length; i++)
        {
            if (!TryFinger(keys[i], side, out FingerRig f)) continue;
            Vector3 axis = (handDelta * f.Axis).Normalized();
            Quaternion c1 = new Quaternion(axis, Mathf.DegToRad(a1[i])) * handDelta;
            Vector3 o1 = new Basis(handDelta) * (_rest[f.B1].Origin - wristRest);
            Vector3 o2 = o1 + new Basis(c1) * (_rest[f.B2].Origin - _rest[f.B1].Origin);
            sum += (o1 + o2) * 0.5f;
            n++;
        }
        return n > 0 ? sum / n : sum;
    }

    private void SetHand(string side, Quaternion delta)
    {
        int bh = _armHand[SideSlot(side)];
        if (bh < 0) { return; }
        Vector3 origin = GlobalNow(_sk!.GetBoneParent(bh)) * _restLocal[bh].Origin;
        _over[bh] = new Transform3D(new Basis(delta) * _rest[bh].Basis, origin);
        _posed.Add(bh);
    }

    private void CurlFinger(string key, string side, Quaternion handDelta, float a1, float a2, float a3, float splayDeg = 0f)
    {
        if (!TryFinger(key, side, out FingerRig f)) return;
        // Abduction is a knuckle swing: apply it once to the whole finger.
        Quaternion abd = Mathf.Abs(splayDeg) < 1e-3f
            ? Quaternion.Identity
            : new Quaternion((handDelta * RestPalmNormal(side)).Normalized(), Mathf.DegToRad(splayDeg));
        Quaternion baseDelta = abd * handDelta;
        Vector3 axis = (baseDelta * f.Axis).Normalized();
        Quaternion c1 = new Quaternion(axis, Mathf.DegToRad(a1)) * baseDelta;
        Quaternion c2 = new Quaternion(axis, Mathf.DegToRad(a2)) * c1;
        Quaternion c3 = new Quaternion(axis, Mathf.DegToRad(a3)) * c2;
        SetChildWithGlobalDelta(f.B1, c1);
        SetChildWithGlobalDelta(f.B2, c2);
        SetChildWithGlobalDelta(f.B3, c3);
    }

    private void SetChildWithGlobalDelta(int b, Quaternion delta)
    {
        Vector3 origin = GlobalNow(_sk!.GetBoneParent(b)) * _restLocal[b].Origin;
        _over[b] = new Transform3D(new Basis(delta) * _rest[b].Basis, origin);
        _posed.Add(b);
    }

    // Rest-space axis that lifts hand fingers: +X for both hands, used to tune palm facing.
    private static readonly Vector3 AxisX = new(1, 0, 0);
    private static readonly Vector3 AxisY = new(0, 1, 0);
    private static readonly Vector3 AxisZ = new(0, 0, 1);

    private void BeginFrame()
    {
        _over.Clear();
        _posed.Clear();
        _jawOpen = 0f;
    }

    private void EndFrame()
    {
        if (_sk is null) return;
        ApplyFollowers();
        foreach (int b in _posed)
        {
            Transform3D parentG = GlobalNow(_sk.GetBoneParent(b));
            _sk.SetBonePose(b, parentG.AffineInverse() * _over[b]);
        }
    }

    private static readonly string[] HeadPrefixes =
    {
        "DEF-brow", "DEF-cheek", "DEF-forehead", "DEF-nose", "DEF-temple", "DEF-eye", "DEF-lid",
        "DEF-chin", "DEF-jaw", "DEF-lip", "DEF-ear", "DEF-teeth", "DEF-tongue",
    };

    private static bool IsJawBone(string n)
    {
        return n == "DEF-jaw" || n == "DEF-jaw.L" || n == "DEF-jaw.R" || n == "DEF-chin"
            || n == "DEF-lip.B.L" || n == "DEF-lip.B.R" || n == "DEF-teeth.B" || n == "DEF-tongue"
            || n == "DEF-jaw_master";
    }

    private static bool IsHeadBone(string n)
    {
        foreach (var p in HeadPrefixes)
            if (n.StartsWith(p, StringComparison.Ordinal)) return true;
        return false;
    }

    private void ApplyFollowers()
    {
        if (_sk is null) return;
        // Rigify deform bones export as disconnected roots; bone-weighted skin helpers
        // must follow the limb/torso transform they belong to or the mesh tears.
        Transform3D headX = GlobalNow("DEF-spine.006") * _rest[B("DEF-spine.006")].AffineInverse();
        Transform3D chestX = GlobalNow("DEF-spine.004") * _rest[B("DEF-spine.004")].AffineInverse();
        Transform3D pelvisX = GlobalNow("DEF-spine") * _rest[B("DEF-spine")].AffineInverse();
        Transform3D footLX = GlobalNow("DEF-foot.L") * _rest[B("DEF-foot.L")].AffineInverse();
        Transform3D footRX = GlobalNow("DEF-foot.R") * _rest[B("DEF-foot.R")].AffineInverse();
        Transform3D elbowLX = GlobalNow("DEF-forearm.L") * _rest[B("DEF-forearm.L")].AffineInverse();
        Transform3D elbowRX = GlobalNow("DEF-forearm.R") * _rest[B("DEF-forearm.R")].AffineInverse();
        Transform3D kneeLX = GlobalNow("DEF-shin.L") * _rest[B("DEF-shin.L")].AffineInverse();
        Transform3D kneeRX = GlobalNow("DEF-shin.R") * _rest[B("DEF-shin.R")].AffineInverse();

        for (var b = 0; b < _rest.Length; b++)
        {
            if (_sk.GetBoneParent(b) >= 0) continue;
            string n = _sk.GetBoneName(b);
            Transform3D? x = null;
            if (IsHeadBone(n)) x = headX;
            else if (n.StartsWith("DEF-shoulder", StringComparison.Ordinal) || n.StartsWith("DEF-breast", StringComparison.Ordinal)) x = chestX;
            else if (n.StartsWith("DEF-pelvis", StringComparison.Ordinal)) x = pelvisX;
            else if (n == "DEF-elbow-helper.L") x = elbowLX;
            else if (n == "DEF-elbow-helper.R") x = elbowRX;
            else if (n == "DEF-knee-helper.L") x = kneeLX;
            else if (n == "DEF-knee-helper.R") x = kneeRX;
            else if (n.StartsWith("DEF-toe", StringComparison.Ordinal)) x = n.EndsWith(".L", StringComparison.Ordinal) ? footLX : footRX;
            if (x.HasValue)
            {
                Transform3D g = x.Value * _rest[b];
                if (_jawOpen != 0f && IsJawBone(n) && x.Value == headX)
                {
                    int jaw = B("DEF-jaw");
                    if (jaw >= 0)
                    {
                        Vector3 pivot = headX * _rest[jaw].Origin;
                        var rb = new Basis(Rot(AxisX, _jawOpen));
                        g = new Transform3D(rb, pivot - rb * pivot) * g;
                    }
                }
                _over[b] = g;
                _posed.Add(b);
            }
        }
    }

    private void RebuildPose()
    {
        _leftGripReady = false;
        _poseTime = 0f;
        Update(0f);
    }

    public void Update(float delta)
    {
        if (_sk is null) return;
        delta *= TempoScale;
        _time += delta;
        _poseTime += delta;
        float scale = ShoulderScale();
        float extraZ = _body switch { 1 => 0.014f, 2 => 0.032f, _ => 0f };
        if (_kind == 0)
        {
            _micMouthValid = false;
            UpdateMic();
            BeginFrame();
            PoseSinger(scale, extraZ);
            EndFrame();
            UpdateMic();
            return;
        }
        BeginFrame();
        if (_kind == 1 && _electricLead)
        {
            PoseElectricLead(scale, extraZ);
            EndFrame();
            UpdateMic();
            return;
        }
        switch (_kind)
        {
            case 1: PoseGuitar(scale, extraZ, 0f); break;
            case 2: PoseGuitar(scale, extraZ, 1f); break;
            case 3: PoseGuitar(scale, extraZ, 2f); break;
            case 4: PoseDrums(extraZ); break;
            case 5: PoseKeyboard(scale, extraZ); break;
            case 6: PoseTurntable(scale, extraZ); break;
        }
        EndFrame();
        UpdateMic();
    }

    private float ShoulderScale()
    {
        int b = B("DEF-upper_arm.L");
        float y = b >= 0 ? _rest[b].Origin.Y : 1.31f;
        return Mathf.Clamp(y / 1.31f, 0.86f, 1.08f);
    }

    // ---- performance variation helpers -------------------------------------

    private static float SmoothPulse(float t, float period, float start, float length, float fade)
    {
        float x = ((t - start) % period + period) % period;
        if (x >= length) return 0f;
        float e = Mathf.Min(fade, length * 0.5f);
        float a = Mathf.Clamp(x / e, 0f, 1f);
        float b = Mathf.Clamp((length - x) / e, 0f, 1f);
        a = a * a * (3f - 2f * a);
        b = b * b * (3f - 2f * b);
        return a * b;
    }

    // ---- lead guitar ------------------------------------------------------

    public const float LeadLoop = 8f;
    public const float LeadPickAreaZ = -0.048f;
    public const float LeadPickHover = 0.014f;
    public const float LeadPickStrokeX = 0.004f;
    public const float LeadPickWindow = 0.045f;
    public const float LeadFingerHover = 0.010f;
    public const float LeadFingerRamp = 0.05f;
    public const int LeadBendNote = 7;
    public const float LeadFretScale = 0.705f;
    private const float LeadBridgeY = -0.104f;
    private const float LeadFretA3 = 28f;

    // 21-note phrase over 8 s: low-position run (0-6), mid-position bend and
    // run (7-12), high-position run and held note (13-17), low finale (18-20).
    public static readonly float[] LeadNoteTimes =
    {
        0.125f, 0.250f, 0.375f, 0.500f, 0.625f, 0.750f, 1.000f,
        2.000f, 2.750f, 2.875f, 3.000f, 3.125f, 3.375f,
        4.125f, 4.250f, 4.375f, 4.500f, 4.750f,
        6.000f, 6.250f, 6.625f,
    };
    public static readonly float[] LeadNoteHolds =
    {
        0.08f, 0.08f, 0.08f, 0.08f, 0.08f, 0.08f, 0.75f,
        0.55f, 0.08f, 0.08f, 0.08f, 0.08f, 0.475f,
        0.08f, 0.08f, 0.08f, 0.08f, 0.75f,
        0.18f, 0.08f, 0.875f,
    };
    public static readonly int[] LeadNoteStrings =
    {
        2, 2, 3, 3, 4, 4, 4,
        3, 2, 2, 3, 3, 4,
        3, 3, 3, 4, 4,
        4, 3, 2,
    };
    public static readonly int[] LeadNoteFrets =
    {
        5, 7, 5, 7, 5, 7, 8,
        8, 8, 9, 10, 11, 10,
        12, 13, 14, 15, 14,
        10, 8, 5,
    };
    public static readonly int[] LeadNoteFingers =
    {
        0, 2, 0, 2, 0, 2, 3,
        0, 0, 1, 2, 3, 2,
        0, 1, 2, 3, 2,
        2, 0, 0,
    };
    public static readonly int[] LeadNoteAnchors =
    {
        5, 5, 5, 5, 5, 5, 5,
        8, 8, 8, 8, 8, 8,
        12, 12, 12, 12, 12,
        8, 8, 5,
    };
    public static readonly int[] LeadVibratoNotes = { 6, 12, 17, 20 };

    private static bool IsLeadVibrato(int note) => note == 6 || note == 12 || note == 17 || note == 20;

    private static float LeadSmooth01(float u)
    {
        u = Mathf.Clamp(u, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    // Measured GLB geometry: strings fan from the bridge saddle line to the nut;
    // local -Z runs toward the headstock and local Y is the string plane normal.
    public static float LeadFretZ(float fret, Vector3 fit)
    {
        float y = fit.Y - LeadFretScale * (1f - Mathf.Pow(2f, -fret / 12f));
        return -y;
    }

    public static float LeadStringX(int guitarString, float zLocal, Vector3 fit)
    {
        float t = Mathf.Clamp(((-zLocal) - LeadBridgeY) / (fit.Y - LeadBridgeY), 0f, 1f);
        float xBridge = -0.0275f + guitarString * 0.011f;
        float xNut = -0.018f + guitarString * 0.0072f;
        return xBridge + (xNut - xBridge) * t;
    }

    public static Vector3 LeadFretPoint(int guitarString, int fret, Vector3 fit)
    {
        float z = LeadFretZ(fret, fit);
        return new Vector3(LeadStringX(guitarString, z, fit), fit.X, z);
    }

    public static Vector3 LeadPickPoint(int guitarString, Vector3 fit) =>
        new(LeadStringX(guitarString, LeadPickAreaZ, fit), fit.X, LeadPickAreaZ);

    private static float LeadPickBaseX(int note, Vector3 fit) =>
        LeadStringX(LeadNoteStrings[note], LeadPickAreaZ, fit);

    private static Vector3 LeadPickTarget(float loopT, Vector3 fit, out float flick)
    {
        float t = loopT % LeadLoop;
        if (t < 0f) t += LeadLoop;
        for (var i = 0; i < LeadNoteTimes.Length; i++)
        {
            float dt = t - LeadNoteTimes[i];
            if (dt > LeadLoop * 0.5f) dt -= LeadLoop;
            else if (dt < -LeadLoop * 0.5f) dt += LeadLoop;
            if (Mathf.Abs(dt) > LeadPickWindow) continue;
            float u = dt / LeadPickWindow;
            float dir = (i & 1) == 0 ? 1f : -1f;
            float stroke = 1.5f * u - 0.5f * u * u * u;
            float lift = 0.5f * (1f - Mathf.Cos(Mathf.Pi * u));
            float s = Mathf.Sin(Mathf.Pi * u);
            flick = 3f * s * s;
            return new Vector3(LeadPickBaseX(i, fit) + dir * LeadPickStrokeX * stroke,
                fit.X + LeadPickHover * lift, LeadPickAreaZ);
        }
        flick = 0f;
        int prev = -1, next = -1;
        float prevT = -1e9f, nextT = 1e9f;
        for (var i = 0; i < LeadNoteTimes.Length; i++)
        {
            float end = LeadNoteTimes[i] + LeadPickWindow;
            while (end > t) end -= LeadLoop;
            if (end > prevT) { prevT = end; prev = i; }
            float start = LeadNoteTimes[i] - LeadPickWindow;
            while (start < t) start += LeadLoop;
            if (start < nextT) { nextT = start; next = i; }
        }
        float uu = nextT > prevT ? LeadSmooth01((t - prevT) / (nextT - prevT)) : 0f;
        float prevPost = LeadPickBaseX(prev, fit) + ((prev & 1) == 0 ? 1f : -1f) * LeadPickStrokeX;
        float nextPre = LeadPickBaseX(next, fit) - ((next & 1) == 0 ? 1f : -1f) * LeadPickStrokeX;
        return new Vector3(Mathf.Lerp(prevPost, nextPre, uu), fit.X + LeadPickHover, LeadPickAreaZ);
    }

    // Precomputes the Lead-only nominal/hover finger curls and pinch offsets.
    // Runs only when Lead is posed and is invalidated on attach/instrument/style/mode changes.
    private void SolveLeadGrip(int variant, Vector3 fit)
    {
        if (_leadGripReady && _leadGripVariant == variant && _leadGripFit == fit) return;
        _leadGripReady = true;
        _leadGripVariant = variant;
        _leadGripFit = fit;
        _leadHandL = HandFrame("L", LocalUp, new Vector3(-1f, 0f, 0f));
        string[] keys = { "f_index", "f_middle", "f_ring", "f_pinky" };
        // Natural fretting grip: all four tips at the plane, staggered along the
        // neck exactly like the measured electric grip, stored in Lead fields only.
        float fretZ = Mathf.Lerp(-fit.Y, -fit.Z, 0.36f);
        float half = variant == 2 ? 0.0186f : variant == 1 ? 0.0210f : 0.0202f;
        float spacing = variant == 2 ? half * 2f / 3f : half * 2f / 5f;
        float[] tx = variant == 2
            ? new[] { spacing * 1.5f, spacing * 0.5f, spacing * 1.5f, spacing * 1.5f }
            : new[] { spacing * 0.5f, -spacing * 0.5f, spacing * 1.5f, spacing * 2.5f };
        float[] tz = variant == 2
            ? new[] { fretZ - 0.028f, fretZ - 0.010f, fretZ + 0.008f, fretZ + 0.044f }
            : new[] { fretZ - 0.022f, fretZ - 0.004f, fretZ + 0.014f, fretZ + 0.032f };
        _leadA1[1] = 26f;
        _leadA2[1] = 46f;
        _leadSplay[1] = 0f;
        _leadNomOff[1] = FingerTipOffset("L", _leadHandL, "f_middle", _leadA1[1], _leadA2[1], LeadFretA3, _leadSplay[1]);
        Vector3 wristNom = new Vector3(tx[1], fit.X, tz[1]) - _leadNomOff[1];
        for (var i = 0; i < 4; i++)
        {
            if (i == 1) continue;
            Vector3 want = new Vector3(tx[i], fit.X, tz[i]) - wristNom;
            SolveLocalFinger(_leadHandL, keys[i], LeadFretA3, want, out _leadA1[i], out _leadA2[i], out _leadSplay[i]);
            _leadNomOff[i] = FingerTipOffset("L", _leadHandL, keys[i], _leadA1[i], _leadA2[i], LeadFretA3, _leadSplay[i]);
        }
        // Relaxed hover pose: same fingers lifted clear of the string plane.
        for (var i = 0; i < 4; i++)
        {
            Vector3 want = _leadNomOff[i] + new Vector3(0f, LeadFingerHover, 0f);
            SolveLocalFinger(_leadHandL, keys[i], LeadFretA3, want, out _leadHoverA1[i], out _leadHoverA2[i], out _leadHoverSplay[i]);
        }
        for (var i = 0; i < LeadNoteTimes.Length; i++)
        {
            int f = LeadNoteFingers[i];
            _leadNoteWrist[i] = LeadFretPoint(LeadNoteStrings[i], LeadNoteFrets[i], fit) - _leadNomOff[f];
        }
        // Right-hand pick pinch frame in instrument-local axes.
        _leadHandR = HandFrame("R", new Vector3(0.74f, -0.02f, -0.56f).Normalized(), new Vector3(0f, -0.95f, -0.30f).Normalized());
        RestHandAxes("R", out Vector3 restFR, out Vector3 restPR, out Vector3 restTR);
        Quaternion thumbBase = _leadHandR
            * new Quaternion(restTR, Mathf.DegToRad(0f))
            * new Quaternion(restPR, Mathf.DegToRad(30f))
            * new Quaternion(restFR, Mathf.DegToRad(-16f));
        _leadThumbTipOff = FingerTipOffset("R", thumbBase, "thumb", 10f, 22f, 14f);
    }

    private void PoseElectricLead(float scale, float extraZ)
    {
        Vector3 fit = Contact();
        SolveLeadGrip(0, fit);
        float t = _poseTime % LeadLoop;
        if (t < 0f) t += LeadLoop;
        float beat = t * Mathf.Pi;          // 2 s cycle
        float sway = Mathf.Sin(beat * 0.5f); // 4 s
        float sway2 = Mathf.Sin(beat);
        float slow = Mathf.Sin(beat * 0.25f); // 8 s

        // Same electric instrument placement; Lead-only periodic groove.
        Vector3 pg = new Vector3(-0.105f, 1.030f, 0.175f);
        pg.Y *= scale;
        pg.Z += extraZ + GuitarClearanceShift(0);
        const float neckUp = 25f, tilt = 13f;
        float na = Mathf.DegToRad(neckUp);
        Vector3 U = new Vector3(Mathf.Cos(na), Mathf.Sin(na), 0f).Normalized();
        float tr = Mathf.DegToRad(tilt);
        Vector3 N = new Vector3(0f, Mathf.Sin(tr), Mathf.Cos(tr)).Normalized();
        Vector3 V = U.Cross(N).Normalized();
        Basis gBasis = new(V, N, -U);
        Quaternion gRock = Rot(new Vector3(0, 0, 1), sway * 1.0f + slow * 0.4f);
        float gy = pg.Y + Mathf.Sin(beat) * 0.004f;
        Transform3D gx = new Transform3D((new Basis(gRock) * gBasis).Orthonormalized(), new Vector3(pg.X, gy, pg.Z));
        if (_instrument is not null) _instrument.Transform = gx;

        Vector3 hipShift = new(sway * 0.015f + slow * 0.006f,
            Mathf.Sin(beat) * 0.005f,
            Mathf.Cos(beat * 0.5f) * 0.005f);
        SetRoot("DEF-spine",
            Rot(AxisY, sway * 2.0f) * Rot(AxisX, -1.0f + sway2 * 0.8f) * Rot(AxisZ, sway * 1.4f), hipShift);
        SetDelta("DEF-spine.001", Rot(AxisX, -1.2f + sway2 * 0.7f) * Rot(AxisY, sway * 1.4f));
        SetDelta("DEF-spine.002", Rot(AxisX, -1.2f) * Rot(AxisZ, -sway * 1.2f) * Rot(AxisY, sway2 * 1.0f));
        SetDelta("DEF-spine.003", Rot(AxisY, -sway * 1.6f) * Rot(AxisX, 1.2f + Mathf.Sin(beat) * 0.6f));
        SetDelta("DEF-spine.004", Rot(AxisY, sway * 1.2f - 3f) * Rot(AxisX, 1.0f + slow * 0.8f));
        SetDelta("DEF-spine.005", Rot(AxisY, sway * 0.9f) * Rot(AxisZ, sway2 * 0.6f));
        SetDelta("DEF-spine.006", Rot(AxisX, 3f + sway * 2.4f + slow * 1.4f)
            * Rot(AxisY, -4f + sway * 2.6f + slow * 1.2f)
            * Rot(AxisZ, slow * 1.0f));
        float knee = (0.5f + 0.5f * Mathf.Sin(beat)) * 1.3f;
        SetRoot("DEF-thigh.L", Rot(AxisX, -1f - knee * 0.4f), hipShift);
        SetRoot("DEF-thigh.R", Rot(AxisX, -1f - knee * 0.4f), hipShift);
        SetDelta("DEF-shin.L", Rot(AxisX, 2f + knee));
        SetDelta("DEF-shin.R", Rot(AxisX, 2f + knee));
        SetDelta("DEF-foot.L", Rot(AxisX, -1f + Mathf.Max(0f, Mathf.Sin(beat)) * 2.0f));
        SetDelta("DEF-foot.R", Rot(AxisX, -1f - Mathf.Max(0f, -Mathf.Sin(beat)) * 1.0f));

        Vector3 shL = OriginOf("DEF-upper_arm.L") + hipShift + new Vector3(0, 0, -0.01f);
        Vector3 shR = OriginOf("DEF-upper_arm.R") + hipShift + new Vector3(0, 0, -0.01f);
        UpdateStrap(gx, 0, scale, shL, extraZ);

        // ---- left fretting hand ----
        int active = -1;
        float localT = 0f;
        for (var i = 0; i < LeadNoteTimes.Length; i++)
        {
            if (t >= LeadNoteTimes[i] && t <= LeadNoteTimes[i] + LeadNoteHolds[i])
            {
                active = i;
                localT = t - LeadNoteTimes[i];
                break;
            }
        }
        Vector3 wristL;
        if (active >= 0)
        {
            wristL = _leadNoteWrist[active];
            float hold = LeadNoteHolds[active];
            if (IsLeadVibrato(active))
            {
                float env = LeadSmooth01(localT / 0.12f) * LeadSmooth01((hold - localT) / 0.12f);
                wristL.X += env * 0.0016f * Mathf.Sin(localT * Mathf.Pi * 2f * 5.5f);
            }
            else if (active == LeadBendNote)
            {
                float env = LeadSmooth01(localT / 0.16f) * LeadSmooth01((hold - localT) / 0.16f);
                wristL.X += env * 0.0032f;
            }
        }
        else
        {
            int prev = -1, next = -1;
            float prevT = -1e9f, nextT = 1e9f;
            for (var i = 0; i < LeadNoteTimes.Length; i++)
            {
                float rel = LeadNoteTimes[i] + LeadNoteHolds[i];
                while (rel > t) rel -= LeadLoop;
                if (rel > prevT) { prevT = rel; prev = i; }
                float att = LeadNoteTimes[i];
                while (att <= t) att += LeadLoop;
                if (att < nextT) { nextT = att; next = i; }
            }
            float u = nextT > prevT ? LeadSmooth01((t - prevT) / (nextT - prevT)) : 0f;
            wristL = _leadNoteWrist[prev].Lerp(_leadNoteWrist[next], u);
        }
        for (var f = 0; f < 4; f++)
        {
            float w = 0f;
            for (var i = 0; i < LeadNoteTimes.Length; i++)
            {
                if (LeadNoteFingers[i] != f) continue;
                float dt = t - LeadNoteTimes[i];
                if (dt > LeadLoop * 0.5f) dt -= LeadLoop;
                else if (dt < -LeadLoop * 0.5f) dt += LeadLoop;
                float hold = LeadNoteHolds[i];
                if (dt >= 0f && dt <= hold) { w = 1f; break; }
                if (dt < 0f && dt > -LeadFingerRamp)
                    w = Mathf.Max(w, LeadSmooth01((dt + LeadFingerRamp) / LeadFingerRamp));
                else if (dt > hold && dt < hold + LeadFingerRamp)
                    w = Mathf.Max(w, LeadSmooth01(1f - (dt - hold) / LeadFingerRamp));
            }
            _leadCurA1[f] = Mathf.Lerp(_leadHoverA1[f], _leadA1[f], w);
            _leadCurA2[f] = Mathf.Lerp(_leadHoverA2[f], _leadA2[f], w);
            _leadCurSplay[f] = Mathf.Lerp(_leadHoverSplay[f], _leadSplay[f], w);
        }
        Vector3 fL = (gx.Basis * new Vector3(0f, 1f, 0f)).Normalized();
        Vector3 pL = (gx.Basis * new Vector3(-1f, 0f, 0f)).Normalized();
        Quaternion handL = HandFrame("L", fL, pL);
        Vector3 poleL = shL + new Vector3(0.18f, -0.42f, 0.02f) + new Vector3(0f, Mathf.Sin(beat) * 0.004f, 0f);
        AimArm("L", shL, gx * wristL, poleL, 0f, 0f, new Basis(handL) * RestPalmNormal("L"));
        SetHand("L", handL);
        string[] fkeys = { "f_index", "f_middle", "f_ring", "f_pinky" };
        for (var f = 0; f < 4; f++)
            CurlFinger(fkeys[f], "L", handL, _leadCurA1[f], _leadCurA2[f], LeadFretA3, _leadCurSplay[f]);
        RestHandAxes("L", out Vector3 restFL, out Vector3 restPL, out Vector3 restTL);
        const float neckBack = 0.006f;
        float wantThumbY = neckBack - 0.008f;
        float loTt = 5f, hiTt = 80f;
        for (var i = 0; i < 14; i++)
        {
            float mid = (loTt + hiTt) * 0.5f;
            float tipY = wristL.Y + ThumbTipOffset("L", _leadHandL, 0f, -60f, mid, 8f, 18f, 12f).Y;
            if (tipY > wantThumbY) loTt = mid; else hiTt = mid;
        }
        CurlThumbOpposed("L", handL, restFL, restPL, restTL, 0f, -60f, (loTt + hiTt) * 0.5f, 8f, 18f, 12f);

        // ---- right picking hand ----
        Vector3 pickTip = LeadPickTarget(t, fit, out float flick);
        Vector3 indexOff = FingerTipOffset("R", _leadHandR, "f_index", 36f + flick, 72f + flick * 0.6f, 16f);
        Vector3 pinchOff = (_leadThumbTipOff + indexOff) * 0.5f;
        Vector3 pickCenterOff = pinchOff + _leadPickTipDir * 0.006f;
        Vector3 pickCenter = pickTip - _leadPickTipDir * 0.0135f;
        Vector3 wristR = pickCenter - pickCenterOff;
        Vector3 fR = (gx.Basis * new Vector3(0.74f, -0.02f, -0.56f).Normalized()).Normalized();
        Vector3 pR = (gx.Basis * new Vector3(0f, -0.95f, -0.30f).Normalized()).Normalized();
        Quaternion handR = HandFrame("R", fR, pR);
        Vector3 poleR = gx * new Vector3(-0.30f, -0.02f, 0.16f) + new Vector3(0f, Mathf.Sin(beat) * 0.002f, 0f);
        AimArm("R", shR, gx * wristR, poleR, 0f, 0f, new Basis(handR) * RestPalmNormal("R"));
        SetHand("R", handR);
        RestHandAxes("R", out Vector3 restFR, out Vector3 restPR, out Vector3 restTR);
        CurlThumbOpposed("R", handR, restFR, restPR, restTR, -16f, 30f, 0f, 10f, 22f, 14f);
        CurlFinger("f_index", "R", handR, 36f + flick, 72f + flick * 0.6f, 16f);
        CurlFinger("f_middle", "R", handR, 55f, 72f, 22f);
        CurlFinger("f_ring", "R", handR, 58f, 75f, 24f);
        CurlFinger("f_pinky", "R", handR, 60f, 76f, 24f);
        if (_pick is not null && _pick.Visible)
        {
            Vector3 pinchAxis = (indexOff - _leadThumbTipOff).Normalized();
            Vector3 pickFace = pinchAxis - _leadPickTipDir * pinchAxis.Dot(_leadPickTipDir);
            pickFace = pickFace.LengthSquared() > 1e-6f ? pickFace.Normalized() : (gx.Basis * new Vector3(1f, 0f, 0f)).Normalized();
            Vector3 pickSide = pickFace.Cross(_leadPickTipDir).Normalized();
            _pick.Transform = gx * new Transform3D(new Basis(pickSide, pickFace, _leadPickTipDir), pickCenter);
        }
    }

    // ---- guitar family ----------------------------------------------------

    private void PoseGuitar(float scale, float extraZ, float variant)
    {
        // variant: 0 electric, 1 acoustic, 2 bass
        float t = _poseTime;
        float groove = variant == 2 ? 1.55f : variant == 0 ? 2.35f : 1.95f;
        float beat = t * Mathf.Pi * 2f / groove;
        float sway = Mathf.Sin(beat * 0.5f);
        float sway2 = Mathf.Sin(beat);
        float move = variant == 0 ? SmoothPulse(t, 14f, 4f, 5f, 0.65f)
            : variant == 1 ? SmoothPulse(t, 16f, 5f, 4.5f, 0.65f) : 0f;
        float bassFill = variant == 2 ? SmoothPulse(t, 11f, 5f, 2.6f, 0.4f) : 0f;
        float flourish = Mathf.Clamp(move + bassFill, 0f, 1f);

        // Instrument placement in character space
        Vector3 pg = variant switch
        {
            0 => new Vector3(-0.105f, 1.030f, 0.175f),
            1 => new Vector3(-0.108f, 1.010f, 0.160f),
            _ => new Vector3(-0.110f, 1.000f, 0.175f),
        };
        pg.Y *= scale;
        pg.Z += extraZ + GuitarClearanceShift((int)variant);
        float neckUp = variant switch { 0 => 25f, 1 => 23f, _ => 22f };
        float tilt = variant switch { 0 => 13f, 1 => 14f, _ => 12f };
        float a = Mathf.DegToRad(neckUp);
        Vector3 U = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f).Normalized();
        float tr = Mathf.DegToRad(tilt);
        Vector3 N = new Vector3(0f, Mathf.Sin(tr), Mathf.Cos(tr)).Normalized();
        Vector3 V = U.Cross(N).Normalized();
        Basis gBasis = new(V, N, -U);

        // Instrument groove: subtle rock around the neck axis plus a small bob.
        Quaternion gRock = Rot(new Vector3(0, 0, 1), Mathf.Sin(beat) * 1.25f + flourish * Mathf.Sin(t * 3.1f) * 0.5f);
        float gy = pg.Y + Mathf.Sin(beat * 2f) * 0.006f;
        Transform3D gx = new Transform3D((new Basis(gRock) * gBasis).Orthonormalized(), new Vector3(pg.X, gy, pg.Z));
        if (_instrument is not null) _instrument.Transform = gx;

        // Torso / spine groove stays alive outside fills.
        Vector3 hipShift = new(
            sway * (variant == 2 ? 0.022f : variant == 1 ? 0.012f : 0.020f) + (variant == 0 ? move * 0.020f : 0f),
            Mathf.Sin(beat * 2f) * (variant == 2 ? 0.008f : 0.006f),
            Mathf.Cos(beat * 0.5f) * 0.006f);
        float leanBack = variant == 1 ? 5f : variant == 2 ? -1.5f : -3f;
        SetRoot("DEF-spine",
            Rot(AxisY, sway * 2.6f) * Rot(AxisX, leanBack * 0.35f - (variant == 0 ? move * 2.5f : 0f) + sway2 * 1.0f)
            * Rot(AxisZ, sway * 1.8f - (variant == 0 ? move * 2f : 0f)), hipShift);
        SetDelta("DEF-spine.001", Rot(AxisX, leanBack * 0.4f + sway2 * 0.8f) * Rot(AxisY, sway * 1.8f));
        SetDelta("DEF-spine.002", Rot(AxisX, leanBack * 0.4f) * Rot(AxisZ, -sway * 1.5f) * Rot(AxisY, sway2 * 1.2f));
        SetDelta("DEF-spine.003", Rot(AxisY, -sway * 2.0f) * Rot(AxisX, 1.5f + Mathf.Sin(beat * 2f) * 0.8f));
        SetDelta("DEF-spine.004", Rot(AxisY, sway * 1.5f - 3f) * Rot(AxisX, 1.0f + flourish * 1.5f));
        SetDelta("DEF-spine.005", Rot(AxisY, sway * 1.1f) * Rot(AxisZ, sway2 * 0.8f));
        float headBase = variant == 1 ? 6f + Mathf.Sin(beat) * 3.8f + move * 4f
            : variant == 2 ? 4f + Mathf.Sin(beat * 2f) * 4.8f + bassFill * 6f
            : 4f + Mathf.Sin(beat) * 3.6f + move * 5f * Mathf.Sin(t * 2.4f);
        SetDelta("DEF-spine.006", Rot(AxisX, headBase)
            * Rot(AxisY, -4f + sway * 3.8f + flourish * 6f * Mathf.Sin(t * 0.8f))
            * Rot(AxisZ, flourish * 3f * Mathf.Sin(beat * 0.5f)));

        // Legs: groove weight shift, bass digs in with a knee bounce during fills.
        float bounce = variant == 2 ? bassFill * (0.5f - 0.5f * Mathf.Cos(beat * 2f)) : 0f;
        float knee = (0.5f + 0.5f * Mathf.Sin(beat * 2f)) * 1.7f;
        SetRoot("DEF-thigh.L", Rot(AxisX, -1f - bounce * 3f - knee * 0.5f), hipShift);
        SetRoot("DEF-thigh.R", Rot(AxisX, -1f - bounce * 3f - knee * 0.5f), hipShift);
        SetDelta("DEF-shin.L", Rot(AxisX, 2f + bounce * 5f + knee));
        SetDelta("DEF-shin.R", Rot(AxisX, 2f + bounce * 5f + knee));
        SetDelta("DEF-foot.L", Rot(AxisX, -1f + Mathf.Max(0f, Mathf.Sin(beat)) * 2.8f));
        SetDelta("DEF-foot.R", Rot(AxisX, -1f - Mathf.Max(0f, -Mathf.Sin(beat)) * 1.4f));

        // Shoulders follow the leaned torso.
        Vector3 shL = OriginOf("DEF-upper_arm.L") + hipShift + new Vector3(0, 0, -0.01f);
        Vector3 shR = OriginOf("DEF-upper_arm.R") + hipShift + new Vector3(0, 0, -0.01f);

        UpdateStrap(gx, (int)variant, scale, shL, extraZ);

        // Instrument-local -> character-space helpers. Local X is across the
        // strings (V), local Y is the top normal (N), local -Z is the headstock (U).
        Vector3 L2W(Vector3 p) => gx * p;
        Vector3 InstrDir(Vector3 d) => gx.Basis * d;
        Vector3 localV = new(1f, 0f, 0f);
        Vector3 localN = new(0f, 1f, 0f);
        Vector3 localU = new(0f, 0f, -1f);

        // ---- left fretting / bass hand (character LEFT, +X) ----
        // Knuckles run along the neck; fingers rise to the board and curl down
        // onto separate strings and frets, with the palm facing across the fretboard.
        float vib = Mathf.Sin(t * Mathf.Pi * 2f * 5.6f) * (0.0012f + flourish * 0.0022f + bassFill * 0.0016f);
        float posShift = flourish * 0.002f * Mathf.Sin(t * 1.7f);
        Vector3 fL = InstrDir(localN).Normalized();
        Vector3 pL = InstrDir(-localV).Normalized();
        Quaternion handL = HandFrame("L", fL, pL);
        // Measured string plane and neck span for this exact instrument.
        Vector3 fit = Contact();
        SolveLeftGrip((int)variant, fit);
        float tap = 0.35f + 0.65f * flourish;
        float tapAmp = 1.0f * tap;
        float idx1 = _leftA1[0] + Mathf.Sin(t * 8.3f) * tapAmp;
        float rng1 = _leftA1[2] + Mathf.Sin(t * 8.3f + 1.6f) * tapAmp;
        float pnk1 = _leftA1[3] + Mathf.Sin(t * 8.3f + 2.4f) * tapAmp;
        Vector3 targetL = L2W(_leftMidContact + new Vector3(posShift + vib, 0f, 0f)) - InstrDir(_leftMidOff);
        Vector3 poleL = shL + new Vector3(0.18f, -0.42f, 0.02f) + new Vector3(0f, Mathf.Sin(beat * 2f) * 0.004f, 0f);
        AimArm("L", shL, targetL, poleL, 0f, 0f, new Basis(handL) * RestPalmNormal("L"));
        SetHand("L", handL);
        void CurlAllL()
        {
            CurlFinger("f_index", "L", handL, idx1, _leftA2[0], 28f, _leftSplay[0]);
            CurlFinger("f_middle", "L", handL, _leftA1[1], _leftA2[1], 28f, _leftSplay[1]);
            CurlFinger("f_ring", "L", handL, rng1, _leftA2[2], 28f, _leftSplay[2]);
            CurlFinger("f_pinky", "L", handL, pnk1, _leftA2[3], 28f, _leftSplay[3]);
        }
        CurlAllL();
        RestHandAxes("L", out Vector3 restFL, out Vector3 restPL, out Vector3 restTL);
        CurlThumbOpposed("L", handL, restFL, restPL, restTL, 0f, -60f, _leftThumbTt, 8f + Mathf.Sin(beat) * 1.0f, 18f, 12f);
        // ---- right strumming / plucking hand (character RIGHT, -X) ----
        Vector3 fR = InstrDir(variant == 2
            ? new Vector3(0.74f, -0.04f, -0.46f)
            : new Vector3(0.74f, -0.02f, -0.56f)).Normalized();
        Vector3 pR = InstrDir(variant == 2
            ? new Vector3(-0.20f, -0.98f, 0f)
            : new Vector3(0f, -0.95f, -0.30f)).Normalized();
        if (variant == 2)
        {
            // Bass: thumb anchored on the neck-side pickup, index and middle
            // alternating across and down through the strings.
            Quaternion handR = HandFrame("R", fR, pR);
            float plPhase = t * Mathf.Pi * 2f * 1.55f;
            float pl = Mathf.Sin(plPhase);
            float p1 = Mathf.Max(0f, Mathf.Sin(plPhase));
            float p2 = Mathf.Max(0f, Mathf.Sin(plPhase + Mathf.Pi));
            p1 = p1 * p1 * (3f - 2f * p1);
            p2 = p2 * p2 * (3f - 2f * p2);
            const float rest1 = 38f, rest2 = 52f, rest3 = 16f;
            const float tc1 = 14f, tc2 = 16f, tc3 = 8f;
            float i1 = rest1 + p1 * 18f, i2 = rest2 + p1 * 8f, i3 = rest3 + p1 * 4f;
            // Solve the wrist from both pads: thumb on the neck pickup cover,
            // index on the strings just neck-side of it.
            Vector3 thumbLocal = new Vector3(-0.030f, fit.X - 0.012f, 0.015f);
            Vector3 pluckLocal = new Vector3(-0.012f, fit.X - 0.001f, 0.004f);
            Vector3 pluckSweep = InstrDir(localV * (pl * 0.004f + Mathf.Sin(beat) * 0.0012f))
                + InstrDir(localN * (0.0052f + 0.0020f * pl * pl));
            Vector3 targetR = (L2W(thumbLocal) - FingerTipOffset("R", handR, "thumb", tc1, tc2, tc3)
                + L2W(pluckLocal) - FingerTipOffset("R", handR, "f_index", i1, i2, i3)) * 0.5f + pluckSweep;
            Vector3 poleR = gx * new Vector3(-0.30f, -0.02f, 0.16f) + new Vector3(0f, 0f, Mathf.Sin(plPhase) * 0.004f);
            AimArm("R", shR, targetR, poleR, 0f, 0f, new Basis(handR) * RestPalmNormal("R"));
            SetHand("R", handR);
            CurlFinger("f_index", "R", handR, i1, i2, i3);
            CurlFinger("f_middle", "R", handR, rest1 + 17f + p2 * 18f, rest2 + 2f + p2 * 8f, rest3 + 2f + p2 * 4f, -30f);
            CurlFinger("f_ring", "R", handR, 42f + p2 * 2f, 54f, 18f);
            CurlFinger("f_pinky", "R", handR, 44f + p1 * 2f, 56f, 20f);
            CurlFinger("thumb", "R", handR, tc1, tc2, tc3);
        }
        else
        {
            // Guitar: the pick is pinched between the thumb pad and the side of
            // the index finger; the wrist rolls and the pick crosses every string.
            float freq = variant == 0 ? 1.35f : 1.25f;
            float phase = t * Mathf.Pi * 2f * freq;
            float s = Mathf.Sin(phase);
            float sweep = s * s * s * 0.18f + s * 0.82f;
            float amp = variant == 0 ? 0.030f + move * 0.003f : 0.038f + move * 0.002f;
            // The string plane itself; the pick centre rides above it.
            Vector3 strumLocal = new(0.000f, fit.X, -0.048f);
            const float s1 = 36f, s2 = 72f, s3 = 16f;
            // Thumb opposition the pose actually renders; shared with
            // CurlThumbOpposed below so the pick aims at the thumb on screen.
            const float thumbFt = -16f, thumbPt = 30f, thumbTt = 0f;
            const float t1 = 10f, t2 = 22f, t3 = 14f;
            float wristRoll = s * (11f + move * 3f);
            Quaternion handR = new Quaternion(InstrDir(localU), Mathf.DegToRad(wristRoll)) * HandFrame("R", fR, pR);
            float flick = s * (2.5f + 1.5f * move);
            RestHandAxes("R", out Vector3 restFR, out Vector3 restPR, out Vector3 restTR);
            Quaternion thumbBase = handR
                * new Quaternion(restTR, Mathf.DegToRad(thumbTt))
                * new Quaternion(restPR, Mathf.DegToRad(thumbPt))
                * new Quaternion(restFR, Mathf.DegToRad(thumbFt));
            // FingerTipOffset only knows the curl angles, so the CMC opposition
            // has to reach it through the hand frame.
            Vector3 thumbTipOff = FingerTipOffset("R", thumbBase, "thumb", t1, t2, t3);
            Vector3 indexTipOff = FingerTipOffset("R", handR, "f_index", s1 + flick, s2 + flick * 0.6f, s3);
            Vector3 pinchOff = (thumbTipOff + indexTipOff) * 0.5f;
            Vector3 pinchAxis = (indexTipOff - thumbTipOff).Normalized();
            // The pads grip the base of the pick, leaving ~2 cm of point free.
            Vector3 pickTip = InstrDir(new Vector3(0f, -0.55f, -0.84f)).Normalized();
            Vector3 pickFace = pinchAxis - pickTip * pinchAxis.Dot(pickTip);
            pickFace = pickFace.LengthSquared() > 1e-6f ? pickFace.Normalized() : InstrDir(localV);
            Vector3 pickCenterOff = pinchOff + pickTip * 0.006f;
            // Mid-stroke dips through every string; only the turnarounds clear them.
            float edge = Mathf.Clamp((Mathf.Abs(s) - 0.78f) / 0.22f, 0f, 1f);
            float plane = 0.0059f + 0.0155f * edge * edge;
            Vector3 strumSweep = InstrDir(localV * (sweep * amp))
                + InstrDir(new Vector3(0f, 0f, -(0.0012f * Mathf.Cos(phase) - 0.008f + move * 0.004f * Mathf.Sin(beat))))
                + InstrDir(localN * plane);
            Vector3 targetR = L2W(strumLocal) + strumSweep - pickCenterOff;
            Vector3 poleR = gx * new Vector3(-0.30f, -0.02f, 0.16f)
                + new Vector3(0f, 0.004f * s, 0f);
            AimArm("R", shR, targetR, poleR, 0f, 0f, new Basis(handR) * RestPalmNormal("R"));
            SetHand("R", handR);
            CurlThumbOpposed("R", handR, restFR, restPR, restTR, thumbFt, thumbPt, thumbTt, t1, t2, t3);
            CurlFinger("f_index", "R", handR, s1 + flick, s2 + flick * 0.6f, s3);
            // The free fingers curl into the palm and clear the strings; only the
            // index and thumb hold the pick down at the string plane.
            CurlFinger("f_middle", "R", handR, 55f + flick * 0.8f, 72f + flick * 0.4f, 22f);
            CurlFinger("f_ring", "R", handR, 58f + flick * 0.5f, 75f, 24f);
            CurlFinger("f_pinky", "R", handR, 60f + flick * 0.35f, 76f, 24f);
            if (_pick is not null && _pick.Visible)
            {
                // The pick sits in the thumb/index pinch and inherits the hand
                // transform through those bone positions.
                Vector3 pickPos = OriginOf("DEF-hand.R") + pickCenterOff;
                // The 3-sided mesh puts its point on local +Z: aim that down the
                // strings and keep the flat faces on the pinch axis.
                Vector3 pickSide = pickFace.Cross(pickTip).Normalized();
                Basis pickBasis = new Basis(pickSide, pickFace, pickTip).Orthonormalized();
                // pickPos is in the performer's local space; keep the pick under _holder.
                _pick.Transform = new Transform3D(pickBasis, pickPos);
            }
        }
    }

    // ---- drums -------------------------------------------------------------

    public const float DrumPeriod = 12f;
    public const float DrumBeat = 0.5f;
    public const float DrumGripToTip = 0.275f;
    public const float DrumButtToGrip = 0.125f;
    // Measured DrumSet.glb top surfaces (Godot performer space, +X = character left):
    // snare head y=0.721, rack tom y=0.946, floor tom y=0.601, hi-hat near
    // (0.360, 0.470) y=0.8647; the 5.2 mm stick tip sits 5.2 mm above each head.
    public static readonly Vector3 DrumSnareHit = new(0.130f, 0.7262f, 0.370f);
    public static readonly Vector3 DrumRackHit = new(0.040f, 0.9512f, 0.500f);
    public static readonly Vector3 DrumFloorHit = new(-0.560f, 0.6062f, 0.020f);
    public static readonly Vector3 DrumHatHit = new(0.320f, 0.8709f, 0.440f);

    // Strike targets: 0 snare, 1 rack tom, 2 floor tom, 3 hi-hat.
    public static Vector3 DrumHit(int target) => target switch
    {
        0 => DrumSnareHit,
        1 => DrumRackHit,
        2 => DrumFloorHit,
        _ => DrumHatHit,
    };

    // LEFT hand: snare backbeats (2 & 4) plus the near side of an alternating fill.
    public static readonly float[] DrumLeftTimes =
    {
        0.50f, 1.50f, 2.50f, 3.50f, 4.50f, 5.50f, 6.00f, 6.50f, 7.00f,
        8.50f, 9.50f, 10.50f, 11.50f,
    };
    public static readonly int[] DrumLeftTargets =
    {
        0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0,
    };
    // RIGHT hand: crossed-over hat eighths, the far (-X) fill, then hats again.
    public static readonly float[] DrumRightTimes =
    {
        0.00f, 0.25f, 0.50f, 0.75f, 1.00f, 1.25f, 1.50f, 1.75f, 2.00f, 2.25f,
        2.50f, 2.75f, 3.00f, 3.25f, 3.50f, 3.75f, 4.00f, 4.25f, 4.50f, 4.75f,
        5.00f, 5.25f, 5.75f, 6.25f, 6.75f, 7.25f,
        8.00f, 8.25f, 8.50f, 8.75f, 9.00f, 9.25f, 9.50f, 9.75f,
        10.00f, 10.25f, 10.50f, 10.75f, 11.00f, 11.25f, 11.50f, 11.75f,
    };
    public static readonly int[] DrumRightTargets =
    {
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        1, 1, 2, 2,
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
    };

    // Stick direction (grip -> tip) at contact. The right hat dir reaches across
    // the body from the -X shoulder to the +X hats; right fill dirs stay on -X.
    private static readonly Vector3 DrumLeftSnareDir = new Vector3(0f, -0.173648f, 0.984808f);
    private static readonly Vector3 DrumLeftRackDir = new Vector3(-0.16f, -0.03f, 0.987f).Normalized();
    private static readonly Vector3 DrumLeftFloorDir = new Vector3(-0.76f, -0.64f, 0.13f).Normalized();
    private static readonly Vector3 DrumRightHatDir = new Vector3(0.64f, -0.15f, 0.76f).Normalized();
    private static readonly Vector3 DrumRightRackDir = new Vector3(0.04f, -0.06f, 0.997f).Normalized();
    private static readonly Vector3 DrumRightFloorDir = new Vector3(-0.76f, -0.64f, 0.13f).Normalized();
    private static Vector3 DrumDir(string side, int target) => (side, target) switch
    {
        ("L", 0) => DrumLeftSnareDir,
        ("L", 1) => DrumLeftRackDir,
        ("L", 2) => DrumLeftFloorDir,
        ("R", 1) => DrumRightRackDir,
        ("R", 2) => DrumRightFloorDir,
        _ => DrumRightHatDir,
    };
    private static readonly Vector3 DrumLeftPalmHint = new(-0.18f, -0.37f, -0.91f);
    private static readonly Vector3 DrumRightPalmHint = new(0.20f, -0.97f, -0.10f);
    private static readonly string[] DrumFingers = { "f_index", "f_middle", "f_ring", "f_pinky" };
    private static readonly float[] DrumCurl1 = { 50f, 70f, 80f, 80f };
    private static readonly float[] DrumCurl2 = { 40f, 55f, 95f, 30f };
    private static readonly float[] DrumCurl3 = { 5f, 35f, 35f, 5f };
    private static readonly float[] DrumSplay = { -15f, -5f, 25f, 25f };

    // Measured travel limits: 4 deg keeps the kick board toe corner ~2 mm off the
    // floor; 12.25 deg touches the batter head face (z=0.409) without passing
    // through; the static hi-hat board lets the heel lift about the ball at 2.5 deg.
    public const float DrumKickPedalMaxDeg = 4f;
    public const float DrumKickBeaterMaxDeg = 12.25f;
    public const float DrumHhFootMaxDeg = 2.5f;
    public const float DrumTipRadius = 0.0052f;
    private static readonly Vector3 DrumKickHinge = new(-0.10f, 0.03f, 0.075f);
    private static readonly Vector3 DrumKickBeaterPivot = new(-0.10f, 0.07f, 0.36f);
    private static readonly Vector3 DrumHhFootPivot = new(0.38f, 0.046f, 0.285f);
    private static readonly float DrumKickRawMin = 2f * Mathf.Exp(-1.5625f);
    private static readonly float DrumKickRawMax = 1f + Mathf.Exp(-6.25f);
    private static readonly float DrumGaussTrough = Mathf.Exp(-6.25f);

    // Effective sole offset below the DEF-foot bone rest for the skinned shoe in
    // the drum leg pose (GLB sole depth plus shin-blend calibration), per side.
    public static float DrumSoleDepth(string gender, int body, bool right) => (gender, Mathf.Clamp(body, 0, 2), right) switch
    {
        ("male", 0, false) => 0.0765f,
        ("male", 1, false) => 0.0764f,
        ("male", 2, false) => 0.0751f,
        ("female", 0, false) => 0.0810f,
        ("female", 1, false) => 0.0843f,
        ("female", 2, false) => 0.0821f,
        ("male", 0, true) => 0.0810f,
        ("male", 1, true) => 0.0803f,
        ("male", 2, true) => 0.0795f,
        ("female", 0, true) => 0.0817f,
        ("female", 1, true) => 0.0848f,
        _ => 0.0829f,
    };

    // Beats peak on every 0.5 s; remapped so the trough is an exact rest at 0.25/0.75 s.
    public static float DrumKickPress(float t)
    {
        float phase = t % 1f;
        if (phase < 0f) phase += 1f;
        float kd0 = Mathf.Min(phase, 1f - phase);
        float kd1 = Mathf.Abs(phase - 0.5f);
        float raw = Mathf.Exp(-Mathf.Pow(kd0 * 5f, 2f)) + Mathf.Exp(-Mathf.Pow(kd1 * 5f, 2f));
        return Mathf.Clamp((raw - DrumKickRawMin) / (DrumKickRawMax - DrumKickRawMin), 0f, 1f);
    }

    // Hi-hat foot pressure peaks on the backbeats (t = 0.5 mod 1 s) and rests on the beat.
    public static float DrumHhPress(float t)
    {
        float phase = t % 1f;
        if (phase < 0f) phase += 1f;
        float raw = Mathf.Exp(-Mathf.Pow((phase - 0.5f) * 5f, 2f));
        return Mathf.Clamp((raw - DrumGaussTrough) / (1f - DrumGaussTrough), 0f, 1f);
    }

    private static Vector3 DrumKickAnkle(float soleDepth, float pedalRad)
    {
        float boardTopAtAnkle = 0.03f + 0.0175f * Mathf.Cos(pedalRad) - 0.081f * Mathf.Sin(pedalRad);
        return new Vector3(-0.10f,
            boardTopAtAnkle + soleDepth * Mathf.Cos(pedalRad),
            0.156f + (0.0175f + soleDepth) * Mathf.Sin(pedalRad) - 0.081f * (1f - Mathf.Cos(pedalRad)));
    }

    private static Vector3 DrumHhAnkle(float soleDepth, float hhDeg)
    {
        // The merged hi-hat board is static: rock the planted foot about the ball
        // contact point on the board so the toe clears the plate and the heel lifts.
        Vector3 rest = new(0.38f, 0.046f + soleDepth, 0.155f);
        return DrumHhFootPivot + Rot(AxisX, hhDeg) * (rest - DrumHhFootPivot);
    }

    public static Vector3 DrumAnkleTarget(string side, string gender, int body, float t)
    {
        bool right = side != "L";
        float sole = DrumSoleDepth(gender, body, right);
        return right
            ? DrumKickAnkle(sole, Mathf.DegToRad(DrumKickPedalMaxDeg * DrumKickPress(t)))
            : DrumHhAnkle(sole, DrumHhFootMaxDeg * DrumHhPress(t));
    }

    private static float WrapPeriod(float t, float period)
    {
        float m = t % period;
        return m < 0f ? m + period : m;
    }

    private static float SmoothStep01(float u)
    {
        u = Mathf.Clamp(u, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    // Fast rebound to a peak, then an accelerating recovery into contact. The
    // non-zero endpoint slopes give an immediate rebound and a real downstroke.
    private static float StrokeShape(float u, float peak)
    {
        if (u <= peak)
        {
            float rise = Mathf.Clamp(u / peak, 0f, 1f);
            return Mathf.Sin(Mathf.Pi * 0.5f * rise);
        }
        float fall = Mathf.Clamp((u - peak) / (1f - peak), 0f, 1f);
        return 1f - fall * fall;
    }

    private static Vector3 PivotDirection(Vector3 contactDir, float tipLift, float gripLift)
    {
        float dy = contactDir.Y;
        float dyNew = Mathf.Clamp(dy + (tipLift - gripLift) / DrumGripToTip, -0.999f, 0.999f);
        Vector3 horiz = new(contactDir.X, 0f, contactDir.Z);
        float oldH = horiz.Length();
        if (oldH < 1e-4f) return new Vector3(0f, dyNew, 0f);
        horiz /= oldH;
        return horiz * Mathf.Sqrt(Mathf.Max(1f - dyNew * dyNew, 0f)) + Vector3.Up * dyNew;
    }

    private static float DrumStrokeAmp(string side, int target)
    {
        if (side == "R" && target == 3) return 0.075f;
        return target == 2 ? 0.105f : 0.125f;
    }

    private static float DrumGrooveAccent(int i) =>
        (i & 3) switch { 0 => 1.00f, 1 => 0.91f, 2 => 1.05f, _ => 0.95f };

    private static float DrumStrokeAccent(string side, int target, int i)
    {
        // Hat eighths alternate accent/upbeat; other strokes use the four-stroke
        // groove accent so consecutive backbeats are not identical.
        if (side == "R" && target == 3) return (i & 1) == 0 ? 1f : 0.667f;
        return DrumGrooveAccent(i);
    }

    // One stroke per schedule entry: at each entry the stick tip touches its
    // target; between entries it rebounds in place or arcs to the next target.
    // Both branches are C0 at the boundaries and at the 12 s wrap.
    private static void DrumEvalStroke(string side, float[] times, int[] targets, float tmod,
        out Vector3 tip, out Vector3 grip, out Vector3 dir)
    {
        int n = times.Length;
        bool wrapped = tmod < times[0] - 1e-6f;
        int i;
        if (wrapped) i = n - 1;
        else
        {
            i = 0;
            for (var k = 0; k < n; k++) { if (tmod >= times[k] - 1e-6f) i = k; else break; }
        }
        float t0 = wrapped ? times[i] - DrumPeriod : times[i];
        int ni = (i + 1) % n;
        float t1 = wrapped ? times[0] : ni == 0 ? times[0] + DrumPeriod : times[ni];
        float dur = Mathf.Max(t1 - t0, 0.01f);
        float u = Mathf.Clamp((tmod - t0) / dur, 0f, 1f);
        int a = targets[i], b = targets[ni];
        Vector3 tipA = DrumHit(a), tipB = DrumHit(b);
        Vector3 dirA = DrumDir(side, a), dirB = DrumDir(side, b);
        Vector3 gripA = tipA - dirA * DrumGripToTip;
        float accent = a == b ? DrumStrokeAccent(side, b, i) : DrumGrooveAccent(i);
        if (a == b)
        {
            float peak = dur > 0.6f ? 0.24f : dur > 0.4f ? 0.32f : 0.40f;
            float lift = DrumStrokeAmp(side, b) * accent * StrokeShape(u, peak);
            float gripLift = lift * 0.22f;
            Vector3 arc = (side == "L" ? new Vector3(-0.05f, 0f, -0.08f) : new Vector3(0.04f, 0f, -0.10f)) * (lift * 0.35f);
            dir = PivotDirection(dirA, lift, gripLift);
            grip = gripA + new Vector3(0f, gripLift, 0f) + arc;
            tip = grip + dir * DrumGripToTip;
        }
        else
        {
            float s = SmoothStep01(u);
            float amp = side == "L" ? 0.100f : a == 2 && b == 3 ? 0.150f : a == 3 && b == 1 ? 0.085f : 0.105f;
            float arc = amp * accent * Mathf.Sin(Mathf.Pi * u);
            float bulge = Mathf.Sin(Mathf.Pi * u);
            if (side == "L") bulge *= bulge;
            // Travel holds the grip near the two contact grips (only 22% of the
            // arc lift, as in the same-target stroke) and pivots the stick down
            // to raise the tip: lifting the whole stick above the body folds the
            // elbow when the hand returns from the floor tom to the hats.
            Vector3 gripA2 = tipA - dirA * DrumGripToTip;
            Vector3 gripB2 = tipB - dirB * DrumGripToTip;
            float gripLift = arc * 0.22f;
            Vector3 dodge = side == "L" ? Vector3.Zero
                : a == 2 && b == 3 ? new Vector3(-0.05f, 0f, 0.16f)
                : new Vector3(0f, 0f, 0.06f);
            grip = gripA2.Lerp(gripB2, s) + new Vector3(0f, gripLift, 0f) + dodge * bulge;
            dir = PivotDirection(dirA.Lerp(dirB, s).Normalized(), arc, gripLift);
            tip = grip + dir * DrumGripToTip;
        }
    }

    private void PoseDrums(float extraZ)
    {
        float t = _poseTime;
        float beat = t / DrumBeat;
        float bp = beat * Mathf.Pi * 2f;
        float tmod = WrapPeriod(t, DrumPeriod);
        float fill = SmoothPulse(t, DrumPeriod, 5.5f, 2.75f, 0.25f);
        float torsoFill = SmoothPulse(t, DrumPeriod, 5.35f, 3.0f, 0.35f);

        // Seated hip placement: sit on throne (seat top 0.488, hips ~0.585)
        float hipY = 0.585f;
        Vector3 hipShift = new Vector3(-fill * 0.020f, hipY - OriginOf("DEF-thigh.L").Y, -0.075f - extraZ);

        // Spine seated, slight forward lean and groove; the torso anticipates
        // the fill by turning toward the floor tom on the drummer's right (-X).
        float sway = Mathf.Sin(bp * 0.5f);
        float nod = Mathf.Sin(bp) * 2.6f;
        float fillYaw = -torsoFill * 7f;
        float fillRoll = torsoFill * 2.5f;
        float fillBend = torsoFill * 2.8f;
        SetRoot("DEF-spine",
            Rot(AxisY, sway * 1.2f + fillYaw * 0.25f)
            * Rot(AxisX, 5.5f + fillBend * 0.2f)
            * Rot(AxisZ, sway * 0.8f + fillRoll * 0.25f), hipShift);
        SetDelta("DEF-spine.001", Rot(AxisX, 4.5f + fillBend * 0.15f) * Rot(AxisY, sway * 1.0f + fillYaw * 0.2f));
        SetDelta("DEF-spine.002", Rot(AxisX, 4.5f) * Rot(AxisZ, -sway * 0.7f + fillRoll * 0.25f));
        SetDelta("DEF-spine.003", Rot(AxisX, 4.5f + Mathf.Sin(bp * 2f) * 0.4f) * Rot(AxisY, sway * 1.0f + fillYaw * 0.2f));
        SetDelta("DEF-spine.004", Rot(AxisX, 3.5f + fillBend * 0.2f) * Rot(AxisY, sway * 0.8f + fillYaw * 0.3f));
        SetDelta("DEF-spine.005", Rot(AxisX, 2.5f));
        float gazeYaw = Mathf.Sin(beat * Mathf.Pi * 0.5f) * 3.5f + sway * 1.0f + fillYaw * 0.9f;
        SetDelta("DEF-spine.006",
            Rot(AxisX, -16f + nod * 0.55f + fill * 3f)
            * Rot(AxisY, gazeYaw));

        // ---- legs / pedals ----
        // Left foot (character LEFT, +X) rocks the hi-hat board on backbeats;
        // right foot (character RIGHT, -X) drives the kick pedal and beater.
        float kickPress = DrumKickPress(t);
        float hhPress = DrumHhPress(t);
        float pedalDeg = DrumKickPedalMaxDeg * kickPress;
        float pedalRad = Mathf.DegToRad(pedalDeg);
        float hhDeg = DrumHhFootMaxDeg * hhPress;
        Vector3 ankleL = DrumHhAnkle(DrumSoleDepth(_gender, _body, false), hhDeg);
        Vector3 ankleR = DrumKickAnkle(DrumSoleDepth(_gender, _body, true), pedalRad);
        AimLeg("L", hipShift, ankleL, new Vector3(0.55f, 0.45f, 0.40f), hhDeg);
        AimLeg("R", hipShift, ankleR, new Vector3(-0.30f, 0.42f, 0.30f), pedalDeg);

        // ---- arms with sticks ----
        // Shoulders ride the posed chest so torso sway/fill lean cannot detach them.
        Transform3D chestX = GlobalNow("DEF-spine.004") * _rest[B("DEF-spine.004")].AffineInverse();
        // Arm roots stay exactly on the chest-followed sockets: any offset here
        // stretches or tears the garment skin between the clavicle and the sleeve.
        Vector3 shL = chestX * _rest[_armUpper[0]].Origin;
        Vector3 shR = chestX * _rest[_armUpper[1]].Origin;

        // LEFT plays snare backbeats and the near side of the fill; RIGHT plays
        // crossed-over hat eighths and the far (-X) side of the fill.
        DrumEvalStroke("L", DrumLeftTimes, DrumLeftTargets, tmod,
            out Vector3 tipL, out Vector3 gripLDes, out Vector3 dirL);
        DrumEvalStroke("R", DrumRightTimes, DrumRightTargets, tmod,
            out Vector3 tipR, out Vector3 gripRDes, out Vector3 dirR);

        Quaternion handL = DrumHandFrame("L", dirL, DrumLeftPalmHint, out Vector3 anchorRestL, out Vector3 wristRestL);
        Quaternion handR = DrumHandFrame("R", dirR, DrumRightPalmHint, out Vector3 anchorRestR, out Vector3 wristRestR);
        Vector3 offL = new Basis(handL) * (anchorRestL - wristRestL);
        Vector3 offR = new Basis(handR) * (anchorRestR - wristRestR);
        Vector3 wristL = gripLDes - offL;
        Vector3 wristR = gripRDes - offR;
        Vector3 palmL = new Basis(handL) * RestPalmNormal("L");
        Vector3 palmR = new Basis(handR) * RestPalmNormal("R");
        // Elbow poles keep the arms out of the torso: the left elbow sits outboard
        // (+X) and the right elbow in front of the chest while it crosses to the
        // hats. The wrist-aligned elbow point sat inside the ribcage.
        RestHandAxes("L", out Vector3 restFL, out Vector3 restPL, out Vector3 restTL);
        RestHandAxes("R", out Vector3 restFR, out Vector3 restPR, out Vector3 restTR);
        Vector3 poleL = shL + new Vector3(0.55f, -0.40f, -0.10f);
        // During the fill the right arm leaves the cross-body hat position and
        // works its own side, so the elbow plane swings outboard/down with it.
        Vector3 poleR = shR + new Vector3(-0.45f, -0.60f, 0.55f).Lerp(new Vector3(-0.80f, -0.45f, -0.05f), fill);
        AimArm("L", shL, wristL, poleL, 0f, 0f, palmL);
        AimArm("R", shR, wristR, poleR, 0f, 0f, palmR);
        SetHand("L", handL);
        SetHand("R", handR);
        for (var i = 0; i < DrumFingers.Length; i++)
        {
            float sp = DrumSplay[i];
            CurlFinger(DrumFingers[i], "L", handL, DrumCurl1[i], DrumCurl2[i], DrumCurl3[i], sp);
            CurlFinger(DrumFingers[i], "R", handR, DrumCurl1[i], DrumCurl2[i], DrumCurl3[i], -sp);
        }
        // Thumb pad opposes the index finger around the shaft (mirrored on right).
        CurlThumbOpposed("L", handL, restFL, restPL, restTL, 40f, 30f, 0f, 15f, 20f, 0f);
        CurlThumbOpposed("R", handR, restFR, restPR, restTR, -40f, -30f, 0f, 15f, 20f, 0f);
        AimStick(_stickL, "L", tipL, gripLDes);
        AimStick(_stickR, "R", tipR, gripRDes);

        // kit transform sits at character origin
        if (_instrument is not null)
            _instrument.Transform = new Transform3D(Basis.Identity, new Vector3(0, 0, 0));

        // Kick pedal: the RIGHT foot (-X) tilts the board while the beater
        // pivots off its axle and touches the batter head at the end of the stroke.
        SetPivotRotation(_kickPedal, DrumKickHinge, pedalRad);
        SetPivotRotation(_kickBeater, DrumKickBeaterPivot, Mathf.DegToRad(DrumKickBeaterMaxDeg * kickPress));
    }

    private static void SetPivotRotation(Node3D? node, Vector3 pivot, float angleRad)
    {
        if (node is null || !GodotObject.IsInstanceValid(node)) return;
        Basis b = new Basis(new Quaternion(Vector3.Right, angleRad));
        node.Transform = new Transform3D(b, pivot - b * pivot);
    }

    private void RestHandAxes(string side, out Vector3 f, out Vector3 p, out Vector3 t)
    {
        int si = SideSlot(side);
        f = _restHandF[si];
        p = _restHandP[si];
        t = _restHandT[si];
    }

    private Vector3 RestPalmNormal(string side)
    {
        RestHandAxes(side, out _, out Vector3 p, out _);
        return p;
    }

    private void CurlThumbOpposed(string side, Quaternion handDelta, Vector3 restF, Vector3 restP, Vector3 restT,
        float ftDeg, float ptDeg, float ttDeg, float c1Deg, float c2Deg, float c3Deg)
    {
        if (!TryFinger("thumb", side, out FingerRig f)) return;
        Quaternion extra = new Quaternion(restT, Mathf.DegToRad(ttDeg))
            * new Quaternion(restP, Mathf.DegToRad(ptDeg))
            * new Quaternion(restF, Mathf.DegToRad(ftDeg));
        Quaternion baseDelta = handDelta * extra;
        Vector3 axis = (baseDelta * f.Axis).Normalized();
        Quaternion c1 = new Quaternion(axis, Mathf.DegToRad(c1Deg)) * baseDelta;
        Quaternion c2 = new Quaternion(axis, Mathf.DegToRad(c2Deg)) * c1;
        Quaternion c3 = new Quaternion(axis, Mathf.DegToRad(c3Deg)) * c2;
        SetChildWithGlobalDelta(f.B1, c1);
        SetChildWithGlobalDelta(f.B2, c2);
        SetChildWithGlobalDelta(f.B3, c3);
    }

    private Quaternion DrumHandFrame(string side, Vector3 stickDir, Vector3? uHint, out Vector3 anchorRest, out Vector3 wristRest)
    {
        int si = SideSlot(side);
        int h = _armHand[si], mid = _handMid[si], idx = _handIndex[si], pnk = _handPinky[si];
        wristRest = h >= 0 ? _rest[h].Origin : Vector3.Zero;
        anchorRest = wristRest;
        if (h < 0 || mid < 0 || idx < 0 || pnk < 0) return Quaternion.Identity;
        Vector3 f = (_rest[mid].Origin - wristRest).Normalized();
        Vector3 across = (_rest[pnk].Origin - _rest[idx].Origin).Normalized();
        Vector3 p = (side == "L" ? -1f : 1f) * f.Cross(across);
        p = (p - f * p.Dot(f)).Normalized();
        Vector3 third = f.Cross(p);
        float handLen = (_rest[mid].Origin - wristRest).Length();
        float handWidth = (_rest[pnk].Origin - _rest[idx].Origin).Length();
        // Matched grip across the palm: shaft rests proximal-ulnar to the
        // thumb/index web, 40 degrees across the hand plane, 125 mm butt offset.
        float ul = side == "L" ? 1f : -1f;
        anchorRest = wristRest + f * (0.85f * handLen) + p * (0.28f * handLen) - third * (ul * 0.18f * handWidth);
        Vector3 vRest = (f * 0.7631f + p * 0.0872f - third * (ul * 0.6403f)).Normalized();
        var a = vRest.Dot(f);
        var b = vRest.Dot(p);
        var c = vRest.Dot(third);
        var dW = stickDir.Normalized();
        Vector3 u = uHint ?? DrumLeftPalmHint;
        u = u.Normalized();
        Vector3 q = u - dW * u.Dot(dW);
        q = q.LengthSquared() > 1e-8f ? q.Normalized() : Vector3.Down;
        var pd = (dW * b + q * Mathf.Sqrt(Mathf.Max(0f, 1f - b * b))).Normalized();
        Vector3 e1 = (dW - pd * b).Normalized();
        Vector3 e2 = pd.Cross(e1);
        var len = Mathf.Sqrt(a * a + c * c);
        Vector3 fd = (e1 * (a / len) + e2 * (c / len)).Normalized();
        var restFrame = new Basis(f, p, third);
        var desFrame = new Basis(fd, pd, fd.Cross(pd));
        return (desFrame * restFrame.Transposed()).GetRotationQuaternion();
    }

    private void AimStick(Node3D? stick, string side, Vector3 tipTarget, Vector3 grip)
    {
        if (stick is null) return;
        Vector3 to = tipTarget - grip;
        if (to.LengthSquared() < 1e-6f) return;
        Vector3 dir = to.Normalized();
        var q = new Quaternion(Vector3.Up, dir);
        // Keep the fulcrum a third of the stick from the butt (125 mm) so the
        // butt still protrudes past the heel of the hand.
        stick.Transform = new Transform3D(new Basis(q), grip - dir * 0.125f);
    }

    // ---- singer ------------------------------------------------------------

    private Vector3 MouthPosition()
    {
        int l = B("DEF-lip.T.L"), r = B("DEF-lip.T.R");
        if (l >= 0 && r >= 0) return (_rest[l].Origin + _rest[r].Origin) * 0.5f;
        return new Vector3(0f, 1.455f, 0.14f);
    }

    private void PoseSinger(float scale, float extraZ)
    {
        float t = _poseTime;
        float beat = t * Mathf.Pi * 2f * 0.85f;
        float sway = Mathf.Sin(beat);
        float sway2 = Mathf.Sin(beat * 0.5f);
        float phrase = Mathf.Clamp(Mathf.Sin(t * 0.9f) * 1.4f, 0f, 1f);
        float leanIn = SmoothPulse(t, 9f, 3f, 2.8f, 0.5f);
        float groove = SmoothPulse(t, 13f, 7f, 4f, 0.6f);
        float gPhase = ((t - 7f) % 13f);
        float gSwing = Mathf.Sin(gPhase * Mathf.Pi * 2f / 4f);
        float gBeat = 0.5f - 0.5f * Mathf.Cos(beat * 2f);

        // Torso: upright with a slow sway; leans into the mic and works the crowd.
        Vector3 hipShift = new Vector3(sway2 * 0.007f + groove * 0.020f * gSwing, 0f, groove * 0.010f * Mathf.Sin(gPhase * Mathf.Pi * 2f / 3f));
        SetRoot("DEF-spine", Rot(AxisY, sway * 1.2f + groove * 3f * gSwing) * Rot(AxisX, -1f + leanIn * 2.2f) * Rot(AxisZ, sway * 0.8f + groove * 2f * gSwing), hipShift);
        SetDelta("DEF-spine.001", Rot(AxisX, -0.5f + leanIn * 0.9f) * Rot(AxisY, sway * 1.0f + groove * 3f * gSwing));
        SetDelta("DEF-spine.002", Rot(AxisX, -0.5f + leanIn * 0.9f) * Rot(AxisZ, -sway * 0.6f - groove * 2f * gSwing));
        SetDelta("DEF-spine.003", Rot(AxisY, sway * 1.5f + groove * 4f * gSwing) * Rot(AxisX, 0.5f + leanIn * 0.9f));
        SetDelta("DEF-spine.004", Rot(AxisY, sway * 1.2f - 2f + groove * 6f * gSwing) * Rot(AxisX, 0.5f + leanIn * 1.0f));
        SetDelta("DEF-spine.005", Rot(AxisY, sway * 0.8f + groove * 4f * gSwing));
        SetDelta("DEF-spine.006", Rot(AxisX, 2f + Mathf.Sin(beat * 2f) * 2.2f + leanIn * 2.5f)
            * Rot(AxisZ, sway * 2.0f + groove * 3f * gSwing) * Rot(AxisY, sway2 * 4f + groove * 9f * gSwing));

        // Legs: relaxed stance, small heel bounce; knees dip with the groove.
        SetRoot("DEF-thigh.L", Rot(AxisX, -1.5f - groove * 3f * gBeat), hipShift);
        SetRoot("DEF-thigh.R", Rot(AxisX, -1.5f - groove * 3f * gBeat), hipShift);
        SetDelta("DEF-shin.L", Rot(AxisX, 3f + groove * 5f * gBeat));
        SetDelta("DEF-shin.R", Rot(AxisX, 3f + groove * 5f * gBeat));
        SetDelta("DEF-foot.L", Rot(AxisX, -1f + Mathf.Max(0f, Mathf.Sin(beat * 2f)) * 1.5f));
        SetDelta("DEF-foot.R", Rot(AxisX, -1f));

        Vector3 shL = OriginOf("DEF-upper_arm.L") + hipShift + new Vector3(sway2 * 0.004f, -0.01f, 0f);
        Vector3 shR = OriginOf("DEF-upper_arm.R") + hipShift + new Vector3(sway2 * 0.004f, -0.01f, 0f);

        bool micOn = _micOn && _micStand is not null && GodotObject.IsInstanceValid(_micStand);
        float[] c1 = { 34f, 38f, 40f, 40f };
        float[] c2 = { 30f, 34f, 36f, 34f };
        float[] c3 = { 18f, 20f, 22f, 20f };
        string[] fk = { "f_index", "f_middle", "f_ring", "f_pinky" };

        // Right hand rests on the mic stand below the capsule (or gestures when no mic).
        Vector3 fR = micOn ? new Vector3(0.08f, -0.80f, 0.60f).Normalized() : new Vector3(0.05f, -0.90f, 0.43f).Normalized();
        Vector3 pR = micOn ? new Vector3(0.95f, 0.10f, 0.28f).Normalized() : new Vector3(0.85f, 0.10f, 0.50f).Normalized();
        Quaternion handR = HandFrame("R", fR, pR);
        Vector3 offR = GripOffset("R", handR, micOn ? new float[] { 50f, 54f, 56f, 56f } : c1,
            micOn ? new float[] { 58f, 62f, 64f, 62f } : c2, micOn ? new float[] { 34f, 36f, 38f, 38f } : c3);
        Vector3 targetR;
        if (micOn)
        {
            Vector3 mouth = _micMouthValid ? _micMouth : MouthPosition();
            float s = Mathf.Clamp(mouth.Y / 1.455f, 0.80f, 1.12f);
            Vector3 pole = new Vector3(mouth.X * 0.9f, 0f, mouth.Z + 0.105f * s + 0.070f * s + 0.050f * s);
            Vector3 grip = new Vector3(pole.X - 0.012f,
                mouth.Y - 0.17f + 0.008f * Mathf.Sin(beat) + leanIn * 0.025f + groove * 0.012f * gBeat,
                pole.Z - 0.004f);
            targetR = grip - offR;
        }
        else
        {
            targetR = new Vector3(-0.245f - sway2 * 0.01f + groove * 0.06f * gSwing,
                1.00f + 0.045f * phrase + leanIn * 0.08f + groove * 0.10f * gBeat, 0.13f + leanIn * 0.05f);
        }
        Vector3 poleR = shR + new Vector3(-0.26f, -0.34f, micOn ? 0.14f : 0.04f);
        AimArm("R", shR, targetR, poleR);
        SetHand("R", handR);
        for (var i = 0; i < fk.Length; i++)
        {
            float tap = micOn ? 0f : 0.5f + 0.5f * Mathf.Sin(t * 2.2f + i * 1.1f);
            float a1 = micOn ? (i < 2 ? 50f : 56f) + leanIn * 6f : c1[i] + 6f * tap;
            float a2 = micOn ? (i < 2 ? 58f : 64f) + leanIn * 5f : c2[i] + 5f * tap;
            CurlFinger(fk[i], "R", handR, a1, a2, micOn ? (i < 2 ? 34f : 38f) : c3[i]);
        }
        CurlFinger("thumb", "R", handR, micOn ? 26f : 18f, micOn ? 20f : 14f, micOn ? 10f : 8f);

        // Left hand: expressive gesture; opens out and pumps above shoulder during groove.
        float armLift = 0.5f - 0.5f * Mathf.Cos(gPhase * Mathf.Pi * 2f / 2f);
        float gWave = Mathf.Sin(gPhase * Mathf.Pi * 2f / 4f);
        float gWave2 = Mathf.Sin(gPhase * Mathf.Pi * 2f / 2f + 0.7f);
        Vector3 fLbase = new Vector3(-0.05f, -0.55f, 0.83f).Normalized();
        Vector3 pLbase = new Vector3(-0.75f, 0.35f, 0.55f).Normalized();
        Vector3 fLgroove = new Vector3(-0.15f - 0.35f * gWave, 0.25f + 0.35f * armLift, 0.75f).Normalized();
        Vector3 pLgroove = new Vector3(-0.85f, 0.15f + 0.35f * gWave2, 0.35f).Normalized();
        Vector3 fL = fLbase.Lerp(fLgroove, groove).Normalized();
        Vector3 pL = pLbase.Lerp(pLgroove, groove).Normalized();
        Quaternion handL = HandFrame("L", fL, pL);
        Vector3 targetL = new Vector3(0.255f + sway2 * 0.012f - leanIn * 0.03f + groove * (0.15f + 0.06f * gWave),
            1.08f + 0.05f * phrase + leanIn * 0.05f + groove * (0.20f * armLift + 0.03f),
            0.17f + leanIn * 0.10f + groove * 0.10f);
        Vector3 poleL = shL + new Vector3(0.28f + groove * 0.06f, -0.32f + groove * 0.10f * armLift, 0.06f);
        AimArm("L", shL, targetL, poleL);
        SetHand("L", handL);
        for (var i = 0; i < fk.Length; i++)
        {
            float tap = 0.5f + 0.5f * Mathf.Sin(t * 2.0f + i * 0.9f + 0.5f);
            float open = 1f - groove * 0.95f;
            CurlFinger(fk[i], "L", handL, 10f - groove * 6f + (8f * tap + i * 1.5f) * open, (22f + 6f * tap) * (1f - groove * 0.7f), 14f * open);
        }
        CurlFinger("thumb", "L", handL, 18f, 14f, 8f);

        // Mouth opens in time with the phrase.
        _jawOpen = 2f + 8f * Mathf.Clamp(Mathf.Sin(t * 2.6f) * 1.4f, 0f, 1f) * (0.4f + 0.6f * phrase);
    }

    // ---- keyboard ----------------------------------------------------------

    private void PoseKeyboard(float scale, float extraZ)
    {
        float t = _poseTime;
        float beat = t * Mathf.Pi * 2f * 1.05f;
        float sway = Mathf.Sin(beat);
        float sway2 = Mathf.Sin(beat * 0.5f);
        float run = SmoothPulse(t, 10f, 4f, 2.4f, 0.45f);
        float kbZ = 0.54f + extraZ * 0.35f;
        if (_instrument is not null)
            _instrument.Transform = new Transform3D(Basis.Identity, new Vector3(0f, 0f, kbZ));

        // Torso leans into the keys and grooves side to side.
        Vector3 hipShift = new Vector3(sway2 * 0.010f, 0f, 0f);
        SetRoot("DEF-spine", Rot(AxisX, 3.5f) * Rot(AxisZ, sway * 2.0f) * Rot(AxisY, sway2 * 1.2f), hipShift);
        SetDelta("DEF-spine.001", Rot(AxisX, 2.5f) * Rot(AxisZ, sway * 1.6f));
        SetDelta("DEF-spine.002", Rot(AxisX, 2.5f) * Rot(AxisY, sway2 * 1.0f));
        SetDelta("DEF-spine.003", Rot(AxisX, 2.0f) * Rot(AxisZ, sway * 1.6f));
        SetDelta("DEF-spine.004", Rot(AxisX, 1.5f + run * 2f) * Rot(AxisZ, sway * 1.2f) * Rot(AxisY, sway2 * 1.5f + run * 4f * Mathf.Sin(t * 3.1f)));
        SetDelta("DEF-spine.005", Rot(AxisX, 1.0f));
        SetDelta("DEF-spine.006", Rot(AxisX, 7f + Mathf.Sin(beat * 2f) * 2.5f + run * 7f) * Rot(AxisY, sway2 * 4f + run * 8f * Mathf.Sin(t * 3.1f)) * Rot(AxisZ, sway * 1.5f));

        // Legs: relaxed stance with a light heel tap on the left foot.
        SetRoot("DEF-thigh.L", Rot(AxisX, -2f), hipShift);
        SetRoot("DEF-thigh.R", Rot(AxisX, -2f), hipShift);
        SetDelta("DEF-shin.L", Rot(AxisX, 4f));
        SetDelta("DEF-shin.R", Rot(AxisX, 4f));
        SetDelta("DEF-foot.L", Rot(AxisX, -2f + Mathf.Max(0f, Mathf.Sin(beat * 2f)) * 3f));
        SetDelta("DEF-foot.R", Rot(AxisX, -2f));

        // Shoulders follow the leaned torso; lean toward the sweep hand during runs.
        float sweepLean = 0f;
        if (run > 0.001f)
        {
            float runX = 0.24f + 0.16f * Mathf.Sin((t - 4f) * Mathf.Pi * 2f * 0.85f);
            sweepLean = run * Mathf.Clamp((runX - 0.24f) / 0.16f, -1f, 1f);
        }
        Vector3 shL = OriginOf("DEF-upper_arm.L") + hipShift + new Vector3(sway2 * 0.004f + sweepLean * 0.045f, -0.035f, 0.035f + run * 0.025f);
        Vector3 shR = OriginOf("DEF-upper_arm.R") + hipShift + new Vector3(sway2 * 0.004f + sweepLean * 0.015f, -0.035f, 0.035f + run * 0.015f);

        // Hands over the keys: palms tilted slightly inward so thumbs and pinkies
        // share the key plane with the longer middle fingers.
        Vector3 fL = new Vector3(-0.12f, -0.18f, 0.97f).Normalized();
        Vector3 pL = new Vector3(0.34f, -0.92f, -0.16f).Normalized();
        Vector3 fR = new Vector3(0.12f, -0.18f, 0.97f).Normalized();
        Vector3 pR = new Vector3(-0.34f, -0.92f, -0.16f).Normalized();
        Quaternion handL = HandFrame("L", fL, pL);
        Quaternion handR = HandFrame("R", fR, pR);

        // Hand drift along the key bed; run sweeps the left hand up the keys
        // while the right hand stays on a chord left of center.
        float xLbase = 0.16f + 0.045f * Mathf.Sin(t * 0.55f) + sway2 * 0.012f;
        float xRbase = -0.13f + 0.035f * Mathf.Sin(t * 0.42f + 1.0f) + sway2 * 0.012f;
        float runSweep = 0.24f + 0.16f * Mathf.Sin((t - 4f) * Mathf.Pi * 2f * 0.85f);
        float xL = Mathf.Lerp(xLbase, runSweep, run);
        float xR = Mathf.Lerp(xRbase, -0.16f, run);
        float keyY = 0.971f; // Baku-measured white key top + fingertip pad
        float keyZ = kbZ - 0.065f; // white-key front land, clear of the black keys
        Vector3 contactL = new Vector3(xL, keyY, keyZ);
        Vector3 contactR = new Vector3(xR, keyY, keyZ);

        float b2L = 26f, b3L = 14f;
        float b2R = 30f, b3R = 16f;
        float targetOffY = -0.075f;
        float bobL = 0.002f + 0.002f * Mathf.Sin(beat * 2f);
        float bobR = 0.002f + 0.002f * Mathf.Sin(beat * 2f + 1.2f);
        float midA1L = SolveFingerMcp("L", handL, "f_middle", b2L, b3L, targetOffY, 0f, 65f);
        float midA1R = SolveFingerMcp("R", handR, "f_middle", b2R, b3R, targetOffY, 0f, 65f);
        Vector3 tipOffL = FingerTipOffset("L", handL, "f_middle", midA1L, b2L, b3L);
        Vector3 tipOffR = FingerTipOffset("R", handR, "f_middle", midA1R, b2R, b3R);
        Vector3 wristL = contactL - tipOffL + new Vector3(0f, bobL, 0f);
        Vector3 wristR = contactR - tipOffR + new Vector3(0f, bobR, 0f);

        Vector3 poleL = shL + new Vector3(0.28f, -0.32f, -0.06f);
        Vector3 poleR = shR + new Vector3(-0.28f, -0.32f, -0.06f);
        AimArm("L", shL, wristL, poleL, 0f, 0f, pL);
        AimArm("R", shR, wristR, poleR, 0f, 0f, pR);
        SetHand("L", handL);
        SetHand("R", handR);

        // Finger tapping: solve each fingertip height onto the key plane.
        float tapRate = t * Mathf.Pi * 2f * (2.1f + run * 2.4f);
        string[] fk = { "f_index", "f_middle", "f_ring", "f_pinky" };
        float[] phase = { 0f, 0.9f, 1.8f, 2.6f };
        float chordPress = 0.5f + 0.5f * Mathf.Sin(beat * 2f);
        for (var i = 0; i < fk.Length; i++)
        {
            float tapL = 0.5f + 0.5f * Mathf.Sin(tapRate * (1.6f + run * 1.4f) + phase[i] + xL * 10f);
            float liftL = (1f - tapL) * (0.005f + run * 0.005f);
            float a1L = SolveFingerMcp("L", handL, fk[i], b2L, b3L, targetOffY + liftL - bobL, 0f, 65f);
            CurlFinger(fk[i], "L", handL, a1L, b2L, b3L);
            float liftR = (1f - chordPress) * 0.004f;
            float a1R = SolveFingerMcp("R", handR, fk[i], b2R, b3R, targetOffY + liftR - bobR, 0f, 65f);
            CurlFinger(fk[i], "R", handR, a1R, b2R, b3R);
        }
        float thumb1L = SolveFingerMcp("L", handL, "thumb", 12f, 8f, targetOffY + 0.001f - bobL, -30f, 42f);
        float thumb1R = SolveFingerMcp("R", handR, "thumb", 12f, 8f, targetOffY + 0.001f - bobR, -30f, 42f);
        CurlFinger("thumb", "L", handL, thumb1L, 12f, 8f);
        CurlFinger("thumb", "R", handR, thumb1R, 12f, 8f);
    }

    // ---- turntablism -------------------------------------------------------

    private void PoseTurntable(float scale, float extraZ)
    {
        float t = _poseTime;
        float grooveBeat = t * Mathf.Pi * 2f * 1.05f;
        float beat = t * Mathf.Pi * 2f * 2.0f; // 120 bpm
        float sway = Mathf.Sin(grooveBeat);
        float sway2 = Mathf.Sin(grooveBeat * 0.5f);
        float nod = Mathf.Sin(beat);
        float scratch = Mathf.Sin(beat);
        float cut = Mathf.Sin(beat * 2f);
        float rootZ = 0.46f + extraZ * 0.30f;

        if (_instrument is not null)
            _instrument.Transform = new Transform3D(Basis.Identity, new Vector3(0f, 0f, rootZ));

        if (_platterL is not null && GodotObject.IsInstanceValid(_platterL))
            _platterL.Rotation = new Vector3(0f, t * 4.2f + scratch * 1.25f, 0f);
        if (_platterR is not null && GodotObject.IsInstanceValid(_platterR))
            _platterR.Rotation = new Vector3(0f, t * 3.4f, 0f);
        if (_crossfader is not null && GodotObject.IsInstanceValid(_crossfader))
            _crossfader.Position = new Vector3(cut * 0.032f, DjCrossfaderY - 0.007f, DjCrossfaderZ);

        // Torso leans in over the decks and nods with the beat.
        Vector3 hipShift = new Vector3(sway2 * 0.010f, 0f, 0f);
        SetRoot("DEF-spine", Rot(AxisX, 4.5f + Mathf.Abs(nod) * 1.2f) * Rot(AxisZ, sway * 2.0f) * Rot(AxisY, sway2 * 1.3f + scratch * 1.5f), hipShift);
        SetDelta("DEF-spine.001", Rot(AxisX, 3.0f) * Rot(AxisZ, sway * 1.4f));
        SetDelta("DEF-spine.002", Rot(AxisX, 3.0f) * Rot(AxisY, sway2 * 1.0f));
        SetDelta("DEF-spine.003", Rot(AxisX, 2.5f) * Rot(AxisZ, sway * 1.4f));
        SetDelta("DEF-spine.004", Rot(AxisX, 2.0f) * Rot(AxisZ, sway * 1.2f) * Rot(AxisY, sway2 * 1.4f + scratch * 2.0f));
        SetDelta("DEF-spine.005", Rot(AxisX, 1.5f));
        SetDelta("DEF-spine.006", Rot(AxisX, 8f + nod * 4.5f) * Rot(AxisY, sway2 * 4f + scratch * 3f) * Rot(AxisZ, sway * 1.8f));

        // Knees dip on the beat while the heels tap.
        SetRoot("DEF-thigh.L", Rot(AxisX, -2f - (0.5f + 0.5f * nod) * 2.5f), hipShift);
        SetRoot("DEF-thigh.R", Rot(AxisX, -2f - (0.5f + 0.5f * nod) * 2.5f), hipShift);
        SetDelta("DEF-shin.L", Rot(AxisX, 4f + (0.5f + 0.5f * nod) * 4f));
        SetDelta("DEF-shin.R", Rot(AxisX, 4f + (0.5f + 0.5f * nod) * 4f));
        SetDelta("DEF-foot.L", Rot(AxisX, -2f + Mathf.Max(0f, Mathf.Sin(beat * 2f)) * 2.5f));
        SetDelta("DEF-foot.R", Rot(AxisX, -2f + Mathf.Max(0f, -Mathf.Sin(beat * 2f)) * 2.5f));

        Vector3 shL = OriginOf("DEF-upper_arm.L") + hipShift + new Vector3(sway2 * 0.004f, -0.035f, 0.030f);
        Vector3 shR = OriginOf("DEF-upper_arm.R") + hipShift + new Vector3(sway2 * 0.004f, -0.035f, 0.030f);

        // Left hand scratches the left record: fingertips stay on the groove and ride back and forth.
        Vector3 contactL = new Vector3(
            DjDeckX + 0.018f,
            DjRecordTopY + 0.001f,
            rootZ + DjPlatterZ + 0.025f + scratch * 0.040f);
        Vector3 fL = new Vector3(-0.12f, -0.24f, 0.96f).Normalized();
        Vector3 pL = new Vector3(0.10f, -0.96f, -0.18f).Normalized();
        Quaternion handL = HandFrame("L", fL, pL);
        const float lA1 = 32f, lA2 = 24f, lA3 = 12f;
        Vector3 tipOffL = FingerTipOffset("L", handL, "f_middle", lA1, lA2, lA3);
        Vector3 wristL = contactL - tipOffL;
        Vector3 poleL = shL + new Vector3(0.32f, -0.28f, 0.04f) + new Vector3(0f, 0f, scratch * 0.012f);
        AimArm("L", shL, wristL, poleL, 0f, 0f, pL);
        SetHand("L", handL);
        string[] fk = { "f_index", "f_middle", "f_ring", "f_pinky" };
        float[] curl = { 30f, lA1, 34f, 38f };
        for (var i = 0; i < fk.Length; i++)
            CurlFinger(fk[i], "L", handL, curl[i], i == 1 ? lA2 : 26f, i == 1 ? lA3 : 14f);
        CurlFinger("thumb", "L", handL, 24f, 20f, 10f);

        // Right hand walks the crossfader and taps the fader caps on the off-beat.
        float tap = Mathf.Max(0f, Mathf.Sin(beat * 2f)) * 0.004f;
        Vector3 contactR = new Vector3(
            cut * 0.032f,
            DjCrossfaderY + 0.001f + tap,
            rootZ + DjCrossfaderZ);
        Vector3 fR = new Vector3(0.12f, -0.30f, 0.95f).Normalized();
        Vector3 pR = new Vector3(-0.10f, -0.95f, -0.20f).Normalized();
        Quaternion handR = HandFrame("R", fR, pR);
        const float rA1 = 34f, rA2 = 28f, rA3 = 14f;
        Vector3 tipOffR = FingerTipOffset("R", handR, "f_middle", rA1, rA2, rA3);
        Vector3 wristR = contactR - tipOffR;
        Vector3 poleR = shR + new Vector3(-0.32f, -0.28f, 0.04f);
        AimArm("R", shR, wristR, poleR, 0f, 0f, pR);
        SetHand("R", handR);
        for (var i = 0; i < fk.Length; i++)
            CurlFinger(fk[i], "R", handR, i == 1 ? rA1 : 32f + i * 2f, i == 1 ? rA2 : 30f, i == 1 ? rA3 : 16f);
        CurlFinger("thumb", "R", handR, 26f, 20f, 10f);
    }

    private float SolveFingerMcp(string side, Quaternion handDelta, string finger, float a2, float a3, float targetOffY, float lo, float hi)
    {
        for (var i = 0; i < 12; i++)
        {
            var mid = (lo + hi) * 0.5f;
            var offY = FingerTipOffset(side, handDelta, finger, mid, a2, a3).Y;
            if (offY > targetOffY) lo = mid;
            else hi = mid;
        }
        return (lo + hi) * 0.5f;
    }

    private void AimLeg(string side, Vector3 hipShift, Vector3 ankle, Vector3 poleDir, float toeDeg)
    {
        int si = SideSlot(side);
        int bt = _legThigh[si], bs = _legShin[si], bf = _legFoot[si];
        if (bt < 0 || bs < 0 || bf < 0) return;
        Vector3 hip = _rest[bt].Origin + hipShift;
        Vector3 restK = _rest[bs].Origin;
        Vector3 restA = _rest[bf].Origin;
        float l1 = (restK - _rest[bt].Origin).Length();
        float l2 = (restA - restK).Length();
        Vector3 to = ankle - hip;
        float d = Mathf.Clamp(to.Length(), Mathf.Abs(l1 - l2) + 0.01f, l1 + l2 - 0.006f);
        Vector3 dir = to.Normalized();
        Vector3 targetAnkle = hip + dir * d;
        float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(l1 * l1 - a * a, 0f));
        Vector3 perp = poleDir - dir * poleDir.Dot(dir);
        perp = perp.LengthSquared() > 1e-8f ? perp.Normalized() : new Vector3(0, 0, 1);
        Vector3 knee = hip + dir * a + perp * h;

        Vector3 restDirT = (restK - _rest[bt].Origin).Normalized();
        Quaternion q1 = Between(restDirT, (knee - hip).Normalized());
        _posed.Add(bt);
        _over[bt] = new Transform3D(new Basis(q1) * _rest[bt].Basis, hip);

        Vector3 kneeNow = GlobalNow(bs).Origin;
        Vector3 restDirS = (restA - restK).Normalized();
        Quaternion q2 = Between(restDirS, (targetAnkle - kneeNow).Normalized());
        _posed.Add(bs);
        _over[bs] = new Transform3D(new Basis(q2) * _rest[bs].Basis, kneeNow);

        Vector3 ankleNow = GlobalNow(bf).Origin;
        Quaternion qf = Rot(AxisX, toeDeg);
        _over[bf] = new Transform3D(new Basis(qf) * _rest[bf].Basis, ankleNow);
        _posed.Add(bf);
    }
}

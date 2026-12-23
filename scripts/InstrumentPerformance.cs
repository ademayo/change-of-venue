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
    private readonly Dictionary<string, FingerRig> _fingers = new();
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
        _gender = gender;
        _body = body;
        _outfit = outfit;
    }

    public void AttachCharacter(Node3D characterRoot)
    {
        if (_sk is not null) _sk.ResetBonePoses();
        _skeletonHost = characterRoot;
        _sk = FindSkeleton(characterRoot);
        _micMouthValid = false;
        _posed.Clear();
        _over.Clear();
        if (_sk is null) return;
        _idx.Clear();
        _leftGripReady = false;
        _rest = new Transform3D[_sk.GetBoneCount()];
        _restLocal = new Transform3D[_sk.GetBoneCount()];
        for (var i = 0; i < _rest.Length; i++)
        {
            _rest[i] = _sk.GetBoneGlobalRest(i);
            var parent = _sk.GetBoneParent(i);
            _restLocal[i] = parent >= 0 ? _rest[parent].AffineInverse() * _rest[i] : _rest[i];
            _idx[_sk.GetBoneName(i)] = i;
        }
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
        if (_kind == 1 || _kind == 3) style = InstrumentCatalog.Clamp(_kind, style);
        style = Mathf.Max(0, style);
        if (style == _style) return;
        _style = style;
        if ((_kind == 1 || _kind == 3) && _instrument is not null && GodotObject.IsInstanceValid(_instrument)) LoadInstrument();
    }

    public void SetInstrument(int kind)
    {
        kind = Mathf.Clamp(kind, 0, InstrumentCount - 1);
        if (kind == _kind) return;
        if (_sk is not null) _sk.ResetBonePoses();
        _over.Clear();
        _kind = kind;
        if (_pick is not null) _pick.Visible = false;
        if (kind == 1 || kind == 3) _style = InstrumentCatalog.Clamp(kind, _style);
        _poseTime = 0f;
        _micMouthValid = false;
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

    private void BuildFingers()
    {
        _fingers.Clear();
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
                _fingers[f + "." + side] = new FingerRig(b1, b2, b3, axis);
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
                _fingers["thumb." + side] = new FingerRig(t1, t2, t3, axis);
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
        string upper = $"DEF-upper_arm.{side}";
        string elbowName = $"DEF-forearm.{side}";
        string handName = $"DEF-hand.{side}";
        int bu = B(upper), be = B(elbowName), bh = B(handName);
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
        int h = B($"DEF-hand.{side}");
        int mid = B($"DEF-f_middle.01.{side}");
        int idx = B($"DEF-f_index.01.{side}");
        int pnk = B($"DEF-f_pinky.01.{side}");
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
        if (!_fingers.TryGetValue(key + "." + side, out FingerRig f)) return Vector3.Zero;
        Quaternion abd = Mathf.Abs(splayDeg) < 1e-3f
            ? Quaternion.Identity
            : new Quaternion((handDelta * RestPalmNormal(side)).Normalized(), Mathf.DegToRad(splayDeg));
        Quaternion baseDelta = abd * handDelta;
        Vector3 axis = (baseDelta * f.Axis).Normalized();
        Quaternion c1 = new Quaternion(axis, Mathf.DegToRad(a1)) * baseDelta;
        Quaternion c2 = new Quaternion(axis, Mathf.DegToRad(a2)) * c1;
        Quaternion c3 = new Quaternion(axis, Mathf.DegToRad(a3)) * c2;
        int bh = B($"DEF-hand.{side}");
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
        if (!_fingers.TryGetValue("thumb." + side, out FingerRig f)) return Vector3.Zero;
        int bh = B($"DEF-hand.{side}");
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
        int bh = B($"DEF-hand.{side}");
        if (bh < 0) return sum;
        Vector3 wristRest = _rest[bh].Origin;
        for (var i = 0; i < keys.Length; i++)
        {
            if (!_fingers.TryGetValue(keys[i] + "." + side, out FingerRig f)) continue;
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
        int bh = B($"DEF-hand.{side}");
        if (bh < 0) { return; }
        Vector3 origin = GlobalNow(_sk!.GetBoneParent(bh)) * _restLocal[bh].Origin;
        _over[bh] = new Transform3D(new Basis(delta) * _rest[bh].Basis, origin);
        _posed.Add(bh);
    }

    private void CurlFinger(string key, string side, Quaternion handDelta, float a1, float a2, float a3, float splayDeg = 0f)
    {
        if (!_fingers.TryGetValue(key + "." + side, out FingerRig f)) return;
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
        pg.Z += extraZ;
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

    private void PoseDrums(float extraZ)
    {
        float t = _poseTime;
        const float bpmPeriod = 0.5f; // 120 bpm beat
        float beat = t / bpmPeriod; // beats elapsed
        float bp = beat * Mathf.Pi * 2f;
        float fill = SmoothPulse(t, 12f, 5.5f, 2.75f, 0.25f);
        float fillX = ((t - 5.5f) % 12f + 12f) % 12f;

        // Seated hip placement: sit on throne (seat top 0.48, hips ~0.585)
        float hipY = 0.585f;
        Vector3 hipShift = new Vector3(fill * 0.020f, hipY - OriginOf("DEF-thigh.L").Y, -0.075f - extraZ);

        // Spine seated, slight forward lean and groove
        float sway = Mathf.Sin(bp * 0.5f);
        float nod = Mathf.Sin(bp) * 3.0f;
        float fillSweep = fill * Mathf.Sin(Mathf.Clamp(fillX / 2.2f, 0f, 1f) * Mathf.Pi);
        SetRoot("DEF-spine", Rot(AxisY, sway * 1.5f - fillSweep * 6f) * Rot(AxisX, 6f + fill * 2f) * Rot(AxisZ, sway * 1.0f - fillSweep * 4f), hipShift);
        SetDelta("DEF-spine.001", Rot(AxisX, 5f) * Rot(AxisY, sway * 1.2f - fillSweep * 4f));
        SetDelta("DEF-spine.002", Rot(AxisX, 5f) * Rot(AxisZ, -sway * 0.8f - fillSweep * 3f));
        SetDelta("DEF-spine.003", Rot(AxisX, 5f + Mathf.Sin(bp * 2f) * 0.5f) * Rot(AxisY, sway * 1.2f - fillSweep * 5f));
        SetDelta("DEF-spine.004", Rot(AxisX, 4f + fill * 2f) * Rot(AxisY, sway * 1.0f - fillSweep * 6f));
        SetDelta("DEF-spine.005", Rot(AxisX, 3f));
        // Eyes follow the hands: head down over the kit and a little toward the
        // hand that is currently working.
        float gazeYaw = Mathf.Sin(beat * Mathf.Pi * 0.5f) * 4f + sway * 1.5f;
        SetDelta("DEF-spine.006", Rot(AxisX, -19f + nod * 0.6f + fill * 5f)
            * Rot(AxisY, gazeYaw - fill * 12f * Mathf.Sin(Mathf.Clamp(fillX / 2.2f, 0f, 1f) * Mathf.Pi)));

        // ---- legs / pedals ----
        // left foot (character LEFT, +X) on kick pedal, right foot (character RIGHT, -X) on hi-hat pedal
        float kphase = (beat / 2f) % 1f;
        float kickPress = Mathf.Exp(-Mathf.Pow(kphase * 5f, 2f)) + Mathf.Exp(-Mathf.Pow((kphase - 0.5f) * 5f, 2f));
        float hhPress = Mathf.Exp(-Mathf.Pow(((beat / 2f + 0.25f) % 1f - 0.5f) * 5f, 2f));

        // Feet sit on top of the pedals: ankles are raised by the shoe-sole
        // offset from the foot bone, and the kick foot tilts with the footboard.
        float pedalDeg = 6.5f * kickPress;
        float pedalRad = Mathf.DegToRad(pedalDeg);
        float boardTopAtAnkle = 0.03f + 0.0175f * Mathf.Cos(pedalRad) - 0.081f * Mathf.Sin(pedalRad);
        Vector3 ankleL = new Vector3(0.10f, boardTopAtAnkle + 0.0765f, 0.156f);
        Vector3 ankleR = new Vector3(-0.34f, 0.1225f, 0.300f);
        AimLeg("L", hipShift, ankleL, new Vector3(0.25f, 0.45f, 0.75f), pedalDeg);
        AimLeg("R", hipShift, ankleR, new Vector3(-0.45f, 0.45f, 0.65f), 0f);

        // ---- arms with sticks ----
        // Shoulders sit slightly forward of the hips (torso leans in over the kit).
        Vector3 shL = _rest[B("DEF-upper_arm.L")].Origin + hipShift + new Vector3(0.0f, -0.028f, 0.100f + sway * 0.004f + fill * 0.025f);
        Vector3 shR = _rest[B("DEF-upper_arm.R")].Origin + hipShift + new Vector3(0.0f, -0.028f, 0.100f - sway * 0.004f + fill * 0.015f);

        // Left hand owns the snare and the floor tom, right hand owns the hi-hat.
        // Wrists stay near navel height; the sticks do the reaching.
        Vector3 snareHit = new Vector3(0.330f, 0.6765f, 0.470f);
        Vector3 floorHit = new Vector3(0.600f, 0.6065f, 0.020f);
        // Strike the hi-hat 9 cm off the centre rod, on the drummer's side.
        Vector3 hatHit = new Vector3(-0.300f, 0.8695f, 0.560f);

        // Backbeats on 2 and 4: a large accent stroke with a periodic rebound.
        float leftPhase = ((beat - 1f) % 2f + 2f) % 2f;
        float leftLift = 0.115f * (0.5f - 0.5f * Mathf.Cos(Mathf.Pi * Mathf.Min(leftPhase, 2f)))
            + 0.025f * Mathf.Sin(Mathf.Pi * Mathf.Clamp(leftPhase / 0.45f, 0f, 1f));
        // Hi-hat eighths: accented on the quarter; amplitude changes only at a
        // stroke boundary where the lift is zero.
        float rightPhase = (beat * 2f) % 1f;
        int eighth = (int)Mathf.Floor(beat * 2f);
        float rightAccent = eighth % 2 == 0 ? 0.020f : 0f;
        float rightLift = (0.080f + rightAccent) * (0.5f - 0.5f * Mathf.Cos(Mathf.Tau * rightPhase))
            + 0.010f * Mathf.Sin(Mathf.Pi * Mathf.Clamp(rightPhase / 0.5f, 0f, 1f));

        // The upstroke arcs in toward the body, not straight up.
        Vector3 tipL = snareHit + new Vector3(-leftLift * 0.06f, leftLift, -leftLift * 0.10f);
        Vector3 wristLGuess = new Vector3(0.31f, 0.93f + leftLift * 0.45f, 0.22f);
        Vector3 tipR = hatHit + new Vector3(rightLift * 0.05f, rightLift, -rightLift * 0.12f);
        Vector3 wristRGuess = new Vector3(-0.33f, 1.00f + rightLift * 0.55f, 0.36f);

        if (fill > 0.001f)
        {
            // Fill: the left hand alternates floor tom and snare in eighths while
            // the right hand keeps the hi-hat going. Contacts sit on the eighth
            // grid (fillX 0.25..2.50) and stay fully blended while they land.
            float p = Mathf.Clamp((fillX - 0.25f) * 4f, 0f, 9f);
            int idx = (int)Mathf.Floor(p);
            float u = p - idx;
            bool floorNow = idx % 2 == 0;
            Vector3 fillTip = (floorNow ? floorHit : snareHit).Lerp(floorNow ? snareHit : floorHit, u * u * (3f - 2f * u))
                + new Vector3(0f, 0.095f * Mathf.Sin(Mathf.Pi * u), 0f);
            Vector3 wristFloor = new Vector3(0.49f, 0.90f, 0.08f);
            Vector3 wristSnare = new Vector3(0.31f, 0.93f, 0.22f);
            Vector3 fillWrist = (floorNow ? wristFloor : wristSnare).Lerp(floorNow ? wristSnare : wristFloor, u * u * (3f - 2f * u));
            tipL = tipL.Lerp(fillTip, fill);
            wristLGuess = wristLGuess.Lerp(fillWrist, fill);
        }
        Vector3 dWL = (tipL - wristLGuess).Normalized();
        Vector3 dWR = (tipR - wristRGuess).Normalized();

        // American (matched) grip: the shaft crosses the palm diagonally from the
        // ulnar heel to the thumb/index pinch, with the palm rolled 45 degrees in.
        Vector3 uL = new Vector3(-0.62f, -0.72f, 0.20f);
        Vector3 uR = new Vector3(0.62f, -0.72f, 0.20f);
        Quaternion handL = DrumHandFrame("L", dWL, uL, out Vector3 anchorRestL, out Vector3 wristRestL);
        Quaternion handR = DrumHandFrame("R", dWR, uR, out Vector3 anchorRestR, out Vector3 wristRestR);
        Vector3 offL = new Basis(handL) * (anchorRestL - wristRestL);
        Vector3 offR = new Basis(handR) * (anchorRestR - wristRestR);
        Vector3 palmL = new Basis(handL) * RestPalmNormal("L");
        Vector3 palmR = new Basis(handR) * RestPalmNormal("R");
        Vector3 wristL = tipL - dWL * 0.275f - offL;
        Vector3 wristR = tipR - dWR * 0.275f - offR;
        Vector3 poleL = shL + new Vector3(Mathf.Lerp(0.06f, 0.02f, fill), -0.46f - 0.04f * fill, -0.02f);
        Vector3 poleR = shR + new Vector3(-0.06f, -0.46f, -0.02f);
        RestHandAxes("L", out Vector3 restFL, out Vector3 restPL, out Vector3 restTL);
        RestHandAxes("R", out Vector3 restFR, out Vector3 restPR, out Vector3 restTR);
        AimArm("L", shL, wristL, poleL, 0f, 0f, palmL);
        AimArm("R", shR, wristR, poleR, 0f, 0f, palmR);
        SetHand("L", handL);
        SetHand("R", handR);
        string[] fk = { "f_index", "f_middle", "f_ring", "f_pinky" };
        float[] c1 = { 42f, 48f, 48f, 44f };
        float[] c2 = { 64f, 68f, 66f, 58f };
        float[] c3 = { 20f, 22f, 26f, 24f };
        for (var i = 0; i < fk.Length; i++)
        {
            CurlFinger(fk[i], "L", handL, c1[i], c2[i], c3[i]);
            CurlFinger(fk[i], "R", handR, c1[i], c2[i], c3[i]);
        }
        // CMC opposition swings the thumb across the palm, then the IP joints
        // flex so the thumb pad closes onto the stick opposite the middle finger.
        CurlThumbOpposed("L", handL, restFL, restPL, restTL, 18f, 40f, 2f, 30f, 54f, 18f);
        CurlThumbOpposed("R", handR, restFR, restPR, restTR, -18f, -40f, 2f, 30f, 54f, 18f);
        AimStick(_stickL, "L", tipL, OriginOf("DEF-hand.L") + offL);
        AimStick(_stickR, "R", tipR, OriginOf("DEF-hand.R") + offR);

        // kit transform sits at character origin
        if (_instrument is not null)
            _instrument.Transform = new Transform3D(Basis.Identity, new Vector3(0, 0, 0));

        // Kick pedal: footboard tilts down under the left foot while the beater
        // pivots off its axle and strikes the batter head.
        SetPivotRotation(_kickPedal, new Vector3(0.10f, 0.03f, 0.075f), pedalRad);
        SetPivotRotation(_kickBeater, new Vector3(0.10f, 0.07f, 0.36f), Mathf.DegToRad(15f * kickPress));
    }

    private static void SetPivotRotation(Node3D? node, Vector3 pivot, float angleRad)
    {
        if (node is null || !GodotObject.IsInstanceValid(node)) return;
        Basis b = new Basis(new Quaternion(Vector3.Right, angleRad));
        node.Transform = new Transform3D(b, pivot - b * pivot);
    }

    private void RestHandAxes(string side, out Vector3 f, out Vector3 p, out Vector3 t)
    {
        int h = B($"DEF-hand.{side}");
        int mid = B($"DEF-f_middle.01.{side}");
        int idx = B($"DEF-f_index.01.{side}");
        int pnk = B($"DEF-f_pinky.01.{side}");
        f = Vector3.Right;
        p = Vector3.Down;
        t = Vector3.Back;
        if (h < 0 || mid < 0 || idx < 0 || pnk < 0) return;
        Vector3 wrist = _rest[h].Origin;
        f = (_rest[mid].Origin - wrist).Normalized();
        Vector3 across = (_rest[pnk].Origin - _rest[idx].Origin).Normalized();
        p = (side == "L" ? -1f : 1f) * f.Cross(across);
        p = (p - f * p.Dot(f)).Normalized();
        t = f.Cross(p);
    }

    private Vector3 RestPalmNormal(string side)
    {
        RestHandAxes(side, out _, out Vector3 p, out _);
        return p;
    }

    private void CurlThumbOpposed(string side, Quaternion handDelta, Vector3 restF, Vector3 restP, Vector3 restT,
        float ftDeg, float ptDeg, float ttDeg, float c1Deg, float c2Deg, float c3Deg)
    {
        if (!_fingers.TryGetValue("thumb." + side, out FingerRig f)) return;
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
        int h = B($"DEF-hand.{side}");
        int mid = B($"DEF-f_middle.01.{side}");
        int idx = B($"DEF-f_index.01.{side}");
        int pnk = B($"DEF-f_pinky.01.{side}");
        wristRest = _rest[h].Origin;
        anchorRest = wristRest;
        if (mid < 0 || idx < 0 || pnk < 0) return Quaternion.Identity;
        Vector3 f = (_rest[mid].Origin - wristRest).Normalized();
        Vector3 across = (_rest[pnk].Origin - _rest[idx].Origin).Normalized();
        Vector3 p = (side == "L" ? -1f : 1f) * f.Cross(across);
        p = (p - f * p.Dot(f)).Normalized();
        Vector3 third = f.Cross(p);
        Vector3 wr = wristRest;
        Vector3 Loc(float lf, float lp, float lt) => wr + f * lf + p * lp + third * lt;
        var ts = side == "L" ? -1f : 1f;
        // Grip at the finger crease so the curled fingers enclose the shaft,
        // with the butt protruding past the heel of the hand. Scale with the
        // hand's width/length so male and female hands close identically.
        float handLen = (_rest[mid].Origin - wristRest).Length();
        float handWidth = (_rest[pnk].Origin - _rest[idx].Origin).Length();
        anchorRest = Loc(1.173f * handLen, 0.014f, ts * 0.663f * handWidth);
        Vector3 buttRest = Loc(0.090f * handLen, 0.020f, -ts * 0.600f * handWidth);
        Vector3 vRest = (anchorRest - buttRest).Normalized();
        var a = vRest.Dot(f);
        var b = vRest.Dot(p);
        var c = vRest.Dot(third);
        var dW = stickDir.Normalized();
        Vector3 u = uHint ?? (side == "L" ? new Vector3(-0.36f, -0.90f, 0.22f) : new Vector3(0.30f, -0.92f, 0.22f));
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
        string thigh = $"DEF-thigh.{side}";
        string shin = $"DEF-shin.{side}";
        string foot = $"DEF-foot.{side}";
        int bt = B(thigh), bs = B(shin), bf = B(foot);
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

using System.Collections.Generic;
using Godot;

/// <summary>One performer on the local stage: character look, outfit and instrument animation.</summary>
public sealed class StagePerformer
{
    private static readonly Color[] ClothPalette =
    {
        new("#f4f1ea"), new("#2b2b30"), new("#b4532a"),
        new("#2f4a7a"), new("#5c7a5a"), new("#c9a97a"),
        new("#7a3040"), new("#6b3f6b"), new("#2e6f6c"), new("#e0a23c"),
    };
    private static readonly string[] SkinFiles = { "fair", "olive", "medium", "dark" };
    private static readonly string[] AccessoryFiles = { "", "Glasses", "Sunglasses", "Headphones" };

    public readonly Node3D Root;
    public readonly CharacterAppearance Look;
    public readonly string Name;
    public readonly int Instrument;
    public readonly int InstrumentStyle;
    public readonly int Mic;
    public readonly int InstrumentColor;
    public readonly bool ElectricLead;
    public InstrumentPerformance Perf { get; }

    private readonly Dictionary<string, MeshInstance3D> _meshes = new();
    private readonly List<(Node3D Node, Transform3D Local)> _accessories = new();
    private Skeleton3D? _skeleton;
    private int _headBone = -1;
    private Node3D? _character;
    private MeshInstance3D? _maleLongHair;

    public StagePerformer(Node parent, CharacterAppearance look, string name, int instrument, int instrumentStyle = 0, int mic = -1, int instrumentColor = 0, bool electricLead = false)
    {
        Look = look.IsValid ? look : new CharacterAppearance(0, 0, 1, 0, 0, 0, 0, 0);
        Name = name;
        Instrument = instrument;
        InstrumentStyle = InstrumentCatalog.Clamp(instrument, instrumentStyle);
        Mic = mic < 0 ? (instrument == 0 ? 1 : 0) : Mathf.Clamp(mic, 0, 1);
        InstrumentColor = Mathf.Clamp(instrumentColor, 0, 5);
        ElectricLead = electricLead;
        Root = new Node3D { Name = "Performer_" + name.Replace(" ", "_") };
        parent.AddChild(Root);
        Perf = new InstrumentPerformance(Root);
        Perf.SetElectricLead(ElectricLead);
        LoadCharacter();
    }

    public void SetTempo(float bpm) => Perf.TempoScale = Mathf.Clamp(bpm / 120f, 0.5f, 2f);

    public void Update(float delta)
    {
        Perf.Update(delta);
        UpdateAccessories();
    }

    public void Free()
    {
        if (GodotObject.IsInstanceValid(Root)) Root.QueueFree();
    }

    private string Gender => Look.Gender == 0 ? "male" : "female";
    private int BodyIndex => Mathf.Clamp((int)Look.Body, 0, 2);

    private void LoadCharacter()
    {
        var path = $"res://assets/characters/{Gender}_{BodyName(BodyIndex)}.glb";
        PackedScene packed = GD.Load<PackedScene>(path);
        if (packed is null)
        {
            GD.PushError($"Missing stage character: {path}");
            return;
        }
        _character = packed.Instantiate<Node3D>();
        Root.AddChild(_character);
        CollectNodes(_character);
        foreach (MeshInstance3D mesh in _meshes.Values) CharacterMaterials.UseAlphaScissor(mesh);
        _maleLongHair = Look.Gender == 0 && Look.Hair == LongHair.StyleIndex
            ? LongHair.AttachMaleLongHair(_character, _meshes, BodyName(BodyIndex))
            : null;

        Perf.SetCharacter(Gender, BodyIndex, OutfitCatalog.Clamp(Look.Outfit));
        Perf.AttachCharacter(_character);
        LoadAccessories();
        ApplyLook();
        Perf.SetInstrumentStyle(InstrumentStyle);
        Perf.SetInstrument(Mathf.Clamp(Instrument, 0, InstrumentPerformance.InstrumentCount - 1));
        Perf.SetMic(Mic == 1);
        Perf.SetInstrumentColor(InstrumentColor);
    }

    private static string BodyName(int body) => body == 0 ? "thin" : body == 1 ? "built" : "big";

    private void CollectNodes(Node node)
    {
        if (node is MeshInstance3D mi) _meshes[mi.Name] = mi;
        foreach (Node child in node.GetChildren()) CollectNodes(child);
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

    private void ApplyLook()
    {
        if (_character is null) return;
        OutfitVisibility();
        HairVisibility();
        HairColour();
        Skin();
        if (_meshes.TryGetValue("Body", out MeshInstance3D? body))
        {
            CharacterMaterials.UseAlphaScissor(body);
            FaceMorph.Apply(body, Look);
        }
        ClothesColour();
        ApplyAccessory();
    }

    private void OutfitVisibility()
    {
        OutfitCatalog.ApplyVisibility(Look.Gender == 0 ? 0 : 1, Look.Outfit, SetVisible);
        SetVisible("Shoes", true);
    }

    private void HairVisibility()
    {
        SetVisible("Hair01", Look.Hair == 0 || (Look.Gender == 0 && Look.Hair == LongHair.StyleIndex));
        SetVisible("Hair02", Look.Hair == 1);
        SetVisible("Hair03", Look.Hair == 2);
        if (_maleLongHair is not null) _maleLongHair.Visible = Look.Hair == LongHair.StyleIndex;
    }

    private void HairColour()
    {
        foreach (var name in new[] { "Hair01", "Hair02", "Hair03" })
            if (_meshes.TryGetValue(name, out MeshInstance3D? mesh)) HairTint.Apply(mesh, Look.HairColor);
        if (_maleLongHair is not null) HairTint.Apply(_maleLongHair, Look.HairColor);
    }

    private void Skin()
    {
        if (!_meshes.TryGetValue("Body", out MeshInstance3D? body)) return;
        var skin = Mathf.Clamp((int)Look.Skin, 0, CharacterAppearance.SkinCount - 1);
        Texture2D tex = GD.Load<Texture2D>($"res://assets/characters/skin/{Gender}_{SkinFiles[skin]}.png");
        if (tex is null) return;
        for (var i = 0; i < body.Mesh.GetSurfaceCount(); i++)
        {
            var src = body.GetActiveMaterial(i) as StandardMaterial3D;
            var mat = (StandardMaterial3D)(src?.Duplicate() ?? new StandardMaterial3D());
            mat.AlbedoTexture = tex;
            body.SetSurfaceOverrideMaterial(i, mat);
        }
    }

    private void ClothesColour()
    {
        Color colour = ClothPalette[Mathf.Clamp((int)Look.ColourIndex, 0, ClothPalette.Length - 1)];
        if (_meshes.TryGetValue("Tee", out MeshInstance3D? tee))
        {
            OutfitCatalog.ResetTee(tee);
            if (OutfitCatalog.UsesPrintedTee(Look.Outfit)) OutfitCatalog.ApplyTeePrint(tee, Look.Outfit);
        }
        Vector2? printLuma = OutfitCatalog.PrintLumaRange(Look.Outfit);
        foreach (var name in OutfitCatalog.Tintable(Look.Gender))
        {
            if (!_meshes.TryGetValue(name, out MeshInstance3D? mi)) continue;
            GarmentTint.Apply(mi, colour, name == "Tee" ? printLuma : null, name == "Tee" ? GarmentTint.TeeInflation : 0.008f);
        }
    }

    private void SetVisible(string name, bool visible)
    {
        if (_meshes.TryGetValue(name, out MeshInstance3D? mi)) mi.Visible = visible;
    }

    private void LoadAccessories()
    {
        _accessories.Clear();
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
            _accessories.Add((node, local));
        }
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
        for (var i = 0; i < _accessories.Count; i++)
            _accessories[i].Node.Visible = Look.Accessory == i + 1;
        UpdateAccessories();
    }

    private void UpdateAccessories()
    {
        if (_skeleton is null || _headBone < 0 || _accessories.Count == 0) return;
        Transform3D head = _skeleton.GetBoneGlobalPose(_headBone);
        foreach ((Node3D node, Transform3D local) in _accessories)
            node.Transform = head * local;
    }
}

#pragma warning disable IDE0007, IDE0008, IDE0011, IDE0022, IDE0044, IDE0047, IDE0054, IDE0059, IDE0060, IDE0074, IDE0290, IDE0305
// Dev-only capture rig for reviewing instrument poses. Not referenced by the game.
// Run: godot-mono --path . tools/PoseCapture.tscn
using Godot;
using System;
using System.Collections.Generic;

public partial class PoseCapture : Node3D
{
    private const string OutDir = "/tmp/rev2";
    private Camera3D _cam = null!;
    private readonly List<StagePerformer> _actors = new();
    private readonly Dictionary<int, (Vector3 L, Vector3 R)> _anchor = new();
    private string _outDir = OutDir;
    private readonly Dictionary<string, Vector3> _contactMap = new();
    private int _spawnId;
    private int _checksPassed;
    private int _checksFailed;

    public override void _Ready()
    {
        DirAccess.MakeDirRecursiveAbsolute(OutDir);
        GetWindow().Size = new Vector2I(960, 760);

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.045f, 0.05f, 0.055f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.55f, 0.6f, 0.65f),
            AmbientLightEnergy = 0.45f,
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddDirectional("Key", new Vector3(-32, 28, 0), new Color(1f, 0.9f, 0.78f), 1.6f, true);
        AddDirectional("Fill", new Vector3(-12, -40, 0), new Color(0.55f, 0.7f, 0.8f), 0.55f, false);
        AddDirectional("Rim", new Vector3(-22, 168, 0), new Color(0.6f, 0.95f, 0.9f), 0.6f, false);

        _cam = new Camera3D { Fov = 34f, Near = 0.02f, Far = 100f, Current = true };
        AddChild(_cam);

        if (OS.GetEnvironment("CAP_MATRIX") == "1")
        {
            _outDir = OutDir + "/matrix";
            DirAccess.MakeDirRecursiveAbsolute(_outDir);
            LoadContacts();
            _ = RunMatrixAsync();
            return;
        }
        var look = new CharacterAppearance(1, 1, 1, 0, 2, 1, 0, 0);
        int[] kinds = { 0, 1, 2, 3, 4, 5, 6 };
        string only = OS.GetEnvironment("CAP_KIND");
        float x = 0f;
        foreach (int kind in kinds)
        {
            if (only.Length > 0 && only != kind.ToString()) { x += 2.4f; continue; }
            var actor = new StagePerformer(this, look, "Cap" + kind, kind);
            actor.Root.Position = new Vector3(x, 0f, 0f);
            actor.SetTempo(120f);
            _actors.Add(actor);
            x += 2.4f;
        }
        _ = RunAsync();
    }

    private void AddDirectional(string name, Vector3 rot, Color color, float energy, bool shadows)
    {
        var light = new DirectionalLight3D
        {
            Name = name,
            RotationDegrees = rot,
            LightColor = color,
            LightEnergy = energy,
            ShadowEnabled = shadows,
        };
        AddChild(light);
    }

    private async System.Threading.Tasks.Task RunAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        // guitar family: sample a groove cycle; drums: sample a bar plus a fill.
        foreach (StagePerformer actor in _actors)
        {
            int kind = actor.Instrument;
            float[] times = kind == 4
                ? new[] { 0f, 0.06f, 0.13f, 0.19f, 0.25f, 0.31f, 0.50f, 0.75f, 5.50f, 5.75f, 6.00f, 6.25f, 6.50f, 6.75f, 7.00f, 7.25f, 7.50f, 7.75f, 8.00f, 8.25f }
                : new[] { 0f, 0.185f, 0.40f, 0.555f, 1.05f, 1.20f };
            float simTime = 0f;
            foreach (float t in times)
            {
                while (simTime < t - 1e-5f)
                {
                    float dt = Mathf.Min(1f / 120f, t - simTime);
                    actor.Update(dt);
                    simTime += dt;
                }
                await CaptureSet(actor, t);
                if (OS.GetEnvironment("POSE_PROBE") == "1") PrintProbe(actor, t);
            }
        }
        GD.Print("PoseCapture done");
        GetTree().Quit();
    }

    private async System.Threading.Tasks.Task CaptureSet(StagePerformer actor, float t, string? prefix = null, string[]? only = null)
    {
        int kind = actor.Instrument;
        Vector3 root = actor.Root.GlobalPosition;
        Skeleton3D? sk = FindSkeleton(actor.Root);
        if (sk is null) return;
        bool W(string key) => only is null || Array.IndexOf(only, key) >= 0;
        Vector3 Hand(string b)
        {
            int i = sk.FindBone(b);
            return i < 0 ? root + new Vector3(0f, 1f, 0f) : sk.GlobalTransform * sk.GetBoneGlobalPose(i).Origin;
        }
        Vector3 hl = Hand("DEF-hand.L"), hr = Hand("DEF-hand.R");
        Vector3 chest = Hand("DEF-spine.004");
        string tag = prefix ?? $"{kind}_{t:0.00}";
        if (kind == 4)
        {
            if (W("kit_front")) await Shot($"{tag}_kit_front", (root + new Vector3(0f, 1.45f, 2.30f)), root + new Vector3(0.02f, 0.92f, 0.10f), 38f);
            if (W("hands_front")) await Shot($"{tag}_hands_front", root + new Vector3(0.15f, 1.35f, 1.15f), (hl + hr) * 0.5f, 34f);
            if (W("hands_top")) await Shot($"{tag}_hands_top", root + new Vector3(0.05f, 2.05f, 0.45f), (hl + hr) * 0.5f, 38f);
            if (W("hand_L")) await Shot($"{tag}_hand_L", hl + new Vector3(0.30f, 0.16f, 0.55f), hl, 40f);
            if (W("hand_R")) await Shot($"{tag}_hand_R", hr + new Vector3(-0.45f, 0.20f, 0.55f), hr, 40f);
            if (W("side")) await Shot($"{tag}_side", root + new Vector3(1.55f, 1.35f, 0.55f), root + new Vector3(0.10f, 0.85f, 0.15f), 36f);
        }
        else
        {
            if (W("upper")) await Shot($"{tag}_upper", root + new Vector3(0f, 1.30f, 1.55f), chest, 34f);
            if (W("hand_L")) await Shot($"{tag}_hand_L", hl + new Vector3(0.26f, 0.10f, 0.26f), hl, 40f);
            if (W("hand_L_back")) await Shot($"{tag}_hand_L_back", hl + new Vector3(0.16f, 0.10f, -0.32f), hl, 40f);
            if (W("hand_L_top")) await Shot($"{tag}_hand_L_top", hl + new Vector3(0.02f, 0.40f, -0.02f), hl, 40f);
            if (W("hand_R")) await Shot($"{tag}_hand_R", hr + new Vector3(0.05f, 0.30f, 0.28f), hr, 40f);
            if (W("neck_side")) await Shot($"{tag}_neck_side", root + new Vector3(0.95f, 1.15f, -0.45f), hl, 38f);
            // Straight down onto the fretboard, so fingertip-vs-string contact is
            // unambiguous instead of foreshortened away.
            Vector3 neck = (hl - hr).Normalized();
            Vector3 upw = new Vector3(0f, 1f, 0f);
            Vector3 fnrm = upw - neck * upw.Dot(neck);
            if (fnrm.LengthSquared() > 1e-4f)
                if (W("board")) await Shot($"{tag}_board", hl + fnrm.Normalized() * 0.30f, hl, 40f);
            if (W("top")) await Shot($"{tag}_top", root + new Vector3(-0.45f, 1.95f, 0.75f), (hl + hr) * 0.5f, 38f);
            // Fixed cameras (anchored at the first sample) so hand-to-string gaps
            // can be measured without the hand-parented framing hiding them.
            if (!_anchor.TryGetValue(kind, out (Vector3 L, Vector3 R) a))
            {
                a = (hl, hr);
                _anchor[kind] = a;
            }
            if (W("pick_fixed")) await Shot($"{tag}_pick_fixed", a.R + new Vector3(0.34f, 0.26f, 0.24f), a.R, 38f);
            if (W("fret_fixed")) await Shot($"{tag}_fret_fixed", a.L + new Vector3(0.26f, 0.24f, 0.20f), a.L, 38f);
        }
    }

    private void PrintProbe(StagePerformer actor, float t)
    {
        Skeleton3D? sk = FindSkeleton(actor.Root);
        if (sk is null) return;
        Vector3 Bone(string name)
        {
            int i = sk.FindBone(name);
            return i < 0 ? Vector3.Zero : sk.GlobalTransform * sk.GetBoneGlobalPose(i).Origin;
        }
        Vector3 Tip(string side, string finger)
        {
            int i = sk.FindBone($"DEF-{finger}.03.{side}");
            if (i < 0) return Vector3.Zero;
            Transform3D gp = sk.GetBoneGlobalPose(i);
            Vector3 dir = (sk.GlobalTransform.Basis * gp.Basis.Y).Normalized();
            return sk.GlobalTransform * gp.Origin + dir * 0.02f;
        }
        Node3D? inst = null;
        foreach (Node child in actor.Root.GetChildren())
        {
            if (child is not Node3D n3) continue;
            string nm = child.Name.ToString();
            if (nm == "GuitarStrap" || nm == "GuitarPick" || nm == "DrumStickL" || nm == "DrumStickR") continue;
            if (FindSkeleton(child) is not null) continue;
            inst = n3;
            break;
        }
        if (inst is null) return;
        Vector3 ToInst(Vector3 world) => inst.GlobalTransform.AffineInverse() * world;
        Vector3 RootLocal(Node3D node) => actor.Root.GlobalTransform.AffineInverse() * node.GlobalTransform.Origin;
        if (actor.Instrument == 1 || actor.Instrument == 2 || actor.Instrument == 3)
        {
            string[] fk = { "f_index", "f_middle", "f_ring", "f_pinky" };
            string tips = "";
            foreach (string f in fk)
            {
                Vector3 p = ToInst(Tip("L", f));
                tips += $" {f}=({p.X:0.000},{p.Y:0.000},{p.Z:0.000})";
            }
            Vector3 th = ToInst(Tip("L", "thumb"));
            tips += $" thumb=({th.X:0.000},{th.Y:0.000},{th.Z:0.000})";
            Vector3 rTh = ToInst(Tip("R", "thumb"));
            Vector3 rIdx = ToInst(Tip("R", "f_index"));
            Vector3 rMid = ToInst(Tip("R", "f_middle"));
            tips += $" Rthumb=({rTh.X:0.000},{rTh.Y:0.000},{rTh.Z:0.000}) Rindex=({rIdx.X:0.000},{rIdx.Y:0.000},{rIdx.Z:0.000}) Rmiddle=({rMid.X:0.000},{rMid.Y:0.000},{rMid.Z:0.000})";
            string pick = "pick=none";
            if (actor.Root.FindChild("GuitarPick", true, false) is Node3D pk && pk is MeshInstance3D pm && pm.Visible)
            {
                Vector3 tipW = pk.GlobalTransform * new Vector3(0f, 0f, 0.0135f);
                Vector3 tipL = ToInst(tipW);
                Vector3 cenL = ToInst(pk.GlobalTransform.Origin);
                float padGap = (ToInst(Tip("R", "thumb")) - ToInst(Tip("R", "f_index"))).Length();
                pick = $"pickTip=({tipL.X:0.000},{tipL.Y:0.000},{tipL.Z:0.000}) pickC=({cenL.X:0.000},{cenL.Y:0.000},{cenL.Z:0.000}) padGap={padGap:0.000}";
            }
            GD.Print($"PROBE kind={actor.Instrument} t={t:0.000} instName={inst.Name} tips:{tips} {pick}");
            if (t == 0f)
            {
                int hL = sk.FindBone("DEF-hand.L");
                Transform3D hp = sk.GetBoneGlobalPose(hL), hr = sk.GetBoneGlobalRest(hL);
                Basis db = hp.Basis * hr.Basis.Inverse();
                Vector3 wristP = sk.GlobalTransform * hp.Origin;
                string knuck = "";
                foreach (string f in fk)
                {
                    int bi = sk.FindBone($"DEF-{f}.01.L");
                    Vector3 rp = sk.GetBoneGlobalRest(bi).Origin;
                    Vector3 bp = wristP + sk.GlobalTransform.Basis * (db * (rp - hr.Origin));
                    Vector3 bl = ToInst(bp);
                    knuck += $" {f}=({bl.X:0.000},{bl.Y:0.000},{bl.Z:0.000})";
                }
                GD.Print($"PROBE knuckles:{knuck}");
            }
            return;
        }
        if (actor.Instrument == 4)
        {
            string sticks = "";
            foreach (string sn in new[] { "DrumStickL", "DrumStickR" })
                if (actor.Root.FindChild(sn, true, false) is Node3D st)
                {
                    Vector3 tipW = st.GlobalTransform * new Vector3(0f, 0.40f, 0f);
                    Vector3 tipL = actor.Root.GlobalTransform.AffineInverse() * tipW;
                    sticks += $" {sn}=({tipL.X:0.000},{tipL.Y:0.000},{tipL.Z:0.000})";
                }
            string grip = "";
            foreach (string side in new[] { "L", "R" })
            {
                string sn = side == "L" ? "DrumStickL" : "DrumStickR";
                if (actor.Root.FindChild(sn, true, false) is not Node3D st) continue;
                Transform3D sg = st.GlobalTransform;
                Vector3 dir = sg.Basis.Y.Normalized();
                float Dist(Vector3 p) { Vector3 v = p - sg.Origin; return (v - dir * v.Dot(dir)).Length(); }
                string[] fk = { "f_index", "f_middle", "f_ring", "f_pinky" };
                float best = 9f;
                foreach (string f in fk)
                {
                    Vector3 a = Bone($"DEF-{f}.01.{side}");
                    Vector3 b = Bone($"DEF-{f}.03.{side}");
                    for (int k = 0; k <= 4; k++) best = Mathf.Min(best, Dist(a.Lerp(b, k / 4f)));
                }
                float thumb = Dist(Tip(side, "thumb"));
                grip += $" {side}:finger={best:0.000},thumb={thumb:0.000}";
            }
            GD.Print($"PROBE kind=4 t={t:0.000} sticks:{sticks}{grip}");
        }
    }

    // ---- verification matrix (dev-only) ------------------------------------

    private sealed class GMeasure
    {
        public Vector3[] Fingers = new Vector3[4];
        public Vector3 Thumb, RThumb, RIndex, RMiddle, PickTip, PickC;
        public float PadGap;
        public bool PickVisible;
    }

    private sealed class DMeasure
    {
        public Vector3 L, R;
        public float FingerL, ThumbL, FingerR, ThumbR;
        public bool SticksVisible;
    }

    private void LoadContacts()
    {
        const string path = "res://assets/instruments/contacts.json";
        if (!FileAccess.FileExists(path)) return;
        Variant parsed = Json.ParseString(FileAccess.GetFileAsString(path));
        if (parsed.VariantType != Variant.Type.Dictionary) return;
        foreach (var pair in parsed.AsGodotDictionary())
        {
            var d = pair.Value.AsGodotDictionary();
            _contactMap[pair.Key.AsString()] = new Vector3(d["plane"].AsSingle(), d["nut"].AsSingle(), d["body"].AsSingle());
        }
    }

    private float PlaneFor(int kind, int style)
    {
        string key = kind == 2 ? "AcousticGuitar" : kind == 3 ? InstrumentCatalog.FileFor(3, style) : InstrumentCatalog.FileFor(1, style);
        if (_contactMap.TryGetValue(key, out Vector3 c)) return c.X;
        return kind == 2 ? 0.084f : kind == 3 ? 0.052f : 0.047f;
    }

    private static Node3D? FindInstrumentNode(Node3D root)
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is not Node3D n3) continue;
            string nm = n3.Name.ToString();
            if (nm == "GuitarStrap" || nm == "GuitarPick" || nm == "DrumStickL" || nm == "DrumStickR") continue;
            if (FindSkeleton(n3) is not null) continue;
            return n3;
        }
        return null;
    }

    private static Vector3 TipOf(Skeleton3D sk, string side, string finger)
    {
        int i = sk.FindBone($"DEF-{finger}.03.{side}");
        if (i < 0) return Vector3.Zero;
        Transform3D gp = sk.GetBoneGlobalPose(i);
        Vector3 dir = (sk.GlobalTransform.Basis * gp.Basis.Y).Normalized();
        return sk.GlobalTransform * gp.Origin + dir * 0.02f;
    }

    private GMeasure MeasureGuitar(StagePerformer actor)
    {
        var m = new GMeasure();
        Skeleton3D? sk = FindSkeleton(actor.Root);
        Node3D? inst = FindInstrumentNode(actor.Root);
        if (sk is null || inst is null) return m;
        Vector3 ToInst(Vector3 world) => inst.GlobalTransform.AffineInverse() * world;
        string[] fk = { "f_index", "f_middle", "f_ring", "f_pinky" };
        for (var i = 0; i < 4; i++) m.Fingers[i] = ToInst(TipOf(sk, "L", fk[i]));
        m.Thumb = ToInst(TipOf(sk, "L", "thumb"));
        m.RThumb = ToInst(TipOf(sk, "R", "thumb"));
        m.RIndex = ToInst(TipOf(sk, "R", "f_index"));
        m.RMiddle = ToInst(TipOf(sk, "R", "f_middle"));
        if (actor.Root.FindChild("GuitarPick", true, false) is MeshInstance3D pk && pk.Visible)
        {
            m.PickVisible = true;
            m.PickTip = ToInst(pk.GlobalTransform * new Vector3(0f, 0f, 0.0135f));
            m.PickC = ToInst(pk.GlobalTransform.Origin);
            m.PadGap = (m.RThumb - m.RIndex).Length();
        }
        return m;
    }

    private DMeasure MeasureDrums(StagePerformer actor)
    {
        var m = new DMeasure();
        Skeleton3D? sk = FindSkeleton(actor.Root);
        if (sk is null) return m;
        bool anyStick = false;
        foreach (string sn in new[] { "DrumStickL", "DrumStickR" })
        {
            if (actor.Root.FindChild(sn, true, false) is not Node3D st) continue;
            anyStick |= st.IsVisibleInTree();
            Vector3 tip = actor.Root.GlobalTransform.AffineInverse() * (st.GlobalTransform * new Vector3(0f, 0.40f, 0f));
            bool left = sn == "DrumStickL";
            if (left) m.L = tip; else m.R = tip;
            Transform3D sg = st.GlobalTransform;
            Vector3 dir = sg.Basis.Y.Normalized();
            float Dist(Vector3 p) { Vector3 v = p - sg.Origin; return (v - dir * v.Dot(dir)).Length(); }
            float best = 9f;
            string side = left ? "L" : "R";
            foreach (string f in new[] { "f_index", "f_middle", "f_ring", "f_pinky" })
            {
                int bi = sk.FindBone($"DEF-{f}.01.{side}");
                int bj = sk.FindBone($"DEF-{f}.03.{side}");
                if (bi < 0 || bj < 0) continue;
                Vector3 a = sk.GlobalTransform * sk.GetBoneGlobalPose(bi).Origin;
                Vector3 b = sk.GlobalTransform * sk.GetBoneGlobalPose(bj).Origin;
                for (var k = 0; k <= 4; k++) best = Mathf.Min(best, Dist(a.Lerp(b, k / 4f)));
            }
            float thumb = Dist(TipOf(sk, side, "thumb"));
            if (left) { m.FingerL = best; m.ThumbL = thumb; }
            else { m.FingerR = best; m.ThumbR = thumb; }
        }
        m.SticksVisible = anyStick;
        return m;
    }

    private static float[] Snapshot(StagePerformer actor)
    {
        var vals = new List<float>();
        Skeleton3D? sk = FindSkeleton(actor.Root);
        if (sk is not null)
        {
            foreach (string bn in new[] { "DEF-hand.L", "DEF-hand.R", "DEF-spine.006", "DEF-foot.L", "DEF-foot.R" })
            {
                int i = sk.FindBone(bn);
                if (i < 0) continue;
                Transform3D t = sk.GlobalTransform * sk.GetBoneGlobalPose(i);
                for (var k = 0; k < 3; k++)
                {
                    vals.Add(t.Origin[k]);
                    vals.Add(t.Basis.X[k]); vals.Add(t.Basis.Y[k]); vals.Add(t.Basis.Z[k]);
                }
            }
        }
        foreach (string nn in new[] { "GuitarPick", "DrumStickL", "DrumStickR", "GuitarStrap" })
        {
            if (actor.Root.FindChild(nn, true, false) is not Node3D nd || !nd.IsVisibleInTree()) continue;
            Transform3D t = nd.GlobalTransform;
            for (var k = 0; k < 3; k++)
            {
                vals.Add(t.Origin[k]);
                vals.Add(t.Basis.X[k]); vals.Add(t.Basis.Y[k]); vals.Add(t.Basis.Z[k]);
            }
        }
        return vals.ToArray();
    }

    private static float SnapshotDiff(float[] a, float[] b)
    {
        float best = 0f;
        int n = Mathf.Min(a.Length, b.Length);
        for (var i = 0; i < n; i++) best = Mathf.Max(best, Mathf.Abs(a[i] - b[i]));
        if (a.Length != b.Length) best = Mathf.Max(best, 1f);
        return best;
    }

    private static bool AllFinite(float[] vals)
    {
        foreach (float v in vals) if (!float.IsFinite(v)) return false;
        return vals.Length > 0;
    }

    private static Node3D? FindCharacterRoot(StagePerformer actor)
    {
        foreach (Node c in actor.Root.GetChildren())
            if (c is Node3D n && FindSkeleton(n) is not null) return n;
        return null;
    }

    private void Check(string label, bool ok, string detail = "")
    {
        if (ok) _checksPassed++; else _checksFailed++;
        GD.Print($"CHECK {(ok ? "PASS" : "FAIL")} {label} {detail}");
    }

    private async System.Threading.Tasks.Task WaitFrames(int n)
    {
        for (var i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async System.Threading.Tasks.Task<StagePerformer> Spawn(CharacterAppearance look, int kind, int style = 0, float bpm = 120f)
    {
        var a = new StagePerformer(this, look, $"Mat{_spawnId++}", kind, style);
        a.Root.Position = Vector3.Zero;
        a.SetTempo(bpm);
        _actors.Add(a);
        await WaitFrames(2);
        return a;
    }

    private async System.Threading.Tasks.Task Drop(StagePerformer a)
    {
        a.Free();
        _actors.Remove(a);
        await WaitFrames(2);
    }

    private static void AdvanceTo(StagePerformer a, float from, float to)
    {
        float t = from;
        while (t < to - 1e-5f)
        {
            float dt = Mathf.Min(1f / 120f, to - t);
            a.Update(dt);
            t += dt;
        }
    }

    private static float MinFingerSeparation(GMeasure m)
    {
        float best = float.MaxValue;
        for (var i = 0; i < 4; i++)
            for (var j = i + 1; j < 4; j++)
                best = Mathf.Min(best, m.Fingers[i].DistanceTo(m.Fingers[j]));
        return best == float.MaxValue ? 0f : best;
    }

    private void CheckGuitarStatic(StagePerformer a, int kind, int style, string label, out GMeasure gm)
    {
        float plane = PlaneFor(kind, style);
        gm = MeasureGuitar(a);
        float maxTipErr = 0f;
        foreach (Vector3 f in gm.Fingers) maxTipErr = Mathf.Max(maxTipErr, Mathf.Abs(f.Y - plane));
        float minSep = MinFingerSeparation(gm);
        float neckBack = kind == 1 ? 0.006f : kind == 2 ? 0.020f : 0.012f;
        float thumbErr = Mathf.Abs(gm.Thumb.Y - (neckBack - 0.008f));
        Check($"{label}.left_contact", maxTipErr <= 0.005f && thumbErr <= 0.006f,
            $"maxTipYErr={maxTipErr * 1000f:0.0}mm thumbErr={thumbErr * 1000f:0.0}mm");
        Check($"{label}.fingers_separated", minSep >= 0.012f, $"minSep={minSep * 1000f:0.0}mm");
        if (kind == 3)
            Check($"{label}.no_pick", !gm.PickVisible, $"visible={gm.PickVisible}");
        else
            Check($"{label}.pick_pinch", gm.PickVisible && gm.PadGap <= 0.022f && gm.PadGap >= 0.004f,
                $"visible={gm.PickVisible} padGap={gm.PadGap * 1000f:0.0}mm");
    }

    private async System.Threading.Tasks.Task RunMatrixAsync()
    {
        await WaitFrames(2);
        var look = new CharacterAppearance(1, 1, 1, 0, 2, 1, 0, 0);
        GD.Print("MATRIX START");
        for (var style = 0; style < 7; style++)
            await VerifyGuitar(look, 1, style, true);
        await VerifyGuitar(look, 2, 0, true);
        await CaptureCycle(look, 1, 0, 1.35f, "cycle_electric");
        await CaptureCycle(look, 2, 0, 1.25f, "cycle_acoustic");

        for (var g = 0; g <= 1; g++)
            for (var b = 0; b <= 2; b++)
            {
                var bodyLook = new CharacterAppearance((byte)g, (byte)b, 1, 0, 0, 0, 0, 0);
                await VerifyBody(bodyLook, g, b);
            }
        var thinM = new CharacterAppearance(0, 1, 2, 0, 0, 0, 0, 0);
        await VerifyOutfit(thinM, 1, 0, "outfit_thin_m_shorts");
        var thinF = new CharacterAppearance(1, 1, 5, 0, 0, 0, 0, 0);
        await VerifyOutfit(thinF, 2, 0, "outfit_thin_f_skirt");

        await VerifyDrumsFull(look);
        for (var g = 0; g <= 1; g++)
            for (var b = 0; b <= 2; b++)
                await VerifyDrumsBody(new CharacterAppearance((byte)g, (byte)b, 1, 0, 0, 0, 0, 0), g, b);

        await VerifyTempo(look);
        await VerifyInstrumentChanges(look);
        await VerifyBass(look);
        await VerifyOther(look);

        GD.Print($"MATRIX SUMMARY passed={_checksPassed} failed={_checksFailed}");
        GetTree().Quit(_checksFailed > 0 ? 1 : 0);
    }

    private async System.Threading.Tasks.Task VerifyGuitar(CharacterAppearance look, int kind, int style, bool capture)
    {
        var a = await Spawn(look, kind, style);
        string tag = kind == 1 ? $"style{style}_eg" : "acoustic";
        if (capture)
            await CaptureSet(a, 0f, tag, new[] { "upper", "hand_L", "hand_L_top", "hand_R", "pick_fixed" });
        CheckGuitarStatic(a, kind, style, $"guitar.k{kind}s{style}", out GMeasure gm);
        float plane = PlaneFor(kind, style);
        float freq = kind == 2 ? 1.25f : 1.35f;
        float period = 1f / freq;
        float sim = 0f;
        float minX = 9f, maxX = -9f, crossMax = 0f, liftMin = 9f;
        var turnSamples = 0;
        const int N = 48;
        for (var i = 0; i <= N; i++)
        {
            float t = period * i / N;
            AdvanceTo(a, sim, t);
            sim = t;
            var m = MeasureGuitar(a);
            float s = Mathf.Sin(Mathf.Tau * freq * t);
            float yErr = m.PickTip.Y - plane;
            minX = Mathf.Min(minX, m.PickTip.X);
            maxX = Mathf.Max(maxX, m.PickTip.X);
            if (Mathf.Abs(s) <= 0.72f) crossMax = Mathf.Max(crossMax, Mathf.Abs(yErr));
            if (Mathf.Abs(s) >= 0.98f) { turnSamples++; liftMin = Mathf.Min(liftMin, yErr); }
        }
        Check($"guitar.k{kind}s{style}.strum_cross",
            crossMax <= 0.005f && minX <= -0.018f && maxX >= 0.018f,
            $"crossMax={crossMax * 1000f:0.0}mm xRange=[{minX:0.000},{maxX:0.000}]");
        Check($"guitar.k{kind}s{style}.strum_lift",
            turnSamples >= 2 && liftMin >= 0.008f,
            $"liftMin={liftMin * 1000f:0.0}mm turns={turnSamples}");
        Check($"guitar.k{kind}s{style}.finite", AllFinite(Snapshot(a)));
        // Also exercise the decorative move/flourish pulse region (t ~ 4-10 s).
        float pulseStart = kind == 2 ? 5.1f : 4.1f;
        AdvanceTo(a, sim, pulseStart);
        sim = pulseStart;
        float pMinX = 9f, pMaxX = -9f, pCrossMax = 0f, pLiftMin = 9f;
        int pTurns = 0;
        for (var i = 0; i <= N; i++)
        {
            float t = pulseStart + period * i / N;
            AdvanceTo(a, sim, t);
            sim = t;
            var m = MeasureGuitar(a);
            float s = Mathf.Sin(Mathf.Tau * freq * t);
            float yErr = m.PickTip.Y - plane;
            pMinX = Mathf.Min(pMinX, m.PickTip.X);
            pMaxX = Mathf.Max(pMaxX, m.PickTip.X);
            if (Mathf.Abs(s) <= 0.72f) pCrossMax = Mathf.Max(pCrossMax, Mathf.Abs(yErr));
            if (Mathf.Abs(s) >= 0.98f) { pTurns++; pLiftMin = Mathf.Min(pLiftMin, yErr); }
        }
        Check($"guitar.k{kind}s{style}.pulse_strum",
            pCrossMax <= 0.005f && pMinX <= -0.018f && pMaxX >= 0.018f && pTurns >= 2 && pLiftMin >= 0.008f,
            $"crossMax={pCrossMax * 1000f:0.0}mm liftMin={pLiftMin * 1000f:0.0}mm xRange=[{pMinX:0.000},{pMaxX:0.000}]");
        // Per-frame continuity through the pulse; the strum hand must not snap.
        var c = await Spawn(look, kind, style);
        float maxStep = 0f;
        Vector3 prev = Vector3.Zero;
        bool finite = true;
        for (var i = 0; i <= 1020; i++)
        {
            if (i > 0) c.Update(1f / 120f);
            var mc = MeasureGuitar(c);
            Vector3 tip = mc.PickTip;
            finite &= float.IsFinite(tip.X) && float.IsFinite(tip.Y) && float.IsFinite(tip.Z);
            if (i > 0) maxStep = Mathf.Max(maxStep, tip.DistanceTo(prev));
            prev = tip;
        }
        Check($"guitar.k{kind}s{style}.continuity", finite && maxStep <= 0.035f,
            $"maxStep={maxStep * 1000f:0.0}mm finite={finite}");
        await Drop(c);
        await Drop(a);
    }

    private async System.Threading.Tasks.Task CaptureCycle(CharacterAppearance look, int kind, int style, float freq, string label)
    {
        var a = await Spawn(look, kind, style);
        float period = 1f / freq;
        float[] times = { 0f, period * 0.25f, period * 0.5f, period * 0.75f };
        float sim = 0f;
        for (var i = 0; i < times.Length; i++)
        {
            AdvanceTo(a, sim, times[i]);
            sim = times[i];
            await CaptureSet(a, times[i], $"{label}_{i}", new[] { "upper", "hand_R", "pick_fixed", "hand_L" });
        }
        await Drop(a);
    }

    private async System.Threading.Tasks.Task VerifyBody(CharacterAppearance look, int g, int b)
    {
        GD.Print($"MATRIX body g={g} b={b} outfit=1 (thick)");
        for (var kind = 1; kind <= 2; kind++)
        {
            var a = await Spawn(look, kind, 0);
            CheckGuitarStatic(a, kind, 0, $"body.g{g}b{b}.k{kind}", out _);
            await CaptureSet(a, 0f, $"body_g{g}b{b}_k{kind}", new[] { "upper", "hand_L", "hand_L_top", "hand_R", "pick_fixed" });
            await Drop(a);
        }
    }

    private async System.Threading.Tasks.Task VerifyOutfit(CharacterAppearance look, int kind, int style, string label)
    {
        GD.Print($"MATRIX {label}");
        var a = await Spawn(look, kind, style);
        CheckGuitarStatic(a, kind, style, label, out _);
        await CaptureSet(a, 0f, label, new[] { "upper", "hand_L", "hand_R", "pick_fixed" });
        await Drop(a);
    }

    private async System.Threading.Tasks.Task VerifyDrumsFull(CharacterAppearance look)
    {
        var a = await Spawn(look, 4, 0);
        Vector3 snareHit = new(0.330f, 0.6765f, 0.470f);
        Vector3 floorHit = new(0.600f, 0.6065f, 0.020f);
        Vector3 hatHit = new(-0.300f, 0.8695f, 0.560f);
        float[] times = { 0f, 0.06f, 0.13f, 0.19f, 0.25f, 0.31f, 0.50f, 0.75f,
            5.50f, 5.75f, 6.00f, 6.25f, 6.50f, 6.75f, 7.00f, 7.25f, 7.50f, 7.75f, 8.00f, 8.25f };
        float sim = 0f, maxContactErr = 0f, leftLift13 = 0f, rightLift13 = 0f;
        bool gripOk = true, sticksShown = true;
        foreach (float t in times)
        {
            AdvanceTo(a, sim, t);
            sim = t;
            var m = MeasureDrums(a);
            bool hatStrike = Mathf.Abs(t) < 1e-3f || Mathf.Abs(t - 0.25f) < 1e-3f || Mathf.Abs(t - 0.50f) < 1e-3f
                || Mathf.Abs(t - 0.75f) < 1e-3f || t >= 5.499f;
            if (hatStrike) maxContactErr = Mathf.Max(maxContactErr, m.R.DistanceTo(hatHit));
            bool snare = Mathf.Abs(t - 0.50f) < 1e-3f || Mathf.Abs(t - 5.50f) < 1e-3f
                || Mathf.Abs(t - 6.00f) < 1e-3f || Mathf.Abs(t - 6.50f) < 1e-3f
                || Mathf.Abs(t - 7.00f) < 1e-3f || Mathf.Abs(t - 7.50f) < 1e-3f
                || Mathf.Abs(t - 8.00f) < 1e-3f;
            bool floor = Mathf.Abs(t - 5.75f) < 1e-3f || Mathf.Abs(t - 6.25f) < 1e-3f
                || Mathf.Abs(t - 6.75f) < 1e-3f || Mathf.Abs(t - 7.25f) < 1e-3f
                || Mathf.Abs(t - 7.75f) < 1e-3f;
            if (snare) maxContactErr = Mathf.Max(maxContactErr, m.L.DistanceTo(snareHit));
            if (floor) maxContactErr = Mathf.Max(maxContactErr, m.L.DistanceTo(floorHit));
            if (Mathf.Abs(t - 0.13f) < 1e-3f)
            {
                leftLift13 = m.L.Y - snareHit.Y;
                rightLift13 = m.R.Y - hatHit.Y;
            }
            gripOk &= m.FingerL <= 0.02f && m.ThumbL <= 0.02f && m.FingerR <= 0.02f && m.ThumbR <= 0.02f;
            sticksShown &= m.SticksVisible;
            bool shot = Mathf.Abs(t) < 1e-3f || Mathf.Abs(t - 0.50f) < 1e-3f || Mathf.Abs(t - 5.75f) < 1e-3f
                || Mathf.Abs(t - 6.00f) < 1e-3f || Mathf.Abs(t - 6.25f) < 1e-3f || Mathf.Abs(t - 6.50f) < 1e-3f
                || Mathf.Abs(t - 7.00f) < 1e-3f || Mathf.Abs(t - 7.50f) < 1e-3f || Mathf.Abs(t - 8.00f) < 1e-3f;
            if (shot)
                await CaptureSet(a, t, $"drum_full_{t:0.00}",
                    new[] { "kit_front", "hands_front", "hands_top", "hand_L", "hand_R", "side" });
        }
        Check("drum.contacts", maxContactErr <= 0.005f, $"maxErr={maxContactErr * 1000f:0.0}mm");
        Check("drum.lifts", leftLift13 >= 0.06f && rightLift13 >= 0.07f,
            $"left={leftLift13 * 1000f:0.0}mm right={rightLift13 * 1000f:0.0}mm");
        Check("drum.grip", gripOk && sticksShown, $"gripOk={gripOk} visible={sticksShown}");
        await Drop(a);

        var b = await Spawn(look, 4, 0);
        Vector3 prevL = Vector3.Zero, prevR = Vector3.Zero;
        float maxStep = 0f;
        bool finite = true;
        for (var i = 0; i <= 1020; i++)
        {
            if (i > 0) b.Update(1f / 120f);
            var m = MeasureDrums(b);
            finite &= float.IsFinite(m.L.X) && float.IsFinite(m.L.Y) && float.IsFinite(m.L.Z)
                && float.IsFinite(m.R.X) && float.IsFinite(m.R.Y) && float.IsFinite(m.R.Z);
            if (i > 0) maxStep = Mathf.Max(maxStep, Mathf.Max(m.L.DistanceTo(prevL), m.R.DistanceTo(prevR)));
            prevL = m.L; prevR = m.R;
        }
        Check("drum.continuity", finite && maxStep <= 0.035f, $"maxStep={maxStep * 1000f:0.0}mm finite={finite}");
        await Drop(b);
    }

    private async System.Threading.Tasks.Task VerifyDrumsBody(CharacterAppearance look, int g, int b)
    {
        Vector3 snareHit = new(0.330f, 0.6765f, 0.470f);
        Vector3 floorHit = new(0.600f, 0.6065f, 0.020f);
        Vector3 hatHit = new(-0.300f, 0.8695f, 0.560f);
        var a = await Spawn(look, 4, 0);
        AdvanceTo(a, 0f, 0.50f);
        var m = MeasureDrums(a);
        float err = Mathf.Max(m.L.DistanceTo(snareHit), m.R.DistanceTo(hatHit));
        bool grip = m.FingerL <= 0.02f && m.ThumbL <= 0.02f && m.FingerR <= 0.02f && m.ThumbR <= 0.02f;
        await CaptureSet(a, 0.50f, $"drum_body_g{g}b{b}", new[] { "kit_front", "hands_top", "hand_L", "hand_R" });
        AdvanceTo(a, 0.50f, 5.75f);
        var mf = MeasureDrums(a);
        float errF = mf.L.DistanceTo(floorHit);
        Check($"drum.body.g{g}b{b}", err <= 0.005f && errF <= 0.005f && grip && m.SticksVisible,
            $"snareHatErr={err * 1000f:0.0}mm floorErr={errF * 1000f:0.0}mm grip={grip} visible={m.SticksVisible} "
            + $"Lf={m.FingerL * 1000f:0.0} Lt={m.ThumbL * 1000f:0.0} Rf={m.FingerR * 1000f:0.0} Rt={m.ThumbR * 1000f:0.0}");
        await Drop(a);
    }

    private async System.Threading.Tasks.Task VerifyTempo(CharacterAppearance look)
    {
        foreach (var (kind, times) in new[] { (1, new[] { 0.185f, 0.40f }), (4, new[] { 0.13f, 5.75f }) })
        {
            foreach (float t in times)
            {
                float[]? reference = null;
                float maxDiff = 0f;
                foreach (float bpm in new[] { 120f, 60f, 240f })
                {
                    var a = await Spawn(look, kind, 0, bpm);
                    float phys = t * 120f / bpm;
                    float elapsed = 0f;
                    while (elapsed < phys - 1e-6f)
                    {
                        float dt = Mathf.Min(1f / 120f, phys - elapsed);
                        a.Update(dt);
                        elapsed += dt;
                    }
                    float[] snap = Snapshot(a);
                    if (reference is null) reference = snap;
                    else maxDiff = Mathf.Max(maxDiff, SnapshotDiff(reference, snap));
                    await Drop(a);
                }
                Check($"tempo.k{kind}t{t:0.000}", maxDiff <= 1e-3f, $"maxTransformDiff={maxDiff:0.000000}");
            }
        }
    }

    private async System.Threading.Tasks.Task VerifyInstrumentChanges(CharacterAppearance look)
    {
        var a = await Spawn(look, 1, 0);
        AdvanceTo(a, 0f, 0.40f);
        Node3D? PickNode() => a.Root.FindChild("GuitarPick", true, false) as Node3D;
        Node3D? StickNode() => a.Root.FindChild("DrumStickL", true, false) as Node3D;
        bool pickFirst = PickNode() is { } p && p.IsVisibleInTree();
        bool sticksHidden = StickNode() is not { } s || !s.IsVisibleInTree();
        Check("change.guitar_initial", pickFirst && sticksHidden, $"pick={pickFirst} sticksHidden={sticksHidden}");

        a.Perf.SetInstrument(4);
        await WaitFrames(2);
        AdvanceTo(a, 0f, 0.50f);
        var dm = MeasureDrums(a);
        Vector3 snareHit = new(0.330f, 0.6765f, 0.470f);
        Vector3 hatHit = new(-0.300f, 0.8695f, 0.560f);
        float err = Mathf.Max(dm.L.DistanceTo(snareHit), dm.R.DistanceTo(hatHit));
        bool pickHiddenDrum = PickNode() is not { } pd || !pd.IsVisibleInTree();
        Check("change.to_drums", dm.SticksVisible && pickHiddenDrum && err <= 0.005f,
            $"sticks={dm.SticksVisible} pickHidden={pickHiddenDrum} err={err * 1000f:0.0}mm");
        await CaptureSet(a, 0.50f, "change_drum", new[] { "kit_front", "hands_top" });

        a.Perf.SetInstrument(0);
        await WaitFrames(2);
        AdvanceTo(a, 0f, 0.50f);
        bool finiteSinger = AllFinite(Snapshot(a));
        bool noProps = (PickNode() is not { } ps || !ps.IsVisibleInTree()) && (StickNode() is not { } ss || !ss.IsVisibleInTree());
        Check("change.to_singer", finiteSinger && noProps, $"finite={finiteSinger} noProps={noProps}");
        await CaptureSet(a, 0.50f, "change_singer", new[] { "upper" });

        a.Perf.SetInstrument(2);
        await WaitFrames(2);
        AdvanceTo(a, 0f, 0.30f);
        CheckGuitarStatic(a, 2, 0, "change.acoustic", out _);
        await CaptureSet(a, 0.30f, "change_acoustic", new[] { "upper", "hand_L", "hand_R" });

        Node3D? ch = FindCharacterRoot(a);
        if (ch is not null)
        {
            a.Perf.AttachCharacter(ch);
            await WaitFrames(2);
            AdvanceTo(a, 0f, 0.30f);
            CheckGuitarStatic(a, 2, 0, "change.reattached", out _);
            var fresh = await Spawn(look, 2, 0);
            AdvanceTo(fresh, 0f, 0.30f);
            float diff = SnapshotDiff(Snapshot(a), Snapshot(fresh));
            Check("change.reattach_clean", diff <= 1e-3f, $"maxTransformDiff={diff:0.000000}");
            await Drop(fresh);
            await CaptureSet(a, 0.30f, "change_reattach", new[] { "upper", "hand_L", "hand_R" });
        }
        else Check("change.reattach_clean", false, "character root not found");
        await Drop(a);
    }

    private async System.Threading.Tasks.Task VerifyBass(CharacterAppearance look)
    {
        var a = await Spawn(look, 3, 0);
        float plane = PlaneFor(3, 0);
        CheckGuitarStatic(a, 3, 0, "bass.left", out GMeasure gm);
        float contactErr = Mathf.Abs(gm.RIndex.Y - plane);
        Check("bass.pluck_contact", contactErr <= 0.005f, $"RIndexYErr={contactErr * 1000f:0.0}mm");
        await CaptureSet(a, 0f, "bass_reg", new[] { "upper", "hand_R", "hand_L", "hand_L_back" });
        AdvanceTo(a, 0f, 0.185f);
        var gm2 = MeasureGuitar(a);
        float liftI = gm2.RIndex.Y - plane;
        AdvanceTo(a, 0.185f, 0.40f);
        var gm3 = MeasureGuitar(a);
        float liftM = gm3.RMiddle.Y - plane;
        Check("bass.pluck_alternation", liftI >= 0.003f && liftM >= 0.003f,
            $"indexLift={liftI * 1000f:0.0}mm middleLift={liftM * 1000f:0.0}mm");
        await Drop(a);
        var c = await Spawn(look, 3, 0);
        float maxStep = 0f;
        Vector3 prev = Vector3.Zero;
        bool finite = true;
        for (var i = 0; i <= 1020; i++)
        {
            if (i > 0) c.Update(1f / 120f);
            var mc = MeasureGuitar(c);
            Vector3 tip = mc.RIndex;
            finite &= float.IsFinite(tip.X) && float.IsFinite(tip.Y) && float.IsFinite(tip.Z)
                && float.IsFinite(mc.RMiddle.X) && float.IsFinite(mc.RMiddle.Y) && float.IsFinite(mc.RMiddle.Z);
            if (i > 0) maxStep = Mathf.Max(maxStep, tip.DistanceTo(prev));
            prev = tip;
        }
        Check("bass.continuity", finite && maxStep <= 0.035f,
            $"maxStep={maxStep * 1000f:0.0}mm finite={finite}");
        await Drop(c);
    }

    private async System.Threading.Tasks.Task VerifyOther(CharacterAppearance look)
    {
        foreach (int kind in new[] { 0, 5, 6 })
        {
            var a = await Spawn(look, kind, 0);
            AdvanceTo(a, 0f, 0.50f);
            bool finite = AllFinite(Snapshot(a));
            Skeleton3D? sk = FindSkeleton(a.Root);
            if (kind == 5 && sk is not null)
            {
                float yl = TipOf(sk, "L", "f_middle").Y, yr = TipOf(sk, "R", "f_middle").Y;
                Check("regress.kind5.contact",
                    yl >= 0.970f && yl <= 0.979f && yr >= 0.970f && yr <= 0.979f,
                    $"L={yl * 1000f:0.0}mm R={yr * 1000f:0.0}mm keyTop=971.0mm");
            }
            if (kind == 6 && sk is not null)
            {
                float yl = TipOf(sk, "L", "f_middle").Y, yr = TipOf(sk, "R", "f_middle").Y;
                // The right fader hand rests slightly above the cap in the
                // original rig; keep the record-groove contact assertion here.
                Check("regress.kind6.contact",
                    Mathf.Abs(yl - 0.942f) <= 0.003f && yr >= 0.950f && yr <= 0.980f,
                    $"recordL={yl * 1000f:0.0}mm faderR={yr * 1000f:0.0}mm");
            }
            if (kind == 0)
            {
                AdvanceTo(a, 0.50f, 2.50f);
                finite &= AllFinite(Snapshot(a));
            }
            Check($"regress.kind{kind}", finite, $"finite={finite}");
            await CaptureSet(a, 0.50f, $"regress_k{kind}", new[] { "upper", "hand_L", "hand_R" });
            await Drop(a);
        }
    }

    private async System.Threading.Tasks.Task Shot(string name, Vector3 pos, Vector3 target, float fov)
    {
        if (OS.GetEnvironment("POSE_NOSHOT") == "1") return;
        _cam.GlobalPosition = pos;
        _cam.LookAt(target, Vector3.Up);
        _cam.Fov = fov;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image img = GetViewport().GetTexture().GetImage();
        img.SavePng($"{_outDir}/{name}.png");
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
}

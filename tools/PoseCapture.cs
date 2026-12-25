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
                ? new[] { 0f, 0.06f, 0.13f, 0.19f, 0.25f, 0.31f, 0.50f, 0.56f, 0.63f, 0.75f, 1.00f, 1.50f,
                    5.50f, 5.63f, 5.75f, 5.81f, 6.00f, 6.13f, 6.25f, 6.50f, 6.75f, 7.00f, 7.25f, 7.50f, 7.75f, 8.00f, 8.13f, 8.25f }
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
            // Fixed cameras in performer space: framing does not follow the
            // hands, so it cannot hide contact or grip gaps.
            if (W("kit_front")) await Shot($"{tag}_kit_front", root + new Vector3(0f, 1.62f, 2.15f), root + new Vector3(0.05f, 0.80f, 0.22f), 38f);
            if (W("kit_side")) await Shot($"{tag}_kit_side", root + new Vector3(2.05f, 1.35f, 0.45f), root + new Vector3(0.15f, 0.82f, 0.22f), 38f);
            if (W("kit_top")) await Shot($"{tag}_kit_top", root + new Vector3(0.08f, 2.45f, 0.45f), root + new Vector3(0.05f, 0.78f, 0.22f), 40f);
            if (W("feet_front")) await Shot($"{tag}_feet_front", root + new Vector3(0.85f, 0.55f, 0.25f), root + new Vector3(0.15f, 0.10f, 0.30f), 40f);
            if (W("pedal_side")) await Shot($"{tag}_pedal_side", root + new Vector3(-0.98f, 0.34f, 0.42f), root + new Vector3(0.05f, 0.12f, 0.30f), 40f);
            if (W("feet_top")) await Shot($"{tag}_feet_top", root + new Vector3(0.10f, 1.30f, 1.10f), root + new Vector3(0.15f, 0.05f, 0.28f), 45f);
            if (W("hands_front")) await Shot($"{tag}_hands_front", root + new Vector3(0.05f, 1.30f, 1.20f), root + new Vector3(0.18f, 0.86f, 0.32f), 40f);
            if (W("hands_top")) await Shot($"{tag}_hands_top", root + new Vector3(0.10f, 2.25f, 0.38f), root + new Vector3(0.15f, 0.80f, 0.28f), 42f);
            if (W("both_hands")) await Shot($"{tag}_both_hands", root + new Vector3(0.00f, 1.15f, 1.00f), root + new Vector3(0.16f, 0.84f, 0.28f), 42f);
            if (W("hand_L")) await Shot($"{tag}_hand_L", root + new Vector3(0.02f, 1.32f, 0.98f), root + new Vector3(0.12f, 0.77f, 0.33f), 30f);
            if (W("hand_R")) await Shot($"{tag}_hand_R", root + new Vector3(0.54f, 1.18f, 0.98f), root + new Vector3(0.30f, 0.88f, 0.43f), 30f);
            if (W("hand_L_fill")) await Shot($"{tag}_hand_L_fill", root + new Vector3(0.55f, 1.30f, 1.20f), root + new Vector3(-0.10f, 0.80f, 0.20f), 32f);
            if (W("grip_L")) await Shot($"{tag}_grip_L", root + new Vector3(0.34f, 0.96f, 0.70f), root + new Vector3(0.13f, 0.78f, 0.30f), 26f);
            if (W("grip_R")) await Shot($"{tag}_grip_R", root + new Vector3(0.56f, 1.12f, 0.76f), root + new Vector3(0.29f, 0.92f, 0.38f), 26f);
            if (W("side")) await Shot($"{tag}_side", root + new Vector3(1.90f, 1.30f, 0.35f), root + new Vector3(0.04f, 0.82f, 0.22f), 38f);
            // Fixed arm/shoulder/cloth views: framing is constant across the
            // cycle so a shoulder or elbow defect cannot hide behind the camera.
            if (W("arm_front")) await Shot($"{tag}_arm_front", root + new Vector3(0.02f, 1.28f, 1.15f), root + new Vector3(0.02f, 1.00f, 0.10f), 35f);
            if (W("arm_L")) await Shot($"{tag}_arm_L", root + new Vector3(0.86f, 1.18f, 0.72f), root + new Vector3(0.16f, 0.88f, 0.08f), 40f);
            if (W("arm_R")) await Shot($"{tag}_arm_R", root + new Vector3(-0.86f, 1.18f, 0.72f), root + new Vector3(-0.16f, 0.88f, 0.08f), 40f);
            if (W("elbow_L")) await Shot($"{tag}_elbow_L", root + new Vector3(0.56f, 0.96f, 0.54f), root + new Vector3(0.12f, 0.78f, 0.02f), 26f);
            if (W("elbow_R")) await Shot($"{tag}_elbow_R", root + new Vector3(-0.56f, 0.96f, 0.54f), root + new Vector3(-0.12f, 0.78f, 0.02f), 26f);
            if (W("arm_top")) await Shot($"{tag}_arm_top", root + new Vector3(0.02f, 2.05f, 0.55f), root + new Vector3(0.02f, 0.95f, 0.12f), 40f);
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

    private sealed class KitSurf
    {
        public Vector3[] HeadTris = Array.Empty<Vector3>();
        public Vector3[] BrassTris = Array.Empty<Vector3>();
        public Vector3[] BlackVerts = Array.Empty<Vector3>();
        public bool Valid;
    }

    private sealed class DGripMeasure
    {
        public bool Visible, Finite;
        public float[] Finger = new float[4];
        public float Thumb;
        public float OpposeDot;
        public float IndexGripGap, ThumbGripGap;
        public Vector3 ButtHand, GripHand, DirHand;
        public Vector3 Shoulder, Elbow, Wrist;
        public Vector3 FWorld, PalmWorld;
        public float WristFlex;
        public float HandLen, HandWidth;
    }

    private readonly Dictionary<ulong, KitSurf> _kitSurf = new();

    private KitSurf GetKitSurface(StagePerformer actor)
    {
        ulong key = actor.Root.GetInstanceId();
        if (_kitSurf.TryGetValue(key, out KitSurf? cached)) return cached;
        var surf = new KitSurf();
        _kitSurf[key] = surf;
        Node3D? kit = FindInstrumentNode(actor.Root);
        if (kit is null) return surf;
        Transform3D toRoot = actor.Root.GlobalTransform.AffineInverse();
        var heads = new List<Vector3>();
        var brass = new List<Vector3>();
        var black = new List<Vector3>();
        void Walk(Node n)
        {
            if (n is MeshInstance3D mi && mi.Mesh is not null)
            {
                Transform3D xf = toRoot * mi.GlobalTransform;
                string nodeName = mi.Name.ToString();
                bool kitMesh = nodeName != "KickPedal" && nodeName != "KickBeater" && nodeName != "HhPedal";
                for (int si = 0; si < mi.Mesh.GetSurfaceCount(); si++)
                {
                    Material? mat = mi.Mesh.SurfaceGetMaterial(si);
                    string mn = mat?.ResourceName ?? "";
                    if (mn == "DR_black")
                    {
                        if (!kitMesh) continue;
                        var bArrays = mi.Mesh.SurfaceGetArrays(si);
                        Vector3[] bv = bArrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                        for (int v = 0; v < bv.Length; v++) black.Add(xf * bv[v]);
                        continue;
                    }
                    if (mn != "DR_head" && mn != "DR_brass") continue;
                    var arrays = mi.Mesh.SurfaceGetArrays(si);
                    Vector3[] vv = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    int[] ii = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                    Vector3[] wv = new Vector3[vv.Length];
                    for (int v = 0; v < vv.Length; v++) wv[v] = xf * vv[v];
                    var dst = mn == "DR_head" ? heads : brass;
                    if (ii.Length >= 3)
                    {
                        for (int t = 0; t + 2 < ii.Length; t += 3)
                        {
                            int a = ii[t], b = ii[t + 1], c = ii[t + 2];
                            if (a < 0 || b < 0 || c < 0 || a >= wv.Length || b >= wv.Length || c >= wv.Length) continue;
                            dst.Add(wv[a]); dst.Add(wv[b]); dst.Add(wv[c]);
                        }
                    }
                    else
                    {
                        for (int v = 0; v + 2 < wv.Length; v += 3)
                        {
                            dst.Add(wv[v]); dst.Add(wv[v + 1]); dst.Add(wv[v + 2]);
                        }
                    }
                }
            }
            foreach (Node c in n.GetChildren()) Walk(c);
        }
        Walk(kit);
        surf.HeadTris = heads.ToArray();
        surf.BrassTris = brass.ToArray();
        surf.BlackVerts = black.ToArray();
        surf.Valid = surf.HeadTris.Length > 0 && surf.BrassTris.Length > 0;
        return surf;
    }

    // Vertical ray against the actual DrumSet mesh: topmost surface at (x, z).
    private bool DrumSurfaceY(StagePerformer actor, Vector3 local, bool brass, out float y, out int used, out float nearest)
    {
        y = 0f; used = 0; nearest = 0f;
        KitSurf surf = GetKitSurface(actor);
        Vector3[] tris = brass ? surf.BrassTris : surf.HeadTris;
        if (tris.Length < 3) return false;
        float bestY = float.MinValue;
        float near = float.MaxValue;
        for (int i = 0; i + 2 < tris.Length; i += 3)
        {
            Vector3 a = tris[i], b = tris[i + 1], c = tris[i + 2];
            float denom = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (Mathf.Abs(denom) < 1e-12f) continue;
            float w0 = ((b.Z - c.Z) * (local.X - c.X) + (c.X - b.X) * (local.Z - c.Z)) / denom;
            float w1 = ((c.Z - a.Z) * (local.X - c.X) + (a.X - c.X) * (local.Z - c.Z)) / denom;
            float w2 = 1f - w0 - w1;
            if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
            float yv = w0 * a.Y + w1 * b.Y + w2 * c.Y;
            used++;
            if (yv > bestY)
            {
                bestY = yv;
                float da = Mathf.Sqrt((a.X - local.X) * (a.X - local.X) + (a.Z - local.Z) * (a.Z - local.Z));
                float db = Mathf.Sqrt((b.X - local.X) * (b.X - local.X) + (b.Z - local.Z) * (b.Z - local.Z));
                float dc2 = Mathf.Sqrt((c.X - local.X) * (c.X - local.X) + (c.Z - local.Z) * (c.Z - local.Z));
                near = Mathf.Min(da, Mathf.Min(db, dc2));
            }
        }
        if (used == 0) return false;
        y = bestY;
        nearest = near;
        return true;
    }

    private static bool NodeRestVerts(StagePerformer actor, string nodeName, string? material, out Vector3[] verts)
    {
        verts = Array.Empty<Vector3>();
        if (actor.Root.FindChild(nodeName, true, false) is not MeshInstance3D mi || mi.Mesh is null) return false;
        var list = new List<Vector3>();
        for (int si = 0; si < mi.Mesh.GetSurfaceCount(); si++)
        {
            if (material is not null && (mi.Mesh.SurfaceGetMaterial(si)?.ResourceName ?? "") != material) continue;
            var arrays = mi.Mesh.SurfaceGetArrays(si);
            Vector3[] vv = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            foreach (Vector3 v in vv) list.Add(v);
        }
        verts = list.ToArray();
        return verts.Length > 0;
    }

    private static bool DrumHiHatBoardBounds(KitSurf ks, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        int n = 0;
        foreach (Vector3 p in ks.BlackVerts)
        {
            if (p.X <= 0.25f || p.Z <= 0.15f || p.Z >= 0.6f || p.Y <= 0.023f || p.Y >= 0.05f) continue;
            min = min.Min(p);
            max = max.Max(p);
            n++;
        }
        return n >= 8;
    }

    private static bool DrumHiHatPlateBounds(KitSurf ks, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        int n = 0;
        foreach (Vector3 p in ks.BlackVerts)
        {
            if (p.X <= 0.25f || p.Y <= 0.06f) continue;
            min = min.Min(p);
            max = max.Max(p);
            n++;
        }
        if (n < 8) return false;
        min.Y = 0f;
        return true;
    }

    private static bool DrumBatterHead(KitSurf ks, out float faceZ, out Vector3 center, out int tris)
    {
        faceZ = float.MaxValue;
        center = Vector3.Zero;
        tris = 0;
        Vector3 sum = Vector3.Zero;
        int nv = 0;
        Vector3[] ht = ks.HeadTris;
        for (int i = 0; i + 2 < ht.Length; i += 3)
        {
            Vector3 a = ht[i], b = ht[i + 1], c = ht[i + 2];
            Vector3 nrm = (b - a).Cross(c - a);
            if (nrm.LengthSquared() < 1e-12f) continue;
            nrm = nrm.Normalized();
            if (Mathf.Abs(nrm.Z) < 0.9f) continue;
            Vector3 cen = (a + b + c) / 3f;
            if (cen.Z > 0.5f) continue;
            if (cen.X * cen.X + (cen.Y - 0.295f) * (cen.Y - 0.295f) > 0.255f * 0.255f) continue;
            tris++;
            faceZ = Mathf.Min(faceZ, Mathf.Min(a.Z, Mathf.Min(b.Z, c.Z)));
            sum += a + b + c;
            nv += 3;
        }
        if (tris == 0) return false;
        center = sum / nv;
        return true;
    }

    private sealed class ShoeSkinData
    {
        public Vector3[] Rest = Array.Empty<Vector3>();
        public int[] Bones = Array.Empty<int>();
        public float[] Weights = Array.Empty<float>();
        public int[] UsedBones = Array.Empty<int>();
        public Vector3[] Skinned = Array.Empty<Vector3>();
        public bool Valid;
    }

    private ShoeSkinData BuildShoeSkin(StagePerformer actor, out Transform3D rootInv)
    {
        var data = new ShoeSkinData();
        rootInv = actor.Root.GlobalTransform.AffineInverse();
        Skeleton3D? sk = FindSkeleton(actor.Root);
        if (sk is null || actor.Root.FindChild("Shoes", true, false) is not MeshInstance3D mi || mi.Mesh is null || mi.Skin is null) return data;
        int bindCount = mi.Skin.GetBindCount();
        var bindToBone = new int[bindCount];
        for (int b = 0; b < bindCount; b++)
            bindToBone[b] = sk.FindBone(mi.Skin.GetBindName(b).ToString());
        Transform3D restToPerf = rootInv * mi.GlobalTransform;
        var rest = new List<Vector3>();
        var bones = new List<int>();
        var weights = new List<float>();
        var used = new Dictionary<int, int>();
        for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
        {
            var arrays = mi.Mesh.SurfaceGetArrays(s);
            Vector3[] vv = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] bb = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
            float[] ww = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            int per = vv.Length > 0 ? bb.Length / vv.Length : 0;
            for (int v = 0; v < vv.Length; v++)
            {
                rest.Add(restToPerf * vv[v]);
                for (int k = 0; k < 4; k++)
                {
                    int bind = k < per ? bb[v * per + k] : 0;
                    float w = k < per ? ww[v * per + k] : 0f;
                    int bi = bind >= 0 && bind < bindCount ? bindToBone[bind] : -1;
                    if (bi < 0 || w <= 0f) { bones.Add(-1); weights.Add(0f); continue; }
                    if (!used.TryGetValue(bi, out int ui)) { ui = used.Count; used[bi] = ui; }
                    bones.Add(ui);
                    weights.Add(w);
                }
            }
        }
        data.Rest = rest.ToArray();
        data.Bones = bones.ToArray();
        data.Weights = weights.ToArray();
        var usedList = new int[used.Count];
        foreach (var kv in used) usedList[kv.Value] = kv.Key;
        data.UsedBones = usedList;
        data.Skinned = new Vector3[data.Rest.Length];
        data.Valid = data.Rest.Length > 0 && usedList.Length > 0;
        return data;
    }

    private static void SkinShoes(Skeleton3D sk, Transform3D rootInv, ShoeSkinData data, Transform3D[] xf)
    {
        Transform3D skPerf = rootInv * sk.GlobalTransform;
        for (int i = 0; i < data.UsedBones.Length; i++)
        {
            int bi = data.UsedBones[i];
            Transform3D rest = skPerf * sk.GetBoneGlobalRest(bi);
            Transform3D pose = skPerf * sk.GetBoneGlobalPose(bi);
            xf[i] = pose * rest.AffineInverse();
        }
        for (int v = 0; v < data.Rest.Length; v++)
        {
            Vector3 p = Vector3.Zero;
            int o = v * 4;
            Vector3 r = data.Rest[v];
            for (int k = 0; k < 4; k++)
            {
                int bi = data.Bones[o + k];
                float w = data.Weights[o + k];
                if (bi >= 0 && w > 0f) p += xf[bi] * r * w;
            }
            data.Skinned[v] = p;
        }
    }

    private struct FootSample
    {
        public bool Valid;
        public float RightMinY, RightMinX, RightMaxX, RightMinZ, RightMaxZ;
        public float RightBoardSoleY;
        public float RightContactMinX, RightContactMaxX, RightContactMinZ, RightContactMaxZ, RightContactCx, RightContactCz;
        public int RightContactCount;
        public float RightPlateDist;
        public float LeftMinY, LeftMinX, LeftMaxX, LeftMinZ, LeftMaxZ;
        public float LeftBoardSoleY;
        public float LeftContactMinX, LeftContactMaxX, LeftContactMinZ, LeftContactMaxZ, LeftContactCx, LeftContactCz;
        public int LeftContactCount;
    }

    private static float AabbDistance(Vector3 p, Vector3 min, Vector3 max)
    {
        float dx = Mathf.Max(Mathf.Max(min.X - p.X, 0f), p.X - max.X);
        float dy = Mathf.Max(Mathf.Max(min.Y - p.Y, 0f), p.Y - max.Y);
        float dz = Mathf.Max(Mathf.Max(min.Z - p.Z, 0f), p.Z - max.Z);
        if (dx == 0f && dy == 0f && dz == 0f)
        {
            float ix = Mathf.Min(p.X - min.X, max.X - p.X);
            float iy = Mathf.Min(p.Y - min.Y, max.Y - p.Y);
            float iz = Mathf.Min(p.Z - min.Z, max.Z - p.Z);
            return -Mathf.Min(ix, Mathf.Min(iy, iz));
        }
        return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static bool InFootprint(Vector3 p, Vector3 bMin, Vector3 bMax)
    {
        return p.X >= bMin.X - 0.001f && p.X <= bMax.X + 0.001f && p.Z >= bMin.Z - 0.001f && p.Z <= bMax.Z + 0.001f;
    }

    private static FootSample MeasureFootSample(Skeleton3D sk, Transform3D rootInv, ShoeSkinData data, Transform3D[] xf,
        Transform3D kickPedalInvPerf, Vector3 plateMin, Vector3 plateMax,
        Vector3 rBoardMin, Vector3 rBoardMax, Vector3 lBoardMin, Vector3 lBoardMax)
    {
        var s = new FootSample { RightPlateDist = float.MaxValue };
        if (!data.Valid) return s;
        SkinShoes(sk, rootInv, data, xf);
        // After the layout change the LEFT foot (+X) rides the static hi-hat
        // board and the RIGHT foot (-X) rides the moving kick board. The r*/l*
        // fields below are therefore hi-hat-board / kick-board measurements,
        // not right-foot / left-foot measurements.
        float rMinY = float.MaxValue, rBoardMinY = float.MaxValue;
        for (int v = 0; v < data.Rest.Length; v++)
        {
            if (data.Rest[v].X <= 0f) continue;
            Vector3 p = data.Skinned[v];
            rMinY = Mathf.Min(rMinY, p.Y);
            if (InFootprint(p, rBoardMin, rBoardMax)) rBoardMinY = Mathf.Min(rBoardMinY, p.Y);
        }
        if (rBoardMinY == float.MaxValue) rBoardMinY = rMinY;
        float rMinX = float.MaxValue, rMaxX = float.MinValue, rMinZ = float.MaxValue, rMaxZ = float.MinValue;
        float rCMinX = float.MaxValue, rCMaxX = float.MinValue, rCMinZ = float.MaxValue, rCMaxZ = float.MinValue;
        float rCx = 0f, rCz = 0f;
        int rN = 0;
        float plateDist = float.MaxValue;
        for (int v = 0; v < data.Rest.Length; v++)
        {
            if (data.Rest[v].X <= 0f) continue;
            Vector3 p = data.Skinned[v];
            rMinX = Mathf.Min(rMinX, p.X); rMaxX = Mathf.Max(rMaxX, p.X);
            rMinZ = Mathf.Min(rMinZ, p.Z); rMaxZ = Mathf.Max(rMaxZ, p.Z);
            if (InFootprint(p, rBoardMin, rBoardMax) && p.Y <= rBoardMinY + 0.003f)
            {
                rCMinX = Mathf.Min(rCMinX, p.X); rCMaxX = Mathf.Max(rCMaxX, p.X);
                rCMinZ = Mathf.Min(rCMinZ, p.Z); rCMaxZ = Mathf.Max(rCMaxZ, p.Z);
                rCx += p.X; rCz += p.Z; rN++;
            }
            plateDist = Mathf.Min(plateDist, AabbDistance(p, plateMin, plateMax));
        }
        float lMinY = float.MaxValue, lBoardMinY = float.MaxValue;
        for (int v = 0; v < data.Rest.Length; v++)
        {
            if (data.Rest[v].X >= 0f) continue;
            Vector3 p = kickPedalInvPerf * data.Skinned[v];
            lMinY = Mathf.Min(lMinY, p.Y);
            if (InFootprint(p, lBoardMin, lBoardMax)) lBoardMinY = Mathf.Min(lBoardMinY, p.Y);
        }
        if (lBoardMinY == float.MaxValue) lBoardMinY = lMinY;
        float lMinX = float.MaxValue, lMaxX = float.MinValue, lMinZ = float.MaxValue, lMaxZ = float.MinValue;
        float lCMinX = float.MaxValue, lCMaxX = float.MinValue, lCMinZ = float.MaxValue, lCMaxZ = float.MinValue;
        float lCx = 0f, lCz = 0f;
        int lN = 0;
        for (int v = 0; v < data.Rest.Length; v++)
        {
            if (data.Rest[v].X >= 0f) continue;
            Vector3 p = kickPedalInvPerf * data.Skinned[v];
            lMinX = Mathf.Min(lMinX, p.X); lMaxX = Mathf.Max(lMaxX, p.X);
            lMinZ = Mathf.Min(lMinZ, p.Z); lMaxZ = Mathf.Max(lMaxZ, p.Z);
            if (InFootprint(p, lBoardMin, lBoardMax) && p.Y <= lBoardMinY + 0.003f)
            {
                lCMinX = Mathf.Min(lCMinX, p.X); lCMaxX = Mathf.Max(lCMaxX, p.X);
                lCMinZ = Mathf.Min(lCMinZ, p.Z); lCMaxZ = Mathf.Max(lCMaxZ, p.Z);
                lCx += p.X; lCz += p.Z; lN++;
            }
        }
        s.Valid = rN > 0 && lN > 0;
        s.RightMinY = rMinY;
        s.RightMinX = rMinX; s.RightMaxX = rMaxX; s.RightMinZ = rMinZ; s.RightMaxZ = rMaxZ;
        s.RightBoardSoleY = rBoardMinY;
        s.RightContactMinX = rCMinX; s.RightContactMaxX = rCMaxX; s.RightContactMinZ = rCMinZ; s.RightContactMaxZ = rCMaxZ;
        s.RightContactCx = rN > 0 ? rCx / rN : 0f; s.RightContactCz = rN > 0 ? rCz / rN : 0f;
        s.RightContactCount = rN;
        s.RightPlateDist = plateDist;
        s.LeftMinY = lMinY;
        s.LeftMinX = lMinX; s.LeftMaxX = lMaxX; s.LeftMinZ = lMinZ; s.LeftMaxZ = lMaxZ;
        s.LeftBoardSoleY = lBoardMinY;
        s.LeftContactMinX = lCMinX; s.LeftContactMaxX = lCMaxX; s.LeftContactMinZ = lCMinZ; s.LeftContactMaxZ = lCMaxZ;
        s.LeftContactCx = lN > 0 ? lCx / lN : 0f; s.LeftContactCz = lN > 0 ? lCz / lN : 0f;
        s.LeftContactCount = lN;
        return s;
    }

    private const float DrumLegRadius = 0.108f;

    private static float FootRotDeg(Skeleton3D sk, int bone)
    {
        Quaternion qp = (sk.GlobalTransform.Basis * sk.GetBoneGlobalPose(bone).Basis).GetRotationQuaternion().Normalized();
        Quaternion qr = (sk.GlobalTransform.Basis * sk.GetBoneGlobalRest(bone).Basis).GetRotationQuaternion().Normalized();
        return QAngleDeg(qp, qr);
    }

    private static float VerticalCylinderClear(Vector3 p, float cx, float cz, float r, float y0, float y1)
    {
        float rr = Mathf.Sqrt((p.X - cx) * (p.X - cx) + (p.Z - cz) * (p.Z - cz));
        float dxz = Mathf.Max(rr - r, 0f);
        float dy = p.Y < y0 ? y0 - p.Y : p.Y > y1 ? p.Y - y1 : 0f;
        return Mathf.Sqrt(dxz * dxz + dy * dy);
    }

    private static float KickDrumClear(Vector3 p)
    {
        float rr = Mathf.Sqrt(p.X * p.X + (p.Y - 0.295f) * (p.Y - 0.295f));
        float dr = Mathf.Max(rr - 0.275f, 0f);
        float dz = p.Z < 0.41f ? 0.41f - p.Z : p.Z > 0.83f ? p.Z - 0.83f : 0f;
        return Mathf.Sqrt(dr * dr + dz * dz);
    }

    private static bool DrumSticksRoot(StagePerformer actor, out Transform3D l, out Transform3D r, out bool visible)
    {
        Transform3D rootInv = actor.Root.GlobalTransform.AffineInverse();
        Node3D? sl = actor.Root.FindChild("DrumStickL", true, false) as Node3D;
        Node3D? sr = actor.Root.FindChild("DrumStickR", true, false) as Node3D;
        visible = sl is not null && sr is not null && sl.IsVisibleInTree() && sr.IsVisibleInTree();
        l = sl is not null ? rootInv * sl.GlobalTransform : Transform3D.Identity;
        r = sr is not null ? rootInv * sr.GlobalTransform : Transform3D.Identity;
        return sl is not null && sr is not null;
    }

    private static Vector3 StickTip(Transform3D t) => t.Origin + t.Basis.Y.Normalized() * 0.40f;
    private static Vector3 StickGrip(Transform3D t) => t.Origin + t.Basis.Y.Normalized() * InstrumentPerformance.DrumButtToGrip;

    private DGripMeasure MeasureDrumGrip(StagePerformer actor, string side)
    {
        var m = new DGripMeasure();
        Skeleton3D? sk = FindSkeleton(actor.Root);
        if (sk is null) return m;
        Transform3D rootInv = actor.Root.GlobalTransform.AffineInverse();
        Transform3D skelRoot = rootInv * sk.GlobalTransform;
        string sn = side == "L" ? "DrumStickL" : "DrumStickR";
        if (actor.Root.FindChild(sn, true, false) is not Node3D st || !st.IsVisibleInTree()) return m;
        m.Visible = true;
        int h = sk.FindBone($"DEF-hand.{side}");
        int mid = sk.FindBone($"DEF-f_middle.01.{side}");
        int idx = sk.FindBone($"DEF-f_index.01.{side}");
        int pnk = sk.FindBone($"DEF-f_pinky.01.{side}");
        if (h < 0 || mid < 0 || idx < 0 || pnk < 0) return m;

        Vector3 RestPos(string bone)
        {
            int bi = sk.FindBone(bone);
            return bi < 0 ? Vector3.Zero : skelRoot * sk.GetBoneGlobalRest(bi).Origin;
        }
        Transform3D RestXf(string bone)
        {
            int bi = sk.FindBone(bone);
            return bi < 0 ? Transform3D.Identity : skelRoot * sk.GetBoneGlobalRest(bi);
        }
        Transform3D PoseXf(string bone)
        {
            int bi = sk.FindBone(bone);
            return bi < 0 ? Transform3D.Identity : skelRoot * sk.GetBoneGlobalPose(bi);
        }

        Vector3 Wr = RestPos($"DEF-hand.{side}");
        Vector3 Mr = RestPos($"DEF-f_middle.01.{side}");
        Vector3 Ir = RestPos($"DEF-f_index.01.{side}");
        Vector3 Pr = RestPos($"DEF-f_pinky.01.{side}");
        Vector3 F = (Mr - Wr).Normalized();
        Vector3 across = (Pr - Ir).Normalized();
        Vector3 P = (side == "L" ? -1f : 1f) * F.Cross(across);
        P = (P - F * P.Dot(F)).Normalized();
        Vector3 T = F.Cross(P);
        Basis frame = new(F, P, T);
        float handLen = (Mr - Wr).Length();
        float handWidth = (Pr - Ir).Length();
        m.HandLen = handLen;
        m.HandWidth = handWidth;
        float ul = side == "L" ? 1f : -1f;

        Transform3D handCur = PoseXf($"DEF-hand.{side}");
        Transform3D handRest = RestXf($"DEF-hand.{side}");
        Basis delta = handCur.Basis.Orthonormalized() * handRest.Basis.Orthonormalized().Inverse();
        Transform3D stick = rootInv * st.GlobalTransform;
        Vector3 butt = stick.Origin;
        Vector3 dir = stick.Basis.Y.Normalized();
        Vector3 tip = butt + dir * 0.40f;
        Vector3 grip = butt + dir * InstrumentPerformance.DrumButtToGrip;
        Vector3 buttH = frame.Transposed() * (delta.Inverse() * (butt - handCur.Origin));
        Vector3 gripH = frame.Transposed() * (delta.Inverse() * (grip - handCur.Origin));
        Vector3 dirH = (frame.Transposed() * (delta.Inverse() * dir)).Normalized();
        m.ButtHand = buttH;
        m.GripHand = gripH;
        m.DirHand = dirH;

        float AxisDist(Vector3 p, out Vector3 radial)
        {
            Vector3 rel = p - buttH;
            float s = Mathf.Clamp(rel.Dot(dirH), 0f, 0.40f);
            Vector3 q = buttH + dirH * s;
            Vector3 v = p - q;
            radial = v.LengthSquared() > 1e-12f ? v.Normalized() : Vector3.Up;
            return v.Length();
        }
        float SegMin(string key, out Vector3 radial)
        {
            radial = Vector3.Up;
            Transform3D p1 = PoseXf($"DEF-{key}.01.{side}");
            Transform3D p2 = PoseXf($"DEF-{key}.02.{side}");
            Transform3D p3 = PoseXf($"DEF-{key}.03.{side}");
            Vector3 Hand(Vector3 rootP) => frame.Transposed() * (delta.Inverse() * (rootP - handCur.Origin));
            Vector3 a = Hand(p1.Origin);
            Vector3 b = Hand(p2.Origin);
            Vector3 c = Hand(p3.Origin);
            Vector3 d = Hand(p3.Origin + p3.Basis.Y.Normalized() * 0.02f);
            float bestD = 9f;
            Vector3 bestR = Vector3.Up;
            foreach ((Vector3 s, Vector3 e) in new[] { (a, b), (b, c), (c, d) })
            {
                for (int k = 0; k <= 6; k++)
                {
                    float dist = AxisDist(s.Lerp(e, k / 6f), out Vector3 rad);
                    if (dist < bestD) { bestD = dist; bestR = rad; }
                }
            }
            radial = bestR;
            return bestD;
        }
        string[] keys = { "f_index", "f_middle", "f_ring", "f_pinky" };
        Vector3 idxRad = Vector3.Up;
        for (var i = 0; i < keys.Length; i++)
        {
            m.Finger[i] = SegMin(keys[i], out Vector3 rad);
            if (i == 0) idxRad = rad;
        }
        m.Thumb = SegMin("thumb", out Vector3 thRad);
        m.OpposeDot = idxRad.Dot(thRad);

        // The fulcrum must sit where the thumb and index actually meet the shaft:
        // distance from the stick's grip point to those two finger chains.
        float PointToFinger(string key)
        {
            Vector3 Hand(Vector3 rootP) => frame.Transposed() * (delta.Inverse() * (rootP - handCur.Origin));
            Transform3D p1 = PoseXf($"DEF-{key}.01.{side}");
            Transform3D p2 = PoseXf($"DEF-{key}.02.{side}");
            Transform3D p3 = PoseXf($"DEF-{key}.03.{side}");
            Vector3 a = Hand(p1.Origin);
            Vector3 b = Hand(p2.Origin);
            Vector3 c = Hand(p3.Origin);
            Vector3 d = Hand(p3.Origin + p3.Basis.Y.Normalized() * 0.02f);
            float best = 9f;
            foreach ((Vector3 s, Vector3 e) in new[] { (a, b), (b, c), (c, d) })
            {
                for (var k = 0; k <= 6; k++)
                {
                    best = Mathf.Min(best, (s.Lerp(e, k / 6f) - gripH).Length());
                }
            }
            return best;
        }
        m.IndexGripGap = PointToFinger("f_index");
        m.ThumbGripGap = PointToFinger("thumb");

        m.Shoulder = PoseXf($"DEF-upper_arm.{side}").Origin;
        m.Elbow = PoseXf($"DEF-forearm.{side}").Origin;
        m.Wrist = handCur.Origin;
        Vector3 fore = (m.Wrist - m.Elbow).Normalized();
        m.FWorld = (delta * F).Normalized();
        m.PalmWorld = (delta * P).Normalized();
        m.WristFlex = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(fore.Dot(m.FWorld), -1f, 1f)));
        m.Finite = true;
        foreach (float f in m.Finger) m.Finite &= float.IsFinite(f);
        m.Finite &= float.IsFinite(m.Thumb) && float.IsFinite(m.WristFlex)
            && float.IsFinite(m.IndexGripGap) && float.IsFinite(m.ThumbGripGap)
            && float.IsFinite(m.ButtHand.X) && float.IsFinite(m.ButtHand.Y) && float.IsFinite(m.ButtHand.Z)
            && float.IsFinite(m.GripHand.X) && float.IsFinite(m.GripHand.Y) && float.IsFinite(m.GripHand.Z)
            && float.IsFinite(m.Wrist.X) && float.IsFinite(m.Elbow.X) && float.IsFinite(m.Shoulder.X)
            && float.IsFinite(m.FWorld.X) && float.IsFinite(m.PalmWorld.X);
        return m;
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

    private static float[] Snapshot(StagePerformer actor)
    {
        var vals = new List<float>();
        Skeleton3D? sk = FindSkeleton(actor.Root);
        if (sk is not null)
        {
            foreach (string bn in new[] { "DEF-hand.L", "DEF-hand.R", "DEF-spine.006", "DEF-foot.L", "DEF-foot.R",
                "DEF-upper_arm.L", "DEF-upper_arm.R", "DEF-forearm.L", "DEF-forearm.R" })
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
        foreach (string nn in new[] { "GuitarPick", "DrumStickL", "DrumStickR", "GuitarStrap", "KickPedal", "KickBeater" })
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

    private async System.Threading.Tasks.Task<StagePerformer> Spawn(CharacterAppearance look, int kind, int style = 0, float bpm = 120f, bool electricLead = false, int instrumentColor = 0)
    {
        var a = new StagePerformer(this, look, $"Mat{_spawnId++}", kind, style, -1, instrumentColor, electricLead);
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
        if (OS.GetEnvironment("CAP_ONLY") == "bodies")
        {
            await RunDrumsBodies();
            return;
        }
        if (OS.GetEnvironment("CAP_ONLY") == "outfits")
        {
            await RunDrumsOutfits();
            return;
        }
        if (OS.GetEnvironment("CAP_ONLY") == "armseq")
        {
            string t0s = OS.GetEnvironment("CAP_T0");
            string ns = OS.GetEnvironment("CAP_N");
            float t0 = t0s.Length > 0 ? float.Parse(t0s, System.Globalization.CultureInfo.InvariantCulture) : 5.900f;
            int n = ns.Length > 0 ? int.Parse(ns, System.Globalization.CultureInfo.InvariantCulture) : 10;
            await CaptureArmSequence(look, t0, n);
            GD.Print("ARM SEQ DONE");
            GetTree().Quit();
            return;
        }
        if (OS.GetEnvironment("CAP_ONLY") == "arm")
        {
            await CaptureArmDiagnostics(look);
            GD.Print("ARM CAPTURE DONE");
            GetTree().Quit();
            return;
        }
        if (OS.GetEnvironment("CAP_ONLY") == "drums")
        {
            await RunDrumsOnly(look);
            return;
        }
        if (OS.GetEnvironment("CAP_ONLY") == "lead")
        {
            _outDir = OutDir + "/lead";
            DirAccess.MakeDirRecursiveAbsolute(_outDir);
            await RunLeadOnly(look);
            return;
        }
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

    // ---- lead guitar verification ------------------------------------------

    private sealed class LeadStats
    {
        public int Events;
        public int Fails;
        public float MaxFretErr;
        public float MaxPickErr;
        public float MinClear = 9f;
        public float MinSep = 9f;
        public float MinFingerY = 9f;
        public float MinHandZ = 9f;
        public float MaxHandZ = -9f;
        public bool PadOk = true;
        public bool Finite = true;
        public bool PickVisible = true;
    }

    private Vector3 LeadFitFor(int style)
    {
        string key = InstrumentCatalog.FileFor(1, style);
        if (_contactMap.TryGetValue(key, out Vector3 c)) return c;
        return new Vector3(0.047f, 0.600f, 0.150f);
    }

    private static float[] LeadSnapshot(StagePerformer actor)
    {
        var vals = new List<float>();
        Skeleton3D? sk = FindSkeleton(actor.Root);
        if (sk is not null)
        {
            foreach (string bn in new[] { "DEF-spine", "DEF-spine.004", "DEF-spine.006", "DEF-foot.L", "DEF-foot.R",
                "DEF-upper_arm.L", "DEF-upper_arm.R", "DEF-forearm.L", "DEF-forearm.R", "DEF-hand.L", "DEF-hand.R" })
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
            foreach (string side in new[] { "L", "R" })
                foreach (string finger in new[] { "f_index", "f_middle", "f_ring", "f_pinky", "thumb" })
                {
                    Vector3 p = TipOf(sk, side, finger);
                    vals.Add(p.X); vals.Add(p.Y); vals.Add(p.Z);
                }
        }
        foreach (string nn in new[] { "GuitarPick", "GuitarStrap" })
        {
            if (actor.Root.FindChild(nn, true, false) is not Node3D nd || !nd.IsVisibleInTree()) continue;
            Transform3D t = nd.GlobalTransform;
            for (var k = 0; k < 3; k++)
            {
                vals.Add(t.Origin[k]);
                vals.Add(t.Basis.X[k]); vals.Add(t.Basis.Y[k]); vals.Add(t.Basis.Z[k]);
            }
        }
        if (FindInstrumentNode(actor.Root) is Node3D inst)
        {
            Transform3D t = inst.GlobalTransform;
            for (var k = 0; k < 3; k++)
            {
                vals.Add(t.Origin[k]);
                vals.Add(t.Basis.X[k]); vals.Add(t.Basis.Y[k]); vals.Add(t.Basis.Z[k]);
            }
        }
        return vals.ToArray();
    }

    private static bool LeadTransformFinite(Transform3D t) =>
        IsFiniteVec(t.Origin) && IsFiniteVec(t.Basis.X) && IsFiniteVec(t.Basis.Y) && IsFiniteVec(t.Basis.Z);

    private bool LeadPropsOk(StagePerformer actor, bool pickVisible, bool strapVisible, out string detail)
    {
        Node3D? pick = actor.Root.FindChild("GuitarPick", true, false) as Node3D;
        Node3D? strap = actor.Root.FindChild("GuitarStrap", true, false) as Node3D;
        Node3D? inst = FindInstrumentNode(actor.Root);
        bool pickVis = pick is not null && pick.IsVisibleInTree();
        bool strapVis = strap is not null && strap.IsVisibleInTree();
        bool finite = (pick is null || LeadTransformFinite(pick.GlobalTransform))
            && (strap is null || LeadTransformFinite(strap.GlobalTransform))
            && (inst is null || LeadTransformFinite(inst.GlobalTransform));
        bool ok = pick is not null && strap is not null && inst is not null
            && pickVis == pickVisible && strapVis == strapVisible && finite;
        detail = $"pick={pickVis} strap={strapVis} finite={finite}";
        return ok;
    }

    private static float LeadHandLocalZ(StagePerformer actor)
    {
        Skeleton3D? sk = FindSkeleton(actor.Root);
        Node3D? inst = FindInstrumentNode(actor.Root);
        if (sk is null || inst is null) return float.NaN;
        int h = sk.FindBone("DEF-hand.L");
        if (h < 0) return float.NaN;
        Vector3 world = sk.GlobalTransform * sk.GetBoneGlobalPose(h).Origin;
        return (inst.GlobalTransform.AffineInverse() * world).Z;
    }

    private Vector3[] LeadKeyPoints(StagePerformer actor)
    {
        var pts = new List<Vector3>();
        Skeleton3D? sk = FindSkeleton(actor.Root);
        Node3D? inst = FindInstrumentNode(actor.Root);
        if (sk is not null)
        {
            foreach (string side in new[] { "L", "R" })
                foreach (string finger in new[] { "f_index", "f_middle", "f_ring", "f_pinky", "thumb" })
                    pts.Add(TipOf(sk, side, finger));
            foreach (string bn in new[] { "DEF-hand.L", "DEF-hand.R", "DEF-forearm.L", "DEF-forearm.R", "DEF-upper_arm.L", "DEF-upper_arm.R", "DEF-spine.006", "DEF-foot.L", "DEF-foot.R" })
            {
                int i = sk.FindBone(bn);
                if (i >= 0) pts.Add(sk.GlobalTransform * sk.GetBoneGlobalPose(i).Origin);
            }
        }
        foreach (string nn in new[] { "GuitarPick", "GuitarStrap" })
            if (actor.Root.FindChild(nn, true, false) is Node3D nd)
            {
                pts.Add(nd.GlobalTransform.Origin);
                if (nn == "GuitarPick") pts.Add(nd.GlobalTransform * new Vector3(0f, 0f, 0.0135f));
            }
        if (inst is not null) pts.Add(inst.GlobalTransform.Origin);
        return pts.ToArray();
    }

    private void AccumulateLeadEvent(StagePerformer a, int style, int note, LeadStats st)
    {
        Vector3 fit = LeadFitFor(style);
        GMeasure m = MeasureGuitar(a);
        int active = InstrumentPerformance.LeadNoteFingers[note];
        Vector3 fretTarget = InstrumentPerformance.LeadFretPoint(InstrumentPerformance.LeadNoteStrings[note], InstrumentPerformance.LeadNoteFrets[note], fit);
        Vector3 pickTarget = InstrumentPerformance.LeadPickPoint(InstrumentPerformance.LeadNoteStrings[note], fit);
        float ferr = m.Fingers[active].DistanceTo(fretTarget);
        float perr = m.PickTip.DistanceTo(pickTarget);
        st.MaxFretErr = Mathf.Max(st.MaxFretErr, ferr);
        st.MaxPickErr = Mathf.Max(st.MaxPickErr, perr);
        st.PadOk &= m.PickVisible && m.PadGap >= 0.004f && m.PadGap <= 0.022f;
        st.PickVisible &= m.PickVisible;
        for (var f = 0; f < 4; f++)
        {
            st.MinFingerY = Mathf.Min(st.MinFingerY, m.Fingers[f].Y);
            if (f != active) st.MinClear = Mathf.Min(st.MinClear, m.Fingers[f].Y - fit.X);
        }
        st.MinSep = Mathf.Min(st.MinSep, MinFingerSeparation(m));
        float hz = LeadHandLocalZ(a);
        if (float.IsFinite(hz)) { st.MinHandZ = Mathf.Min(st.MinHandZ, hz); st.MaxHandZ = Mathf.Max(st.MaxHandZ, hz); }
        st.Finite &= AllFinite(LeadSnapshot(a));
        st.Events++;
        if (ferr > 0.005f || perr > 0.005f || !m.PickVisible || m.PadGap < 0.004f || m.PadGap > 0.022f
            || m.Fingers[active].Y < fit.X - 0.003f)
            st.Fails++;
    }

    private bool LeadStatsPass(LeadStats st, Vector3 fit, bool requireRange)
    {
        bool ok = st.Events == InstrumentPerformance.LeadNoteTimes.Length && st.Fails == 0
            && st.MaxFretErr <= 0.005f && st.MaxPickErr <= 0.005f
            && st.MinClear >= 0.006f && st.MinSep >= 0.012f && st.MinFingerY >= fit.X - 0.002f
            && st.PadOk && st.PickVisible && st.Finite;
        // No penetration: active fingertip sits at the plane; allow tiny solver slack.
        if (requireRange) ok &= (st.MaxHandZ - st.MinHandZ) >= 0.10f;
        return ok;
    }

    private string LeadStatsDetail(LeadStats st) =>
        $"events={st.Events} fails={st.Fails} fretErr={st.MaxFretErr * 1000f:0.0}mm pickErr={st.MaxPickErr * 1000f:0.0}mm "
        + $"minClear={st.MinClear * 1000f:0.0}mm minSep={st.MinSep * 1000f:0.0}mm minFingerY={st.MinFingerY * 1000f:0.0}mm "
        + $"padOk={st.PadOk} pickVis={st.PickVisible} finite={st.Finite} handZ=[{st.MinHandZ:0.000},{st.MaxHandZ:0.000}]";

    private async System.Threading.Tasks.Task VerifyLeadEvents(CharacterAppearance look, int style, string label, bool capture)
    {
        var a = await Spawn(look, 1, style, 120f, true);
        var st = new LeadStats();
        float sim = 0f;
        Vector3 fit = LeadFitFor(style);
        string[] cams = { "upper", "front", "fret_top", "pick_close" };
        for (var i = 0; i < InstrumentPerformance.LeadNoteTimes.Length; i++)
        {
            float t = InstrumentPerformance.LeadNoteTimes[i];
            AdvanceTo(a, sim, t);
            sim = t;
            AccumulateLeadEvent(a, style, i, st);
            if (capture && i == 9) await CaptureLeadViews(a, t, $"{label}_n{i}", cams);
        }
        Check($"{label}.events", LeadStatsPass(st, fit, true), LeadStatsDetail(st));
        await Drop(a);
    }

    private async System.Threading.Tasks.Task VerifyLeadContinuity(CharacterAppearance look)
    {
        var a = await Spawn(look, 1, 0, 120f, true);
        var st = new LeadStats();
        float[] snap0 = LeadSnapshot(a);
        Vector3[] kp = LeadKeyPoints(a);
        float maxTipStep = 0f, maxPickStep = 0f, maxOtherStep = 0f;
        bool finite = AllFinite(snap0);
        for (var i = 1; i <= 962; i++)
        {
            a.Update(1f / 120f);
            float[] snap = LeadSnapshot(a);
            finite &= AllFinite(snap);
            Vector3[] next = LeadKeyPoints(a);
            int n = Mathf.Min(kp.Length, next.Length);
            for (var k = 0; k < n; k++)
            {
                float step = kp[k].DistanceTo(next[k]);
                if (k < 10) maxTipStep = Mathf.Max(maxTipStep, step);
                else if (k == 20) maxPickStep = Mathf.Max(maxPickStep, step);
                else maxOtherStep = Mathf.Max(maxOtherStep, step);
            }
            if (i == 960)
            {
                // t = 8: must equal the loop start, and the next step must equal a fresh actor at 1/120.
                float loopDiff = SnapshotDiff(snap0, snap);
                var fresh1 = await Spawn(look, 1, 0, 120f, true);
                AdvanceTo(fresh1, 0f, 1f / 120f);
                float[] snap8 = snap;
                a.Update(1f / 120f);
                float[] snapAfter = LeadSnapshot(a);
                float stepAfter = SnapshotDiff(snap8, snapAfter);
                float wrapDiff = SnapshotDiff(snapAfter, LeadSnapshot(fresh1));
                Check("lead.continuity",
                    finite && loopDiff <= 1e-3f && wrapDiff <= 1e-3f && maxTipStep <= 0.03f && maxOtherStep <= 0.03f && maxPickStep <= 0.03f && stepAfter <= 0.03f,
                    $"finite={finite} loopDiff={loopDiff:0.000000} wrapDiff={wrapDiff:0.000000} maxTipStep={maxTipStep * 1000f:0.0}mm maxPickStep={maxPickStep * 1000f:0.0}mm maxOtherStep={maxOtherStep * 1000f:0.0}mm wrapStep={stepAfter * 1000f:0.0}mm");
                await Drop(fresh1);
                break;
            }
            kp = next;
        }
        await Drop(a);
    }

    private async System.Threading.Tasks.Task VerifyLeadStrokes(CharacterAppearance look)
    {
        var a = await Spawn(look, 1, 0, 120f, true);
        Vector3 fit = LeadFitFor(0);
        float[] xDev = new float[InstrumentPerformance.LeadNoteTimes.Length];
        bool finite = true;
        float minHover = 9f, minX = 9f, maxX = -9f;
        float prevX = 0f, maxStepX = 0f;
        bool havePrev = false;
        for (var i = 0; i <= 960; i++)
        {
            if (i > 0) a.Update(1f / 120f);
            float t = i / 120f;
            GMeasure m = MeasureGuitar(a);
            finite &= IsFiniteVec(m.PickTip);
            minX = Mathf.Min(minX, m.PickTip.X);
            maxX = Mathf.Max(maxX, m.PickTip.X);
            if (havePrev) maxStepX = Mathf.Max(maxStepX, Mathf.Abs(m.PickTip.X - prevX));
            prevX = m.PickTip.X;
            havePrev = true;
            bool nearEvent = false;
            for (var n = 0; n < InstrumentPerformance.LeadNoteTimes.Length; n++)
            {
                float dt = t - InstrumentPerformance.LeadNoteTimes[n];
                if (dt > 4f) dt -= 8f; else if (dt < -4f) dt += 8f;
                if (Mathf.Abs(dt) <= 0.04f)
                {
                    nearEvent = true;
                    float targetX = InstrumentPerformance.LeadStringX(InstrumentPerformance.LeadNoteStrings[n], InstrumentPerformance.LeadPickAreaZ, fit);
                    xDev[n] = Mathf.Max(xDev[n], Mathf.Abs(m.PickTip.X - targetX));
                }
            }
            if (!nearEvent) minHover = Mathf.Min(minHover, m.PickTip.Y - fit.X);
        }
        float maxDev = 0f;
        foreach (float d in xDev) maxDev = Mathf.Max(maxDev, d);
        Check("lead.strokes.compact", finite && maxDev <= 0.005f && minHover >= 0.010f && (maxX - minX) <= 0.065f && maxStepX <= 0.012f,
            $"maxPerNoteXDev={maxDev * 1000f:0.0}mm hoverMin={minHover * 1000f:0.0}mm pickX=[{minX:0.000},{maxX:0.000}] maxXStep={maxStepX * 1000f:0.0}mm");
        await Drop(a);
    }

    private async System.Threading.Tasks.Task VerifyLeadTempo(CharacterAppearance look)
    {
        float[] times = { 0.125f, 0.75f, 1.4f, 2.4f, 4.375f, 6.7f };
        foreach (float t in times)
        {
            float[]? reference = null;
            float maxDiff = 0f;
            foreach (float bpm in new[] { 120f, 60f, 240f })
            {
                var a = await Spawn(look, 1, 0, bpm, true);
                float phys = t * 120f / bpm;
                float elapsed = 0f;
                while (elapsed < phys - 1e-6f)
                {
                    float dt = Mathf.Min(1f / 120f, phys - elapsed);
                    a.Update(dt);
                    elapsed += dt;
                }
                float[] snap = LeadSnapshot(a);
                if (reference is null) reference = snap;
                else maxDiff = Mathf.Max(maxDiff, SnapshotDiff(reference, snap));
                await Drop(a);
            }
            Check($"lead.tempo.t{t:0.000}", maxDiff <= 1e-3f, $"maxTransformDiff={maxDiff:0.000000}");
        }
    }

    private async System.Threading.Tasks.Task VerifyLeadBodies(CharacterAppearance look)
    {
        for (var g = 0; g <= 1; g++)
            for (var b = 0; b <= 2; b++)
            {
                var bl = new CharacterAppearance((byte)g, (byte)b, 1, 0, 0, 0, 0, 0);
                var a = await Spawn(bl, 1, 0, 120f, true);
                var st = new LeadStats();
                float sim = 0f;
                for (var i = 0; i < InstrumentPerformance.LeadNoteTimes.Length; i++)
                {
                    float t = InstrumentPerformance.LeadNoteTimes[i];
                    AdvanceTo(a, sim, t);
                    sim = t;
                    AccumulateLeadEvent(a, 0, i, st);
                }
                Check($"lead.body.g{g}b{b}", LeadStatsPass(st, LeadFitFor(0), false), LeadStatsDetail(st));
                AdvanceTo(a, sim, 4.5f);
                await CaptureLeadViews(a, 4.5f, $"lead_body_g{g}b{b}", new[] { "upper", "full", "fret_front", "pick_close" });
                await Drop(a);
            }
        // Worst-clearance outfits (thick and thin layers) for both genders.
        var outfitCases = new[]
        {
            (new CharacterAppearance(0, 1, 1, 0, 0, 0, 0, 0), "male_outfit1"),
            (new CharacterAppearance(0, 1, 2, 0, 0, 0, 0, 0), "male_outfit2"),
            (new CharacterAppearance(1, 1, 5, 0, 0, 0, 0, 0), "female_outfit5"),
            (new CharacterAppearance(1, 1, 2, 0, 0, 0, 0, 0), "female_outfit2"),
        };
        foreach (var (ol, tag) in outfitCases)
        {
            var a = await Spawn(ol, 1, 0, 120f, true);
            var st = new LeadStats();
            float sim = 0f;
            for (var i = 0; i < InstrumentPerformance.LeadNoteTimes.Length; i++)
            {
                float t = InstrumentPerformance.LeadNoteTimes[i];
                AdvanceTo(a, sim, t);
                sim = t;
                AccumulateLeadEvent(a, 0, i, st);
            }
            Check($"lead.outfit.{tag}", LeadStatsPass(st, LeadFitFor(0), false), LeadStatsDetail(st));
            AdvanceTo(a, sim, 4.5f);
            await CaptureLeadViews(a, 4.5f, $"lead_{tag}", new[] { "upper", "full", "side", "fret_front", "pick_close" });
            await Drop(a);
        }
    }

    private async System.Threading.Tasks.Task VerifyLeadStateChanges(CharacterAppearance look)
    {
        var leadFresh = await Spawn(look, 1, 0, 120f, true);
        var rhythmFresh = await Spawn(look, 1, 0, 120f, false);
        AdvanceTo(leadFresh, 0f, 0.40f);
        AdvanceTo(rhythmFresh, 0f, 0.40f);
        var leadRef = LeadSnapshot(leadFresh);
        var rhythmRef = LeadSnapshot(rhythmFresh);
        bool freshProps = LeadPropsOk(leadFresh, true, true, out string pf1);
        Check("lead.state.fresh_lead", AllFinite(leadRef) && freshProps, pf1);

        var sw = await Spawn(look, 1, 0, 120f, false);
        AdvanceTo(sw, 0f, 0.40f);
        sw.Perf.SetElectricLead(true);
        AdvanceTo(sw, 0f, 0.40f);
        float diffToLead = SnapshotDiff(LeadSnapshot(sw), leadRef);
        bool propsLead = LeadPropsOk(sw, true, true, out string pf2);
        sw.Perf.SetElectricLead(false);
        AdvanceTo(sw, 0f, 0.40f);
        float diffBack = SnapshotDiff(LeadSnapshot(sw), rhythmRef);
        bool propsBack = LeadPropsOk(sw, true, true, out string pf3);
        Check("lead.state.rhythm_lead_rhythm", diffToLead <= 1e-3f && diffBack <= 1e-3f && propsLead && propsBack && AllFinite(LeadSnapshot(sw)),
            $"toLead={diffToLead:0.000000} back={diffBack:0.000000} props={pf2}/{pf3}");

        // Lead electric -> acoustic -> bass -> drums -> electric Lead.
        var e = await Spawn(look, 1, 0, 120f, true);
        AdvanceTo(e, 0f, 0.40f);
        e.Perf.SetInstrument(2);
        await WaitFrames(1);
        AdvanceTo(e, 0f, 0.40f);
        var fa = await Spawn(look, 2, 0, 120f, false);
        AdvanceTo(fa, 0f, 0.40f);
        float dA = SnapshotDiff(LeadSnapshot(e), LeadSnapshot(fa));
        bool pa = LeadPropsOk(e, true, true, out string pfa);
        Check("lead.state.to_acoustic", dA <= 1e-3f && pa && AllFinite(LeadSnapshot(e)), $"diff={dA:0.000000} {pfa}");
        await Drop(fa);

        e.Perf.SetInstrument(3);
        await WaitFrames(1);
        AdvanceTo(e, 0f, 0.40f);
        var fb = await Spawn(look, 3, 0, 120f, false);
        AdvanceTo(fb, 0f, 0.40f);
        float dB = SnapshotDiff(LeadSnapshot(e), LeadSnapshot(fb));
        bool pb = LeadPropsOk(e, false, true, out string pfb);
        Check("lead.state.to_bass", dB <= 1e-3f && pb && AllFinite(LeadSnapshot(e)), $"diff={dB:0.000000} {pfb}");
        await Drop(fb);

        e.Perf.SetInstrument(4);
        await WaitFrames(1);
        AdvanceTo(e, 0f, 0.50f);
        var fd = await Spawn(look, 4, 0, 120f, false);
        AdvanceTo(fd, 0f, 0.50f);
        float dD = SnapshotDiff(LeadSnapshot(e), LeadSnapshot(fd));
        bool pd = LeadPropsOk(e, false, false, out string pfd);
        Check("lead.state.to_drums", dD <= 1e-3f && pd && AllFinite(LeadSnapshot(e)), $"diff={dD:0.000000} {pfd}");
        await Drop(fd);

        e.Perf.SetInstrument(1);
        await WaitFrames(1);
        AdvanceTo(e, 0f, 0.40f);
        float dBack = SnapshotDiff(LeadSnapshot(e), leadRef);
        bool pe = LeadPropsOk(e, true, true, out string pfe);
        Check("lead.state.back_to_electric_lead", dBack <= 1e-3f && pe && AllFinite(LeadSnapshot(e)), $"diff={dBack:0.000000} {pfe}");

        // Style + colour change while in Lead.
        var st = await Spawn(look, 1, 1, 120f, true);
        AdvanceTo(st, 0f, 0.40f);
        st.Perf.SetInstrumentStyle(3);
        st.Perf.SetInstrumentColor(2);
        await WaitFrames(1);
        AdvanceTo(st, 0f, 0.40f);
        var fs = await Spawn(look, 1, 3, 120f, true, 2);
        AdvanceTo(fs, 0f, 0.40f);
        float dS = SnapshotDiff(LeadSnapshot(st), LeadSnapshot(fs));
        bool ps = LeadPropsOk(st, true, true, out string pfs);
        Check("lead.state.style_colour", dS <= 1e-3f && ps && AllFinite(LeadSnapshot(st)), $"diff={dS:0.000000} {pfs}");

        // Reattach clean.
        Node3D? ch = FindCharacterRoot(st);
        if (ch is not null)
        {
            st.Perf.AttachCharacter(ch);
            await WaitFrames(1);
            AdvanceTo(st, 0f, 0.40f);
            float dR = SnapshotDiff(LeadSnapshot(st), LeadSnapshot(fs));
            bool pr = LeadPropsOk(st, true, true, out string pfr);
            Check("lead.state.reattach_clean", dR <= 1e-3f && pr && AllFinite(LeadSnapshot(st)), $"diff={dR:0.000000} {pfr}");
        }
        else Check("lead.state.reattach_clean", false, "character root not found");
        await Drop(fs);

        // Two simultaneous electric performers with different modes.
        var dualR = await Spawn(look, 1, 0, 120f, false);
        var dualL = await Spawn(look, 1, 0, 120f, true);
        AdvanceTo(dualR, 0f, 0.75f);
        AdvanceTo(dualL, 0f, 0.75f);
        var dfR = await Spawn(look, 1, 0, 120f, false);
        var dfL = await Spawn(look, 1, 0, 120f, true);
        AdvanceTo(dfR, 0f, 0.75f);
        AdvanceTo(dfL, 0f, 0.75f);
        float dR1 = SnapshotDiff(LeadSnapshot(dualR), LeadSnapshot(dfR));
        float dL1 = SnapshotDiff(LeadSnapshot(dualL), LeadSnapshot(dfL));
        float dRL = SnapshotDiff(LeadSnapshot(dualR), LeadSnapshot(dualL));
        bool pR = LeadPropsOk(dualR, true, true, out string pdr);
        bool pL = LeadPropsOk(dualL, true, true, out string pdl);
        Check("lead.state.two_performers", dR1 <= 1e-3f && dL1 <= 1e-3f && dRL > 1e-3f && pR && pL,
            $"rhythmDiff={dR1:0.000000} leadDiff={dL1:0.000000} modesDiffer={dRL:0.000000} {pdr}/{pdl}");

        await Drop(sw);
        await Drop(e);
        await Drop(st);
        await Drop(dualR);
        await Drop(dualL);
        await Drop(dfR);
        await Drop(dfL);
        await Drop(leadFresh);
        await Drop(rhythmFresh);
    }

    private async System.Threading.Tasks.Task CaptureLeadViews(StagePerformer actor, float t, string tag, string[] cams)
    {
        Vector3 root = actor.Root.GlobalPosition;
        bool W(string key) => cams is null || Array.IndexOf(cams, key) >= 0;
        // Fixed root-anchored cameras; never hand-parented.
        if (W("front")) await Shot($"{tag}_front", root + new Vector3(0f, 1.28f, 1.65f), root + new Vector3(0f, 1.14f, 0.10f), 36f);
        if (W("threequarter")) await Shot($"{tag}_threequarter", root + new Vector3(0.95f, 1.38f, 1.48f), root + new Vector3(0.02f, 1.12f, 0.12f), 36f);
        if (W("side")) await Shot($"{tag}_side", root + new Vector3(1.80f, 1.28f, 0.30f), root + new Vector3(0.02f, 1.12f, 0.12f), 36f);
        if (W("upper")) await Shot($"{tag}_upper", root + new Vector3(0f, 1.38f, 1.12f), root + new Vector3(0f, 1.18f, 0.12f), 32f);
        if (W("full")) await Shot($"{tag}_full", root + new Vector3(0.85f, 1.35f, 2.35f), root + new Vector3(0f, 0.86f, 0.05f), 42f);
        if (W("fret_front")) await Shot($"{tag}_fret_front", root + new Vector3(0.62f, 1.24f, 0.90f), root + new Vector3(0.24f, 1.11f, 0.10f), 28f);
        if (W("fret_back")) await Shot($"{tag}_fret_back", root + new Vector3(0.86f, 1.36f, -0.42f), root + new Vector3(0.28f, 1.11f, 0.10f), 30f);
        if (W("fret_top")) await Shot($"{tag}_fret_top", root + new Vector3(0.40f, 1.92f, 0.55f), root + new Vector3(0.24f, 1.10f, 0.10f), 32f);
        if (W("pick_close")) await Shot($"{tag}_pick_close", root + new Vector3(0.24f, 1.30f, 0.52f), root + new Vector3(-0.06f, 1.06f, 0.225f), 26f);
    }

    private async System.Threading.Tasks.Task CaptureLeadStrip(CharacterAppearance look, float tStart, int count, string[] cams, string tag, int style = 0, bool electricLead = true)
    {
        var a = await Spawn(look, 1, style, 120f, electricLead);
        if (tStart > 0f) AdvanceTo(a, 0f, tStart);
        for (var i = 0; i < count; i++)
        {
            if (i > 0) a.Update(1f / 120f);
            await CaptureLeadViews(a, tStart + i / 120f, $"{tag}_{i:00}", cams);
        }
        await Drop(a);
    }

    private async System.Threading.Tasks.Task CaptureLeadSequences(CharacterAppearance look)
    {
        string[] strip = { "upper", "fret_front", "pick_close" };
        string[] wrap = { "upper", "fret_front" };
        await CaptureLeadStrip(look, 0.125f - 3f / 120f, 8, strip, "lead_seq_attack");
        await CaptureLeadStrip(look, 0.205f - 3f / 120f, 8, strip, "lead_seq_release");
        await CaptureLeadStrip(look, 2.74f, 32, strip, "lead_seq_fast_run_crossing");
        await CaptureLeadStrip(look, 1.90f, 16, strip, "lead_seq_shift_low_mid");
        await CaptureLeadStrip(look, 4.00f, 18, strip, "lead_seq_shift_mid_high");
        await CaptureLeadStrip(look, 5.90f, 22, strip, "lead_seq_shift_high_low");
        await CaptureLeadStrip(look, 1.20f, 16, strip, "lead_seq_vibrato");
        await CaptureLeadStrip(look, 2.05f, 16, strip, "lead_seq_bend");
        await CaptureLeadStrip(look, 7.45f, 18, strip, "lead_seq_pause_phrase");
        await CaptureLeadStrip(look, 7.80f, 48, wrap, "lead_seq_loop_wrap");
        // Rhythm -> Lead -> Rhythm switch strips at fixed root-anchored cameras.
        var sw = await Spawn(look, 1, 0, 120f, false);
        AdvanceTo(sw, 0f, 0.40f);
        for (var i = 0; i < 3; i++) { if (i > 0) sw.Update(1f / 120f); await CaptureLeadViews(sw, 0.40f + i / 120f, $"lead_seq_mode_rhythm_a_{i:00}", strip); }
        sw.Perf.SetElectricLead(true);
        AdvanceTo(sw, 0f, 0.40f);
        for (var i = 0; i < 3; i++) { if (i > 0) sw.Update(1f / 120f); await CaptureLeadViews(sw, 0.40f + i / 120f, $"lead_seq_mode_lead_{i:00}", strip); }
        sw.Perf.SetElectricLead(false);
        AdvanceTo(sw, 0f, 0.40f);
        for (var i = 0; i < 3; i++) { if (i > 0) sw.Update(1f / 120f); await CaptureLeadViews(sw, 0.40f + i / 120f, $"lead_seq_mode_rhythm_b_{i:00}", strip); }
        await Drop(sw);
        // All seven electric styles at a representative contact and both genders x bodies.
        for (var style = 0; style < 7; style++)
        {
            var a = await Spawn(look, 1, style, 120f, true);
            AdvanceTo(a, 0f, 4.5f);
            await CaptureLeadViews(a, 4.5f, $"lead_style{style}", new[] { "upper", "fret_top", "pick_close" });
            await Drop(a);
        }
    }

    private async System.Threading.Tasks.Task RunLeadOnly(CharacterAppearance look)
    {
        _anchor.Clear();
        GD.Print("LEAD MATRIX START");
        await VerifyLeadContinuity(look);
        await VerifyLeadEvents(look, 0, "lead.base", true);
        await VerifyLeadStrokes(look);
        for (var style = 0; style < 7; style++)
            await VerifyLeadEvents(look, style, $"lead.style{style}", true);
        await VerifyLeadBodies(look);
        await VerifyLeadTempo(look);
        await VerifyLeadStateChanges(look);
        await CaptureLeadSequences(look);
        GD.Print($"LEAD SUMMARY passed={_checksPassed} failed={_checksFailed}");
        GetTree().Quit(_checksFailed > 0 ? 1 : 0);
    }

    private async System.Threading.Tasks.Task RunDrumsOnly(CharacterAppearance look)
    {
        await VerifyDrumsFull(look);
        for (var g = 0; g <= 1; g++)
            for (var b = 0; b <= 2; b++)
                await VerifyDrumsBody(new CharacterAppearance((byte)g, (byte)b, 1, 0, 0, 0, 0, 0), g, b);
        await VerifyDrumTempo(look);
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

    // Stroke schedules live in InstrumentPerformance so the rig and the
    // validation rig cannot drift apart.
    private static float SmoothStep01(float u)
    {
        u = Mathf.Clamp(u, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    // Hemisphere-aware: q and -q are the same rotation, so a sign flip is not a jump.
    private static float QAngleDeg(Quaternion a, Quaternion b) =>
        Mathf.RadToDeg(2f * Mathf.Acos(Mathf.Clamp(Mathf.Abs(a.Dot(b)), -1f, 1f)));

    private static bool IsFiniteVec(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    // Diagnostic dump of the drummer's arm chain, one CSV row per frame per side.
    // Read by an external script; not part of the pass/fail checks.
    private static void DumpArmFrame(System.Text.StringBuilder sb, StagePerformer actor, int frame, float t)
    {
        Skeleton3D? sk = FindSkeleton(actor.Root);
        if (sk is null) return;
        Transform3D G(int i) => sk.GlobalTransform * sk.GetBoneGlobalPose(i);
        Basis Gb(int i) => sk.GlobalTransform.Basis * sk.GetBoneGlobalPose(i).Basis;
        if (frame == 0)
        {
            foreach (string side in new[] { "L", "R" })
            {
                int u = sk.FindBone($"DEF-upper_arm.{side}"), f = sk.FindBone($"DEF-forearm.{side}"),
                    h = sk.FindBone($"DEF-hand.{side}"), sh = sk.FindBone($"DEF-shoulder.{side}");
                if (u < 0 || f < 0 || h < 0) continue;
                Vector3 ru = sk.GlobalTransform * sk.GetBoneGlobalRest(u).Origin;
                Vector3 rf = sk.GlobalTransform * sk.GetBoneGlobalRest(f).Origin;
                Vector3 rh = sk.GlobalTransform * sk.GetBoneGlobalRest(h).Origin;
                Vector3 rsh = sh < 0 ? Vector3.Zero : sk.GlobalTransform * sk.GetBoneGlobalRest(sh).Origin;
                sb.AppendLine($"#rest {side} {ru.X:0.00000} {ru.Y:0.00000} {ru.Z:0.00000} {rf.X:0.00000} {rf.Y:0.00000} {rf.Z:0.00000} {rh.X:0.00000} {rh.Y:0.00000} {rh.Z:0.00000} {rsh.X:0.00000} {rsh.Y:0.00000} {rsh.Z:0.00000}");
            }
        }
        foreach (string side in new[] { "L", "R" })
        {
            int u = sk.FindBone($"DEF-upper_arm.{side}"), f = sk.FindBone($"DEF-forearm.{side}"),
                h = sk.FindBone($"DEF-hand.{side}"), sh = sk.FindBone($"DEF-shoulder.{side}"),
                ch = sk.FindBone("DEF-spine.004");
            if (u < 0 || f < 0 || h < 0) continue;
            Vector3 pu = G(u).Origin, pf = G(f).Origin, ph = G(h).Origin;
            Vector3 psh = sh < 0 ? Vector3.Zero : G(sh).Origin;
            Vector3 pch = ch < 0 ? Vector3.Zero : G(ch).Origin;
            Quaternion qu = Gb(u).GetRotationQuaternion(), qf = Gb(f).GetRotationQuaternion(), qh = Gb(h).GetRotationQuaternion();
            DrumSticksRoot(actor, out Transform3D sl, out Transform3D sr, out _);
            Transform3D st = side == "L" ? sl : sr;
            Vector3 tip = st * new Vector3(0f, 0.40f, 0f);
            Vector3 sdir = st.Basis.Y.Normalized();
            sb.AppendLine(string.Join(" ", frame, side, t.ToString("0.00000",
                System.Globalization.CultureInfo.InvariantCulture),
                $"{pu.X:0.00000} {pu.Y:0.00000} {pu.Z:0.00000}",
                $"{pf.X:0.00000} {pf.Y:0.00000} {pf.Z:0.00000}",
                $"{ph.X:0.00000} {ph.Y:0.00000} {ph.Z:0.00000}",
                $"{psh.X:0.00000} {psh.Y:0.00000} {psh.Z:0.00000}",
                $"{pch.X:0.00000} {pch.Y:0.00000} {pch.Z:0.00000}",
                $"{qu.X:0.00000} {qu.Y:0.00000} {qu.Z:0.00000} {qu.W:0.00000}",
                $"{qf.X:0.00000} {qf.Y:0.00000} {qf.Z:0.00000} {qf.W:0.00000}",
                $"{qh.X:0.00000} {qh.Y:0.00000} {qh.Z:0.00000} {qh.W:0.00000}",
                $"{tip.X:0.00000} {tip.Y:0.00000} {tip.Z:0.00000}",
                $"{sdir.X:0.00000} {sdir.Y:0.00000} {sdir.Z:0.00000}"));
        }
    }

    private static bool NodeMeshBoundsLocal(StagePerformer actor, string nodeName, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        if (!NodeRestVerts(actor, nodeName, null, out Vector3[] verts)) return false;
        foreach (Vector3 v in verts)
        {
            min = min.Min(v);
            max = max.Max(v);
        }
        return true;
    }

    private async System.Threading.Tasks.Task VerifyDrumLayout(CharacterAppearance look)
    {
        var a = await Spawn(look, 4, 0);
        KitSurf ks = GetKitSurface(a);
        bool sOk = DrumSurfaceY(a, InstrumentPerformance.DrumSnareHit, false, out float sY, out int sVerts, out _);
        bool fOk = DrumSurfaceY(a, InstrumentPerformance.DrumFloorHit, false, out float fY, out int fVerts, out _);
        bool hOk = DrumSurfaceY(a, InstrumentPerformance.DrumHatHit, true, out float hY, out int hVerts, out _);
        float tipR = InstrumentPerformance.DrumTipRadius;
        float sErr = Mathf.Abs(sY + tipR - InstrumentPerformance.DrumSnareHit.Y);
        float fErr = Mathf.Abs(fY + tipR - InstrumentPerformance.DrumFloorHit.Y);
        float hErr = Mathf.Abs(hY + tipR - InstrumentPerformance.DrumHatHit.Y);
        bool boardOk = DrumHiHatBoardBounds(ks, out Vector3 bMin, out Vector3 bMax);
        bool plateOk = DrumHiHatPlateBounds(ks, out Vector3 pMin, out Vector3 pMax);
        bool batterOk = DrumBatterHead(ks, out float faceZ, out Vector3 bCenter, out int bTris);
        bool kpOk = NodeMeshBoundsLocal(a, "KickPedal", out Vector3 kpMin, out Vector3 kpMax);
        bool kbOk = NodeMeshBoundsLocal(a, "KickBeater", out Vector3 kbMin, out Vector3 kbMax);
        bool signs = InstrumentPerformance.DrumSnareHit.X > 0.05f
            && InstrumentPerformance.DrumRackHit.X > -0.05f
            && InstrumentPerformance.DrumFloorHit.X < -0.10f
            && InstrumentPerformance.DrumHatHit.X > 0.10f
            && (kpMin.X + kpMax.X) * 0.5f < -0.05f
            && (bMin.X + bMax.X) * 0.5f > 0.25f
            && Mathf.Abs(bCenter.X) <= 0.03f;
        Check("drum.layout.surfaces", sOk && fOk && hOk && sErr <= 0.002f && fErr <= 0.002f && hErr <= 0.002f,
            $"snare y={sY:0.0000} err={sErr * 1000f:0.0}mm verts={sVerts} floor y={fY:0.0000} err={fErr * 1000f:0.0}mm verts={fVerts} "
            + $"hat y={hY:0.0000} err={hErr * 1000f:0.0}mm verts={hVerts} tipR={tipR * 1000f:0.0}mm");
        Check("drum.layout.sides", ks.Valid && boardOk && plateOk && batterOk && kpOk && kbOk && signs,
            $"snareX={InstrumentPerformance.DrumSnareHit.X:0.00} rackX={InstrumentPerformance.DrumRackHit.X:0.00} floorX={InstrumentPerformance.DrumFloorHit.X:0.00} hatX={InstrumentPerformance.DrumHatHit.X:0.00} "
            + $"kickPedalX=[{kpMin.X:0.000},{kpMax.X:0.000}] kickPedalZ=[{kpMin.Z:0.000},{kpMax.Z:0.000}] "
            + $"kickBeaterX=[{kbMin.X:0.000},{kbMax.X:0.000}] kickBeaterZ=[{kbMin.Z:0.000},{kbMax.Z:0.000}] "
            + $"hhBoardX=[{bMin.X:0.000},{bMax.X:0.000}] hhBoardZ=[{bMin.Z:0.000},{bMax.Z:0.000}] hhPlateZ=[{pMin.Z:0.000},{pMax.Z:0.000}] "
            + $"kickBatterFaceZ={faceZ:0.000} kickCenter=({bCenter.X:0.000},{bCenter.Y:0.000}) tris={bTris}");
        await Drop(a);
    }

    private async System.Threading.Tasks.Task VerifyDrumsFull(CharacterAppearance look)
    {
        await VerifyDrumLayout(look);
        await VerifyDrumCycle(look, "drum.full");
        await CaptureDrumCoverage(look);
    }

    private async System.Threading.Tasks.Task VerifyDrumsBody(CharacterAppearance look, int g, int b)
    {
        await VerifyDrumCycle(look, $"drum.body.g{g}b{b}");
    }

    private async System.Threading.Tasks.Task VerifyDrumCycle(CharacterAppearance look, string label)
    {
        const int Frames = 1441;
        var a = await Spawn(look, 4, 0);
        Vector3[] tipL = new Vector3[Frames], tipR = new Vector3[Frames];
        Vector3[] gripL = new Vector3[Frames], gripR = new Vector3[Frames];
        Vector3[] dirL = new Vector3[Frames], dirR = new Vector3[Frames];
        bool[] vis = new bool[Frames];
        float[] snap0 = Snapshot(a);
        bool finite = AllFinite(snap0);
        bool armDump = OS.GetEnvironment("POSE_ARM_DUMP") == "1";
        var dumpSb = new System.Text.StringBuilder();

        // Arm-chain accumulators (see drum.arm_stability for the justification of
        // the limits). Bone origins/rotations come from the live posed skeleton.
        Skeleton3D? armSk = FindSkeleton(a.Root);
        int armChest = armSk?.FindBone("DEF-spine.004") ?? -1;
        var armUp = new int[2];
        var armFo = new int[2];
        var armHa = new int[2];
        var armRestLen1 = new float[2];
        var armRestLen2 = new float[2];
        for (var s2 = 0; s2 < 2; s2++)
        {
            string sd = s2 == 0 ? "L" : "R";
            armUp[s2] = armSk?.FindBone($"DEF-upper_arm.{sd}") ?? -1;
            armFo[s2] = armSk?.FindBone($"DEF-forearm.{sd}") ?? -1;
            armHa[s2] = armSk?.FindBone($"DEF-hand.{sd}") ?? -1;
            if (armSk is null || armUp[s2] < 0 || armFo[s2] < 0 || armHa[s2] < 0) continue;
            Vector3 ru = armSk.GetBoneGlobalRest(armUp[s2]).Origin;
            Vector3 rf = armSk.GetBoneGlobalRest(armFo[s2]).Origin;
            Vector3 rh = armSk.GetBoneGlobalRest(armHa[s2]).Origin;
            armRestLen1[s2] = (rf - ru).Length();
            armRestLen2[s2] = (rh - rf).Length();
        }
        var armPrevE = new Vector3[2];
        var armPrevQf = new Quaternion[2];
        var armPrevQh = new Quaternion[2];
        var armPrevPerp = new Vector3[2];
        float armElbowStepMax = 0f, armForeVelMax = 0f, armHandVelMax = 0f, armPerpStepMax = 0f;
        float armFlexMin = 999f, armFlexMax = 0f, armReachMax = 0f, armLenErrMax = 0f, armSocketMax = 0f;
        string armWorst = "";
        int armFlips = 0;

        float minFinger = 9f, maxFinger = 0f, minThumb = 9f, maxThumb = 0f;
        float maxOppose = -9f, maxPinch = 0f, maxFlex = 0f;
        float maxPalmY = -9f, maxButtF = -9f, minButtTRatio = 9f, maxElbowRise = -9f;
        bool allVisible = true;
        string gripWorst = "", flexWorst = "";

        // ---- drum feet / pedals / knees setup ----
        Skeleton3D? drumSk = armSk;
        string gender = look.Gender == 0 ? "male" : "female";
        int body = Mathf.Clamp((int)look.Body, 0, 2);
        int bFootL = drumSk?.FindBone("DEF-foot.L") ?? -1;
        int bFootR = drumSk?.FindBone("DEF-foot.R") ?? -1;
        int bShinL = drumSk?.FindBone("DEF-shin.L") ?? -1;
        int bShinR = drumSk?.FindBone("DEF-shin.R") ?? -1;
        int bThighL = drumSk?.FindBone("DEF-thigh.L") ?? -1;
        int bThighR = drumSk?.FindBone("DEF-thigh.R") ?? -1;
        Node3D? kickPedalNode = a.Root.FindChild("KickPedal", true, false) as Node3D;
        Node3D? kickBeaterNode = a.Root.FindChild("KickBeater", true, false) as Node3D;
        bool kickPedalVertsOk = NodeRestVerts(a, "KickPedal", null, out Vector3[] kickPedalVerts);
        bool beaterVertsOk = NodeRestVerts(a, "KickBeater", "DR_black", out Vector3[] beaterFeltVerts);
        bool kickNodesOk = kickPedalNode is not null && kickBeaterNode is not null && kickPedalVertsOk && beaterVertsOk;
        Vector3 kickToeMarker = Vector3.Zero;
        float kickToeRestY = 0f;
        Vector3 kickBoardMin = Vector3.Zero, kickBoardMax = Vector3.Zero;
        if (kickPedalVertsOk)
        {
            kickBoardMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            kickBoardMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            float maxRad = Mathf.DegToRad(InstrumentPerformance.DrumKickPedalMaxDeg);
            float bestY = float.MaxValue;
            foreach (Vector3 v in kickPedalVerts)
            {
                kickBoardMin = kickBoardMin.Min(v);
                kickBoardMax = kickBoardMax.Max(v);
                float ry = v.Y - 0.03f, rz = v.Z - 0.075f;
                float yAtMax = 0.03f + ry * Mathf.Cos(maxRad) - rz * Mathf.Sin(maxRad);
                if (yAtMax < bestY) { bestY = yAtMax; kickToeMarker = v; kickToeRestY = v.Y; }
            }
        }
        ShoeSkinData shoeSkin = BuildShoeSkin(a, out Transform3D rootInv);
        Transform3D[] skinXf = new Transform3D[Mathf.Max(shoeSkin.UsedBones.Length, 1)];
        KitSurf kitSurf = GetKitSurface(a);
        bool boardOk = DrumHiHatBoardBounds(kitSurf, out Vector3 hhBoardMin, out Vector3 hhBoardMax);
        bool plateOk = DrumHiHatPlateBounds(kitSurf, out Vector3 hhPlateMin, out Vector3 hhPlateMax);
        bool batterOk = DrumBatterHead(kitSurf, out float batterFaceZ, out _, out _);
        float hhBoardTop = boardOk ? hhBoardMax.Y : 0.046f;
        float kickBoardTop = kickPedalVertsOk ? kickBoardMax.Y : 0.0475f;

        float ankleTargetErrLMax = 0f, ankleTargetErrRMax = 0f;
        float leftAnkleYMin = 9f, leftAnkleYMax = -9f, rightAnkleYMin = 9f, rightAnkleYMax = -9f;
        float leftFootRotMin = 9f, leftFootRotMax = -9f, rightFootRotMin = 9f, rightFootRotMax = -9f;
        float kickPedalMinY = 9f, kickTravelMin = 9f, kickTravelMax = -9f;
        float beaterMaxZ = -9f;
        float kickPeakAnkleYMax = -9f, kickTroughAnkleYMin = 9f;
        float kickPeakPedalTravelMin = 9f, kickTroughPedalTravelMax = -9f;
        float kickPeakBeaterZMin = 9f, kickTroughBeaterZMax = -9f;
        float kickPeakFootRotMin = 9f, kickTroughFootRotMax = -9f;
        int kickPeakCount = 0, kickTroughCount = 0;
        float hhPeakAnkleYMin = 9f, hhTroughAnkleYMax = -9f;
        float hhPeakFootRotMin = 9f, hhTroughFootRotMax = -9f;
        float hhMidAnkleYMin = 9f, hhKickPeakAnkleYMax = -9f;
        int hhPeakCount = 0, hhTroughCount = 0, hhMidCount = 0;
        int footSamples = 0;
        float rBoardPenMax = 0f, rBoardGapMax = 0f, lBoardPenMax = 0f, lBoardGapMax = 0f;
        float rBoardSoleMin = 9f, rBoardSoleMax = -9f, lBoardSoleMin = 9f, lBoardSoleMax = -9f;
        float rGlobalMin = 9f, rGlobalMax = -9f, lGlobalMin = 9f, lGlobalMax = -9f;
        float rGapT = 0f, lGapT = 0f;
        bool rContactOnBoard = true, lContactOnBoard = true;
        int rContactNMin = 999, lContactNMin = 999;
        float rContactSpanXMin = 9f, rContactSpanZMin = 9f, lContactSpanXMin = 9f, lContactSpanZMin = 9f;
        float rHeelOverhangMax = 0f, rToeMarginMin = 9f, rLateralOverhangMax = 0f;
        float rPlateClearMin = 9f, rFloorClearMin = 9f;
        float rContactZMin = 9f, rContactZMax = -9f;
        float rContactCxMin = 9f, rContactCxMax = -9f, rContactCzMin = 9f, rContactCzMax = -9f;
        float lContactZMin = 9f, lContactZMax = -9f;
        int legSamples = 0;
        float snareClearMin = 9f, floorTomClearMin = 9f, kickClearMin = 9f;
        float kneeSepMin = 9f, kneeSideMin = 9f;
        Vector3 kneeMinL = Vector3.Zero, kneeMinR = Vector3.Zero;

        for (var i = 0; i < Frames; i++)
        {
            if (i > 0) a.Update(1f / 120f);
            DrumSticksRoot(a, out Transform3D sl, out Transform3D sr, out bool v);
            vis[i] = v;
            allVisible &= v;
            tipL[i] = StickTip(sl);
            tipR[i] = StickTip(sr);
            gripL[i] = StickGrip(sl);
            gripR[i] = StickGrip(sr);
            dirL[i] = sl.Basis.Y.Normalized();
            dirR[i] = sr.Basis.Y.Normalized();
            if (armDump) DumpArmFrame(dumpSb, a, i, i / 120f);
            if (armSk is not null)
            {
                Transform3D chest = armChest < 0 ? Transform3D.Identity
                    : armSk.GlobalTransform * armSk.GetBoneGlobalPose(armChest);
                for (var s2 = 0; s2 < 2; s2++)
                {
                    string side2 = s2 == 0 ? "L" : "R";
                    if (armUp[s2] < 0) continue;
                    Vector3 S = (armSk.GlobalTransform * armSk.GetBoneGlobalPose(armUp[s2])).Origin;
                    Vector3 E = (armSk.GlobalTransform * armSk.GetBoneGlobalPose(armFo[s2])).Origin;
                    Vector3 W = (armSk.GlobalTransform * armSk.GetBoneGlobalPose(armHa[s2])).Origin;
                    Quaternion qf = (armSk.GlobalTransform.Basis * armSk.GetBoneGlobalPose(armFo[s2]).Basis).GetRotationQuaternion().Normalized();
                    Quaternion qh = (armSk.GlobalTransform.Basis * armSk.GetBoneGlobalPose(armHa[s2]).Basis).GetRotationQuaternion().Normalized();
                    float l1 = armRestLen1[s2], l2 = armRestLen2[s2];
                    armLenErrMax = Mathf.Max(armLenErrMax, Mathf.Max(
                        Mathf.Abs((E - S).Length() - l1), Mathf.Abs((W - E).Length() - l2)));
                    armReachMax = Mathf.Max(armReachMax, (W - S).Length() / (l1 + l2));
                    Vector3 a1 = (S - E).Normalized(), a2 = (W - E).Normalized();
                    float flex = 180f - Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(a1.Dot(a2), -1f, 1f)));
                    armFlexMin = Mathf.Min(armFlexMin, flex);
                    armFlexMax = Mathf.Max(armFlexMax, flex);
                    if (armChest >= 0)
                    {
                        // Where the rest socket lands once the chest is posed: the
                        // upper-arm root must stay welded to it, or the garment skin
                        // between clavicle and sleeve tears.
                        Transform3D chestX = chest * (armSk.GlobalTransform * armSk.GetBoneGlobalRest(armChest)).AffineInverse();
                        Vector3 socket = chestX * (armSk.GlobalTransform * armSk.GetBoneGlobalRest(armUp[s2])).Origin;
                        armSocketMax = Mathf.Max(armSocketMax, S.DistanceTo(socket));
                    }
                    Vector3 dir = (W - S).Normalized();
                    Vector3 perp = (E - S) - dir * (E - S).Dot(dir);
                    if (perp.LengthSquared() > 1e-12f) perp = perp.Normalized();
                    if (i > 0)
                    {
                        float step = E.DistanceTo(armPrevE[s2]);
                        if (step > armElbowStepMax)
                        {
                            armElbowStepMax = step;
                            armWorst = $"elbow {side2} t={i / 120f:0.000}";
                        }
                        armForeVelMax = Mathf.Max(armForeVelMax, QAngleDeg(qf, armPrevQf[s2]) * 120f);
                        armHandVelMax = Mathf.Max(armHandVelMax, QAngleDeg(qh, armPrevQh[s2]) * 120f);
                        // Elbow side swings freely inside its plane; a pole/elbow branch
                        // flip is a >60 deg jump of the perpendicular in one frame.
                        float perpStep = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(perp.Dot(armPrevPerp[s2]), -1f, 1f)));
                        armPerpStepMax = Mathf.Max(armPerpStepMax, perpStep);
                        if (perpStep > 60f) armFlips++;
                    }
                    armPrevE[s2] = E;
                    armPrevQf[s2] = qf;
                    armPrevQh[s2] = qh;
                    armPrevPerp[s2] = perp;
                }
            }
            finite &= IsFiniteVec(tipL[i]) && IsFiniteVec(tipR[i]) && IsFiniteVec(gripL[i]) && IsFiniteVec(gripR[i])
                && IsFiniteVec(dirL[i]) && IsFiniteVec(dirR[i]);
            if (i % 120 == 0) finite &= AllFinite(Snapshot(a));
            if (i % 15 == 0)
            {
                foreach (string side in new[] { "L", "R" })
                {
                    DGripMeasure gm = MeasureDrumGrip(a, side);
                    finite &= gm.Finite && gm.Visible;
                    allVisible &= gm.Visible;
                    float minF = 9f, maxF = 0f;
                    foreach (float d in gm.Finger) { minF = Mathf.Min(minF, d); maxF = Mathf.Max(maxF, d); }
                    minFinger = Mathf.Min(minFinger, minF);
                    maxFinger = Mathf.Max(maxFinger, maxF);
                    minThumb = Mathf.Min(minThumb, gm.Thumb);
                    maxThumb = Mathf.Max(maxThumb, gm.Thumb);
                    if (gm.OpposeDot > maxOppose) { maxOppose = gm.OpposeDot; gripWorst = $"{side} t={i / 120f:0.000}"; }
                    maxPinch = Mathf.Max(maxPinch, Mathf.Max(gm.IndexGripGap, gm.ThumbGripGap));
                    if (gm.WristFlex > maxFlex) { maxFlex = gm.WristFlex; flexWorst = $"{side} t={i / 120f:0.000}"; }
                    maxPalmY = Mathf.Max(maxPalmY, gm.PalmWorld.Y);
                    maxButtF = Mathf.Max(maxButtF, gm.ButtHand.X / Mathf.Max(gm.HandLen, 1e-4f));
                    minButtTRatio = Mathf.Min(minButtTRatio, Mathf.Abs(gm.ButtHand.Z) / Mathf.Max(gm.HandWidth, 1e-4f));
                    maxElbowRise = Mathf.Max(maxElbowRise, gm.Elbow.Y - gm.Shoulder.Y);
                }
            }
            // ---- drum feet / pedals / knees ----
            if (drumSk is not null)
            {
                Transform3D skPerf = rootInv * drumSk.GlobalTransform;
                Vector3 footL = bFootL >= 0 ? skPerf * drumSk.GetBoneGlobalPose(bFootL).Origin : Vector3.Zero;
                Vector3 footR = bFootR >= 0 ? skPerf * drumSk.GetBoneGlobalPose(bFootR).Origin : Vector3.Zero;
                float tNow = i / 120f;
                Vector3 targetL = InstrumentPerformance.DrumAnkleTarget("L", gender, body, tNow);
                Vector3 targetR = InstrumentPerformance.DrumAnkleTarget("R", gender, body, tNow);
                ankleTargetErrLMax = Mathf.Max(ankleTargetErrLMax, footL.DistanceTo(targetL));
                ankleTargetErrRMax = Mathf.Max(ankleTargetErrRMax, footR.DistanceTo(targetR));
                leftAnkleYMin = Mathf.Min(leftAnkleYMin, footL.Y);
                leftAnkleYMax = Mathf.Max(leftAnkleYMax, footL.Y);
                rightAnkleYMin = Mathf.Min(rightAnkleYMin, footR.Y);
                rightAnkleYMax = Mathf.Max(rightAnkleYMax, footR.Y);
                float rotL = bFootL >= 0 ? FootRotDeg(drumSk, bFootL) : 0f;
                float rotR = bFootR >= 0 ? FootRotDeg(drumSk, bFootR) : 0f;
                leftFootRotMin = Mathf.Min(leftFootRotMin, rotL); leftFootRotMax = Mathf.Max(leftFootRotMax, rotL);
                rightFootRotMin = Mathf.Min(rightFootRotMin, rotR); rightFootRotMax = Mathf.Max(rightFootRotMax, rotR);
                float travel = 0f;
                float beaterZ = 0f;
                if (kickNodesOk)
                {
                    Transform3D kpPerf = rootInv * kickPedalNode!.GlobalTransform;
                    Vector3 toePosed = kpPerf * kickToeMarker;
                    travel = kickToeRestY - toePosed.Y;
                    kickPedalMinY = Mathf.Min(kickPedalMinY, toePosed.Y);
                    kickTravelMin = Mathf.Min(kickTravelMin, travel);
                    kickTravelMax = Mathf.Max(kickTravelMax, travel);
                    Transform3D kbPerf = rootInv * kickBeaterNode!.GlobalTransform;
                    beaterZ = -9f;
                    foreach (Vector3 vb in beaterFeltVerts)
                    {
                        float pz = (kbPerf * vb).Z;
                        if (pz > beaterZ) beaterZ = pz;
                    }
                    beaterMaxZ = Mathf.Max(beaterMaxZ, beaterZ);
                }
                if (i < 1440)
                {
                    // RIGHT foot drives the kick; LEFT foot presses the hi-hat.
                    if (i % 60 == 0)
                    {
                        kickPeakCount++;
                        kickPeakAnkleYMax = Mathf.Max(kickPeakAnkleYMax, footR.Y);
                        kickPeakPedalTravelMin = Mathf.Min(kickPeakPedalTravelMin, travel);
                        kickPeakBeaterZMin = Mathf.Min(kickPeakBeaterZMin, beaterZ);
                        kickPeakFootRotMin = Mathf.Min(kickPeakFootRotMin, rotR);
                    }
                    else if (i % 60 == 30)
                    {
                        kickTroughCount++;
                        kickTroughAnkleYMin = Mathf.Min(kickTroughAnkleYMin, footR.Y);
                        kickTroughPedalTravelMax = Mathf.Max(kickTroughPedalTravelMax, travel);
                        kickTroughBeaterZMax = Mathf.Max(kickTroughBeaterZMax, beaterZ);
                        kickTroughFootRotMax = Mathf.Max(kickTroughFootRotMax, rotR);
                    }
                    if (i % 120 == 60)
                    {
                        hhPeakCount++;
                        hhPeakAnkleYMin = Mathf.Min(hhPeakAnkleYMin, footL.Y);
                        hhPeakFootRotMin = Mathf.Min(hhPeakFootRotMin, rotL);
                    }
                    else if (i % 120 == 0)
                    {
                        hhTroughCount++;
                        hhTroughAnkleYMax = Mathf.Max(hhTroughAnkleYMax, footL.Y);
                        hhTroughFootRotMax = Mathf.Max(hhTroughFootRotMax, rotL);
                        hhKickPeakAnkleYMax = Mathf.Max(hhKickPeakAnkleYMax, footL.Y);
                    }
                    else if (i % 120 == 30 || i % 120 == 90)
                    {
                        hhMidCount++;
                        hhMidAnkleYMin = Mathf.Min(hhMidAnkleYMin, footL.Y);
                    }
                }
                if (i % 30 == 0 && bThighL >= 0 && bShinL >= 0 && bFootL >= 0 && bThighR >= 0 && bShinR >= 0 && bFootR >= 0)
                {
                    legSamples++;
                    Vector3 hipL = skPerf * drumSk.GetBoneGlobalPose(bThighL).Origin;
                    Vector3 kneeL = skPerf * drumSk.GetBoneGlobalPose(bShinL).Origin;
                    Vector3 hipR = skPerf * drumSk.GetBoneGlobalPose(bThighR).Origin;
                    Vector3 kneeR = skPerf * drumSk.GetBoneGlobalPose(bShinR).Origin;
                    float kneeD = kneeL.DistanceTo(kneeR);
                    if (kneeD < kneeSepMin) { kneeSepMin = kneeD; kneeMinL = kneeL; kneeMinR = kneeR; }
                    kneeSideMin = Mathf.Min(kneeSideMin, kneeL.X - kneeR.X);
                    for (var leg = 0; leg < 2; leg++)
                    {
                        Vector3 h = leg == 0 ? hipL : hipR;
                        Vector3 k = leg == 0 ? kneeL : kneeR;
                        Vector3 an = leg == 0 ? footL : footR;
                        for (var seg = 0; seg < 2; seg++)
                        {
                            Vector3 p0 = seg == 0 ? h : k;
                            Vector3 p1 = seg == 0 ? k : an;
                            for (var q = 0; q <= 10; q++)
                            {
                                Vector3 p = p0.Lerp(p1, q / 10f);
                                float sn = Mathf.Min(
                                    VerticalCylinderClear(p, 0.10f, 0.38f, 0.178f, 0.5805f, 0.721f),
                                    VerticalCylinderClear(p, 0.10f, 0.38f, 0.09f, 0.565f, 0.585f)) - DrumLegRadius;
                                float ft = VerticalCylinderClear(p, -0.60f, 0.02f, 0.203f, 0.22f, 0.601f) - DrumLegRadius;
                                float kk = KickDrumClear(p) - DrumLegRadius;
                                snareClearMin = Mathf.Min(snareClearMin, sn);
                                floorTomClearMin = Mathf.Min(floorTomClearMin, ft);
                                kickClearMin = Mathf.Min(kickClearMin, kk);
                            }
                        }
                    }
                }
                if (i % 30 == 0 && shoeSkin.Valid && kickPedalNode is not null && boardOk && kickPedalVertsOk)
                {
                    Transform3D kpInv = (rootInv * kickPedalNode.GlobalTransform).AffineInverse();
                    FootSample fs = MeasureFootSample(drumSk, rootInv, shoeSkin, skinXf, kpInv, hhPlateMin, hhPlateMax,
                        hhBoardMin, hhBoardMax, kickBoardMin, kickBoardMax);
                    if (fs.Valid)
                    {
                        footSamples++;
                        float rBPen = Mathf.Max(0f, hhBoardTop - fs.RightBoardSoleY);
                        float rGap = Mathf.Max(0f, fs.RightBoardSoleY - hhBoardTop);
                        float lBPen = Mathf.Max(0f, kickBoardTop - fs.LeftBoardSoleY);
                        float lGap = Mathf.Max(0f, fs.LeftBoardSoleY - kickBoardTop);
                        if (rBPen > rBoardPenMax) rBoardPenMax = rBPen;
                        if (rGap > rBoardGapMax) { rBoardGapMax = rGap; rGapT = tNow; }
                        if (lBPen > lBoardPenMax) lBoardPenMax = lBPen;
                        if (lGap > lBoardGapMax) { lBoardGapMax = lGap; lGapT = tNow; }
                        rBoardSoleMin = Mathf.Min(rBoardSoleMin, fs.RightBoardSoleY);
                        rBoardSoleMax = Mathf.Max(rBoardSoleMax, fs.RightBoardSoleY);
                        lBoardSoleMin = Mathf.Min(lBoardSoleMin, fs.LeftBoardSoleY);
                        lBoardSoleMax = Mathf.Max(lBoardSoleMax, fs.LeftBoardSoleY);
                        rGlobalMin = Mathf.Min(rGlobalMin, fs.RightMinY); rGlobalMax = Mathf.Max(rGlobalMax, fs.RightMinY);
                        lGlobalMin = Mathf.Min(lGlobalMin, fs.LeftMinY); lGlobalMax = Mathf.Max(lGlobalMax, fs.LeftMinY);
                        float rSpanX = fs.RightContactMaxX - fs.RightContactMinX;
                        float rSpanZ = fs.RightContactMaxZ - fs.RightContactMinZ;
                        float lSpanX = fs.LeftContactMaxX - fs.LeftContactMinX;
                        float lSpanZ = fs.LeftContactMaxZ - fs.LeftContactMinZ;
                        rContactSpanXMin = Mathf.Min(rContactSpanXMin, rSpanX);
                        rContactSpanZMin = Mathf.Min(rContactSpanZMin, rSpanZ);
                        lContactSpanXMin = Mathf.Min(lContactSpanXMin, lSpanX);
                        lContactSpanZMin = Mathf.Min(lContactSpanZMin, lSpanZ);
                        rContactNMin = Mathf.Min(rContactNMin, fs.RightContactCount);
                        lContactNMin = Mathf.Min(lContactNMin, fs.LeftContactCount);
                        bool rC = fs.RightContactCx >= hhBoardMin.X && fs.RightContactCx <= hhBoardMax.X
                            && fs.RightContactCz >= hhBoardMin.Z && fs.RightContactCz <= hhBoardMax.Z
                            && rSpanX >= 0.02f && rSpanZ >= 0.02f;
                        rContactOnBoard &= rC;
                        bool lC = fs.LeftContactCx >= kickBoardMin.X && fs.LeftContactCx <= kickBoardMax.X
                            && fs.LeftContactCz >= kickBoardMin.Z && fs.LeftContactCz <= kickBoardMax.Z
                            && lSpanX >= 0.02f && lSpanZ >= 0.02f;
                        lContactOnBoard &= lC;
                        rContactZMin = Mathf.Min(rContactZMin, fs.RightContactMinZ);
                        rContactZMax = Mathf.Max(rContactZMax, fs.RightContactMaxZ);
                        rContactCxMin = Mathf.Min(rContactCxMin, fs.RightContactCx);
                        rContactCxMax = Mathf.Max(rContactCxMax, fs.RightContactCx);
                        rContactCzMin = Mathf.Min(rContactCzMin, fs.RightContactCz);
                        rContactCzMax = Mathf.Max(rContactCzMax, fs.RightContactCz);
                        lContactZMin = Mathf.Min(lContactZMin, fs.LeftContactMinZ);
                        lContactZMax = Mathf.Max(lContactZMax, fs.LeftContactMaxZ);
                        rHeelOverhangMax = Mathf.Max(rHeelOverhangMax, hhBoardMin.Z - fs.RightMinZ);
                        rToeMarginMin = Mathf.Min(rToeMarginMin, hhBoardMax.Z - fs.RightMaxZ);
                        rLateralOverhangMax = Mathf.Max(rLateralOverhangMax,
                            Mathf.Max(hhBoardMin.X - fs.RightMinX, fs.RightMaxX - hhBoardMax.X));
                        rPlateClearMin = Mathf.Min(rPlateClearMin, fs.RightPlateDist);
                        rFloorClearMin = Mathf.Min(rFloorClearMin, fs.RightMinY);
                    }
                }
            }
        }

        Check($"{label}.sticks_visible", allVisible, $"visible={allVisible}");
        Check($"{label}.grip_containment",
            minFinger >= 0.010f && maxFinger <= 0.026f && minThumb >= 0.010f && maxThumb <= 0.026f
            && maxOppose <= -0.25f && maxPinch <= 0.030f,
            $"fingers=[{minFinger * 1000f:0.0},{maxFinger * 1000f:0.0}]mm thumb=[{minThumb * 1000f:0.0},{maxThumb * 1000f:0.0}]mm "
            + $"opposeDot={maxOppose:0.00} gripToPinch={maxPinch * 1000f:0.0}mm worstOppose={gripWorst}");
        Check($"{label}.grip_butt_protrusion",
            maxButtF <= -0.03f && minButtTRatio >= 0.65f,
            $"buttF={maxButtF:0.00}*handLen buttT={minButtTRatio:0.00}*handWidth");
        Check($"{label}.anatomy_range",
            maxFlex <= 65f && maxPalmY <= -0.20f && maxElbowRise <= 0.04f,
            $"wristFlexMax={maxFlex:0.0}deg palmMaxY={maxPalmY:0.00} elbowAboveShoulderMax={maxElbowRise:0.000}m worstFlex={flexWorst}");

        // ---- authored contacts against actual mesh surfaces ----
        // Both hands use the schedules exposed by InstrumentPerformance, so the
        // snare/rack/floor/hat contacts are checked at the authored times only.
        float maxContactErr = 0f, maxSurfaceErr = 0f, maxContactPen = 0f;
        int contactFails = 0;
        int usedMin = 999;
        float maxNearest = 0f;
        void CheckContacts(float[] times, int[] targets, Vector3[] tips)
        {
            for (var k = 0; k < times.Length; k++)
            {
                int fi = Mathf.RoundToInt(times[k] * 120f) % 1440;
                Vector3 target = InstrumentPerformance.DrumHit(targets[k]);
                float err = tips[fi].DistanceTo(target);
                maxContactErr = Mathf.Max(maxContactErr, err);
                bool ok = DrumSurfaceY(a, target, targets[k] == 3, out float sy, out int used, out float nearest);
                Vector3 expected = new(target.X, sy + 0.0052f, target.Z);
                float serr = tips[fi].DistanceTo(expected);
                float pen = Mathf.Max(0f, sy + 0.0052f - tips[fi].Y);
                maxSurfaceErr = Mathf.Max(maxSurfaceErr, serr);
                maxContactPen = Mathf.Max(maxContactPen, pen);
                usedMin = Mathf.Min(usedMin, used);
                maxNearest = Mathf.Max(maxNearest, nearest);
                if (!ok || used < 1 || serr > 0.005f || pen > 0.0015f) contactFails++;
                if (err > 0.005f) contactFails++;
            }
        }
        CheckContacts(InstrumentPerformance.DrumLeftTimes, InstrumentPerformance.DrumLeftTargets, tipL);
        CheckContacts(InstrumentPerformance.DrumRightTimes, InstrumentPerformance.DrumRightTargets, tipR);
        // Independent anchors for the hand-to-surface contract: the schedules
        // are shared with the rig, so assert the two fixed groove contacts here.
        int anchorL = Mathf.RoundToInt(0.50f * 120f), anchorR = Mathf.RoundToInt(1.00f * 120f);
        float anchorErr = Mathf.Max(tipL[anchorL].DistanceTo(InstrumentPerformance.DrumSnareHit),
            tipR[anchorR].DistanceTo(InstrumentPerformance.DrumHatHit));
        Check($"{label}.hand_targets",
            anchorErr <= 0.005f && InstrumentPerformance.DrumLeftTargets[0] == 0
            && InstrumentPerformance.DrumRightTargets[0] == 3,
            $"leftSnare+rightHatErr={anchorErr * 1000f:0.0}mm");
        Check($"{label}.contacts", contactFails == 0 && maxContactErr <= 0.005f,
            $"fails={contactFails} maxTipErr={maxContactErr * 1000f:0.0}mm maxSurfaceErr={maxSurfaceErr * 1000f:0.0}mm "
            + $"maxPen={maxContactPen * 1000f:0.0}mm verts={usedMin} nearest={maxNearest * 1000f:0.0}mm");

        // ---- lift / rebound / approach / pivot per stroke ----
        // Schedule-driven: one pass per hand, so hat eighths, snare backbeats and
        // the alternating cross-kit fill are all checked with the same rules.
        float minRebound = 9f, minPreLift = 9f, minApproach = 9f, minRecovery = 9f;
        float minSamePeak = 9f, maxSamePeak = 0f, minArcPeak = 9f, maxArcPeak = 0f;
        float maxPivotRatio = 0f, minPivotAngle = 90f, minRightPivotAngle = 90f;
        float accentPeakSum = 0f, normalPeakSum = 0f;
        int accentCount = 0, normalCount = 0;
        int strokeFails = 0;

        void EvalStrokeCycle(float[] times, int[] targets, Vector3[] tips, Vector3[] grips, Vector3[] dirs, bool right)
        {
            int n = times.Length;
            for (var k = 0; k < n; k++)
            {
                int k1 = (k + 1) % n;
                float t1 = k == n - 1 ? times[0] + InstrumentPerformance.DrumPeriod : times[k1];
                int i0 = Mathf.RoundToInt(times[k] * 120f) % 1440;
                int dur = Mathf.RoundToInt((t1 - times[k]) * 120f);
                if (dur <= 0) continue;
                Vector3 cA = InstrumentPerformance.DrumHit(targets[k]);
                Vector3 cB = InstrumentPerformance.DrumHit(targets[k1]);
                bool same = targets[k] == targets[k1];
                int jPeak = 0;
                float peakMetric = -9f;
                for (var j = 0; j <= dur; j++)
                {
                    Vector3 tip = tips[(i0 + j) % 1440];
                    float metric = same ? tip.Y - cA.Y
                        : tip.Y - Mathf.Lerp(cA.Y, cB.Y, SmoothStep01(j / (float)dur));
                    if (metric > peakMetric) { peakMetric = metric; jPeak = j; }
                }
                float rebound = tips[(i0 + 3) % 1440].Y - cA.Y;
                float preLift = tips[(i0 + dur - 3) % 1440].Y - cB.Y;
                float approach = tips[(i0 + dur - 4) % 1440].Y - tips[(i0 + dur - 1) % 1440].Y;
                int jr = Mathf.RoundToInt(0.85f * dur);
                Vector3 recTip = tips[(i0 + jr) % 1440];
                float recovery = same ? recTip.Y - cA.Y
                    : recTip.Y - Mathf.Lerp(cA.Y, cB.Y, SmoothStep01(jr / (float)dur));
                minRebound = Mathf.Min(minRebound, rebound);
                minPreLift = Mathf.Min(minPreLift, preLift);
                minApproach = Mathf.Min(minApproach, approach);
                minRecovery = Mathf.Min(minRecovery, recovery);
                if (rebound < 0.004f || preLift < 0.003f || approach < 0.0015f || recovery < 0.002f) strokeFails++;
                if (same)
                {
                    if (targets[k] == 3)
                    {
                        if ((k & 1) == 0)
                        {
                            accentPeakSum += peakMetric; accentCount++;
                            if (peakMetric < 0.060f || peakMetric > 0.095f) strokeFails++;
                        }
                        else
                        {
                            normalPeakSum += peakMetric; normalCount++;
                            if (peakMetric < 0.035f || peakMetric > 0.070f) strokeFails++;
                        }
                    }
                    else
                    {
                        minSamePeak = Mathf.Min(minSamePeak, peakMetric);
                        maxSamePeak = Mathf.Max(maxSamePeak, peakMetric);
                        if (peakMetric < 0.075f || peakMetric > 0.16f) strokeFails++;
                    }
                    int fiP = (i0 + jPeak) % 1440;
                    float tipLift = tips[fiP].Y - tips[i0].Y;
                    float gripLift = grips[fiP].Y - grips[i0].Y;
                    if (tipLift > 0.002f) maxPivotRatio = Mathf.Max(maxPivotRatio, gripLift / tipLift);
                    float ang = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(dirs[i0].Dot(dirs[fiP]), -1f, 1f)));
                    minPivotAngle = Mathf.Min(minPivotAngle, ang);
                    if (right) minRightPivotAngle = Mathf.Min(minRightPivotAngle, ang);
                }
                else
                {
                    minArcPeak = Mathf.Min(minArcPeak, peakMetric);
                    maxArcPeak = Mathf.Max(maxArcPeak, peakMetric);
                    if (peakMetric < 0.070f || peakMetric > 0.16f) strokeFails++;
                }
            }
        }
        EvalStrokeCycle(InstrumentPerformance.DrumLeftTimes, InstrumentPerformance.DrumLeftTargets, tipL, gripL, dirL, false);
        EvalStrokeCycle(InstrumentPerformance.DrumRightTimes, InstrumentPerformance.DrumRightTargets, tipR, gripR, dirR, true);
        float avgAccent = accentCount > 0 ? accentPeakSum / accentCount : 0f;
        float avgNormal = normalCount > 0 ? normalPeakSum / normalCount : 0f;
        Check($"{label}.stroke_cycle",
            strokeFails == 0 && minRebound >= 0.004f && minPreLift >= 0.003f && minApproach >= 0.0015f && minRecovery >= 0.002f,
            $"fails={strokeFails} minRebound={minRebound * 1000f:0.0}mm minPreLift={minPreLift * 1000f:0.0}mm "
            + $"minApproach={minApproach * 1000f:0.0}mm minRecovery={minRecovery * 1000f:0.0}mm");
        Check($"{label}.lift_profile",
            minSamePeak >= 0.075f && maxSamePeak <= 0.16f && minArcPeak >= 0.070f && maxArcPeak <= 0.16f
            && avgAccent >= 0.060f && avgAccent <= 0.095f && avgNormal >= 0.035f && avgNormal <= 0.070f
            && avgAccent - avgNormal >= 0.010f,
            $"samePeak=[{minSamePeak * 1000f:0.0},{maxSamePeak * 1000f:0.0}]mm arcPeak=[{minArcPeak * 1000f:0.0},{maxArcPeak * 1000f:0.0}]mm "
            + $"hatAccent={avgAccent * 1000f:0.0}mm hatNormal={avgNormal * 1000f:0.0}mm");
        Check($"{label}.fulcrum_pivot",
            maxPivotRatio <= 0.40f && maxPivotRatio >= 0.03f && minPivotAngle >= 5f && minRightPivotAngle >= 5f,
            $"grip/tipLift={maxPivotRatio:0.00} minDirChange={minPivotAngle:0.0}deg hatDirChange={minRightPivotAngle:0.0}deg");

        // ---- continuity, finite transforms and 12 s wrap ----
        float maxTipStep = 0f, maxGripStep = 0f, maxDirStep = 0f;
        for (var i = 1; i < Frames; i++)
        {
            maxTipStep = Mathf.Max(maxTipStep, Mathf.Max(tipL[i].DistanceTo(tipL[i - 1]), tipR[i].DistanceTo(tipR[i - 1])));
            maxGripStep = Mathf.Max(maxGripStep, Mathf.Max(gripL[i].DistanceTo(gripL[i - 1]), gripR[i].DistanceTo(gripR[i - 1])));
            float dL = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(dirL[i].Dot(dirL[i - 1]), -1f, 1f)));
            float dR = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(dirR[i].Dot(dirR[i - 1]), -1f, 1f)));
            maxDirStep = Mathf.Max(maxDirStep, Mathf.Max(dL, dR));
        }
        float wrapTip = Mathf.Max(tipL[1440].DistanceTo(tipL[0]), tipR[1440].DistanceTo(tipR[0]));
        float wrapGrip = Mathf.Max(gripL[1440].DistanceTo(gripL[0]), gripR[1440].DistanceTo(gripR[0]));
        float wrapDir = Mathf.RadToDeg(Mathf.Max(
            Mathf.Acos(Mathf.Clamp(dirL[1440].Dot(dirL[0]), -1f, 1f)),
            Mathf.Acos(Mathf.Clamp(dirR[1440].Dot(dirR[0]), -1f, 1f))));
        float wrapSnap = SnapshotDiff(snap0, Snapshot(a));
        Check($"{label}.continuity",
            finite && maxTipStep <= 0.04f && maxGripStep <= 0.04f && maxDirStep <= 10f
            && wrapTip <= 0.001f && wrapGrip <= 0.001f && wrapDir <= 0.5f && wrapSnap <= 0.001f,
            $"finite={finite} tipStep={maxTipStep * 1000f:0.0}mm gripStep={maxGripStep * 1000f:0.0}mm "
            + $"dirStep={maxDirStep:0.0}deg wrapTip={wrapTip * 1000f:0.00}mm wrapGrip={wrapGrip * 1000f:0.00}mm "
            + $"wrapDir={wrapDir:0.00}deg wrapSnap={wrapSnap:0.000000}");

        // Limits, with the measured 120 Hz values across all six gender/body
        // combinations of the accepted drum cycle: elbow travel 14.3-19.3 mm per
        // frame = 1.7-2.3 m/s, below the 3.4 m/s fastest accepted stick tip, so
        // 20 mm is where the joint would outrun the hand that drives it; forearm
        // 891 deg/s and hand 591 deg/s angular speed, so 1000 deg/s bounds it;
        // elbow flexion 72-131 deg away from straight, so 40..150 deg excludes
        // both a locked arm and a fold-back; reach at most 81 % of arm length, so
        // 97 % means the IK never clamps; elbow-plane swing per frame measured
        // under 5 deg, so 60 deg in one frame is a pole/elbow branch flip.
        float armElbowStepLim = 0.020f, armVelLim = 1000f;
        Check($"{label}.arm_stability",
            armSk is not null && armFlips == 0 && armElbowStepMax <= armElbowStepLim
            && armForeVelMax <= armVelLim && armHandVelMax <= armVelLim
            && armPerpStepMax <= 60f && armFlexMin >= 40f && armFlexMax <= 150f
            && armReachMax <= 0.97f && armLenErrMax <= 1e-4f && armSocketMax <= 0.001f,
            $"flips={armFlips} elbowStep={armElbowStepMax * 1000f:0.0}mm foreVel={armForeVelMax:0}deg/s "
            + $"handVel={armHandVelMax:0}deg/s planeStep={armPerpStepMax:0.0}deg flex=[{armFlexMin:0},{armFlexMax:0}]deg "
            + $"reach={armReachMax * 100f:0}%pct lenErr={armLenErrMax * 1000f:0.00}mm socketGap={armSocketMax * 1000f:0.00}mm worst={armWorst}");

        if (armDump && label == "drum.full")
            using (FileAccess fa = FileAccess.Open("/tmp/armdump.csv", FileAccess.ModeFlags.Write))
                fa?.StoreString(dumpSb.ToString());

        // ---- collision-free clearance during the whole cycle ----
        {
            const float tipRadius = 0.0052f, shaftR = 0.005f;
            KitSurf ks = GetKitSurface(a);
            float minClear = 9f, minShaft = 9f;
            int penFails = 0, shaftFails = 0, tipSamples = 0, shaftSamples = 0;
            // Clearance of a point against whatever head/cymbal surface is
            // under it, as |height difference| - radius, so a stick far below a
            // cymbal is clear while one inside a head is not. Both hands are
            // tested against both material sets; a ray that hits nothing is
            // skipped, so the sample counters prove the test ran.
            void Probe(Vector3 p, float radius, ref float min, ref int fails, ref int samples)
            {
                for (var m = 0; m < 2; m++)
                {
                    if (!DrumSurfaceY(a, p, m == 1, out float sy, out int used, out _) || used < 1) continue;
                    samples++;
                    float clear = Mathf.Abs(p.Y - sy) - radius;
                    min = Mathf.Min(min, clear);
                    if (clear < -0.0015f) fails++;
                }
            }
            for (var i = 0; i < 1440; i++)
            {
                Probe(tipL[i], tipRadius, ref minClear, ref penFails, ref tipSamples);
                Probe(tipR[i], tipRadius, ref minClear, ref penFails, ref tipSamples);
                if ((i & 1) != 0) continue;
                for (var side = 0; side < 2; side++)
                {
                    Vector3 g = side == 0 ? gripL[i] : gripR[i];
                    Vector3 tp = side == 0 ? tipL[i] : tipR[i];
                    Vector3 dirShaft = (tp - g).Normalized();
                    // Full stick span, butt to tip, so the swinging butt end is
                    // covered as well as the strike end.
                    for (var k = 0; k <= 8; k++)
                    {
                        float s = -InstrumentPerformance.DrumButtToGrip
                            + (InstrumentPerformance.DrumButtToGrip + InstrumentPerformance.DrumGripToTip) * (k / 8f);
                        Probe(g + dirShaft * s, shaftR, ref minShaft, ref shaftFails, ref shaftSamples);
                    }
                }
            }
            Check($"{label}.no_penetration",
                ks.Valid && tipSamples >= 100 && penFails == 0 && minClear >= -0.0015f,
                $"penFails={penFails} minClear={minClear * 1000f:0.0}mm samples={tipSamples} mesh={ks.Valid}");
            Check($"{label}.shaft_clearance",
                ks.Valid && shaftSamples >= 100 && shaftFails == 0 && minShaft >= -0.0015f,
                $"shaftFails={shaftFails} minShaftClear={minShaft * 1000f:0.0}mm samples={shaftSamples}");
        }

        // ---- drum feet / pedals / knees ----
        // RIGHT foot = kick amplitude, LEFT foot = hi-hat chick amplitude.
        float hhAmp = leftAnkleYMax - leftAnkleYMin;
        float kickAmp = rightAnkleYMax - rightAnkleYMin;
        Check($"{label}.foot_placement",
            footSamples >= 40 && shoeSkin.Valid && boardOk && kickPedalVertsOk
            && rBoardPenMax <= 0.0005f && rBoardGapMax <= 0.0025f
            && lBoardPenMax <= 0.0005f && lBoardGapMax <= 0.0015f
            && rContactOnBoard && lContactOnBoard,
            $"samples={footSamples} boardTop={hhBoardTop:0.0000}/{kickBoardTop:0.0000} "
            + $"hhBoardSoleY=[{rBoardSoleMin:0.0000},{rBoardSoleMax:0.0000}] hhGlobalMin={rGlobalMin:0.0000} hhBoardPen={rBoardPenMax * 1000f:0.00}mm hhGap={rBoardGapMax * 1000f:0.00}mm@{rGapT:0.00} "
            + $"hhContactN>={rContactNMin} span=[{rContactSpanXMin * 1000f:0.0},{rContactSpanZMin * 1000f:0.0}]mm C=({rContactCxMin:0.000}..{rContactCxMax:0.000},{rContactCzMin:0.000}..{rContactCzMax:0.000}) z=[{rContactZMin:0.000},{rContactZMax:0.000}] onBoard={rContactOnBoard} "
            + $"kickBoardSoleY=[{lBoardSoleMin:0.0000},{lBoardSoleMax:0.0000}] kickGlobalMin={lGlobalMin:0.0000} kickBoardPen={lBoardPenMax * 1000f:0.00}mm kickGap={lBoardGapMax * 1000f:0.00}mm@{lGapT:0.00} "
            + $"kickContactN>={lContactNMin} span=[{lContactSpanXMin * 1000f:0.0},{lContactSpanZMin * 1000f:0.0}]mm z=[{lContactZMin:0.000},{lContactZMax:0.000}] onBoard={lContactOnBoard} "
            + $"hhBoardZ=[{hhBoardMin.Z:0.000},{hhBoardMax.Z:0.000}] hhBoardX=[{hhBoardMin.X:0.000},{hhBoardMax.X:0.000}] "
            + $"heelOverhang={rHeelOverhangMax * 1000f:0.0}mm lateralOverhang={rLateralOverhangMax * 1000f:0.0}mm");
        Check($"{label}.foot_clearance",
            footSamples >= 40 && boardOk && plateOk
            && rPlateClearMin >= 0.004f && rFloorClearMin >= 0.005f && rToeMarginMin >= 0.005f,
            $"samples={footSamples} plateClearMin={rPlateClearMin * 1000f:0.0}mm floorClearMin={rFloorClearMin * 1000f:0.0}mm "
            + $"toeMarginMin={rToeMarginMin * 1000f:0.0}mm heelOverhangMax={rHeelOverhangMax * 1000f:0.0}mm lateralOverhangMax={rLateralOverhangMax * 1000f:0.0}mm "
            + $"hhPlateZ=[{hhPlateMin.Z:0.000},{hhPlateMax.Z:0.000}] hhBoardZ=[{hhBoardMin.Z:0.000},{hhBoardMax.Z:0.000}]");
        Check($"{label}.foot_reach",
            drumSk is not null && footSamples >= 40 && ankleTargetErrLMax <= 0.001f && ankleTargetErrRMax <= 0.001f,
            $"maxAnkleTargetErrL={ankleTargetErrLMax * 1000f:0.00}mm maxAnkleTargetErrR={ankleTargetErrRMax * 1000f:0.00}mm samples={footSamples}");
        Check($"{label}.kick_cycle",
            kickNodesOk && batterOk && kickPeakCount >= 20 && kickTroughCount >= 20
            && kickAmp >= 0.004f
            && kickPeakAnkleYMax <= kickTroughAnkleYMin - 0.003f
            && kickPeakPedalTravelMin >= 0.015f && kickTroughPedalTravelMax <= 0.003f
            && kickPedalMinY >= 0.0005f
            && kickPeakBeaterZMin >= batterFaceZ - 0.0012f && kickTroughBeaterZMax <= 0.3645f
            && beaterMaxZ <= batterFaceZ + 0.0005f
            && kickPeakFootRotMin >= 3.0f && kickTroughFootRotMax <= 0.2f,
            $"peaks={kickPeakCount} troughs={kickTroughCount} beaterMaxZ={beaterMaxZ:0.00000} faceZ={batterFaceZ:0.00000} gap={(batterFaceZ - beaterMaxZ) * 1000f:0.00}mm "
            + $"peakBeaterMinZ={kickPeakBeaterZMin:0.00000} troughBeaterMaxZ={kickTroughBeaterZMax:0.00000} "
            + $"pedalTravelPeakMin={kickPeakPedalTravelMin * 1000f:0.00}mm troughMax={kickTroughPedalTravelMax * 1000f:0.00}mm pedalFloorMin={kickPedalMinY * 1000f:0.00}mm "
            + $"rightAnkleY=[{rightAnkleYMin:0.0000},{rightAnkleYMax:0.0000}] amp={kickAmp * 1000f:0.0}mm peakAnkleMax={kickPeakAnkleYMax:0.0000} troughAnkleMin={kickTroughAnkleYMin:0.0000} "
            + $"rightFootRot=[{rightFootRotMin:0.0},{rightFootRotMax:0.0}]deg peakRotMin={kickPeakFootRotMin:0.0} troughRotMax={kickTroughFootRotMax:0.0}");
        Check($"{label}.hat_pressure",
            hhPeakCount >= 10 && hhTroughCount >= 10 && hhMidCount >= 10
            && hhAmp >= 0.004f
            && hhPeakAnkleYMin >= hhTroughAnkleYMax + 0.003f
            && hhPeakFootRotMin >= 2.0f && hhTroughFootRotMax <= 0.2f
            && hhKickPeakAnkleYMax <= hhTroughAnkleYMax + 0.0005f
            && hhMidAnkleYMin >= hhTroughAnkleYMax + 0.0008f,
            $"peaks={hhPeakCount} troughs={hhTroughCount} mid={hhMidCount} leftAnkleY=[{leftAnkleYMin:0.0000},{leftAnkleYMax:0.0000}] amp={hhAmp * 1000f:0.0}mm "
            + $"peakAnkleMin={hhPeakAnkleYMin:0.0000} troughAnkleMax={hhTroughAnkleYMax:0.0000} leftFootRot=[{leftFootRotMin:0.0},{leftFootRotMax:0.0}]deg peakRotMin={hhPeakFootRotMin:0.0} "
            + $"indepKickPeakAnkleMax={hhKickPeakAnkleYMax:0.0000} indepKickTroughAnkleMin={hhMidAnkleYMin:0.0000} "
            + $"hhPress50={InstrumentPerformance.DrumHhPress(0.5f):0.00} hhPress00={InstrumentPerformance.DrumHhPress(0f):0.00} kick50={InstrumentPerformance.DrumKickPress(0.5f):0.00} kick00={InstrumentPerformance.DrumKickPress(0f):0.00}");
        Check($"{label}.leg_clearance",
            legSamples >= 40
            && snareClearMin >= 0.002f && floorTomClearMin >= 0.002f && kickClearMin >= 0.002f
            && kneeSepMin >= DrumLegRadius * 2f + 0.02f && kneeSideMin >= 0.10f,
            $"samples={legSamples} r={DrumLegRadius * 1000f:0.0}mm snare={snareClearMin * 1000f:0.0}mm floorTom={floorTomClearMin * 1000f:0.0}mm kick={kickClearMin * 1000f:0.0}mm "
            + $"kneeSepMin={kneeSepMin * 1000f:0.0}mm kneeGapMin={(kneeSepMin - DrumLegRadius * 2f) * 1000f:0.0}mm kneeSideMin={kneeSideMin * 1000f:0.0}mm "
            + $"kneeL=({kneeMinL.X:0.000},{kneeMinL.Y:0.000},{kneeMinL.Z:0.000}) kneeR=({kneeMinR.X:0.000},{kneeMinR.Y:0.000},{kneeMinR.Z:0.000})");
        await Drop(a);
    }

    private async System.Threading.Tasks.Task CaptureDrumCoverage(CharacterAppearance look)
    {
        var a = await Spawn(look, 4, 0);
        float[] fullKitTimes = { 0f, 0.13f, 0.25f, 0.375f, 0.50f, 0.63f, 1.00f, 1.50f,
            5.50f, 5.63f, 5.75f, 5.81f, 6.00f, 6.13f, 6.25f, 6.875f, 7.00f, 7.25f, 7.875f,
            8.00f, 8.13f, 8.25f, 11.75f, 11.875f, 12.00f };
        string[] fullCams = { "kit_front", "kit_side", "kit_top", "hands_front", "hands_top", "both_hands", "feet_front", "pedal_side", "feet_top" };
        float[] closeTimes = { 0f, 0.13f, 0.25f, 0.50f, 0.63f, 5.63f, 5.75f, 6.00f, 6.75f, 7.25f, 8.00f };
        string[] closeCams = { "hand_L", "hand_R", "grip_L", "grip_R", "hand_L_fill" };
        float sim = 0f;
        foreach (float t in fullKitTimes)
        {
            AdvanceTo(a, sim, t);
            sim = t;
            await CaptureSet(a, t, $"drum_key_{t:0.00}", fullCams);
        }
        await Drop(a);
        a = await Spawn(look, 4, 0);
        sim = 0f;
        foreach (float t in closeTimes)
        {
            AdvanceTo(a, sim, t);
            sim = t;
            await CaptureSet(a, t, $"drum_close_{t:0.00}", closeCams);
        }
        await Drop(a);
        a = await Spawn(look, 4, 0);
        sim = 0f;
        for (var i = 0; i < 8; i++)
        {
            float t = i * 0.25f;
            AdvanceTo(a, sim, t);
            sim = t;
            await CaptureSet(a, t, $"seq_bar_{i:00}", new[] { "kit_front", "hands_front", "hand_L_fill" });
        }
        await Drop(a);
        a = await Spawn(look, 4, 0);
        sim = 0f;
        for (var i = 0; i < 12; i++)
        {
            float t = 5.5f + i * 0.25f;
            AdvanceTo(a, sim, t);
            sim = t;
            await CaptureSet(a, t, $"seq_fill_{i:00}", new[] { "kit_front", "hands_front", "hand_L_fill" });
        }
        await Drop(a);
    }

    // Short 120 Hz filmstrips of the arm around a chosen time: adjacent frames,
    // not just pretty strike poses.
    private async System.Threading.Tasks.Task CaptureArmSequence(CharacterAppearance look, float t0, int count)
    {
        string[] cams = { "arm_front", "arm_L", "elbow_L", "arm_R" };
        var a = await Spawn(look, 4, 0);
        AdvanceTo(a, 0f, t0);
        for (var i = 0; i < count; i++)
        {
            if (i > 0) a.Update(1f / 120f);
            await CaptureSet(a, t0 + i / 120f, $"seq_{t0:0.000}_{i:00}", cams);
        }
        await Drop(a);
    }

    // Every gender/body combination in the outfit that exposed the worst
    // shoulder glitch (index 1), with fixed-camera shoulder/arm frames.
    private async System.Threading.Tasks.Task RunDrumsBodies()
    {
        for (var g = 0; g <= 1; g++)
            for (var b = 0; b <= 2; b++)
            {
                var look = new CharacterAppearance((byte)g, (byte)b, 1, 0, 0, 0, 0, 0);
                await VerifyDrumCycle(look, $"drum.body.g{g}b{b}");
                var a = await Spawn(look, 4, 0);
                AdvanceTo(a, 0f, 0.50f);
                await CaptureSet(a, 0.50f, $"drum_body_g{g}b{b}_t0.50", new[] { "arm_front", "arm_top" });
                AdvanceTo(a, 0.50f, 6.50f);
                await CaptureSet(a, 6.50f, $"drum_body_g{g}b{b}_t6.50", new[] { "arm_front", "arm_top" });
                await Drop(a);
            }
        GD.Print($"MATRIX SUMMARY passed={_checksPassed} failed={_checksFailed}");
        GetTree().Quit(_checksFailed > 0 ? 1 : 0);
    }

    // Every outfit for each gender at one body type, drumming: numeric arm
    // checks plus fixed-camera shoulder/arm frames.
    private async System.Threading.Tasks.Task RunDrumsOutfits()
    {
        float[] times = { 0f, 0.50f, 5.75f, 6.50f, 8.00f };
        string[] cams = { "arm_front", "arm_top", "arm_L" };
        for (var g = 0; g <= 1; g++)
            for (var o = 0; o <= OutfitCatalog.MaxIndex; o++)
            {
                var look = new CharacterAppearance((byte)g, (byte)1, (byte)o, 0, 0, 0, 0, 0);
                await VerifyDrumCycle(look, $"drum.outfit.g{g}o{o}");
                var a = await Spawn(look, 4, 0);
                float sim = 0f;
                foreach (float t in times)
                {
                    AdvanceTo(a, sim, t);
                    sim = t;
                    await CaptureSet(a, t, $"drum_outfit_g{g}o{o}_{t:0.00}", cams);
                }
                await Drop(a);
            }
        GD.Print($"MATRIX SUMMARY passed={_checksPassed} failed={_checksFailed}");
        GetTree().Quit(_checksFailed > 0 ? 1 : 0);
    }

    private async System.Threading.Tasks.Task CaptureArmDiagnostics(CharacterAppearance look)
    {
        float[] times = { 0f, 0.25f, 0.50f, 5.50f, 5.625f, 5.75f, 5.875f, 6.00f, 6.50f, 7.00f, 7.50f, 7.875f, 8.00f };
        string[] cams = { "arm_front", "arm_L", "arm_R", "elbow_L", "elbow_R", "arm_top" };
        var a = await Spawn(look, 4, 0);
        float sim = 0f;
        foreach (float t in times)
        {
            AdvanceTo(a, sim, t);
            sim = t;
            await CaptureSet(a, t, $"arm_{t:0.000}", cams);
        }
        await Drop(a);
    }

    private async System.Threading.Tasks.Task VerifyTempo(CharacterAppearance look)
    {
        foreach (float t in new[] { 0.185f, 0.40f })
        {
            float[]? reference = null;
            float maxDiff = 0f;
            foreach (float bpm in new[] { 120f, 60f, 240f })
            {
                var a = await Spawn(look, 1, 0, bpm);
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
            Check($"tempo.k1t{t:0.000}", maxDiff <= 1e-3f, $"maxTransformDiff={maxDiff:0.000000}");
        }
        await VerifyDrumTempo(look);
    }

    private async System.Threading.Tasks.Task VerifyDrumTempo(CharacterAppearance look)
    {
        var looks = new[]
        {
            (new CharacterAppearance(0, 0, 1, 0, 0, 0, 0, 0), "male_thin"),
            (new CharacterAppearance(0, 1, 1, 0, 0, 0, 0, 0), "male_built"),
            (new CharacterAppearance(0, 2, 1, 0, 0, 0, 0, 0), "male_big"),
            (new CharacterAppearance(1, 0, 1, 0, 0, 0, 0, 0), "female_thin"),
            (look, "female_built"),
            (new CharacterAppearance(1, 2, 1, 0, 0, 0, 0, 0), "female_big"),
        };
        float[] drumTimes = { 0.13f, 0.50f, 5.63f, 5.75f, 6.13f, 8.0f };
        foreach (var (dl, tag) in looks)
        {
            foreach (float t in drumTimes)
            {
                float[]? reference = null;
                float maxDiff = 0f;
                foreach (float bpm in new[] { 120f, 60f, 240f })
                {
                    var a = await Spawn(dl, 4, 0, bpm);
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
                Check($"tempo.{tag}.k4t{t:0.000}", maxDiff <= 1e-3f, $"maxTransformDiff={maxDiff:0.000000}");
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

        // Guitar -> drums, including a fill contact and grip checks.
        a.Perf.SetInstrument(4);
        await WaitFrames(2);
        AdvanceTo(a, 0f, 0.50f);
        DrumSticksRoot(a, out Transform3D sl, out Transform3D sr, out bool visBoth);
        float err = Mathf.Max(StickTip(sl).DistanceTo(InstrumentPerformance.DrumSnareHit),
            StickTip(sr).DistanceTo(InstrumentPerformance.DrumHatHit));
        DGripMeasure gl = MeasureDrumGrip(a, "L"), gr = MeasureDrumGrip(a, "R");
        bool gripOk = gl.Visible && gr.Visible && gl.Finite && gr.Finite
            && gl.Thumb <= 0.026f && gr.Thumb <= 0.026f && gl.OpposeDot <= -0.25f && gr.OpposeDot <= -0.25f;
        bool pickHiddenDrum = PickNode() is not { } pd || !pd.IsVisibleInTree();
        Check("change.to_drums", visBoth && pickHiddenDrum && err <= 0.005f && gripOk,
            $"sticksVisible={visBoth} pickHidden={pickHiddenDrum} err={err * 1000f:0.0}mm gripOk={gripOk}");
        await CaptureSet(a, 0.50f, "change_drum", new[] { "kit_front", "hands_top", "hand_L", "hand_R" });
        AdvanceTo(a, 0.50f, 5.75f);
        DrumSticksRoot(a, out sl, out sr, out visBoth);
        float fillErr = StickTip(sr).DistanceTo(InstrumentPerformance.DrumRackHit);
        Check("change.drum_fill_contact", visBoth && fillErr <= 0.005f, $"rackErr={fillErr * 1000f:0.0}mm");
        await CaptureSet(a, 5.75f, "change_drum_fill", new[] { "kit_front", "hands_front", "hand_L_fill" });

        // Drum reattachment must rebuild the exact same pose as a fresh actor.
        Node3D? ch = FindCharacterRoot(a);
        if (ch is not null)
        {
            a.Perf.AttachCharacter(ch);
            await WaitFrames(2);
            AdvanceTo(a, 0f, 0.50f);
            var freshD = await Spawn(look, 4, 0);
            AdvanceTo(freshD, 0f, 0.50f);
            float diffD = SnapshotDiff(Snapshot(a), Snapshot(freshD));
            bool freshGrip = MeasureDrumGrip(freshD, "L").OpposeDot <= -0.25f && MeasureDrumGrip(freshD, "R").OpposeDot <= -0.25f;
            Check("change.drum_reattach_clean", diffD <= 1e-3f && freshGrip,
                $"maxTransformDiff={diffD:0.000000} freshGrip={freshGrip}");
            await Drop(freshD);
            await CaptureSet(a, 0.50f, "change_drum_reattach", new[] { "kit_front", "hands_front", "hand_L", "hand_R" });
        }
        else Check("change.drum_reattach_clean", false, "character root not found");

        // Drums -> singer.
        a.Perf.SetInstrument(0);
        await WaitFrames(2);
        AdvanceTo(a, 0f, 0.50f);
        bool finiteSinger = AllFinite(Snapshot(a));
        bool noProps = (PickNode() is not { } ps || !ps.IsVisibleInTree()) && (StickNode() is not { } ss || !ss.IsVisibleInTree());
        Check("change.to_singer", finiteSinger && noProps, $"finite={finiteSinger} noProps={noProps}");
        await CaptureSet(a, 0.50f, "change_singer", new[] { "upper" });

        // Singer -> acoustic guitar, then reattach.
        a.Perf.SetInstrument(2);
        await WaitFrames(2);
        AdvanceTo(a, 0f, 0.30f);
        CheckGuitarStatic(a, 2, 0, "change.acoustic", out _);
        await CaptureSet(a, 0.30f, "change_acoustic", new[] { "upper", "hand_L", "hand_R" });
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

        // Acoustic -> bass / keyboard / DJ / drums round-trip.
        foreach (int kind in new[] { 3, 5, 6 })
        {
            a.Perf.SetInstrument(kind);
            await WaitFrames(2);
            AdvanceTo(a, 0f, 0.50f);
            bool fin = AllFinite(Snapshot(a));
            bool hidden = (StickNode() is not { } sn || !sn.IsVisibleInTree());
            Check($"change.to_kind{kind}", fin && hidden, $"finite={fin} sticksHidden={hidden}");
            await CaptureSet(a, 0.50f, $"change_kind{kind}", new[] { "upper", "hand_L", "hand_R" });
        }
        a.Perf.SetInstrument(4);
        await WaitFrames(2);
        AdvanceTo(a, 0f, 0.50f);
        DrumSticksRoot(a, out sl, out sr, out bool visBack);
        float errBack = Mathf.Max(StickTip(sl).DistanceTo(InstrumentPerformance.DrumSnareHit),
            StickTip(sr).DistanceTo(InstrumentPerformance.DrumHatHit));
        bool gripBack = MeasureDrumGrip(a, "L").OpposeDot <= -0.25f && MeasureDrumGrip(a, "R").OpposeDot <= -0.25f;
        Check("change.back_to_drums", visBack && errBack <= 0.005f && gripBack,
            $"sticksVisible={visBack} err={errBack * 1000f:0.0}mm grip={gripBack}");
        await CaptureSet(a, 0.50f, "change_back_drums", new[] { "kit_front", "hands_top", "hand_L", "hand_R" });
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

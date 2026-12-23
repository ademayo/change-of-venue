using System.Collections.Generic;
using Godot;

/// <summary>
/// Recolours the primary body/wrap surfaces of an instrument while leaving
/// hardware, fretboards, heads and keys untouched. Index 0 restores originals.
/// </summary>
public static class InstrumentTint
{
    private const string ShaderPath = "res://assets/shaders/instrument_tint.gdshader";
    private static Shader? CachedShader;

    private static readonly Color[] Tints =
    {
        new("#000000"),
        new("#c97a2b"), // amber
        new("#2f7c77"), // teal
        new("#9b2f2a"), // cherry
        new("#e7dcc3"), // ivory
        new("#2a3040"), // midnight
    };

    public static Color Swatch(int instrument, int index)
    {
        if (index > 0 && index < Tints.Length) return Tints[index];
        return instrument switch
        {
            1 => new Color("#a85a1f"),
            2 => new Color("#d8b27a"),
            3 => new Color("#9a4e1c"),
            4 => new Color("#16565c"),
            5 => new Color("#30333a"),
            6 => new Color("#2f3642"),
            _ => new Color("#6c7074"),
        };
    }

    public static void Apply(Node3D root, int instrument, int colourIndex)
    {
        CachedShader ??= GD.Load<Shader>(ShaderPath);
        var meshes = new List<MeshInstance3D>();
        Collect(root, meshes);
        foreach (MeshInstance3D mi in meshes)
        {
            if (mi.Mesh is null) continue;
            for (var s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                mi.SetSurfaceOverrideMaterial(s, null);
                if (colourIndex <= 0 || colourIndex >= Tints.Length || CachedShader is null) continue;
                if (mi.GetActiveMaterial(s) is not StandardMaterial3D src) continue;
                var name = src.ResourceName ?? "";
                Color tint = Tints[colourIndex];

                if (instrument == 5)
                {
                    if (!name.Contains("KB_shell") && !name.Contains("KB_panel")) continue;
                    var mat = (StandardMaterial3D)src.Duplicate();
                    mat.AlbedoColor = name.Contains("KB_panel") ? tint * 0.72f : tint;
                    mi.SetSurfaceOverrideMaterial(s, mat);
                    continue;
                }
                if (instrument == 6)
                {
                    if (!name.Contains("TT_body") && !name.Contains("TT_panel")) continue;
                    var mat = (StandardMaterial3D)src.Duplicate();
                    mat.AlbedoColor = name.Contains("TT_panel") ? tint * 0.72f : tint;
                    mi.SetSurfaceOverrideMaterial(s, mat);
                    continue;
                }

                var match = instrument switch
                {
                    1 => name == "EG_top" || name == "EG_back",
                    2 => name == "AG_top" || name == "AG_mahogany",
                    3 => name == "BG_body" || name == "BG_back",
                    4 => name == "DR_wrap",
                    _ => false,
                };
                if (!match) continue;

                var sm = new ShaderMaterial { Shader = CachedShader };
                sm.SetShaderParameter("tint", tint);
                sm.SetShaderParameter("roughness_v", src.Roughness);
                sm.SetShaderParameter("metallic_v", src.Metallic);
                var useTex = src.AlbedoTexture is not null;
                if (instrument == 3)
                {
                    // bass body texture is near-black; use flat glossy paint
                    sm.SetShaderParameter("use_tex", false);
                }
                else if (useTex)
                {
                    sm.SetShaderParameter("albedo_tex", src.AlbedoTexture);
                    sm.SetShaderParameter("use_tex", true);
                    switch (instrument)
                    {
                        case 1 when name == "EG_top":
                            sm.SetShaderParameter("luma_base", 0.22f);
                            sm.SetShaderParameter("luma_gain", 1.85f);
                            break;
                        case 1:
                            sm.SetShaderParameter("luma_base", 0.35f);
                            sm.SetShaderParameter("luma_gain", 1.6f);
                            break;
                        case 2 when name == "AG_top":
                            sm.SetShaderParameter("luma_base", 0.15f);
                            sm.SetShaderParameter("luma_gain", 1.65f);
                            break;
                        case 2:
                            sm.SetShaderParameter("luma_base", 0.35f);
                            sm.SetShaderParameter("luma_gain", 1.5f);
                            break;
                        default: // drums wrap
                            sm.SetShaderParameter("luma_base", 0.30f);
                            sm.SetShaderParameter("luma_gain", 2.0f);
                            break;
                    }
                }
                else
                {
                    sm.SetShaderParameter("use_tex", false);
                }
                mi.SetSurfaceOverrideMaterial(s, sm);
            }
        }
    }

    private static void Collect(Node node, List<MeshInstance3D> outList)
    {
        if (node is MeshInstance3D mi) outList.Add(mi);
        foreach (Node child in node.GetChildren()) Collect(child, outList);
    }
}

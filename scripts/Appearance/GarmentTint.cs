using Godot;

/// <summary>
/// Replaces a garment's hue while keeping its texture's weave and pattern as
/// shading. Plain multiply tinting turned coloured textures muddy, so the
/// sweater and dress could never reach the chosen colour.
/// </summary>
public static class GarmentTint
{
    private const string ShaderPath = "res://assets/shaders/garment_tint.gdshader";
    private static Shader? CachedShader;

    public const float TeeInflation = 0.02f;

    public static void Apply(MeshInstance3D mesh, Color tint, Vector2? printLuma = null, float inflation = 0.008f)
    {
        if (mesh.Mesh is null) return;
        CachedShader ??= GD.Load<Shader>(ShaderPath);
        if (CachedShader is null) return;

        for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            Material active = mesh.GetActiveMaterial(i);
            if (active is ShaderMaterial existing && existing.Shader == CachedShader)
            {
                existing.SetShaderParameter("garment_tint", tint);
                existing.SetShaderParameter("inflation", inflation);
                SetPrintRange(existing, printLuma);
                continue;
            }

            var source = active as StandardMaterial3D;
            var material = new ShaderMaterial { Shader = CachedShader };
            if (source?.AlbedoTexture is Texture2D texture)
                material.SetShaderParameter("garment_texture", texture);
            material.SetShaderParameter("garment_tint", tint);
            material.SetShaderParameter("inflation", inflation);
            SetPrintRange(material, printLuma);
            mesh.SetSurfaceOverrideMaterial(i, material);
        }
    }

    private static void SetPrintRange(ShaderMaterial material, Vector2? printLuma)
    {
        material.SetShaderParameter("print_pattern", printLuma.HasValue);
        if (!printLuma.HasValue) return;
        material.SetShaderParameter("luma_min", printLuma.Value.X);
        material.SetShaderParameter("luma_max", printLuma.Value.Y);
    }
}

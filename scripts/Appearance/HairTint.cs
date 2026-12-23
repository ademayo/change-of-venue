using Godot;

/// <summary>
/// Recolours hair by keeping the texture's strand shading and replacing its hue.
/// The shader is only applied to the three hair meshes, so skin and clothes keep
/// their own materials.
/// </summary>
public static class HairTint
{
    private const string ShaderPath = "res://assets/shaders/hair_tint.gdshader";
    private static Shader? CachedShader;

    public static void Apply(MeshInstance3D mesh, int colorIndex)
    {
        if (mesh.Mesh is null) return;
        CachedShader ??= GD.Load<Shader>(ShaderPath);
        if (CachedShader is null) return;

        for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            Material active = mesh.GetActiveMaterial(i);
            if (active is ShaderMaterial existing && existing.Shader == CachedShader)
            {
                existing.SetShaderParameter("hair_tint", HairPalette.At(colorIndex));
                continue;
            }

            var source = active as StandardMaterial3D;
            var material = new ShaderMaterial { Shader = CachedShader };
            if (source?.AlbedoTexture is Texture2D texture)
                material.SetShaderParameter("hair_texture", texture);
            material.SetShaderParameter("hair_tint", HairPalette.At(colorIndex));
            mesh.SetSurfaceOverrideMaterial(i, material);
        }
    }
}

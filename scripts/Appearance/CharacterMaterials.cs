using Godot;

/// <summary>
/// The GLB import marks every surface as alpha-blended, which sorts badly on
/// Firefox. Alpha scissor keeps the cutout textures and removes the blending.
/// </summary>
public static class CharacterMaterials
{
    public static void UseAlphaScissor(MeshInstance3D mesh, float threshold = 0.5f)
    {
        if (mesh.Mesh is null) return;

        for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            if (mesh.GetActiveMaterial(i) is not StandardMaterial3D source) continue;
            var material = (StandardMaterial3D)source.Duplicate();
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = threshold;
            mesh.SetSurfaceOverrideMaterial(i, material);
        }
    }
}

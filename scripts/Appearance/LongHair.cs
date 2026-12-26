using System.Collections.Generic;
using Godot;

/// <summary>
/// Male models ship only three short hair meshes, but they share the female
/// model's skeleton (same bone names and order). The female Long hair mesh
/// (Hair01) can be skinned onto the male skeleton, so the male Long option is
/// that mesh cloned at runtime onto the character's existing hair parent.
/// </summary>
public static class LongHair
{
    public const string NodeName = "HairLong";
    public const int StyleIndex = 3;

    public static MeshInstance3D? AttachMaleLongHair(Node? character, Dictionary<string, MeshInstance3D> meshes, string body)
    {
        if (character is null) return null;
        if (!meshes.TryGetValue("Hair01", out MeshInstance3D? hairRef) || hairRef.GetParent() is not Node parent)
            return null;

        PackedScene? female = GD.Load<PackedScene>($"res://assets/characters/female_{body}.glb");
        if (female is null) return null;

        Node3D donor = female.Instantiate<Node3D>();
        MeshInstance3D? donorHair = FindMesh(donor, "Hair01");
        if (donorHair?.Mesh is null || donorHair.Skin is null)
        {
            donor.Free();
            return null;
        }

        var mesh = new MeshInstance3D
        {
            Name = NodeName,
            Mesh = donorHair.Mesh,
            Skin = donorHair.Skin,
            Skeleton = hairRef.Skeleton,
            Visible = false,
        };
        for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            if (donorHair.GetActiveMaterial(i) is Material mat)
                mesh.SetSurfaceOverrideMaterial(i, mat);
        }
        parent.AddChild(mesh);
        donor.Free();
        return mesh;
    }

    private static MeshInstance3D? FindMesh(Node node, string name)
    {
        if (node is MeshInstance3D mi && mi.Name == name) return mi;
        foreach (Node child in node.GetChildren())
        {
            MeshInstance3D? found = FindMesh(child, name);
            if (found is not null) return found;
        }
        return null;
    }
}

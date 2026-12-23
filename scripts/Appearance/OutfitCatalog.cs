using System;
using Godot;

/// <summary>Shared outfit names, visibility rules and gig-tee prints for wardrobe and stage actors.</summary>
public static class OutfitCatalog
{
    public const int Count = 11;
    public const int MaxIndex = Count - 1;

    public static readonly string[] Male =
    {
        "Casual", "Suit", "Shorts", "Blazer", "Smart", "Trouser",
        "Gig Tee", "Flannel", "Tour Tee", "Tuck Tee", "Jkt + Jeans",
    };

    public static readonly string[] Female =
    {
        "Casual", "Elegant", "Cosy", "Dress", "Blazer", "Skirt",
        "Gig Tee", "Flannel", "Tour Tee", "Dress+Jeans", "Tee Skirt",
    };

    public static readonly string[] SubMale =
    {
        "Tee · Denim", "Tailored", "Summer", "Blazer · Denim", "Blazer · Shorts", "Tee · Trousers",
        "Band tee · Denim", "Plaid shirt · Denim", "Tour tee · Denim", "Tee · Tucked denim", "Blazer · Denim",
    };

    public static readonly string[] SubFemale =
    {
        "Tee · Denim", "Shirt · Skirt", "Knit · Denim", "Dress", "Blazer · Denim", "Knit · Skirt",
        "Band tee · Denim", "Plaid shirt · Denim", "Tour tee · Denim", "Dress · Denim", "Tee · Skirt",
    };

    private static readonly string[] HiddenGarments =
    {
        "Tee", "Jeans", "JeansTucked", "SuitTop", "SuitBottom", "Shoes", "Shorts", "Sweater", "Dress",
    };

    private static readonly string[] TintableMale = { "Tee", "SuitTop", "SuitBottom" };
    private static readonly string[] TintableFemale = { "Tee", "SuitTop", "SuitBottom", "Sweater", "Dress" };

    public static string[] Tintable(int gender) => gender == 0 ? TintableMale : TintableFemale;

    public static string[] Names(int gender) => gender == 0 ? Male : Female;
    public static string[] Subs(int gender) => gender == 0 ? SubMale : SubFemale;

    public static int Clamp(int outfit) => Mathf.Clamp(outfit, 0, MaxIndex);

    public static bool UsesPrintedTee(int outfit) => outfit >= 6 && outfit <= 8;

    // Luminance span of each print texture, used to keep the pattern readable under tint.
    public static Vector2? PrintLumaRange(int outfit) => outfit switch
    {
        6 => new Vector2(0.04f, 0.66f),
        7 => new Vector2(0.06f, 0.36f),
        8 => new Vector2(0.49f, 0.73f),
        _ => null,
    };

    public static void ApplyVisibility(int gender, int outfit, Action<string, bool> setVisible)
    {
        foreach (var m in HiddenGarments) setVisible(m, false);
        outfit = Clamp(outfit);
        if (gender == 0)
        {
            switch (outfit)
            {
                case 0: setVisible("Tee", true); setVisible("Jeans", true); break;
                case 1: setVisible("SuitTop", true); setVisible("SuitBottom", true); break;
                case 2: setVisible("Tee", true); setVisible("Shorts", true); break;
                case 3: setVisible("SuitTop", true); setVisible("JeansTucked", true); break;
                case 4: setVisible("SuitTop", true); setVisible("Shorts", true); break;
                case 5: setVisible("Tee", true); setVisible("SuitBottom", true); break;
                case 6: setVisible("Tee", true); setVisible("Jeans", true); break;
                case 7: setVisible("Tee", true); setVisible("Jeans", true); break;
                case 8: setVisible("Tee", true); setVisible("JeansTucked", true); break;
                case 9: setVisible("Tee", true); setVisible("JeansTucked", true); break;
                default: setVisible("SuitTop", true); setVisible("Jeans", true); break;
            }
        }
        else
        {
            switch (outfit)
            {
                case 0: setVisible("Tee", true); setVisible("Jeans", true); break;
                case 1: setVisible("SuitTop", true); setVisible("SuitBottom", true); break;
                case 2: setVisible("Sweater", true); setVisible("Jeans", true); break;
                case 3: setVisible("Dress", true); break;
                case 4: setVisible("SuitTop", true); setVisible("JeansTucked", true); break;
                case 5: setVisible("Sweater", true); setVisible("SuitBottom", true); break;
                case 6: setVisible("Tee", true); setVisible("JeansTucked", true); break;
                case 7: setVisible("Tee", true); setVisible("Jeans", true); break;
                case 8: setVisible("Tee", true); setVisible("Jeans", true); break;
                case 9: setVisible("Dress", true); setVisible("Jeans", true); break;
                default: setVisible("Tee", true); setVisible("SuitBottom", true); break;
            }
        }
    }

    public static void ResetTee(MeshInstance3D? tee)
    {
        if (tee?.Mesh is null) return;
        for (var i = 0; i < tee.Mesh.GetSurfaceCount(); i++) tee.SetSurfaceOverrideMaterial(i, null);
    }

    public static void ApplyTeePrint(MeshInstance3D? tee, int outfit)
    {
        if (!UsesPrintedTee(outfit) || tee?.Mesh is null) return;
        var file = outfit == 6 ? "tee_band.png" : outfit == 7 ? "tee_flannel.png" : "tee_tour.png";
        Texture2D? tex = GD.Load<Texture2D>($"res://assets/characters/garments/{file}");
        if (tex is null) return;
        for (var i = 0; i < tee.Mesh.GetSurfaceCount(); i++)
        {
            var mat = new StandardMaterial3D
            {
                AlbedoTexture = tex,
                Roughness = 0.85f,
                Metallic = 0f,
                MetallicSpecular = 0.3f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
            };
            tee.SetSurfaceOverrideMaterial(i, mat);
        }
    }
}

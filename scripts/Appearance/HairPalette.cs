using Godot;

/// <summary>Hair colour swatches shared by the creator, practice match and online stage.</summary>
public static class HairPalette
{
    public static readonly string[] Names = { "Black", "Brown", "Auburn", "Blonde", "Silver", "Teal" };

    public static readonly Color[] Colors =
    {
        new("#17120f"), new("#4a2f1f"), new("#8f3d22"),
        new("#d9b877"), new("#cfccc4"), new("#2e6f6c"),
    };

    public static Color At(int index) => Colors[Mathf.Clamp(index, 0, Colors.Length - 1)];
}

using Godot;

/// <summary>Drives the baked facial blend shapes from the appearance sliders.</summary>
public static class FaceMorph
{
    private static readonly (string Positive, string Negative)[] Pairs =
    {
        ("JawWide", "JawNarrow"),
        ("ChinLong", "ChinShort"),
        ("CheeksFull", "CheeksLean"),
        ("NoseWide", "NoseNarrow"),
        ("NoseLong", "NoseShort"),
        ("LipsFull", "LipsThin"),
    };

    public static void Apply(MeshInstance3D body, CharacterAppearance look) =>
        Apply(body, look.Jaw, look.Chin, look.Cheeks, look.NoseWidth, look.NoseLength, look.Lips);

    public static void Apply(MeshInstance3D body, int jaw, int chin, int cheeks, int noseWidth, int noseLength, int lips)
    {
        if (body.Mesh is null) return;
        var values = new[] { jaw, chin, cheeks, noseWidth, noseLength, lips };
        for (var i = 0; i < Pairs.Length; i++)
        {
            var v = Mathf.Clamp(values[i], 0, CharacterAppearance.FaceSteps - 1);
            var centre = CharacterAppearance.FaceNeutral;
            var positive = v > centre ? (v - centre) / (float)(CharacterAppearance.FaceSteps - 1 - centre) : 0f;
            var negative = v < centre ? (centre - v) / (float)centre : 0f;
            Set(body, Pairs[i].Positive, positive);
            Set(body, Pairs[i].Negative, negative);
        }
    }

    private static void Set(MeshInstance3D body, string shape, float weight)
    {
        var index = body.FindBlendShapeByName(shape);
        if (index >= 0) body.SetBlendShapeValue(index, weight);
    }
}

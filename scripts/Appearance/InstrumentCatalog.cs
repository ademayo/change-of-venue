using System;
using Godot;

/// <summary>Guitar and bass body-style names and model files shared by the wardrobe and stage.</summary>
public static class InstrumentCatalog
{
    public static readonly string[] GuitarNames = { "Double Cut", "Slab", "Carved", "Reverse", "Arrow", "Wedge", "Semi-Hollow" };
    private static readonly string[] GuitarFiles =
    {
        "ElectricGuitar", "ElectricGuitarSlab", "ElectricGuitarCarved", "ElectricGuitarReverse",
        "ElectricGuitarArrow", "ElectricGuitarWedge", "ElectricGuitarSemiHollow",
    };

    public static readonly string[] BassNames = { "Split", "Offset", "Reverse", "Wedge", "Compact", "Semi-Hollow" };
    private static readonly string[] BassFiles =
    {
        "ElectricBass", "ElectricBassOffset", "ElectricBassReverse", "ElectricBassWedge",
        "ElectricBassCompact", "ElectricBassSemiHollow",
    };

    public static string[] Names(int instrument) => instrument == 1 ? GuitarNames : instrument == 3 ? BassNames : Array.Empty<string>();

    public static int Count(int instrument) => instrument == 1 ? GuitarNames.Length : instrument == 3 ? BassNames.Length : 1;

    public static int Clamp(int instrument, int style) => Mathf.Clamp(style, 0, Count(instrument) - 1);

    public static string FileFor(int instrument, int style) =>
        instrument == 1 ? GuitarFiles[Clamp(instrument, style)] :
        instrument == 3 ? BassFiles[Clamp(instrument, style)] : "";

    public static string NameFor(int instrument, int style)
    {
        var names = Names(instrument);
        return names.Length == 0 ? "" : names[Clamp(instrument, style)];
    }
}

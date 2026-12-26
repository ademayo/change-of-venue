public readonly record struct CharacterAppearance(
    byte Gender,
    byte Body,
    byte Outfit,
    byte Hair,
    byte HairColor,
    byte Skin,
    byte ColourIndex,
    byte Accessory,
    byte Jaw,
    byte Chin,
    byte Cheeks,
    byte NoseWidth,
    byte NoseLength,
    byte Lips)
{
    public const int PaletteSize = 10;
    public const int HairColorCount = 6;
    public const int SkinCount = 4;
    public const int FaceFeatureCount = 6;
    public const int FaceSteps = 9;
    public const int FaceNeutral = 4;

    public CharacterAppearance(byte gender, byte body, byte outfit, byte hair, byte hairColor, byte skin, byte colourIndex, byte accessory)
        : this(gender, body, outfit, hair, hairColor, skin, colourIndex, accessory,
            FaceNeutral, FaceNeutral, FaceNeutral, FaceNeutral, FaceNeutral, FaceNeutral)
    {
    }

    public bool IsValid =>
        Gender <= 1 &&
        Body <= 2 &&
        Outfit <= 10 &&
        Hair <= 3 &&
        HairColor < HairColorCount &&
        Skin < SkinCount &&
        ColourIndex < PaletteSize &&
        Accessory <= 3 &&
        Jaw < FaceSteps &&
        Chin < FaceSteps &&
        Cheeks < FaceSteps &&
        NoseWidth < FaceSteps &&
        NoseLength < FaceSteps &&
        Lips < FaceSteps;
}

using Godot;

public sealed class PlayerIdentity
{
    private const string Path = "user://character.cfg";

    public string Name = "Player 1";
    public CharacterAppearance Appearance = new(0, 0, 1, 0, 0, 0, 0, 0);

    public static PlayerIdentity Load()
    {
        var identity = new PlayerIdentity();
        var config = new ConfigFile();
        if (config.Load(Path) != Error.Ok) return identity;

        identity.Name = config.GetValue("character", "name", "Player 1").AsString();
        // v1 skin order was fair, medium, dark, olive; v2 is lightest to darkest: fair, olive, medium, dark.
        var version = config.GetValue("character", "version", 1).AsInt32();
        var skin = config.GetValue("character", "skin", 0).AsInt32();
        if (version < 2)
            skin = skin switch { 1 => 2, 2 => 3, 3 => 1, _ => 0 };
        identity.Appearance = new CharacterAppearance(
            (byte)config.GetValue("character", "gender", 0).AsInt32(),
            (byte)config.GetValue("character", "body", 0).AsInt32(),
            (byte)config.GetValue("character", "outfit", 1).AsInt32(),
            (byte)config.GetValue("character", "hair", 0).AsInt32(),
            (byte)config.GetValue("character", "hair_color", 0).AsInt32(),
            (byte)skin,
            (byte)config.GetValue("character", "colour", 0).AsInt32(),
            (byte)config.GetValue("character", "accessory", 0).AsInt32(),
            (byte)config.GetValue("character", "jaw", CharacterAppearance.FaceNeutral).AsInt32(),
            (byte)config.GetValue("character", "chin", CharacterAppearance.FaceNeutral).AsInt32(),
            (byte)config.GetValue("character", "cheeks", CharacterAppearance.FaceNeutral).AsInt32(),
            (byte)config.GetValue("character", "nose_width", CharacterAppearance.FaceNeutral).AsInt32(),
            (byte)config.GetValue("character", "nose_length", CharacterAppearance.FaceNeutral).AsInt32(),
            (byte)config.GetValue("character", "lips", CharacterAppearance.FaceNeutral).AsInt32());

        if (!identity.Appearance.IsValid) identity.Appearance = new(0, 0, 1, 0, 0, 0, 0, 0);
        return identity;
    }

    public void Save()
    {
        var config = new ConfigFile();
        config.SetValue("character", "version", 2);
        config.SetValue("character", "name", Name);
        config.SetValue("character", "gender", Appearance.Gender);
        config.SetValue("character", "body", Appearance.Body);
        config.SetValue("character", "outfit", Appearance.Outfit);
        config.SetValue("character", "hair", Appearance.Hair);
        config.SetValue("character", "hair_color", Appearance.HairColor);
        config.SetValue("character", "skin", Appearance.Skin);
        config.SetValue("character", "colour", Appearance.ColourIndex);
        config.SetValue("character", "accessory", Appearance.Accessory);
        config.SetValue("character", "jaw", Appearance.Jaw);
        config.SetValue("character", "chin", Appearance.Chin);
        config.SetValue("character", "cheeks", Appearance.Cheeks);
        config.SetValue("character", "nose_width", Appearance.NoseWidth);
        config.SetValue("character", "nose_length", Appearance.NoseLength);
        config.SetValue("character", "lips", Appearance.Lips);
        Error error = config.Save(Path);
        if (error != Error.Ok) GD.PushWarning($"Could not save character: {error}");
    }
}

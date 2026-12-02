using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PadGlow;

internal sealed record DefaultProfile(LightEffect Effect, string Colour, double Brightness, double CycleTime)
{
    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter<LightEffect>(allowIntegerValues: false) }
    };

    public static string UserPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PadGlow", "default-profile.json");

    public static DefaultProfile? Load(string path)
    {
        try
        {
            var profile = JsonSerializer.Deserialize<DefaultProfile>(File.ReadAllText(path), Format);
            return profile is not null && profile.Colour is not null && Rgb.TryParse(profile.Colour, out _)
                && profile.Brightness is >= 0 and <= 100 && profile.CycleTime is >= 1 and <= 15
                ? profile : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, Format));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using KbmToDs4.Core;

namespace KbmToDs4.Config;

public sealed class ConfigManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public ConfigManager()
    {
        ProfilesDir = Path.Combine(AppContext.BaseDirectory, "profiles");
        Directory.CreateDirectory(ProfilesDir);
    }

    public string ProfilesDir { get; }

    public string LastProfilePath => Path.Combine(ProfilesDir, "ultimo_perfil.json");

    public Profile LoadLastOrDefault()
    {
        try
        {
            if (File.Exists(LastProfilePath)) return Load(LastProfilePath);
        }
        catch
        {
            // perfil corrompido: volta ao padrão sem derrubar o app
        }
        return Profile.CreateDefault();
    }

    public Profile Load(string path)
    {
        string json = File.ReadAllText(path);
        var profile = JsonSerializer.Deserialize<Profile>(json, JsonOptions)
                      ?? throw new InvalidDataException("Profile file is empty.");
        if (profile.Version < 2)
        {
            // v1.0.0 saved the US apostrophe key as the default, which is another key on ABNT2.
            if (profile.ToggleVk == 0xDE) profile.ToggleVk = KeyboardLayout.ApostropheVk;
            profile.Version = 2;
        }
        return profile;
    }

    /// <summary>Escrita atômica (arquivo temporário + move).</summary>
    public void Save(string path, Profile profile)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(profile, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    public void SaveLast(Profile profile) => Save(LastProfilePath, profile);
}

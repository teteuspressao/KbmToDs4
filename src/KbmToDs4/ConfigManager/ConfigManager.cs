using System.Text.Json;
using System.Text.Json.Serialization;
using KbmToDs4.Core;

namespace KbmToDs4.Config;

public readonly record struct ProfileEntry(string Path, string FileName, Profile Profile, bool IsDefault);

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
        EnsureDefaultProfile();
    }

    public string ProfilesDir { get; }

    public string LastProfilePath => Path.Combine(ProfilesDir, "ultimo_perfil.json");

    public string DefaultProfilePath => Path.Combine(ProfilesDir, "perfil_perfeito_padrao.json");

    public void EnsureDefaultProfile()
    {
        try
        {
            if (!File.Exists(DefaultProfilePath))
                Save(DefaultProfilePath, Profile.CreateDefault());
        }
        catch
        {
            // não impede a inicialização se a pasta estiver protegida
        }
    }

    public Profile LoadLastOrDefault()
    {
        try
        {
            if (File.Exists(LastProfilePath)) return Load(LastProfilePath);
        }
        catch
        {
            // perfil corrompido: cai no perfil padrão
        }
        return LoadDefaultOrBuiltIn();
    }

    public Profile LoadDefaultOrBuiltIn()
    {
        try
        {
            if (File.Exists(DefaultProfilePath)) return Load(DefaultProfilePath);
        }
        catch
        {
            // arquivo padrão corrompido: recria a partir do embutido
        }
        return Profile.CreateDefault();
    }

    public List<ProfileEntry> ListProfiles()
    {
        var list = new List<ProfileEntry>();
        EnsureDefaultProfile();
        if (!Directory.Exists(ProfilesDir)) return list;

        foreach (string file in Directory.GetFiles(ProfilesDir, "*.json"))
        {
            string name = Path.GetFileName(file);
            if (string.Equals(name, "ultimo_perfil.json", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var p = Load(file);
                bool isDef = string.Equals(file, DefaultProfilePath, StringComparison.OrdinalIgnoreCase);
                list.Add(new ProfileEntry(file, name, p, isDef));
            }
            catch
            {
                // ignora JSON inválido na listagem
            }
        }

        list.Sort((a, b) =>
        {
            if (a.IsDefault != b.IsDefault) return a.IsDefault ? -1 : 1;
            return StringComparer.OrdinalIgnoreCase.Compare(a.Profile.Name, b.Profile.Name);
        });
        return list;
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
        if (profile.Name == "Perfil Perfeito (Padrão)") profile.Name = "Perfect Profile (Default)"; // name used by v2.0.0
        if (profile.Version < 3)
        {
            profile.OverflowCarryMs = 0;
            profile.SubLsbPrecision = true;
            profile.Version = 3;
        }
        // Evita perfis quebrados (Speed for 100% = 0 ou Exponent = 0 travam o analógico em 100%).
        if (profile.FullScaleSpeed < 200) profile.FullScaleSpeed = 3000;
        if (profile.CurveExponent < 0.1) profile.CurveExponent = 1.0;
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

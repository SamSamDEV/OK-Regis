using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OkRegis.Core.Settings;

/// <summary>Lit et écrit les réglages dans un fichier JSON.</summary>
public class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // garde les accents lisibles
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    public SettingsStore(string path) => _path = path;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OK-Regis", "settings.json");

    /// <summary>Charge les réglages. Fichier absent ou abîmé → réglages par défaut.</summary>
    public AppSettings Load()
    {
        if (!File.Exists(_path)) return new AppSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Options) ?? new AppSettings();
            // Les anciennes versions enregistraient les phrases françaises par défaut : on les oublie pour que la langue choisie s'applique.
            foreach (var language in Enum.GetValues<Language>())
                if (IsExactlyDefaults(settings.Responses, Languages.LanguagePack.For(language))) { settings.Responses = new(); break; }
            Migrate(settings);
            return settings;
        }
        catch (JsonException)
        {
            File.Move(_path, _path + ".bad", overwrite: true); // on garde le fichier abîmé
            return new AppSettings();
        }
    }

    /// <summary>Le numéro de version actuel du format des réglages.</summary>
    public const int CurrentVersion = 1;

    // Version 1 : le seuil de confiance par défaut passe de 0,6 à 0,75. On migre UNE seule fois : ensuite un choix
    // volontaire de 0,6 est respecté (c'est la version enregistrée qui fait la différence, pas la valeur).
    private static void Migrate(AppSettings settings)
    {
        if ((settings.SettingsVersion ?? 0) >= 1) return;
        if (Math.Abs(settings.MinConfidence - 0.6) < 1e-9) settings.MinConfidence = 0.75;
        settings.SettingsVersion = 1;
    }

    private static bool IsExactlyDefaults(Dictionary<string, List<string>>? responses, Languages.LanguagePack pack) =>
        responses is { Count: > 0 } && responses.Count == pack.DefaultResponses.Count
        && pack.DefaultResponses.All(d => responses.TryGetValue(d.Key, out var list) && list.SequenceEqual(d.Value));

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        settings.SettingsVersion = CurrentVersion;
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, Options));
    }
}

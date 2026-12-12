using OkRegis.Core.Settings;

namespace OkRegis.Tests;

/// <summary>Le seuil de confiance passe de 0,6 à 0,75 : on migre les anciens réglages une seule fois.</summary>
public class SettingsMigrationTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "okregis-mig-" + Guid.NewGuid() + ".json");
    public void Dispose() { if (File.Exists(_path)) File.Delete(_path); }

    private AppSettings LoadJson(string json)
    {
        File.WriteAllText(_path, json);
        return new SettingsStore(_path).Load();
    }

    [Fact]
    public void Un_ancien_reglage_reste_a_06_passe_a_075()
        => Assert.Equal(0.75, LoadJson("{ \"MinConfidence\": 0.6, \"FirstRunDone\": true }").MinConfidence);

    [Fact]
    public void Un_seuil_choisi_a_la_main_n_est_pas_touche()
        => Assert.Equal(0.7, LoadJson("{ \"MinConfidence\": 0.7 }").MinConfidence);

    [Fact]
    public void Apres_la_migration_un_choix_volontaire_de_06_est_respecte()
    {
        var store = new SettingsStore(_path);
        var s = LoadJson("{ \"MinConfidence\": 0.6 }");   // migré : 0,75
        s.MinConfidence = 0.6;                            // l'utilisateur choisit 0,6 exprès
        store.Save(s);
        Assert.Equal(0.6, store.Load().MinConfidence);    // pas de seconde migration
    }

    [Fact]
    public void Un_fichier_deja_a_jour_garde_06_si_c_est_une_vraie_valeur()
        => Assert.Equal(0.6, LoadJson("{ \"MinConfidence\": 0.6, \"SettingsVersion\": 1 }").MinConfidence);

    [Fact]
    public void Sans_fichier_les_valeurs_par_defaut_sont_les_nouvelles()
    {
        var s = new SettingsStore(_path).Load();
        Assert.Equal(0.75, s.MinConfidence);
    }

    [Fact]
    public void L_enregistrement_note_la_version_des_reglages()
    {
        var store = new SettingsStore(_path);
        store.Save(new AppSettings());
        Assert.Contains("\"SettingsVersion\": 1", File.ReadAllText(_path));
    }
}

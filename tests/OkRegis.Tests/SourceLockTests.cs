using OkRegis.Core.Commands;
using OkRegis.Core.Languages;
using OkRegis.Core.Orchestration;
using OkRegis.Core.Settings;

namespace OkRegis.Tests;

/// <summary>Le verrou d'une source (par scène + source) : réglages, refus du masquage par Régis, garde anti-boucle.</summary>
public class SourceLockTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "okregis-lock-" + Guid.NewGuid() + ".json");
    public void Dispose() { if (File.Exists(_path)) File.Delete(_path); }

    private static readonly ObsSnapshot Snap = new(new[] { "LoL", "CS2" }, "LoL", new[] { "AFK", "Chat" }, new[] { "Spotify" });

    // ---- réglages ----

    [Fact]
    public void Verrouiller_puis_deverrouiller()
    {
        var s = new AppSettings();
        Assert.False(s.IsLocked("LoL", "AFK"));
        s.SetLocked("LoL", "AFK", true);
        Assert.True(s.IsLocked("LoL", "AFK"));
        s.SetLocked("LoL", "AFK", false);
        Assert.False(s.IsLocked("LoL", "AFK"));
        Assert.False(s.HasLocks);
    }

    [Fact]
    public void Le_verrou_est_par_scene_et_par_source()
    {
        var s = new AppSettings();
        s.SetLocked("LoL", "AFK", true);
        Assert.False(s.IsLocked("CS2", "AFK"));   // même source, autre scène
        Assert.False(s.IsLocked("LoL", "Chat"));  // même scène, autre source
        Assert.True(s.HasLocks);
    }

    [Fact]
    public void Verrouiller_deux_fois_ne_cree_pas_de_doublon()
    {
        var s = new AppSettings();
        s.SetLocked("LoL", "AFK", true); s.SetLocked("LoL", "AFK", true);
        Assert.Single(s.AllLocks());
    }

    [Fact]
    public void Les_verrous_survivent_a_l_enregistrement()
    {
        var store = new SettingsStore(_path);
        var s = new AppSettings();
        s.SetLocked("LoL", "AFK", true); s.SetLocked("CS2", "Webcam", true);
        store.Save(s);
        var loaded = store.Load();
        Assert.True(loaded.IsLocked("LoL", "AFK"));
        Assert.True(loaded.IsLocked("CS2", "Webcam"));
        Assert.False(loaded.IsLocked("LoL", "Webcam"));
    }

    [Fact]
    public void Un_ancien_fichier_sans_verrous_se_charge()
    {
        File.WriteAllText(_path, "{ \"FirstRunDone\": true }");
        Assert.False(new SettingsStore(_path).Load().HasLocks);
    }

    // ---- refus du masquage ----

    [Fact]
    public async Task Regis_refuse_de_masquer_une_source_verrouillee()
    {
        var obs = new FakeObsClient();
        var s = new AppSettings();
        s.SetLocked("LoL", "AFK", true);
        var r = await new CommandExecutor(obs, s).ExecuteAsync(new Command(CommandKind.HideSource, "AFK"), Snap);
        Assert.False(r.Success);
        Assert.Equal("locked", r.ActionKey);
        Assert.Equal("AFK", r.Name);
        Assert.Empty(obs.Calls);                 // OBS n'est même pas sollicité
    }

    [Fact]
    public async Task Une_source_verrouillee_peut_toujours_etre_affichee()
    {
        var obs = new FakeObsClient();
        var s = new AppSettings();
        s.SetLocked("LoL", "AFK", true);
        var r = await new CommandExecutor(obs, s).ExecuteAsync(new Command(CommandKind.ShowSource, "AFK"), Snap);
        Assert.True(r.Success);
        Assert.Contains("visible LoL/AFK=True", obs.Calls);
    }

    [Fact]
    public async Task Une_source_non_verrouillee_se_masque_normalement()
    {
        var obs = new FakeObsClient();
        var s = new AppSettings();
        s.SetLocked("LoL", "AFK", true);
        var r = await new CommandExecutor(obs, s).ExecuteAsync(new Command(CommandKind.HideSource, "Chat"), Snap);
        Assert.True(r.Success);
        Assert.Contains("visible LoL/Chat=False", obs.Calls);
    }

    [Fact]
    public async Task Le_verrou_d_une_autre_scene_ne_bloque_pas_la_scene_affichee()
    {
        var obs = new FakeObsClient();
        var s = new AppSettings();
        s.SetLocked("CS2", "AFK", true);          // verrouillée dans CS2, pas dans LoL (la scène affichée)
        var r = await new CommandExecutor(obs, s).ExecuteAsync(new Command(CommandKind.HideSource, "AFK"), Snap);
        Assert.True(r.Success);
    }

    // ---- réponses vocales ----

    [Theory]
    [InlineData(Language.French)]
    [InlineData(Language.English)]
    [InlineData(Language.Spanish)]
    public void Chaque_langue_a_une_reponse_de_refus_qui_nomme_la_source(Language language)
    {
        var s = new AppSettings { Language = language };
        var phrase = new ResponsePicker(s).Pick("locked", "AFK");
        Assert.Contains("AFK", phrase);
        Assert.DoesNotContain("{", phrase);
    }

    // ---- garde anti-boucle ----

    [Fact]
    public void La_garde_laisse_passer_quelques_reaffichages_puis_se_suspend()
    {
        var guard = new ReshowGuard(maxPerWindow: 3, window: TimeSpan.FromSeconds(5), suspension: TimeSpan.FromSeconds(30));
        var t = new DateTime(2026, 12, 13, 12, 0, 0);
        Assert.Equal(ReshowDecision.Allow, guard.Check("LoL/AFK", t));
        Assert.Equal(ReshowDecision.Allow, guard.Check("LoL/AFK", t.AddMilliseconds(100)));
        Assert.Equal(ReshowDecision.Allow, guard.Check("LoL/AFK", t.AddMilliseconds(200)));
        Assert.Equal(ReshowDecision.Suspend, guard.Check("LoL/AFK", t.AddMilliseconds(300)));   // 4e en 5 s : boucle
        Assert.Equal(ReshowDecision.Ignore, guard.Check("LoL/AFK", t.AddSeconds(2)));           // déjà suspendue : silence
    }

    [Fact]
    public void La_surveillance_reprend_apres_la_suspension()
    {
        var guard = new ReshowGuard(2, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30));
        var t = new DateTime(2026, 12, 13, 12, 0, 0);
        guard.Check("k", t); guard.Check("k", t); Assert.Equal(ReshowDecision.Suspend, guard.Check("k", t));
        Assert.Equal(ReshowDecision.Allow, guard.Check("k", t.AddSeconds(31)));
    }

    [Fact]
    public void Des_reaffichages_espaces_ne_sont_jamais_une_boucle()
    {
        var guard = new ReshowGuard(3, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30));
        var t = new DateTime(2026, 12, 13, 12, 0, 0);
        for (var i = 0; i < 20; i++) Assert.Equal(ReshowDecision.Allow, guard.Check("k", t.AddSeconds(i * 10)));
    }

    [Fact]
    public void Chaque_source_a_sa_propre_garde()
    {
        var guard = new ReshowGuard(1, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30));
        var t = DateTime.UtcNow;
        guard.Check("a", t);
        Assert.Equal(ReshowDecision.Suspend, guard.Check("a", t));
        Assert.Equal(ReshowDecision.Allow, guard.Check("b", t));
    }
}

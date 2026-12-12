using OkRegis.Core.Commands;
using OkRegis.Core.Orchestration;
using OkRegis.Core.Settings;
using OkRegis.Core.Text;

namespace OkRegis.Tests;

/// <summary>Le verrou vu de l'orchestrateur : refus vocal, réaffichage aussitôt, seulement pendant l'écoute.</summary>
public class OrchestratorLockTests
{
    private readonly FakeObsClient _obs = new();
    private readonly FakeMic _mic = new();
    private readonly FakeResponder _voice = new();
    private readonly FakeWatcher _watcher = new();
    private readonly AppSettings _settings = new();
    private readonly Orchestrator _o;

    public OrchestratorLockTests()
    {
        _obs.Snapshot = new ObsSnapshot(
            new[] { "LoL", "CS2" }, "LoL", new[] { "AFK", "Chat", "Group1" }, new[] { "Spotify" },
            new Dictionary<string, IReadOnlyList<string>> { ["LoL"] = new[] { "AFK", "Chat", "Group1", "Webcam" }, ["CS2"] = new[] { "AFK" } });
        _voice.Mic = _mic;
        var vocab = new Vocabulary(new[] { "régis", "ok", "hey", "mets", "lol", "afk", "cache", "affiche", "chat" });
        _o = new Orchestrator(_settings, _obs, _mic, _voice, _watcher, vocab, new PlainProtector()) { RetryDelay = TimeSpan.Zero };
        _o.Start();
    }

    private void Listen() => _watcher.RaiseStarted();

    // ---- refus vocal ----

    [Fact]
    public void La_voix_ne_peut_pas_masquer_une_source_verrouillee_et_le_dit()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        _obs.Calls.Clear();   // la connexion a déjà affiché la source verrouillée : on repart d'une liste vide
        _mic.Say("ok régis cache afk", 0.95);
        Assert.DoesNotContain(_obs.Calls, c => c.StartsWith("visible"));
        Assert.Single(_voice.Said);
        Assert.Contains("AFK", _voice.Said[0]);                 // la réponse nomme la source
        var line = _o.History.Last();
        Assert.False(line.Success);
        Assert.Contains("afk", line.Heard);
    }

    // ---- réaffichage ----

    [Fact]
    public void Une_source_verrouillee_masquee_ailleurs_est_reaffichee_aussitot()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        _obs.Calls.Clear();
        _obs.RaiseVisibility("LoL", "AFK", false);               // un clic dans OBS, un raccourci, un plugin…
        Assert.Contains("visible LoL/AFK=True", _obs.Calls);
        Assert.Contains(_o.History, h => h.Result.Contains("AFK") && h.Success);
    }

    [Fact]
    public void Une_source_non_verrouillee_masquee_est_laissee_tranquille()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        _obs.Calls.Clear();
        _obs.RaiseVisibility("LoL", "Chat", false);
        Assert.Empty(_obs.Calls);
    }

    [Fact]
    public void Une_source_qui_devient_visible_ne_declenche_rien()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        _obs.Calls.Clear();
        _obs.RaiseVisibility("LoL", "AFK", true);
        Assert.Empty(_obs.Calls);
    }

    [Fact]
    public void Le_verrou_est_propre_a_la_scene()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        _obs.Calls.Clear();
        _obs.RaiseVisibility("CS2", "AFK", false);               // la même source dans une scène non verrouillée
        Assert.Empty(_obs.Calls);
    }

    [Fact]
    public void Une_source_dans_un_groupe_est_reaffichee_dans_son_groupe()
    {
        _settings.SetLocked("LoL", "Webcam", true);              // verrouillée dans la scène LoL
        Listen();
        _obs.Calls.Clear();
        _obs.RaiseVisibility("Group1", "Webcam", false);         // OBS annonce le GROUPE comme conteneur
        // la scène LoL contient « Group1 » : la source de ce groupe est bien celle qu'on a verrouillée
        Assert.Contains("visible Group1/Webcam=True", _obs.Calls);
    }

    // ---- seulement pendant l'écoute ----

    [Fact]
    public void En_pause_la_surveillance_est_coupee()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        _o.Pause();
        Assert.False(_obs.WatchVisibility);
        _obs.Calls.Clear();
        _obs.RaiseVisibility("LoL", "AFK", false);
        Assert.Empty(_obs.Calls);
    }

    [Fact]
    public void Sans_verrou_on_n_ecoute_meme_pas_la_visibilite()
    {
        Listen();
        Assert.False(_obs.WatchVisibility);                       // zéro travail pour rien
    }

    [Fact]
    public void Avec_un_verrou_et_a_l_ecoute_la_surveillance_est_active()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        Assert.True(_obs.WatchVisibility);
    }

    [Fact]
    public void A_la_reprise_les_sources_verrouillees_masquees_entre_temps_reviennent()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        _o.Pause();
        _obs.Calls.Clear();
        _o.Resume();
        Assert.Contains("visible LoL/AFK=True", _obs.Calls);
        Assert.True(_obs.WatchVisibility);
    }

    [Fact]
    public void A_la_connexion_aussi_les_verrous_sont_appliques()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        Assert.Contains("visible LoL/AFK=True", _obs.Calls);
    }

    // ---- poser / retirer un verrou ----

    [Fact]
    public async Task Verrouiller_une_source_l_affiche_et_active_la_surveillance()
    {
        Listen();
        await _o.SetSourceLockAsync("LoL", "AFK", true);
        Assert.True(_settings.IsLocked("LoL", "AFK"));
        Assert.Contains("visible LoL/AFK=True", _obs.Calls);     // même si elle était masquée
        Assert.True(_obs.WatchVisibility);
    }

    [Fact]
    public async Task Deverrouiller_n_affiche_rien_et_coupe_la_surveillance_s_il_n_y_a_plus_de_verrou()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        _obs.Calls.Clear();
        await _o.SetSourceLockAsync("LoL", "AFK", false);
        Assert.False(_settings.IsLocked("LoL", "AFK"));
        Assert.Empty(_obs.Calls);
        Assert.False(_obs.WatchVisibility);
    }

    // ---- boucle ----

    [Fact]
    public void Une_boucle_de_masquage_est_coupee_et_signalee_une_fois()
    {
        _settings.SetLocked("LoL", "AFK", true);
        Listen();
        _obs.Calls.Clear();
        for (var i = 0; i < 20; i++) _obs.RaiseVisibility("LoL", "AFK", false);   // un plugin qui la remasque sans cesse
        Assert.InRange(_obs.Calls.Count(c => c == "visible LoL/AFK=True"), 1, 6);
        Assert.Equal(1, _o.History.Count(h => h.Result.Contains("boucle") || h.Result.Contains("loop") || h.Result.Contains("bucle")));
    }
}

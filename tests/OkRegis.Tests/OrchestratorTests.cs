using OkRegis.Core.Orchestration;
using OkRegis.Core.Settings;
using OkRegis.Core.Text;

namespace OkRegis.Tests;

public class OrchestratorTests
{
    private readonly FakeObsClient _obs = new();
    private readonly FakeMic _mic = new();
    private readonly FakeResponder _voice = new();
    private readonly FakeWatcher _watcher = new();
    private readonly AppSettings _settings = new();
    private readonly Orchestrator _o;

    public OrchestratorTests()
    {
        _voice.Mic = _mic;
        var vocab = new Vocabulary(new[] { "régis", "bob", "mets", "lol", "ok", "hey", "afk" });
        _o = new Orchestrator(_settings, _obs, _mic, _voice, _watcher, vocab, new PlainProtector()) { RetryDelay = TimeSpan.Zero };
        _o.Start();
    }

    [Fact]
    public void Au_depart_on_est_en_veille_micro_ferme()
    {
        Assert.Equal(RegisState.Idle, _o.State);
        Assert.False(_mic.Running);
    }

    [Fact]
    public void Obs_demarre_on_ecoute_une_seule_fois_avec_la_grammaire()
    {
        _watcher.RaiseStarted();
        Assert.Equal(RegisState.Listening, _o.State);
        Assert.True(_mic.Running);
        Assert.Equal(1, _mic.StartCount);
        Assert.Single(_mic.Grammars);
    }

    [Fact]
    public void Obs_ferme_micro_ferme_et_veille()
    {
        _watcher.RaiseStarted();
        _watcher.RaiseStopped();
        Assert.Equal(RegisState.Idle, _o.State);
        Assert.False(_mic.Running);
    }

    [Fact]
    public async Task Changement_dans_obs_reconstruit_la_grammaire()
    {
        _watcher.RaiseStarted();
        _obs.RaiseSnapshotChanged();
        await WaitUntil(() => _mic.Grammars.Count >= 2);
        Assert.Equal(2, _mic.Grammars.Count);
    }

    [Fact]
    public void Phrase_comprise_execute_repond_et_journalise()
    {
        _watcher.RaiseStarted();
        _mic.Say("ok régis mets lol");
        Assert.Contains("scene LoL", _obs.Calls);
        Assert.Single(_voice.Said);
        Assert.True(_o.History.Last().Success);
        Assert.Equal("ok régis mets lol", _o.LastHeard);
    }

    [Fact]
    public void Confiance_trop_basse_ne_fait_rien()
    {
        _watcher.RaiseStarted();
        _mic.Say("ok régis mets lol", 0.3);
        Assert.DoesNotContain("scene LoL", _obs.Calls);
        Assert.False(_o.History.Last().Success);
        Assert.Empty(_voice.Said);
    }

    [Fact]
    public void Le_micro_est_coupe_pendant_que_regis_parle_puis_rouvert()
    {
        _watcher.RaiseStarted();
        _mic.Say("ok régis mets lol");
        Assert.True(_voice.MicMutedWhileSpeaking);
        Assert.False(_mic.Muted);
    }

    [Fact]
    public void Pause_ferme_le_micro_et_obs_qui_demarre_ne_le_rouvre_pas()
    {
        _watcher.RaiseStarted();
        _o.Pause();
        Assert.False(_mic.Running);
        _watcher.RaiseStopped();
        _watcher.RaiseStarted();
        Assert.Equal(RegisState.Paused, _o.State);
        Assert.False(_mic.Running);
        _o.Resume();
        Assert.True(_mic.Running);
        Assert.Equal(RegisState.Listening, _o.State);
    }

    [Fact]
    public void Panne_obs_pendant_une_commande_ne_leve_pas_dexception()
    {
        _watcher.RaiseStarted();
        _obs.FailWith = new InvalidOperationException("OBS fermé");
        _mic.Say("ok régis mets lol");
        Assert.False(_o.History.Last().Success);
    }

    [Fact]
    public void Connexion_perdue_micro_ferme_puis_reconnexion()
    {
        _watcher.RaiseStarted();
        _obs.RaiseDisconnected();
        Assert.Equal(RegisState.Listening, _o.State); // OBS tourne encore → reconnecté
        Assert.Equal(2, _mic.StartCount);
    }

    [Fact]
    public void Connexion_qui_echoue_est_reessayee()
    {
        _obs.ConnectFailures = 2;
        _watcher.RaiseStarted();
        Assert.Equal(RegisState.Listening, _o.State);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
    }

    // Revue n°1 : fermer OBS pendant que Régis tente de se reconnecter doit arrêter la boucle.
    [Fact]
    public async Task Obs_ferme_pendant_la_reconnexion_arrete_les_essais()
    {
        _o.RetryDelay = TimeSpan.FromMilliseconds(10);
        _watcher.RaiseStarted();
        _obs.ConnectFailures = int.MaxValue;
        _obs.RaiseDisconnected();          // la connexion tombe : Régis réessaie
        _watcher.RaiseStopped();           // puis on constate qu'OBS est fermé
        await WaitUntil(() => _o.State == RegisState.Idle);
        Assert.Equal(RegisState.Idle, _o.State);
        Assert.False(_mic.Running);
    }

    // Revue n°5 : une pause demandée pendant la connexion ne doit pas être écrasée.
    [Fact]
    public void Pause_pendant_la_connexion_garde_le_micro_ferme()
    {
        var gate = new TaskCompletionSource();
        _obs.ConnectGate = gate.Task;
        _watcher.RaiseStarted();           // la connexion attend la porte
        _o.Pause();
        gate.SetResult();
        Assert.Equal(RegisState.Paused, _o.State);
        Assert.False(_mic.Running);
        _o.Resume();                        // et on peut reprendre ensuite
        Assert.Equal(RegisState.Listening, _o.State);
        Assert.True(_mic.Running);
    }

    // Revue n°9 : un micro/modèle qui ne s'ouvre pas ne doit pas afficher "À l'écoute".
    [Fact]
    public void Micro_qui_ne_souvre_pas_nest_pas_ecoute_et_laisse_une_trace()
    {
        _mic.FailStart = true;
        _watcher.RaiseStarted();
        Assert.NotEqual(RegisState.Listening, _o.State);
        Assert.Contains(_o.History, h => !h.Success && h.Result.Contains("Micro"));
    }

    [Fact]
    public async Task Actualiser_relit_les_scenes_et_sources()
    {
        _watcher.RaiseStarted();
        _obs.Snapshot = _obs.Snapshot with { Scenes = new[] { "LoL", "Nouvelle" } };
        _o.Refresh();
        await WaitUntil(() => _mic.Grammars.Count >= 2);
        Assert.Contains("Nouvelle", _o.Snapshot!.Scenes);
        Assert.Equal(2, _mic.Grammars.Count);
    }

    [Fact]
    public async Task Le_bouton_muet_passe_par_obs()
    {
        _watcher.RaiseStarted();
        var nowMuted = await _o.ToggleMuteAsync("Spotify");
        Assert.True(nowMuted);
        Assert.Contains("togglemute Spotify", _obs.Calls);
    }

    [Fact]
    public async Task La_grammaire_peut_etre_reconstruite_en_arriere_plan()
    {
        _watcher.RaiseStarted();
        var before = _mic.Grammars.Count;
        _settings.AssistantName = "bob";
        _o.RebuildGrammarInBackground();
        await WaitUntil(() => _mic.Grammars.Count > before);
        Assert.Contains("bob", _mic.Grammars.Last());
    }

    [Fact]
    public void Historique_limite_a_200()
    {
        _watcher.RaiseStarted();
        for (var i = 0; i < 250; i++) _mic.Say("ok régis mets lol");
        Assert.Equal(200, _o.History.Count);
    }

    [Fact]
    public void Nouveau_nom_de_lassistant_reconstruit_la_grammaire()
    {
        _watcher.RaiseStarted();
        _settings.AssistantName = "bob";
        _o.RebuildGrammar();
        Assert.Contains("bob", _mic.Grammars.Last());
    }
}

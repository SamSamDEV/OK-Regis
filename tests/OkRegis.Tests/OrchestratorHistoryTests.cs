using OkRegis.Core.Orchestration;
using OkRegis.Core.Settings;
using OkRegis.Core.Text;

namespace OkRegis.Tests;

/// <summary>La confiance dans l'historique, la règle « nom mot par mot », et les changements de scène hors de Régis.</summary>
public class OrchestratorHistoryTests
{
    private readonly FakeObsClient _obs = new();
    private readonly FakeMic _mic = new();
    private readonly FakeResponder _voice = new();
    private readonly FakeWatcher _watcher = new();
    private readonly AppSettings _settings = new();
    private readonly Orchestrator _o;

    public OrchestratorHistoryTests()
    {
        _voice.Mic = _mic;
        var vocab = new Vocabulary(new[] { "régis", "ok", "hey", "mets", "lol", "afk", "cache", "affiche" });
        _o = new Orchestrator(_settings, _obs, _mic, _voice, _watcher, vocab, new PlainProtector()) { RetryDelay = TimeSpan.Zero };
        _o.Start();
        _watcher.RaiseStarted();   // OBS ouvert : Régis écoute
    }

    // ---- confiance ----

    [Fact]
    public void Un_nom_trop_faible_est_refuse_meme_si_la_moyenne_est_haute()
    {
        _mic.SayWords(("ok", 0.99), ("régis", 0.70), ("mets", 0.99), ("lol", 0.99));
        Assert.DoesNotContain("scene LoL", _obs.Calls);
        var last = _o.History.Last();
        Assert.False(last.Success);
        Assert.Equal(0.70, last.Confidence!.Value, 2);
    }

    [Fact]
    public void Un_nom_assez_sur_est_execute_et_la_confiance_est_notee()
    {
        _mic.SayWords(("ok", 0.9), ("régis", 0.85), ("mets", 0.8), ("lol", 0.9));
        Assert.Contains("scene LoL", _obs.Calls);
        var last = _o.History.Last();
        Assert.True(last.Success);
        Assert.Equal(0.85, last.Confidence!.Value, 2);   // le plus faible entre le nom (0,85) et le reste (0,85)
    }

    [Fact]
    public void Le_nom_seul_est_ignore_sans_toucher_obs()
    {
        _mic.SayWords(("régis", 0.99), ("mets", 0.99), ("lol", 0.99));
        Assert.Empty(_obs.Calls.Where(c => c.StartsWith("scene")));
        Assert.False(_o.History.Last().Success);
    }

    [Fact]
    public void Chaque_phrase_de_l_historique_garde_sa_confiance()
    {
        _mic.Say("ok régis mets lol", 0.9);
        _mic.Say("ok régis mets lol", 0.3);
        Assert.All(_o.History, h => Assert.NotNull(h.Confidence));
    }

    [Fact]
    public void Le_seuil_par_defaut_de_075_refuse_une_phrase_a_07()
    {
        _mic.Say("ok régis mets lol", 0.70);
        Assert.DoesNotContain("scene LoL", _obs.Calls);
    }

    // ---- scène changée en dehors de Régis ----

    [Fact]
    public void Un_changement_de_scene_venu_d_ailleurs_est_note()
    {
        _obs.RaiseSceneChanged("CS2");
        var line = _o.History.Last();
        Assert.Contains("CS2", line.Result);
        Assert.Contains("Régis", line.Result);
        Assert.Equal("", line.Heard);
    }

    [Fact]
    public void Un_changement_de_scene_demande_par_regis_n_est_pas_note()
    {
        _mic.Say("ok régis mets lol", 0.9);
        _obs.RaiseSceneChanged("LoL");        // OBS confirme la scène que Régis vient de demander
        Assert.DoesNotContain(_o.History, h => h.Result.Contains("en dehors"));
        Assert.Equal(1, _o.History.Count);    // seulement la commande elle-même
    }

    [Fact]
    public void L_evenement_qui_arrive_pendant_la_commande_est_reconnu()
    {
        _obs.RaiseSceneEventDuringSwitch = true;   // OBS répond avant même que la commande soit terminée
        _mic.Say("ok régis mets lol", 0.9);
        Assert.Equal(1, _o.History.Count);
    }

    [Fact]
    public void Une_autre_scene_apres_une_commande_est_quand_meme_signalee()
    {
        _mic.Say("ok régis mets lol", 0.9);
        _obs.RaiseSceneChanged("LoL");
        _obs.RaiseSceneChanged("CS2");        // quelqu'un change à la main juste après
        Assert.Contains(_o.History, h => h.Result.Contains("CS2"));
    }

    [Fact]
    public async Task L_attente_d_une_confirmation_expire()
    {
        _o.ExpectedSceneWindow = TimeSpan.FromMilliseconds(30);
        _obs.Snapshot = _obs.Snapshot with { Scenes = new[] { "LoL" } };
        _mic.Say("ok régis mets lol", 0.9);   // Régis attend « LoL »... qui n'arrive jamais
        await Task.Delay(120);
        _obs.RaiseSceneChanged("LoL");         // un changement identique mais tardif est un changement extérieur
        Assert.Contains(_o.History, h => h.Result.Contains("en dehors"));
    }

    [Fact]
    public void En_pause_rien_n_est_ecrit()
    {
        _o.Pause();
        _obs.RaiseSceneChanged("CS2");
        Assert.DoesNotContain(_o.History, h => h.Result.Contains("CS2"));
    }
}

using OkRegis.Core.Commands;
using OkRegis.Core.Obs;
using OkRegis.Core.Settings;
using OkRegis.Core.Speech;
using OkRegis.Core.Text;
using OkRegis.Core.Localization;

namespace OkRegis.Core.Orchestration;

/// <summary>
/// Le chef d'orchestre : OBS s'ouvre → on se connecte et on écoute ; une phrase arrive → on la comprend,
/// on l'exécute dans OBS et on répond ; OBS se ferme → on ferme le micro et on retourne en veille.
/// </summary>
public class Orchestrator
{
    private const int MaxHistory = 200;

    private readonly AppSettings _settings;
    private readonly IObsClient _obs;
    private readonly IMicListener _mic;
    private readonly IResponder _voice;
    private readonly IObsProcessWatcher _watcher;
    private readonly Vocabulary _vocab;
    private readonly ISecretProtector _secrets;
    private readonly List<HistoryEntry> _history = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _stateLock = new();
    private volatile bool _obsRunning;
    private readonly object _sceneLock = new();
    private string? _expectedScene;          // la scène que Régis vient de demander : OBS va la confirmer
    private DateTime _expectedAt;
    private readonly ReshowGuard _reshowGuard = new();   // anti-boucle du verrou

    public RegisState State { get; private set; } = RegisState.Idle;
    public ObsSnapshot? Snapshot { get; private set; }
    public GrammarResult? Grammar { get; private set; }
    public string LastHeard { get; private set; } = "";
    /// <summary>Attente entre deux essais de connexion à OBS.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(5);
    /// <summary>Combien de temps on attend qu'OBS confirme un changement de scène demandé par Régis.</summary>
    public TimeSpan ExpectedSceneWindow { get; set; } = TimeSpan.FromSeconds(5);
    public event Action? Changed;

    public IReadOnlyList<HistoryEntry> History { get { lock (_history) return _history.ToList(); } }

    public Orchestrator(AppSettings settings, IObsClient obs, IMicListener mic, IResponder voice,
        IObsProcessWatcher watcher, Vocabulary vocab, ISecretProtector secrets)
    {
        _settings = settings; _obs = obs; _mic = mic; _voice = voice;
        _watcher = watcher; _vocab = vocab; _secrets = secrets;
    }

    public void Start()
    {
        // _obsRunning change tout de suite (avant d'attendre son tour) : une boucle de reconnexion en cours le voit et s'arrête.
        _watcher.ObsStarted += () => { _obsRunning = true; _ = RunSafe(OnObsStartedAsync); };
        _watcher.ObsStopped += () => { _obsRunning = false; _ = RunSafe(OnObsStoppedAsync); };
        _obs.Disconnected += () => _ = RunSafe(OnObsDisconnectedAsync);
        _obs.SnapshotChanged += () => _ = RunSafe(RefreshSnapshotAsync);
        _obs.CurrentSceneChanged += OnSceneChanged;
        _obs.SourceVisibilityChanged += OnSourceVisibility;
        _mic.PhraseHeard += heard => _ = RunSafe(() => OnPhraseHeardAsync(heard));
        _voice.SpeakingStarted += () => _mic.Muted = true;
        _voice.SpeakingEnded += () => _mic.Muted = false;
        SetState(RegisState.Idle);
        _watcher.Start();
    }

    public void Pause()
    {
        lock (_stateLock)
        {
            State = RegisState.Paused; // d'abord l'état : une connexion en cours ne rouvrira pas le micro
            _mic.Stop();
            RefreshWatch();
        }
        Changed?.Invoke();
    }

    public void Resume() => _ = RunSafe(async () =>
    {
        bool connected, micFailed = false;
        lock (_stateLock)
        {
            if (State != RegisState.Paused) return;
            if (!_obsRunning) { State = RegisState.Idle; connected = false; }
            else if (_obs.IsConnected) { micFailed = !StartListeningLocked(); connected = true; }
            else { State = RegisState.Connecting; connected = false; }
        }
        if (micFailed) AddHistory("", MicFailedText, false);
        Changed?.Invoke();
        if (connected && !micFailed) await EnforceLocksAsync();   // pendant la pause, une source verrouillée a pu être masquée
        if (!connected && State == RegisState.Connecting) await ConnectLoopAsync();
    });

    /// <summary>Relit les scènes et sources dans OBS (bouton « Actualiser »).</summary>
    public void Refresh() => _ = RunSafe(RefreshSnapshotAsync);

    /// <summary>Coupe / rétablit une source audio. Renvoie le nouvel état (vrai = coupée).</summary>
    public Task<bool> ToggleMuteAsync(string audioSource) => _obs.ToggleMuteAsync(audioSource);

    private int _rebuildPending, _rebuildRunning;

    /// <summary>
    /// Reconstruit la grammaire SANS bloquer l'interface (Vosk peut mettre un moment à la compiler).
    /// Plusieurs demandes d'affilée sont regroupées en une seule.
    /// </summary>
    public void RebuildGrammarInBackground()
    {
        Interlocked.Exchange(ref _rebuildPending, 1);
        if (Interlocked.CompareExchange(ref _rebuildRunning, 1, 0) != 0) return; // un travail tourne déjà : il reprendra
        _ = Task.Run(() =>
        {
            try
            {
                while (Interlocked.Exchange(ref _rebuildPending, 0) == 1)
                {
                    try { RebuildGrammar(); }
                    catch (Exception) { Interlocked.Exchange(ref _rebuildPending, 1); Thread.Sleep(50); } // réglage modifié en même temps : on réessaie
                }
            }
            finally
            {
                Interlocked.Exchange(ref _rebuildRunning, 0);
                if (Volatile.Read(ref _rebuildPending) == 1) RebuildGrammarInBackground();
            }
        });
    }

    /// <summary>Reconstruit la liste de mots (ex. après un changement de nom ou de surnom).</summary>
    public void RebuildGrammar()
    {
        if (Snapshot is null) return;
        Grammar = GrammarBuilder.Build(_settings, Snapshot, _vocab);
        _mic.SetGrammar(GrammarBuilder.ToVoskJson(Grammar));
        Changed?.Invoke();
    }

    // ---- événements ----

    private async Task OnObsStartedAsync()
    {
        if (State == RegisState.Paused) return;
        await ConnectLoopAsync();
    }

    private Task OnObsStoppedAsync()
    {
        _mic.Stop();
        _ = _obs.DisconnectAsync();
        SetStateUnlessPaused(RegisState.Idle);
        return Task.CompletedTask;
    }

    private async Task OnObsDisconnectedAsync()
    {
        _mic.Stop();
        if (!SetStateUnlessPaused(RegisState.Idle)) return;
        if (_obsRunning) await ConnectLoopAsync(); // OBS tourne encore : on se reconnecte
    }

    // Réessaie de se connecter tant qu'OBS tourne (le serveur WebSocket peut être lent à démarrer).
    private async Task ConnectLoopAsync()
    {
        if (!SetStateUnlessPaused(RegisState.Connecting)) return;
        while (_obsRunning && State == RegisState.Connecting)
        {
            try
            {
                var password = _settings.ObsPasswordEncrypted.Length == 0 ? "" : _secrets.Unprotect(_settings.ObsPasswordEncrypted);
                await _obs.ConnectAsync(_settings.ObsHost, _settings.ObsPort, password);
                Snapshot = await _obs.GetSnapshotAsync();
                RebuildGrammar();
                bool micFailed;
                lock (_stateLock)
                {
                    if (State != RegisState.Connecting) return; // pause (ou OBS fermé) pendant la connexion : micro fermé
                    micFailed = !StartListeningLocked();
                }
                if (micFailed) AddHistory("", MicFailedText, false);
                Changed?.Invoke();
                if (!micFailed) await EnforceLocksAsync();
                return;
            }
            catch (Exception)
            {
                await Task.Delay(RetryDelay);
            }
        }
        if (_obsRunning == false) SetStateUnlessPaused(RegisState.Idle);
    }

    // Ouvre le micro et passe en « À l'écoute » (à appeler avec _stateLock pris).
    // Renvoie false si le micro (ou le modèle vocal) n'a pas pu s'ouvrir : on reste en veille, sans faire semblant d'écouter.
    private bool StartListeningLocked()
    {
        _mic.Start(_settings.MicDeviceName);
        State = _mic.IsRunning ? RegisState.Listening : RegisState.Idle;
        RefreshWatch();
        return _mic.IsRunning;
    }

    private static string MicFailedText => Loc.T("Micro ou modèle vocal indisponible : Régis n'écoute pas");

    // Change l'état sauf si l'utilisateur a mis Régis en pause. Renvoie false si la pause a gagné.
    private bool SetStateUnlessPaused(RegisState state)
    {
        lock (_stateLock)
        {
            if (State == RegisState.Paused) return false;
            State = state;
            RefreshWatch();
        }
        Changed?.Invoke();
        return true;
    }

    private async Task RefreshSnapshotAsync()
    {
        if (!_obs.IsConnected) return;
        Snapshot = await _obs.GetSnapshotAsync().ConfigureAwait(false);
        Changed?.Invoke();               // l'affichage se met à jour tout de suite
        RebuildGrammarInBackground();    // la grammaire (lourde) se refait sans bloquer l'interface
    }

    private async Task OnPhraseHeardAsync(Heard heard)
    {
        if (string.IsNullOrWhiteSpace(heard.Text)) return;
        LastHeard = heard.Text;
        if (Snapshot is null) { AddHistory(heard.Text, Loc.T("Pas assez sûr, ignoré"), false, heard.Confidence); return; }

        var parsed = new CommandParser(_settings).Parse(heard.Text, Snapshot);

        // Sans « ok/hey » + nom : ce n'est pas pour Régis (voix d'un jeu, d'un ami…).
        if (parsed.Status == ParseStatus.NoWakeWord)
        {
            AddHistory(heard.Text, Loc.T("Pas pour moi"), false, heard.Confidence);
            return;
        }

        // Le mot d'appel et chaque mot du nom doivent dépasser le seuil (minimum, pas la moyenne) ; le reste, en moyenne.
        var verdict = ConfidenceCheck.Evaluate(heard, parsed.WakeSpan, _settings.MinConfidence);
        if (!verdict.Accepted)
        {
            AddHistory(heard.Text, Loc.T("Pas assez sûr, ignoré"), false, verdict.Score);
            return;
        }
        if (parsed.Status != ParseStatus.Ok)
        {
            AddHistory(heard.Text, parsed.Status switch
            {
                ParseStatus.UnknownVerb => Loc.T("Commande inconnue"),
                ParseStatus.UnknownTarget => Loc.T("Scène ou source inconnue"),
                _ => Loc.T("Commande désactivée"),
            }, false, verdict.Score);
            return;
        }

        // Régis va changer de scène : on le note AVANT, pour reconnaître la confirmation d'OBS (qui peut arriver tout de suite).
        var switching = parsed.Command!.Kind == CommandKind.SwitchScene;
        if (switching) ExpectScene(parsed.Command.Target);
        var result = await new CommandExecutor(_obs, _settings).ExecuteAsync(parsed.Command!, Snapshot);
        if (switching && !result.Success) ExpectScene(null);
        AddHistory(heard.Text, result.Success ? $"{parsed.Command!.Kind} {result.Name}".Trim()
            : result.ActionKey == "locked" ? Loc.T("Source verrouillée : masquage refusé") : Loc.T("Échec dans OBS"), result.Success, verdict.Score);
        var sentence = new ResponsePicker(_settings).Pick(result.ActionKey, result.Name);
        await _voice.RespondAsync(result.ActionKey, sentence);
    }

    // ---- verrou des sources ----

    /// <summary>
    /// Pose ou retire le verrou d'une source. Verrouiller une source l'AFFICHE aussitôt (même si elle était masquée).
    /// L'appelant enregistre ensuite les réglages.
    /// </summary>
    public async Task SetSourceLockAsync(string scene, string source, bool locked)
    {
        _settings.SetLocked(scene, source, locked);
        RefreshWatch();
        if (locked && _obs.IsConnected)
        {
            try { await _obs.SetSourceVisibleAsync(scene, source, true); }
            catch (Exception) { /* source introuvable ou OBS fermé : le verrou reste posé */ }
        }
        Changed?.Invoke();
    }

    // On n'écoute les changements de visibilité d'OBS que si c'est utile : au moins un verrou ET Régis écoute.
    private void RefreshWatch() => _obs.WatchVisibility = State == RegisState.Listening && _settings.HasLocks;

    // Régis écoute : toute source verrouillée doit être visible (au démarrage de l'écoute, ou à la reprise après une pause).
    private async Task EnforceLocksAsync()
    {
        if (State != RegisState.Listening || !_obs.IsConnected) return;
        foreach (var (scene, source) in _settings.AllLocks())
        {
            try { await _obs.SetSourceVisibleAsync(scene, source, true); }
            catch (Exception) { /* la source n'existe plus dans cette scène */ }
        }
    }

    // Une source vient d'être affichée ou masquée dans OBS (clic, raccourci, plugin…). Pas de passage par la file d'attente :
    // la réponse doit être immédiate, même si Régis est en train de parler.
    private void OnSourceVisibility(string container, string source, bool visible)
    {
        if (visible || State != RegisState.Listening) return;

        // Quel verrou concerne cette source ? Celui de la scène elle-même, ou d'une scène qui contient ce groupe.
        var byScene = Snapshot?.SourcesByScene;
        var locked = _settings.AllLocks().Any(l => l.Source == source &&
            (l.Scene == container || (byScene != null && byScene.TryGetValue(l.Scene, out var inScene) && inScene.Contains(container))));
        if (!locked) return;

        switch (_reshowGuard.Check(container + "/" + source, DateTime.UtcNow))
        {
            case ReshowDecision.Ignore: return;
            case ReshowDecision.Suspend:
                AddHistory("", Loc.T("Source verrouillée masquée en boucle : {0} (surveillance suspendue 30 s)", source), false);
                return;
        }
        _ = ReshowAsync(container, source);
    }

    private async Task ReshowAsync(string container, string source)
    {
        try
        {
            await _obs.SetSourceVisibleAsync(container, source, true);
            AddHistory("", Loc.T("Source verrouillée réaffichée : {0}", source), true);
        }
        catch (Exception) { /* OBS fermé ou source supprimée entre-temps */ }
    }

    // ---- changement de scène hors de Régis ----

    private void ExpectScene(string? scene)
    {
        lock (_sceneLock) { _expectedScene = scene; _expectedAt = DateTime.UtcNow; }
    }

    // OBS a changé de scène. Si ce n'est pas Régis qui l'a demandé, on l'écrit dans l'historique (seulement pendant l'écoute).
    private void OnSceneChanged(string scene)
    {
        if (State != RegisState.Listening) return;
        lock (_sceneLock)
        {
            var expected = _expectedScene;
            var fresh = DateTime.UtcNow - _expectedAt <= ExpectedSceneWindow;
            if (expected != null && fresh && expected == scene) { _expectedScene = null; return; } // la confirmation attendue
            if (expected != null && !fresh) _expectedScene = null;                                   // attente périmée
        }
        AddHistory("", Loc.T("Scène changée en dehors de Régis : {0}", scene), true);
    }

    // ---- outils ----

    // Un événement ne doit jamais faire planter l'appli.
    private async Task RunSafe(Func<Task> action)
    {
        await _gate.WaitAsync();
        try { await action(); }
        catch (Exception ex) { AddHistory("", Loc.T("Erreur interne : ") + ex.Message, false); }
        finally { _gate.Release(); }
    }

    private void SetState(RegisState state) { State = state; RefreshWatch(); Changed?.Invoke(); }

    private void AddHistory(string heard, string result, bool success, double? confidence = null)
    {
        lock (_history)
        {
            _history.Add(new HistoryEntry(DateTime.Now, heard, result, success, confidence));
            if (_history.Count > MaxHistory) _history.RemoveRange(0, _history.Count - MaxHistory);
        }
        Changed?.Invoke();
    }
}

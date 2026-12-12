using OkRegis.Core.Commands;

namespace OkRegis.Core.Obs;

public enum RecordAction { Start, Stop, Pause }

/// <summary>Tout ce que Régis demande à OBS. La vraie version (WebSocket) est dans l'appli.</summary>
public interface IObsClient
{
    bool IsConnected { get; }
    event Action Connected;
    event Action Disconnected;
    /// <summary>OBS a changé (scènes, sources...). Levé une seule fois par rafale.</summary>
    event Action SnapshotChanged;
    /// <summary>OBS a changé de scène (nom de la nouvelle scène). Immédiat, pas regroupé.</summary>
    event Action<string> CurrentSceneChanged;
    /// <summary>
    /// Une source a été affichée ou masquée dans OBS : (conteneur = scène ou groupe, nom de la source, visible).
    /// Levé seulement tant que WatchVisibility est vrai (sinon on n'interroge pas OBS pour rien).
    /// </summary>
    event Action<string, string, bool> SourceVisibilityChanged;
    /// <summary>À mettre à vrai seulement quand quelqu'un écoute les changements de visibilité (économie).</summary>
    bool WatchVisibility { get; set; }

    Task ConnectAsync(string host, int port, string password);
    Task DisconnectAsync();
    Task<ObsSnapshot> GetSnapshotAsync();
    Task SetCurrentSceneAsync(string scene);
    Task SetSourceVisibleAsync(string scene, string source, bool visible);
    Task SetMutedAsync(string audioSource, bool muted);
    /// <summary>Inverse le muet d'une source audio ; renvoie le nouvel état (vrai = coupée).</summary>
    Task<bool> ToggleMuteAsync(string audioSource);
    Task AdjustVolumeDbAsync(string audioSource, double deltaDb);
    Task RecordAsync(RecordAction action);
    Task StreamAsync(bool start);
}

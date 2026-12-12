namespace OkRegis.Core.Speech;

/// <summary>Un mot entendu et sa confiance (0 à 1).</summary>
public record HeardWord(string Word, double Confidence);

/// <summary>
/// Une phrase entendue : la confiance globale de Vosk et, quand on l'a, la confiance de chaque mot
/// (pour vérifier le nom de l'assistant mot par mot).
/// </summary>
public record Heard(string Text, double Confidence, IReadOnlyList<HeardWord>? Words = null);

/// <summary>Écoute le micro. La vraie version (NAudio + Vosk) est dans l'appli.</summary>
public interface IMicListener : IDisposable
{
    event Action<Heard> PhraseHeard;
    /// <summary>Ouvre le micro (null = micro par défaut).</summary>
    void Start(string? micDeviceName);
    /// <summary>Vrai si le micro est vraiment ouvert (faux si le micro ou le modèle est indisponible).</summary>
    bool IsRunning { get; }
    /// <summary>Ferme le micro.</summary>
    void Stop();
    /// <summary>Change la liste de mots reconnus, sans fermer le micro.</summary>
    void SetGrammar(string voskJsonGrammar);
    /// <summary>Vrai pendant que Régis parle : tout ce qui est capté est jeté.</summary>
    bool Muted { get; set; }
}

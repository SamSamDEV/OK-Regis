using OkRegis.Core.Text;

namespace OkRegis.Core.Speech;

/// <summary>Le verdict de confiance : accepté ou non, et le score réellement comparé au seuil (0 à 1).</summary>
public readonly record struct ConfidenceVerdict(bool Accepted, double Score);

/// <summary>
/// Décide si une phrase est assez sûre pour être exécutée.
/// Règle : le mot d'appel (« ok ») et chaque mot du nom de l'assistant doivent CHACUN dépasser le seuil
/// (on prend le minimum, pas la moyenne), et la moyenne du reste de la phrase doit aussi le dépasser.
/// Évite que la voix d'un jeu ou d'un ami déclenche une commande : le nom est le verrou.
/// </summary>
public static class ConfidenceCheck
{
    /// <param name="wakeSpan">nombre de mots du début qui forment l'appel (« ok » + nom)</param>
    public static ConfidenceVerdict Evaluate(Heard heard, int wakeSpan, double min)
    {
        // Sans détail par mot (ou détail inexploitable) : on retombe sur la confiance globale.
        var tokens = Expand(heard);
        if (tokens == null || wakeSpan <= 0 || tokens.Count < wakeSpan)
            return new ConfidenceVerdict(heard.Confidence >= min, heard.Confidence);

        var wakeMin = tokens.Take(wakeSpan).Min();
        var restAverage = tokens.Count > wakeSpan ? tokens.Skip(wakeSpan).Average() : 1.0;
        return new ConfidenceVerdict(wakeMin >= min && restAverage >= min, Math.Min(wakeMin, restAverage));
    }

    // Une confiance par mot NORMALISÉ (comme le parseur) : un mot Vosk qui donne deux mots une fois normalisé
    // ("peut-être" → "peut", "etre") donne sa confiance aux deux, pour que le début de la phrase reste bien aligné.
    private static List<double>? Expand(Heard heard)
    {
        if (heard.Words is not { Count: > 0 } words) return null;
        var result = new List<double>();
        foreach (var w in words)
        {
            var count = Normalizer.Normalize(w.Word).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            for (var i = 0; i < count; i++) result.Add(w.Confidence);
        }
        return result;
    }
}

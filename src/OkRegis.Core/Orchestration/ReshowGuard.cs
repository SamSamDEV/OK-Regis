namespace OkRegis.Core.Orchestration;

public enum ReshowDecision
{
    /// <summary>On peut réafficher la source.</summary>
    Allow,
    /// <summary>Trop de réaffichages d'affilée : on s'arrête (et on le signale une seule fois).</summary>
    Suspend,
    /// <summary>Déjà suspendu : on ne fait rien et on ne dit rien.</summary>
    Ignore,
}

/// <summary>
/// Anti-boucle du verrou : si un autre programme remasque sans cesse une source verrouillée, Régis la réafficherait
/// à l'infini (une guerre de clics, de la charge pour rien). Après quelques réaffichages rapprochés, il s'arrête un moment.
/// </summary>
public sealed class ReshowGuard
{
    private sealed class State { public readonly Queue<DateTime> Times = new(); public DateTime? SuspendedUntil; }

    private readonly Dictionary<string, State> _states = new();
    private readonly int _maxPerWindow;
    private readonly TimeSpan _window, _suspension;

    public ReshowGuard(int maxPerWindow = 5, TimeSpan? window = null, TimeSpan? suspension = null)
    {
        _maxPerWindow = maxPerWindow;
        _window = window ?? TimeSpan.FromSeconds(5);
        _suspension = suspension ?? TimeSpan.FromSeconds(30);
    }

    /// <param name="key">la source concernée (ex. « scène/source »)</param>
    public ReshowDecision Check(string key, DateTime now)
    {
        lock (_states)
        {
            if (!_states.TryGetValue(key, out var st)) _states[key] = st = new State();
            if (st.SuspendedUntil is { } until)
            {
                if (now < until) return ReshowDecision.Ignore;
                st.SuspendedUntil = null; st.Times.Clear();   // la suspension est finie : on repart de zéro
            }
            while (st.Times.Count > 0 && now - st.Times.Peek() > _window) st.Times.Dequeue();
            if (st.Times.Count >= _maxPerWindow) { st.SuspendedUntil = now + _suspension; return ReshowDecision.Suspend; }
            st.Times.Enqueue(now);
            return ReshowDecision.Allow;
        }
    }
}

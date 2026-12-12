namespace OkRegis.Core.Orchestration;

public enum RegisState { Idle, Connecting, Listening, Paused }

/// <param name="Confidence">le score de confiance réellement comparé au seuil (0 à 1) ; null pour une ligne qui n'est pas une phrase entendue</param>
public record HistoryEntry(DateTime At, string Heard, string Result, bool Success, double? Confidence = null);

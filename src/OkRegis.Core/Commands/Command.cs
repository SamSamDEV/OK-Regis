using OkRegis.Core.Settings;

namespace OkRegis.Core.Commands;

/// <summary>Un ordre compris. Target = le VRAI nom dans OBS (null pour enregistrement/stream).</summary>
public record Command(CommandKind Kind, string? Target);

public enum ParseStatus { Ok, NoWakeWord, UnknownVerb, UnknownTarget, Disabled }

/// <param name="WakeSpan">Nombre de mots du début de la phrase qui forment l'appel (« ok » + nom) ; 0 s'il n'y a pas d'appel valide.</param>
public record ParseResult(ParseStatus Status, Command? Command, int WakeSpan = 0);

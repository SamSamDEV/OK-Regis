# OK Régis 1.0.4

## English

**Fewer false triggers, and source locks.**

- **Wake word is now mandatory.** A command must start with **"ok"** or **"hey"** (and **"oye"** in Spanish) before the assistant's name, in all three languages. The name alone no longer does anything — no more scene changes triggered by a game, a friend or a video while you're wearing a headset.
- **Stricter confidence.** The wake word and **each word of the name** must individually beat the threshold (the minimum, not the average); the rest of the phrase must beat it on average. The default **confidence threshold is now 0.75** (settings that were left at the old 0.6 are migrated once; a value you choose later is respected).
- **History shows confidence.** A new **Confidence** column shows the score actually compared with the threshold, and a line **"Scene changed outside Régis"** appears when OBS switches scene without a Régis command (only while Régis is listening).
- **Source lock.** A **padlock** on each source of each scene (left of "+ Nickname"):
  - Régis **refuses "hide" commands** on a locked source and says so out loud (reply editable in "Régis's replies");
  - if anything else hides it (an OBS click, a hotkey, a plugin), Régis **shows it again right away** (≈ 30 ms measured on a real OBS) and logs it;
  - locking a hidden source **shows it**; sources hidden while Régis was paused come back when listening resumes;
  - locks are per scene + source, saved in your settings, and only watched while Régis listens. If another program keeps hiding the source, Régis stops after a few tries and says so.
- Zero overhead without locks: OBS visibility events are not even requested when no source is locked.

Download **`OKRegis-Setup-1.0.4.exe`** below (French, English and Spanish voice models included). You can install it over a previous version; your settings are kept.

## Français

**Moins de faux déclenchements, et verrou des sources.**

- **Le mot d'appel est maintenant obligatoire.** Une commande doit commencer par **« ok »** ou **« hey »** (et **« oye »** en espagnol) avant le nom de l'assistant, dans les trois langues. Le nom seul ne fait plus rien — plus de changement de scène déclenché par un jeu, un ami ou une vidéo quand tu es au casque.
- **Confiance plus stricte.** Le mot d'appel et **chaque mot du nom** doivent dépasser le seuil individuellement (le minimum, pas la moyenne) ; le reste de la phrase doit le dépasser en moyenne. Le **seuil de confiance par défaut est maintenant 0,75** (les réglages restés à l'ancien 0,6 sont migrés une seule fois ; une valeur que tu choisis ensuite est respectée).
- **L'historique affiche la confiance.** Une colonne **Confiance** montre le score réellement comparé au seuil, et une ligne **« Scène changée en dehors de Régis »** apparaît quand OBS change de scène sans commande de Régis (seulement pendant l'écoute).
- **Verrou des sources.** Un **cadenas** sur chaque source de chaque scène (à gauche de « + Surnom ») :
  - Régis **refuse « cache / masque »** sur une source verrouillée et le dit à voix haute (réponse modifiable dans « Réponses de Régis ») ;
  - si autre chose la masque (un clic dans OBS, un raccourci, un plugin), Régis **la réaffiche aussitôt** (≈ 30 ms mesurés sur un vrai OBS) et l'écrit dans l'historique ;
  - verrouiller une source masquée **l'affiche** ; les sources masquées pendant une pause reviennent à la reprise de l'écoute ;
  - les verrous sont par scène + source, enregistrés dans tes réglages, et surveillés seulement quand Régis écoute. Si un autre programme la remasque sans cesse, Régis s'arrête après quelques essais et le dit.
- Aucun surcoût sans verrou : les événements de visibilité d'OBS ne sont même pas demandés quand aucune source n'est verrouillée.

Télécharge **`OKRegis-Setup-1.0.4.exe`** ci-dessous (modèles vocaux français, anglais et espagnol inclus). Tu peux l'installer par-dessus une version précédente ; tes réglages sont conservés.

# Spiel-Berührungspunkte (Game Hooks)

> ⚠️ **Noch nichts verifiziert.** Diese Liste ist die Arbeitsvorlage für Phase 0. Jeder Eintrag braucht Klasse, Methode und exakte Signatur aus dem Decompiler (ILSpy/dnSpyEx) für **1.40.8**.
> Bis dahin gilt AGENTS.md Regel 10: keine Signaturen raten, kein Patch-Code.

| # | Zweck | Vermuteter Ort (unverifiziert) | Signatur 1.40.8 | Verified |
|---|---|---|---|---|
| H1 | XC-Menü-Button | BSML `MenuButtons`-API (Mod-API, nicht Spiel) | – | ☐ |
| H2 | Level als Solo starten, mit Practice-Startzeit | `MenuTransitionsHelper.StartStandardLevel(...)` | ? | ☐ |
| H3 | Level-Ende (Cleared/Failed/Quit) + Ergebnis | Callback von H2 / `StandardLevelScenesTransitionSetupDataSO` | ? | ☐ |
| H4 | Level-Daten auflösen (LevelId → Level, Characteristic, Difficulty) | `BeatmapLevelsModel`, `BeatmapKey`, SongCore-API | ? | ☐ |
| H5 | Song-Zeit lesen/setzen | `AudioTimeSyncController` | ? | ☐ |
| H6 | Score, Combo, Accuracy, Energie live | `ScoreController`, `ComboController`, `RelativeScoreAndImmediateRankCounter`, `GameEnergyCounter` | ? | ☐ |
| H7 | Noten-Ereignisse (Phase 8) | `BeatmapObjectManager` | ? | ☐ |
| H8 | Kopf-/Hand-Posen (Phase 5) | `PlayerTransforms` / VR-Controller | ? | ☐ |
| H9 | Spieler-Daten (Name, User-ID, Einstellungen) | `IPlatformUserModel`, `PlayerDataModel` | ? | ☐ |
| H10 | Pause erkennen / fortsetzen (E3) | `PauseController` | ? | ☐ |
| H11 | Score-Upload unterbinden (E4) | Practice-/Modifier-Mechanik oder BeatLeader/ScoreSaber-API | ? | ☐ |
| H12 | Map-Download nach Hash | BeatSaver-API + `SongCore.Loader.RefreshSongs` | ? | ☐ |

## Vorgehen für Erik (oder Claude Code mit Spiel-DLLs)
1. `Beat Saber_Data/Managed/Main.dll` (und ggf. `BeatmapCore.dll`, `GameplayCore.dll`) in ILSpy öffnen.
2. Für jede Zeile: Klasse suchen, Methode + Parameter exakt notieren, Zeile ausfüllen, „Verified" auf `1.40.8` setzen.
3. Dekompilierten Code **nicht** ins Repo kopieren (Regel 9), nur Signaturen.

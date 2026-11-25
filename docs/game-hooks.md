# Spiel-Berührungspunkte (Game Hooks)

> Geprüft am 25.11.2026 gegen **Beat Saber 1.40.8_7379** (Unity 2022.3.33f1) mit SiraUtil 3.2.1, BSML 1.12.5, SongCore 3.15.3, BSIPA 4.3.6.
> Quelle: ILSpy-Dekompilat, nur lokal unter `/home/CodeProjects/tools/decompiled/1.40.8` (nie ins Repo, Regel 9).
> Alle hier genutzten Member sind `public`, ein Assembly-Publicizer ist bisher **nicht** nötig.
> Spiel-Typen ohne Namespace-Angabe liegen im globalen Namespace.

Spalte **Genutzt**: wo XC den Punkt verwendet. „–" = geprüft, aber noch nicht im Code.

## H1 Menü & UI (BSML / HMUI)
| Member | Assembly | Genutzt | Verified |
|---|---|---|---|
| `BeatSaberMarkupLanguage.MenuButtons.MenuButton(string text, string hoverHint, Action onClick, bool interactable = true)` | BSML | `XC.Core/UI/XcMenuButton` | 1.40.8 |
| `MenuButtons.RegisterButton(MenuButton)` / `UnregisterButton(MenuButton)`. Injizieren statt `MenuButtons.Instance` (wirft, solange der Menü-Container installiert wird) | BSML | `XcMenuButton` | 1.40.8 |
| `BeatSaberUI.MainFlowCoordinator` (static), Extension `PresentFlowCoordinator(this FlowCoordinator, FlowCoordinator, Action = null, AnimationDirection = Horizontal, bool immediately = false, bool replaceTopViewController = false)`, `DismissFlowCoordinator(this FlowCoordinator, FlowCoordinator, Action = null, AnimationDirection = Horizontal, bool immediately = false)` | BSML | `XcMenuButton`, `XcFlowCoordinator` | 1.40.8 |
| `HMUI.FlowCoordinator` (**BeatSaber.ViewSystem.dll**): `protected abstract void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)`, `protected virtual void BackButtonWasPressed(ViewController)`, `ProvideInitialViewControllers(...)`, `SetTitle(string, ...)`, `showBackButton`. ⚠️ HMUI-`DismissFlowCoordinator` hat Callback und Richtung in anderer Reihenfolge als die BSML-Extension | BeatSaber.ViewSystem | `XcFlowCoordinator` | 1.40.8 |
| `BeatSaberMarkupLanguage.ViewControllers.BSMLAutomaticViewController`, `BeatSaberMarkupLanguage.Attributes.ViewDefinitionAttribute(string)`, `UIValue`, Makro `macro.for-each hosts='…'` | BSML | `ModuleListViewController` | 1.40.8 |

## H1b Vanilla-Multiplayer-UI (wiederverwendet, `XC.Multiplayer/Game/V1_40_8/Ui`)
Die Szenen-Instanzen werden aus dem Menü-Container aufgelöst (Fallback: `Resources.FindObjectsOfTypeAll`). Sie werden mit Vanilla-MP geteilt, das nie gleichzeitig aktiv ist.
| Komponente | Genutzte API | Verified |
|---|---|---|
| `MultiplayerModeSelectionViewController` | `didFinishEvent(vc, MenuButton {QuickPlay, CreateServer, JoinWithCode, GameBrowser})`; private Felder `_quickPlayButton`, `_gameBrowserButton`, `_maintenanceMessageText` werden per `FieldAccessor` ausgeblendet (und beim Verlassen wieder eingeblendet) | 1.40.8 |
| `ServerCodeEntryViewController` | `didFinishEvent(bool join, string code)`; Bestätigen-Knopf heißt „Ok" | 1.40.8 |
| `LobbySetupViewController` | `Setup(BeatmapLevelSelectionMask, isPartyOwner, allowSongSelection, allowModifierSelection, isManaged, isQuickStart)`, `SetLobbyState(MultiplayerLobbyState)`, `SetLobbyPlayerData(LobbyPlayerData)`, `SetStartGameEnabled(CannotStartGameReason)`, `SetPlayersMissingLevelText(string)`; Events `selectBeatmapEvent`, `selectModifiersEvent`, `startGameOrReadyEvent`, `cancelGameOrUnreadyEvent`. ⚠️ `allowSongSelection=false` blendet auch den gewählten Song aus → für Gäste `true` | 1.40.8 |
| `ServerPlayerListViewController` | Affinity-Prefix überspringt `DidActivate`/`DidDeactivate` (liest sonst die getrennte Vanilla-Sitzung → NRE); Tabelle `_gameServerPlayersTableView.SetData(List<IConnectedPlayer>, ILobbyPlayersDataModel, hasKick, …)`, `kickPlayerEvent(string userId)`; `_invitePlayerButton` ausgeblendet | 1.40.8 |
| `IConnectedPlayer` (BGNetCore), `ILobbyPlayersDataModel`, `LobbyPlayerData` (DataModels) | eigene Implementierungen `XcConnectedPlayer`, `XcLobbyPlayersDataModel` | 1.40.8 |
| `LevelSelectionFlowCoordinator` | Unterklasse `XcLevelSelectionFlowCoordinator` (Overrides `enableCustomLevels`, `actionButtonText`, `ActionButtonWasPressed`, `BackButtonWasPressed`; `Setup(new State(LevelCategory.All, …))`). Nicht `MultiplayerLevelSelectionFlowCoordinator`: schließt sich ohne Vanilla-Sitzung sofort, keine Custom-Songs | 1.40.8 |
| `SelectModifiersViewController` | `Setup(GameplayModifiers)`, `gameplayModifiers` (Übernahme beim Zurück-Knopf) | 1.40.8 |
| `GameplaySetupViewController` | `Setup(false, true, true, true, PlayerSettingsPanelLayout.Multiplayer)` als linker Bildschirm (Tabs: Multiplayer, Player Options, Environments, Colors; die Umgebung gilt, weil jeder ein Solo-Level mit `playerData.overrideEnvironmentSettings` startet): `showMultiplayer` stellt den Original-Tab „Multiplayer“ an den Anfang; `RefreshContent` → `TextSegmentedControl.SetTexts` → `ReloadData` wählt immer Segment 0, der Tab ist also vorausgewählt. Panel: `_multiplayerSettingsPanelController` (privat, `MultiplayerSettingsPanelController`, 90 × 62, `VerticalLayoutGroup`) mit `HideConnectionSettings(bool)` (Original-`ServerCodeView`) und `HideSpectateSettings(bool)`; XC blendet beide aus und hängt `UI/RoomOptionsTab` hinein (beim Verlassen wiederhergestellt) | 1.40.8 |
| `MultiplayerResultsViewController` | `Init(MultiplayerResultsData, BeatmapKey, true, true)`, `backToLobbyPressedEvent`, `backToMenuPressedEvent`. `MultiplayerResultsData` per `FormatterServices.GetUninitializedObject` + private Felder `_gameId`, `_localPlayerResultData`, `_otherPlayersData`, `_allPlayersSortedData` | 1.40.8 |
| `SimpleDialogPromptViewController` | `Init(title, message, button1, [button2,] Action<int>)` (Verlassen bestätigen) | 1.40.8 |
| FlowCoordinator | `ReplaceTopViewController(vc, cb, AnimationType, AnimationDirection)`, `Set{Left,Right,Bottom}ScreenViewController`, `TransitionDidFinish` (erneut abgleichen, weil Wechsel während Animationen ignoriert werden) | 1.40.8 |

Neue Referenzen: `BGNetCore`, `BGLib.Polyglot`, `Interactable`. ⚠️ `BGNetCore` hat ein globales `LevelInfo` (→ unser Typ heißt `InstalledLevel`).

## H2 Level starten (Solo)
`MenuTransitionsHelper : MonoBehaviour` (Main.dll), im Menü-Container injizierbar.

```
StartStandardLevel(string gameMode, in BeatmapKey beatmapKey, BeatmapLevel beatmapLevel,
    OverrideEnvironmentSettings overrideEnvironmentSettings, ColorScheme playerOverrideColorScheme,
    bool playerOverrideLightshowColors, ColorScheme beatmapOverrideColorScheme,
    GameplayModifiers gameplayModifiers, PlayerSpecificSettings playerSpecificSettings,
    PracticeSettings practiceSettings, EnvironmentsListModel environmentsListModel,
    string backButtonText, bool useTestNoteCutSoundEffects, bool startPaused,
    Action beforeSceneSwitchToGameplayCallback, Action<DiContainer> afterSceneSwitchToGameplayCallback,
    Action<StandardLevelScenesTransitionSetupDataSO, LevelCompletionResults> levelFinishedCallback,
    Action<StandardLevelScenesTransitionSetupDataSO, LevelCompletionResults> levelRestartedCallback,
    RecordingToolManager.SetupData? recordingToolData = null)
```
Zweite Überladung: zusätzlich `IBeatmapLevelData beatmapLevelData` nach `beatmapLevel`; Restart-Callback dann `Action<LevelScenesTransitionSetupDataSO, LevelCompletionResults>`.

So ruft das Spiel es selbst auf (`SinglePlayerLevelSelectionFlowCoordinator`): `gameMode = "Solo"`, `startPaused = false`, Farben aus `ColorSchemesSettings.GetOverrideColorScheme()` / `ShouldOverrideLightshowColors()` und `beatmapLevel.GetColorScheme(characteristic, difficulty)`, Back-Text `Localization.Get("BUTTON_MENU")`. `EnvironmentsListModel` ist im Menü injizierbar.

| Typ | Details | Verified |
|---|---|---|
| `PracticeSettings` (DataModels) | `PracticeSettings(float startSongTime, float songSpeedMul)`; Properties `startSongTime`, `songSpeedMul`, `startInAdvanceAndClearNotes` (Standard true); `const float kDelayBeforeStart = 1f` | 1.40.8 |
| `GameplayModifiers` (GameplayCore) | `GameplayModifiers(EnergyType energyType, bool noFailOn0Energy, bool instaFail, bool failOnSaberClash, EnabledObstacleType enabledObstacleType, bool noBombs, bool fastNotes, bool strictAngles, bool disappearingArrows, SongSpeed songSpeed, bool noArrows, bool ghostNotes, bool proMode, bool zenMode, bool smallCubes)`. Enums: `EnergyType {Bar, Battery}`, `EnabledObstacleType {All, FullHeightOnly, NoObstacles}`, `SongSpeed {Normal, Faster, Slower, SuperFast}` (×1 / 1.2 / 0.85 / 1.5) | 1.40.8 |
| `PlayerDataModel.playerData` → `PlayerData.playerSpecificSettings`, `.overrideEnvironmentSettings`, `.colorSchemesSettings` | public Getter | 1.40.8 |

## H3 Level-Ende
- Callback: `Action<StandardLevelScenesTransitionSetupDataSO, LevelCompletionResults>`. Kommt **nach** der Rückkehr ins Menü. Bei `levelEndAction == Restart` wird stattdessen der Restart-Callback gerufen.
- `LevelCompletionResults` (GameplayCore), public readonly Felder: `levelEndStateType` (`Incomplete, Cleared, Failed`), `levelEndAction` (`None, Quit, Restart`), `modifiedScore`, `multipliedScore`, `maxCombo`, `missedCount`, `badCutsCount`, `goodCutsCount`, `energy`, `endSongTime`, `fullCombo`, `rank`, `invalidated`.

## H4 Level-Daten
| Member | Assembly | Verified |
|---|---|---|
| `BeatmapLevelsModel.GetBeatmapLevel(string levelId) : BeatmapLevel?` (injiziert), `GetAllPacks()` → `BeatmapLevelPack.AllBeatmapLevels()`. ⚠️ `ostAndExtrasBeatmapLevelsRepository` bleibt leer. Besitz: `entitlements.GetLevelEntitlementStatusAsync(levelId, ct) == EntitlementStatus.Owned` (braucht Referenz AdditionalContentModel.Interfaces); DLC-Levels sind auch ohne Besitz geladen | DataModels | 1.40.8 |
| `readonly struct BeatmapKey(string levelId, BeatmapCharacteristicSO beatmapCharacteristic, BeatmapDifficulty difficulty)` | DataModels | 1.40.8 |
| `BeatmapCharacteristicCollection.GetBeatmapCharacteristicBySerializedName(string)` (injiziert); `BeatmapCharacteristicSO.serializedName`, `.icon` (Sprite, Song-Karte) | DataModels | 1.40.8 |
| Objektzahlen wie `StandardLevelDetailView.CalculateAndSetContentAsync`: `BeatmapLevelsEntitlementModel.GetLevelDataVersionAsync(string, CancellationToken)` → `BeatmapLevelsModel.LoadBeatmapLevelDataAsync(string, BeatmapLevelDataVersion, CancellationToken) : LoadBeatmapLevelDataResult` (`isError`, `beatmapLevelData`) → `BeatmapDataLoader.LoadBasicBeatmapDataAsync(IBeatmapLevelData, BeatmapKey) : BeatmapDataBasicInfo?` (`cuttableNotesCount`, `obstaclesCount`, `bombsCount`). Custom-Maps haben in `BeatmapBasicData` 0 Noten. Alle drei im Menü-Kontext injiziert (der Song-Browser bekommt sie dort). **Genutzt:** `Game/V1_40_8/LevelCountsSource` (Menü-Installer) | DataModels | 1.40.8 |
| `BeatmapDifficulty { Easy, Normal, Hard, Expert, ExpertPlus }` (gleiche Reihenfolge wie `XC.Protocol.Models.Difficulty`) | BeatmapCore | 1.40.8 |
| `SongCore.Loader.GetLevelByHash(string hash)` (static, sucht `custom_level_` + Hash in Großbuchstaben), `GetLevelById(string)`, `Loader.Instance.RefreshSongs(bool fullRefresh = true)`, `static event Action<Loader, ConcurrentDictionary<string, BeatmapLevel>> SongsLoadedEvent`, `static bool AreSongsLoaded`. ⚠️ `CustomLevels` ist nach **Ordnerpfad** geschlüsselt, nicht nach Hash | SongCore | 1.40.8 |

| SongCore **Genutzt:** `Loader.Instance.RefreshSongs(fullRefresh: false)` + `SongsLoadedEvent` nach einem Download (`Game/V1_40_8/SongCoreLibrary`); Custom-Level-Ordner `<InstallPath>/Beat Saber_Data/CustomLevels` | SongCore | 3.15.3 |

## H5 Song-Zeit
- `AudioTimeSyncController : MonoBehaviour, IAudioTimeSource`: `songTime`, `startSongTime`, `songTimeOffset`, `timeScale`, `songLength`, `state` (`Playing, Paused, Stopped`), `isReady`, `isAudioLoaded`, `StartSong(float startTimeOffset = 0f)`, `SeekTo(float)`, `Pause()`, `Resume()`, `event Action stateChangedEvent`.
- Startablauf (`StandardLevelGameplayManager`, private `Start()`-Coroutine): wartet auf `GameSongController.waitUntilIsReadyToStartTheSong` (= Audio geladen), dann `GameSongController.StartSong()`, danach `public event Action levelDidStartEvent`.
- **Genutzt (synchroner Start):** Affinity-Prefix auf `GameSongController.StartSong(float songTimeOffset)` hält den Aufruf an (`XC.Multiplayer/Game/V1_40_8/Patches/SongStartPatch`). Freigabe ruft `StartSong(offset + Verspätung)`; `AudioTimeSyncController.StartSong` spult per `SeekTo` vor. Solange gehalten, steht die Song-Zeit still.

## H5b Menü-Musik (#4)
- `SongPreviewPlayer` (Main, im Menü injizierbar): `CrossfadeTo(AudioClip clip, float musicVolume, float startTime, float duration, Action onFadeOutCallback)`, `CrossfadeToDefault()`. Audio: `BeatmapLevel.previewMediaData.GetPreviewAudioClip()` (Task) + `BeatmapLevel.songTimeOffset`. **Genutzt:** `Game/V1_40_8/LobbyMusic`. Braucht Referenz `UnityEngine.AudioModule`. Verified 1.40.8.

## H6 Live-Score (Main.dll, alles public)
- `ScoreController : IScoreController`: `multipliedScore`, `modifiedScore`, `immediateMaxPossibleModifiedScore`, `event Action<int,int> scoreDidChangeEvent` (multiplied, modified).
- `ComboController : IComboController`: `maxCombo`, `event Action<int> comboDidChangeEvent`, `comboBreakingEventHappenedEvent`. Kein Property für die aktuelle Combo → aus dem Event mitzählen.
- `RelativeScoreAndImmediateRankCounter`: `relativeScore` (0..1), `event Action relativeScoreOrImmediateRankDidChangeEvent`.
- `GameEnergyCounter : IGameEnergyCounter`: `energy` (0..1), `event Action<float> gameEnergyDidChangeEvent`.
- `BeatmapObjectManager`: `event Action<NoteController> noteWasMissedEvent`, `event NoteWasCutDelegate noteWasCutEvent` mit `delegate void NoteWasCutDelegate(NoteController, in NoteCutInfo)`.

## H8 Posen (Phase 5)
- Kopf: `Camera.main.transform`. Hände: `VRController` (HMLib) mit `node` (`XRNode.LeftHand/RightHand`, UnityEngine.XRModule), `position`, `rotation`; nur aktive Controller zählen (Menü und Level haben eigene). **Genutzt:** `Game/V1_40_8/PoseSource`. Darstellung mit `GameObject.CreatePrimitive` (Collider entfernt, UnityEngine.PhysicsModule) und Shader `Sprites/Default` (im Spiel vorhanden, glüht durch Bloom; `Custom/SimpleLit`/`Custom/Glowing`/`Unlit/Color` sind per `Shader.Find` nicht verfügbar). Verified 1.40.8.

## H8a Original-Avatare
- `BeatSaber.AvatarCore.AvatarSystemCollection` (im Menü-Container, wird in `MenuAvatarCapture` für Levels festgehalten): `anyAvatarCreated`, `GetMultiplayerAvatarsData(PlayerData.selectedAvatarSystemTypeId)`, `GetAvatarSystem(uint)`. `IAvatarSystem.InstantiateAvatar(AvatarDisplayContext.MultiplayerGameplay, 0, null)` → `Avatar` (`SetVisualDataProvider(new StaticAvatarVisualDataProvider(MultiplayerAvatarsData))`). Pose: `BeatSaber.BeatAvatarSDK.BeatAvatarPoseController.UpdateTransforms(headPos, lPos, rPos, headRot, lRot, rRot)` (lokal zur Avatar-Wurzel). Änderungen: `AvatarDataModel.didChangeAvatarDataEvent`. `MultiplayerAvatarsData(List<MultiplayerAvatarData(uint, byte[])>, IEnumerable<uint>)` (GameplayCore). Keine Vanilla-Sitzung nötig. **Genutzt:** `Game/V1_40_8/VanillaAvatars`. Verified 1.40.8.

## H8c Lobby-Erweiterungen (Browser, Quick Play, Countdown)
- **Server-Browser:** `GameServerBrowserViewController` (in 1.40.8 nur noch serialisierte Felder ohne Logik): `_gameServersListTableView` (`GameServersListTableView.SetData(IEnumerable<INetworkPlayer>, bool)`, `joinButtonPressedEvent`), `_mainLoadingControl`/`_smallLoadingControl` (`LoadingControl.ShowLoading/ShowText/Hide`, `didPressRefreshButtonEvent`), `_createServerButton`, `_filterServersButton`, `_filterText`. Zeilen lesen `INetworkPlayer.userName`, `currentPartySize`, `configuration.maxPlayerCount`, `selectionMask` (`GameServerListTableCell.SetData`). Die Liste merkt sich die Auswahl per Referenz → Einträge aktualisieren statt ersetzen. Ein Text ohne Lokalisierung („!Not Defined!") wird ausgeblendet. **Genutzt:** `Ui/ServerBrowserPresenter`, `Ui/XcBrowserEntry`.
- **Quick Play:** `JoinQuickPlayViewController.Setup(QuickPlaySetupData, MultiplayerModeSettings)`, `didFinishEvent(bool)`, `multiplayerModeSettings.quickPlayBeatmapDifficulty`; `_beatmapDifficultyDropdown.includeAllDifficulties` (vor dem ersten Zeigen setzen) und `_songPacksDropdown` (Zeile ausgeblendet). Modus-Knöpfe: `MultiplayerModeSelectionViewController.MenuButton.QuickPlay/GameBrowser`.
- **Lobby-Zustände:** `LobbySetupViewController.SetLobbyState`: `GameStarting` = Host ohne Start, Unready nicht klickbar (Lobby-Countdown); `LobbyCountdown` = Unready möglich (Warten auf Downloads). `_startGameReadyButton` dient als Anker für Status und *Join*/*Watch*.
- **Spiel-Symbole** (BSML `#Name`): `ArcVisibilityIcon`, `RandomIcon`, `GlobalIcon`, `LockIcon` (in den Spiel-Assets gefunden). Offenes Schloss und Auge gibt es nicht; die Titel-Knöpfe nutzen eigene Icons (`UI/Icons`, erzeugt von `tools/scripts/make_icons.py`, BSML-Pfad `XC.Multiplayer:XC.Multiplayer.UI.Icons.<name>.png`).
- **Titel-Knöpfe:** `ScreenSystem.titleViewController` (über `FlowCoordinator._screenSystem`, privat) und `TitleViewController._text` (privat, `TextMeshProUGUI`); XC hängt `UI/TitleIcons` als letztes Kind in die Titelansicht und setzt sie rechts neben `_text.textBounds`. Die Titelansicht teilen sich alle FlowCoordinators, daher nur in Lobby und XC-Song-Browser sichtbar. Während ein Kind-FlowCoordinator angezeigt wird, ist der Eltern-Coordinator `isActivated == false`. Fester Platz: rechter Rand des Titels **mit** Code (`TMP_Text.GetPreferredValues(string)`, Titel ist zentriert; horizontaler Teil von `TextAlignmentOptions` im unteren Byte). BSML `icon-button` (Vorlage: Practice-Knopf) legt das Icon in eine `Content`-Gruppe mit großem Innenabstand; `pad` setzt diesen. **Genutzt:** `Ui/XcLobbyFlowCoordinator.UpdateTitleIcons`. Verified 1.40.8.
- **Addressables:** Gong `Assets/Audio/SFX/Multiplayer/MultiplayerLobbyGong.wav` (`Addressables.LoadAssetAsync<AudioClip>`, `Unity.Addressables`/`Unity.ResourceManager`). Das Prefab `Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab` hat in 1.40.8 keine eigene Logik mehr (Texte mit Skalierung/Alpha 0, gesteuert von einer Timeline der Multiplayer-Szene, die Stimme ist Teil der Szene) und bleibt allein unsichtbar; XC zeichnet „READY!/SET!/GO!" deshalb selbst (BSML-FloatingScreen, ein TextMeshPro mit Standardmaterial wird vom Bloom des Spiels verschluckt). **Genutzt:** `LobbySounds`, `IntroCountdown`. Verified 1.40.8.

## H8d Hauptmenü, Pause, Rangliste, BetterSongSearch
- **Online-Knopf:** `MainFlowCoordinator.HandleMainMenuViewControllerDidFinish(MainMenuViewController, MainMenuViewController.MenuButton)` (privat), `MenuButton.Multiplayer` = „Online“. Prefix öffnet XC Multiplayer über `IXcPages.OpenFromMainMenu`. **Genutzt:** `Patches/OnlineButtonPatch`.
- **Pause:** `PauseController.Pause()` ist der einzige Einstieg (Pause-Knopf, Fokusverlust, Start pausiert). Prefix überspringt ihn in Multiplayer-Runden; „Menu" ruft `IReturnToMenuController.ReturnToMenu()`. **Genutzt:** `Patches/PausePatch`, `Gameplay/MultiplayerPauseMenu`.
- **Rangliste:** `PlatformLeaderboardViewController.SetData(in BeatmapKey)` (rechter Bildschirm der Lobby, wie in der Solo-Auswahl). Umschalter Lobby/Global als Kind von `ScreenSystem.rightScreen` (HMUI `Screen`, eigenes Canvas, 120 × 80 Einheiten, Maßstab 0,03), unten innen, damit er beim Tausch der Ansicht bleibt; `PlatformLeaderboardViewController.rectTransform.anchoredPosition` wird in der XC-Lobby um 9 Einheiten angehoben und danach exakt zurückgesetzt (die Solo-Auswahl nutzt dieselbe Ansicht). **Genutzt:** `Ui/XcLobbyFlowCoordinator.ShowRightScreen`, `UI/RightScreenSwitcher`.
- **Scrollen:** `HMUI.ScrollView` (HMUI.dll): öffentlich `_scrollType` (`PageSize`/`FixedCellSize`/`FocusItems`), `_fixedCellSize`, `_scrollItemRelativeThresholdPosition`, `_pageStepNormalizedSize`; privat `_smooth`, `_joystickScrollSpeed` (Standard 60), `_joystickQuickSnapMaxTime`. Der Joystick verschiebt das Ziel um `y · Δt · Geschwindigkeit`, beim Loslassen rastet es je nach Typ ein. BSMLs `scroll-view` kopiert die EULA-Ansicht; XC übernimmt die Werte vom Player-Options-Panel (`GameplaySetupViewController._playerSettingsPanelController`, selbst eine `ScrollView`). **Genutzt:** `Ui/XcLobbyFlowCoordinator.MatchPlayerOptionsScrolling`. Verified 1.40.8.
- **BetterSongSearch 0.8.1** (optional, Reflection + direktes Harmony, interne Typen): `BetterSongSearch.UI.Manager.ShowFlow(bool)` öffnet BSS auf dem jüngsten FlowCoordinator und kehrt dorthin zurück. In der XC-Lobby: Prefix auf `SelectedSongView.PlaySong(SongSearchSong)` (schließt BSS über `BSSFlowCoordinator.Close(bool, bool)`, meldet `SongSearchSong.GetCustomLevelIdString()`; bei frisch geladenen Songs läuft erst BSS' eigenes Neuladen, das `PlaySong` danach erneut aufruft), Postfix auf `SelectedSongView.SetIsDownloaded(bool, bool)` benennt `playButton` in „Select“ um. BSS 0.8.1 hängt außerdem per Postfix auf `GameplaySetupViewController.RefreshContent` eine Zelle „Better Song Search“ an die obere Tab-Leiste (`BSMLBackground/BSMLTabSelector`), sichtbar nur bei `_showMultiplayer`; deren Auswahl ruft `Manager.ShowFlow()`. In der XC-Lobby ist sie damit der Weg zu BSS. Vorauswahl im Song-Browser: `LevelSelectionFlowCoordinator.State(All, SongCore.Loader.CustomLevelsPack, BeatmapKey, level)`. **Genutzt:** `ModAdapters/BetterSongSearchAdapter`, `Ui/XcLevelSelectionFlowCoordinator.Open`. Verified 1.40.8.

## H8e Lobby-Karte, Schwierigkeit, Counters+
- **Level-Daten ohne Laden:** `BeatmapLevel.GetDifficultyBeatmapData(BeatmapCharacteristicSO, BeatmapDifficulty)` → `BeatmapBasicData` (`notesCount`, `obstaclesCount`, `bombsCount`, `noteJumpMovementSpeed` (OST: 0 → `BeatmapDifficulty.DefaultNoteJumpMovementSpeed()`), `noteJumpStartBeatOffset`, `mappers`), `GetDifficulties(characteristic)`, `songDuration`, `beatsPerMinute`, `previewMediaData.GetCoverSpriteAsync()`. **Genutzt:** `LevelInfoSource`.
- **Lobby-Anker:** `LobbySetupViewController._modifiersSelectionView` (`EditableModifiersSelectionView`) und `_startGameReadyButton`: XC-Elemente werden dazwischen bzw. darunter positioniert (eigene Objekte mit `LayoutElement.ignoreLayout`, das Original-Layout bleibt unberührt). Spielerliste: Zellen haben Rich Text aus, XC schaltet ihn nach `SetData` ein (Ping-Farbe).
- **Segmente:** `HMUI.TextSegmentedControl` (Assembly `SegmentedControl.dll`, über BSML `text-segments`), `SetTexts`, `SelectCellWithNumber`.
- **Counters+ 2.3.11** (für 1.40.0, Repo NuggoDEV/CountersPlus; optional): eigener Zähler über das Manifest-Feature `CountersPlus.CustomCounter` (`CounterLocation`, `ConfigDefaults`) und `CountersPlus.Counters.Custom.BasicCustomCounter` (`CounterInit`/`CounterDestroy`, `CanvasUtility.CreateTextFromSettings(Settings)`). Counters+ ist gegen net48 gebaut (`ResolveAssemblyReferenceIgnoreTargetFrameworkAttributeVersionMismatch`). Die Datei wird nur kompiliert, wenn `Plugins/Counters+.dll` beim Bauen vorhanden ist. **Genutzt:** `ModAdapters/CountersPlusLiveCounter`. Verified 1.40.8.

## H6b Noten-Ereignisse (#3 Stufe B)
- `BeatmapObjectManager.noteWasCutEvent` (`NoteWasCutDelegate(NoteController, in NoteCutInfo)`, `NoteCutInfo.allIsOK`), `noteWasMissedEvent`, `noteWasSpawnedEvent`, `noteWasDespawnedEvent`; `NoteData.time` (Sekunden), `lineIndex`, `noteLineLayer`, `colorType`, `gameplayType` (Bomb). `NoteController.Dissolve(float)` lässt eine Note beim Zuschauer verschwinden. **Genutzt:** `NoteEventSource`, `NoteReplay`. Verified 1.40.8.
- SongCore: Ordner eines Custom-Levels über `Loader.CustomLevelLoader._loadedBeatmapSaveData[levelId].customLevelFolderInfo.folderPath` (privat, FieldAccessor). **Genutzt:** `SongCoreLibrary.FolderOf` (Map-Weitergabe).

## H6c Level auf den Bahnen der anderen
- `IReadonlyBeatmapData.GetBeatmapDataItems<NoteData>(0)` / `<ObstacleData>(0)` (Noten, Bomben, Wände: `time`, `duration`, `lineIndex`, `lineLayer`, `width`, `height`), `NoteCutDirectionExtensions.RotationAngle` + `NoteData.cutDirectionAngleOffset`, `AudioTimeSyncController.songTime`, `ColorManager.ColorForType(ColorType)` / `obstaclesColor`. **Genutzt:** `LaneNoteSource`.
- Noten-Modelle: das Original hat eigene Prefabs für andere Spieler (`MultiplayerConnectedPlayerInstaller._multiplayerGameNoteControllerPrefab` usw.), die aber nur in der Multiplayer-Szene existieren. XC kopiert deshalb beim ersten lokalen Sprung (`BeatmapObjectManager.noteDidStartJumpEvent`) Mesh, Materialien und Property-Block aller `MeshRenderer` unter `NoteController.noteTransform`; Pfeil/Punkt aus `ColorNoteVisuals._arrowMeshRenderers` / `_circleMeshRenderers` (privat), Farbe über `_Color`, `_Cutout` auf 0. Verified 1.40.8.

## H8f Säbel der anderen
- `SaberModelContainer._saberModelControllerPrefab` und `._saber` (privat) der lokalen Säbel; Instanz über den Level-`DiContainer` (`ColorManager` wird injiziert), `SaberModelController.InitColor(SaberType)`, Leuchtspur über `SaberModelController._saberTrail` (privat) → `SaberTrail.Setup(Color, IBladeMovementData)` mit eigenem `SaberMovementData.AddNewData(top, bottom, TimeHelper.time)` pro Frame; Klingenpunkte aus `Saber._saberBladeTopTransform` / `_saberBladeBottomTransform`. Ersetzt eine Säbel-Mod das Prefab durch eine Unterklasse (z. B. CustomSabersLite 1.0.3: `LiteSaberModelController`, zeichnet erst nach seinem eigenen `PreInit(Transform, Saber)` mit echtem `Saber`), bekommen die anderen das Original-Modell: das Prefab, auf das das `SaberModelContainer`-Asset (nicht die Szenen-Instanz) verweist, sonst ein unverändertes `SaberModelController`-Asset (`BasicSaberModel`, nicht `BasicSaberModelHologram`). **Genutzt:** `SaberModels`. Zuschauer blenden nur Säbel unter einem `Saber` aus (`SpectatorView`). Verified 1.40.8.
- Zufalls-Avatar für Spieler ohne Avatar-Daten: `IAvatarSystem.__GetRandomizedMultiplayerAvatarsData()` mit `UnityEngine.Random.InitState(Seed aus dem Namen)` (Zustand wird danach wiederhergestellt), damit alle Clients denselben sehen. **Genutzt:** `VanillaAvatars.CreateRandomLookAsync`.

## H8b Zuschauen (#3)
- Eigene Säbel ausblenden: `SaberModelController` (Main) → `gameObject.SetActive(false)` (Modell + Trail), die `Saber`-Logik bleibt aktiv. Noten weg über den Zen-Modus (`GameplayModifiers.zenMode`). **Genutzt:** `Game/V1_40_8/SpectatorView`. Verified 1.40.8.

## Fremd-Mods (Soft-Disable, #5)
| Mod | Ziel | Art | Verified |
|---|---|---|---|
| IntroSkip 4.0.6 | `IntroSkip.Installers.IntroSkipGameInstaller.InstallBindings()` (internal) | Harmony-Prefix per Name (Affinity unmöglich ohne `typeof`), `XC.Multiplayer/Game/V1_40_8/ModAdapters/IntroSkipAdapter`. Fehlt der Typ, bleibt der Adapter aus und der Server blockiert wie gehabt | 1.40.8 |

## H9 Spieler-Identität
- **Genutzt:** `MultiplayerSession` (Name und Steam-ID im Hello; `[InjectOptional]` im App-Container funktioniert).
- `IPlatformUserModel` (**PlatformUserModel.dll**): `Task<UserInfo> GetUserInfo(CancellationToken)`. `UserInfo`: `platform` (`Test, Steam, Oculus, PS4, PS5`), `platformUserId`, `userName`.

## H10 Pause
- `PauseController`: Events `didPauseEvent`, `didStartToResumeEvent`, `didResumeEvent`, `didReturnToMenuEvent`, `event Action<Action<bool>> canPauseEvent`.
- `IGamePause`: `isPaused`, `didPauseEvent`, `willResumeEvent`, `didResumeEvent`.
- **Genutzt (`PausePatch`):** Prefix auf `PauseController.Pause()` ersetzt im Multiplayer den Körper ohne `IGamePause.Pause` (stoppt Song/Audio/Score) und ohne `BeatmapObjectManager.Hide/PauseAllBeatmapObjects`: setzt `_pauseChangedStateTime` und `_paused` (privat), `SaberManager.disableSabers = true`, `PauseMenuManager.ShowMenu()`. *Continue* läuft über die Original-Handler (`IGamePause.WillResume/Resume` sind dann No-ops, `didResumeEvent` feuert). Restart: `PauseMenuManager._restartButton` (privat) wird in einem Postfix auf `PauseMenuManager.Start` ausgeblendet, ein Prefix auf `PauseMenuManager.RestartButtonPressed` (privat, auch Taste R) blockiert. Verified 1.40.8.
- Songzeit vs. Audio: `AudioTimeSyncController.songTime = Audiozeit − (songTimeOffset + _audioLatency)` (privat, Latenz-Kalibrierung aus den Einstellungen). **Genutzt:** `SongStartGate.DriftSec`.

## H11 Score-Upload (E4)
- `SiraUtil.Submissions.Submission` (gebunden bei `Location.Player`): `Ticket DisableScoreSubmission(string source, string? subsource = null)`, `Remove(Ticket)`. Kein „Prolong"-API in 3.2.1.

## Mod-Infrastruktur
| Member | Assembly | Genutzt | Verified |
|---|---|---|---|
| `[IPA.Plugin(RuntimeOptions.SingleStartInit)]`, `[IPA.Init]`, Logger `IPA.Logging.Logger` | IPA.Loader | `XC.Core/Plugin`, `XC.Sample/Plugin` | BSIPA 4.3.6 |
| `IPA.Loader.PluginManager.EnabledPlugins`, `PluginMetadata.Id`, `.Assembly`, `.HVersion` | IPA.Loader | `ModuleRegistry` | BSIPA 4.3.6 |
| `IPA.Utilities.UnityGame.UserDataPath` | IPA.Loader | `Plugin` (Config-Pfad) | BSIPA 4.3.6 |
| `SiraUtil.Zenject.Zenjector`: `Install<T>(Location, params object[])`, `Install(Location, Action<DiContainer>)`, `UseLogger(Logger?)`. `Location`: `App, Menu, StandardPlayer, …, Player, Singleplayer` | SiraUtil | `Plugin`, `ModuleInstallerBridge` | 3.2.1 |
| `SiraUtil.Affinity`: `IAffinity`, `AffinityPatch(Type, string?, …)`, `AffinityPrefix`/`AffinityPostfix`. Patch-Klasse als `IAffinity` binden (`BindInterfacesTo<T>()`) | SiraUtil | – | 3.2.1 |
| `SiraUtil.Logging.SiraLog`: `Info/Warn/Error/Debug(object)` | SiraUtil | `XC.Sample` | 3.2.1 |
| `Zenject.InstallerBase.InstallBindings()`, `DiContainer.Instantiate(Type)` | Zenject | `ModuleRegistry.RunInstaller` | 1.40.8 |

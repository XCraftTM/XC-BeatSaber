# Game Hooks

> Verified on 2026-11-25 against **Beat Saber 1.40.8_7379** (Unity 2022.3.33f1; BSIPA 4.3.6, SiraUtil 3.2.1, BSML 1.12.5, SongCore 3.15.3) and on 2026-12-12 against **Beat Saber 1.44.1_20239** (Unity 6 `6000.0.40f1`; BSIPA 4.3.7, SiraUtil 3.3.1, BSML 1.14.1, SongCore 3.16.0 — see [Beat Saber 1.44.1 Verified Deltas](#beat-saber-1441-unity-6-6000040f1-verified-deltas) below).
> Source: ILSpy decompilation, local only at `/home/CodeProjects/tools/decompiled/1.40.8` (never committed to the repo, Rule 9).
> For `private`/`internal` fields and methods, XC selectively uses `IPA.Utilities.FieldAccessor`, reflection, or Affinity/Harmony; an assembly publicizer is not needed.
> Game types without a namespace live in the global namespace.

**Used in** column: where XC uses the hook. "–" = verified, not yet used in code.

<a id="h1"></a>
## H1 Menu & UI (BSML / HMUI)
| Member | Assembly | Used in | Verified |
|---|---|---|---|
| `BeatSaberMarkupLanguage.MenuButtons.MenuButton(string text, string hoverHint, Action onClick, bool interactable = true)` | BSML | `XC.Core/UI/XcMenuButton` | 1.40.8 |
| `MenuButtons.RegisterButton(MenuButton)` / `UnregisterButton(MenuButton)`. Inject instead of `MenuButtons.Instance` (throws while the Menu container is being installed) | BSML | `XcMenuButton` | 1.40.8 |
| `BeatSaberUI.MainFlowCoordinator` (static), extensions `PresentFlowCoordinator(this FlowCoordinator, FlowCoordinator, Action = null, AnimationDirection = Horizontal, bool immediately = false, bool replaceTopViewController = false)`, `DismissFlowCoordinator(this FlowCoordinator, FlowCoordinator, Action = null, AnimationDirection = Horizontal, bool immediately = false)` | BSML | `XcMenuButton`, `XcFlowCoordinator` | 1.40.8 |
| `HMUI.FlowCoordinator` (**BeatSaber.ViewSystem.dll**): `protected abstract void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)`, `protected virtual void BackButtonWasPressed(ViewController)`, `ProvideInitialViewControllers(...)`, `SetTitle(string, ...)`, `showBackButton`. ⚠️ HMUI's `DismissFlowCoordinator` takes the callback and direction in the opposite order from the BSML extension | BeatSaber.ViewSystem | `XcFlowCoordinator` | 1.40.8 |
| `BeatSaberMarkupLanguage.ViewControllers.BSMLAutomaticViewController`, `BeatSaberMarkupLanguage.Attributes.ViewDefinitionAttribute(string)`, `UIValue`, macro `macro.for-each hosts='…'` | BSML | `ModuleListViewController` | 1.40.8 |

<a id="h1b"></a>
## H1b Vanilla Multiplayer UI (reused, `XC.Multiplayer/Game/V1_40_8/Ui`)
Scene instances are resolved from the Menu container (fallback: `Resources.FindObjectsOfTypeAll`). They are shared with vanilla multiplayer, which is never active at the same time.
| Component | API Used | Verified |
|---|---|---|
| `MultiplayerModeSelectionViewController` | `didFinishEvent(vc, MenuButton {QuickPlay, CreateServer, JoinWithCode, GameBrowser})`; private fields `_maintenanceMessageText` (and unused vanilla notices) are hidden via `FieldAccessor` on open and restored on leave | 1.40.8 |
| `ServerCodeEntryViewController` | `didFinishEvent(bool join, string code)`; confirm button is labeled "Ok" | 1.40.8 |
| `LobbySetupViewController` | `Setup(BeatmapLevelSelectionMask, isPartyOwner, allowSongSelection, allowModifierSelection, isManaged, isQuickStart)`, `SetLobbyState(MultiplayerLobbyState)`, `SetLobbyPlayerData(LobbyPlayerData)`, `SetStartGameEnabled(CannotStartGameReason)`, `SetPlayersMissingLevelText(string)`; events `selectBeatmapEvent`, `selectModifiersEvent`, `startGameOrReadyEvent`, `cancelGameOrUnreadyEvent`. ⚠️ `allowSongSelection=false` also hides the selected song → keep `true` for guests | 1.40.8 |
| `ServerPlayerListViewController` | Affinity prefix skips `DidActivate`/`DidDeactivate` (otherwise reads the disconnected vanilla session → NRE); table `_gameServerPlayersTableView.SetData(List<IConnectedPlayer>, ILobbyPlayersDataModel, hasKick, …)`, `kickPlayerEvent(string userId)`; `_invitePlayerButton` hidden | 1.40.8 |
| `IConnectedPlayer` (BGNetCore), `ILobbyPlayersDataModel`, `LobbyPlayerData` (DataModels) | custom implementations `XcConnectedPlayer`, `XcLobbyPlayersDataModel` | 1.40.8 |
| `LevelSelectionFlowCoordinator` | subclass `XcLevelSelectionFlowCoordinator` (overrides `enableCustomLevels`, `actionButtonText`, `ActionButtonWasPressed`, `BackButtonWasPressed`; `Setup(new State(LevelCategory.All, …))`). Not `MultiplayerLevelSelectionFlowCoordinator`: closes immediately without a vanilla session, no custom songs | 1.40.8 |
| `SelectModifiersViewController` | `Setup(GameplayModifiers)`, `gameplayModifiers` (applied when pressing Back) | 1.40.8 |
| `GameplaySetupViewController` | `Setup(false, false, true, false, PlayerSettingsPanelLayout.Multiplayer)` as the left screen | 1.40.8 |
| `MultiplayerResultsViewController` | `Init(MultiplayerResultsData, BeatmapKey, true, true)`, `backToLobbyPressedEvent`, `backToMenuPressedEvent`. `MultiplayerResultsData` created via `FormatterServices.GetUninitializedObject` + private fields `_gameId`, `_localPlayerResultData`, `_otherPlayersData`, `_allPlayersSortedData` | 1.40.8 |
| `SimpleDialogPromptViewController` | `Init(title, message, button1, [button2,] Action<int>)` (confirm leave) | 1.40.8 |
| FlowCoordinator | `ReplaceTopViewController(vc, cb, AnimationType, AnimationDirection)`, `Set{Left,Right,Bottom}ScreenViewController`, `TransitionDidFinish` (re-sync because transitions during animations are ignored) | 1.40.8 |

New references: `BGNetCore`, `BGLib.Polyglot`, `Interactable`. ⚠️ `BGNetCore` defines a global `LevelInfo` (→ our type is named `InstalledLevel`).

## H2 Starting a Level (Solo)
`MenuTransitionsHelper : MonoBehaviour` (Main.dll), injectable in the Menu container.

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
Second overload: additionally takes `IBeatmapLevelData beatmapLevelData` after `beatmapLevel`; the restart callback is then `Action<LevelScenesTransitionSetupDataSO, LevelCompletionResults>`.

How the game itself calls it (`SinglePlayerLevelSelectionFlowCoordinator`): `gameMode = "Solo"`, `startPaused = false`, colors from `ColorSchemesSettings.GetOverrideColorScheme()` / `ShouldOverrideLightshowColors()` and `beatmapLevel.GetColorScheme(characteristic, difficulty)`, back button text `Localization.Get("BUTTON_MENU")`. `EnvironmentsListModel` is injectable in the Menu container.

| Type | Details | Verified |
|---|---|---|
| `PracticeSettings` (DataModels) | `PracticeSettings(float startSongTime, float songSpeedMul)`; properties `startSongTime`, `songSpeedMul`, `startInAdvanceAndClearNotes` (default true); `const float kDelayBeforeStart = 1f` | 1.40.8 |
| `GameplayModifiers` (GameplayCore) | `GameplayModifiers(EnergyType energyType, bool noFailOn0Energy, bool instaFail, bool failOnSaberClash, EnabledObstacleType enabledObstacleType, bool noBombs, bool fastNotes, bool strictAngles, bool disappearingArrows, SongSpeed songSpeed, bool noArrows, bool ghostNotes, bool proMode, bool zenMode, bool smallCubes)`. Enums: `EnergyType {Bar, Battery}`, `EnabledObstacleType {All, FullHeightOnly, NoObstacles}`, `SongSpeed {Normal, Faster, Slower, SuperFast}` (×1 / 1.2 / 0.85 / 1.5) | 1.40.8 |
| `PlayerDataModel.playerData` → `PlayerData.playerSpecificSettings`, `.overrideEnvironmentSettings`, `.colorSchemesSettings` | public getters | 1.40.8 |

## H3 Level Completion
- Callback: `Action<StandardLevelScenesTransitionSetupDataSO, LevelCompletionResults>`. Fires **after** returning to the menu. When `levelEndAction == Restart`, the restart callback is invoked instead.
- `LevelCompletionResults` (GameplayCore), public readonly fields: `levelEndStateType` (`Incomplete, Cleared, Failed`), `levelEndAction` (`None, Quit, Restart`), `modifiedScore`, `multipliedScore`, `maxCombo`, `missedCount`, `badCutsCount`, `goodCutsCount`, `energy`, `endSongTime`, `fullCombo`, `rank`, `invalidated`.

<a id="h4-level-daten"></a>
## H4 Level Data
| Member | Assembly | Verified |
|---|---|---|
| `BeatmapLevelsModel.GetBeatmapLevel(string levelId) : BeatmapLevel?` (injected), `GetAllPacks()` → `BeatmapLevelPack.AllBeatmapLevels()`. ⚠️ `ostAndExtrasBeatmapLevelsRepository` stays empty. Ownership: `entitlements.GetLevelEntitlementStatusAsync(levelId, ct) == EntitlementStatus.Owned` (requires reference `AdditionalContentModel.Interfaces`); DLC levels are loaded even if not owned | DataModels | 1.40.8 |
| `readonly struct BeatmapKey(string levelId, BeatmapCharacteristicSO beatmapCharacteristic, BeatmapDifficulty difficulty)` | DataModels | 1.40.8 |
| `BeatmapCharacteristicCollection.GetBeatmapCharacteristicBySerializedName(string)` (injected); `BeatmapCharacteristicSO.serializedName` | DataModels | 1.40.8 |
| `BeatmapDifficulty { Easy, Normal, Hard, Expert, ExpertPlus }` (same order as `XC.Protocol.Models.Difficulty`) | BeatmapCore | 1.40.8 |
| `SongCore.Loader.GetLevelByHash(string hash)` (static, looks up `custom_level_` + uppercase hash), `GetLevelById(string)`, `Loader.Instance.RefreshSongs(bool fullRefresh = true)`, `static event Action<Loader, ConcurrentDictionary<string, BeatmapLevel>> SongsLoadedEvent`, `static bool AreSongsLoaded`. ⚠️ `CustomLevels` is keyed by **folder path**, not by hash | SongCore | 1.40.8 |

| SongCore **Used in:** `Loader.Instance.RefreshSongs(fullRefresh: false)` + `SongsLoadedEvent` after a download (`Game/V1_40_8/SongCoreLibrary`); custom levels folder `<InstallPath>/Beat Saber_Data/CustomLevels` | SongCore | 3.15.3 |

<a id="h5-song-zeit"></a>
## H5 Song Time
- `AudioTimeSyncController : MonoBehaviour, IAudioTimeSource`: `songTime`, `startSongTime`, `songTimeOffset`, `timeScale`, `songLength`, `state` (`Playing, Paused, Stopped`), `isReady`, `isAudioLoaded`, `StartSong(float startTimeOffset = 0f)`, `SeekTo(float)`, `Pause()`, `Resume()`, `event Action stateChangedEvent`.
- Startup sequence (`StandardLevelGameplayManager`, private `Start()` coroutine): waits for `GameSongController.waitUntilIsReadyToStartTheSong` (= audio loaded), then `GameSongController.StartSong()`, then `public event Action levelDidStartEvent`.
- **Used in (synchronized start):** Affinity prefix on `GameSongController.StartSong(float songTimeOffset)` holds the call (`XC.Multiplayer/Game/V1_40_8/Patches/SongStartPatch`). Release calls `StartSong(offset + delay)`; `AudioTimeSyncController.StartSong` seeks forward via `SeekTo`. While held, song time remains paused.

## H5b Menu Music (#4)
- `SongPreviewPlayer` (Main, injectable in Menu): `CrossfadeTo(AudioClip clip, float musicVolume, float startTime, float duration, Action onFadeOutCallback)`, `CrossfadeToDefault()`. Audio: `BeatmapLevel.previewMediaData.GetPreviewAudioClip()` (Task) + `BeatmapLevel.songTimeOffset`. **Used in:** `Game/V1_40_8/LobbyMusic`. Requires reference `UnityEngine.AudioModule`. Verified 1.40.8.

## H6 Live Score (Main.dll, all public)
- `ScoreController : IScoreController`: `multipliedScore`, `modifiedScore`, `immediateMaxPossibleModifiedScore`, `event Action<int,int> scoreDidChangeEvent` (multiplied, modified).
- `ComboController : IComboController`: `maxCombo`, `event Action<int> comboDidChangeEvent`, `comboBreakingEventHappenedEvent`. No property for current combo → track it from the event.
- `RelativeScoreAndImmediateRankCounter`: `relativeScore` (0..1), `event Action relativeScoreOrImmediateRankDidChangeEvent`.
- `GameEnergyCounter : IGameEnergyCounter`: `energy` (0..1), `event Action<float> gameEnergyDidChangeEvent`.
- `BeatmapObjectManager`: `event Action<NoteController> noteWasMissedEvent`, `event NoteWasCutDelegate noteWasCutEvent` with `delegate void NoteWasCutDelegate(NoteController, in NoteCutInfo)`.

## H8 Poses (Phase 5)
- Head: `Camera.main.transform`. Hands: `VRController` (HMLib) with `node` (`XRNode.LeftHand/RightHand`, UnityEngine.XRModule), `position`, `rotation`; only active controllers count (menu and level have their own). **Used in:** `Game/V1_40_8/PoseSource`. Rendered with `GameObject.CreatePrimitive` (collider removed, UnityEngine.PhysicsModule) and shader `Sprites/Default` (present in the game, glows via bloom; `Custom/SimpleLit`/`Custom/Glowing`/`Unlit/Color` are not available via `Shader.Find`). Verified 1.40.8.

## H8a Vanilla Avatars
- `BeatSaber.AvatarCore.AvatarSystemCollection` (in the Menu container, captured in `MenuAvatarCapture` for levels): `anyAvatarCreated`, `GetMultiplayerAvatarsData(PlayerData.selectedAvatarSystemTypeId)`, `GetAvatarSystem(uint)`. `IAvatarSystem.InstantiateAvatar(AvatarDisplayContext.MultiplayerGameplay, 0, null)` → `Avatar` (`SetVisualDataProvider(new StaticAvatarVisualDataProvider(MultiplayerAvatarsData))`). Pose: `BeatSaber.BeatAvatarSDK.BeatAvatarPoseController.UpdateTransforms(headPos, lPos, rPos, headRot, lRot, rRot)` (local to avatar root). Changes: `AvatarDataModel.didChangeAvatarDataEvent`. `MultiplayerAvatarsData(List<MultiplayerAvatarData(uint, byte[])>, IEnumerable<uint>)` (GameplayCore). No vanilla session needed. **Used in:** `Game/V1_40_8/VanillaAvatars`. Verified 1.40.8.

## H8c Lobby Extensions (Browser, Quick Play, Countdown)
- **Server Browser:** `GameServerBrowserViewController` (in 1.40.8 only serialized fields remain, no logic): `_gameServersListTableView` (`GameServersListTableView.SetData(IEnumerable<INetworkPlayer>, bool)`, `joinButtonPressedEvent`), `_mainLoadingControl`/`_smallLoadingControl` (`LoadingControl.ShowLoading/ShowText/Hide`, `didPressRefreshButtonEvent`), `_createServerButton`, `_filterServersButton`, `_filterText`. Rows read `INetworkPlayer.userName`, `currentPartySize`, `configuration.maxPlayerCount`, `selectionMask` (`GameServerListTableCell.SetData`). The list tracks selection by reference → update entries in place instead of replacing them. An unlocalized text element ("!Not Defined!") is hidden. **Used in:** `Ui/ServerBrowserPresenter`, `Ui/XcBrowserEntry`.
- **Quick Play:** `JoinQuickPlayViewController.Setup(QuickPlaySetupData, MultiplayerModeSettings)`, `didFinishEvent(bool)`, `multiplayerModeSettings.quickPlayBeatmapDifficulty`; `_beatmapDifficultyDropdown.includeAllDifficulties` (set before showing for the first time) and `_songPacksDropdown` (row hidden). Mode buttons: `MultiplayerModeSelectionViewController.MenuButton.QuickPlay/GameBrowser`.
- **Lobby States:** `LobbySetupViewController.SetLobbyState`: `GameStarting` = host cannot start, unready not clickable (lobby countdown); `LobbyCountdown` = unready allowed (waiting for downloads). `_startGameReadyButton` serves as the anchor for the XC bar.
- **Game Icons** (BSML `#Name`): `ArcVisibilityIcon`, `RandomIcon`, `GlobalIcon`, `LockIcon` (found in the game assets).
- **Addressables:** Gong `Assets/Audio/SFX/Multiplayer/MultiplayerLobbyGong.wav` (`Addressables.LoadAssetAsync<AudioClip>`, `Unity.Addressables`/`Unity.ResourceManager`). The prefab `Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab` no longer has its own logic in 1.40.8 (texts have scale/alpha 0, driven by a Multiplayer scene timeline; the voice is part of the scene) and stays invisible on its own; therefore XC draws "READY!/SET!/GO!" itself (BSML FloatingScreen, since a TextMeshPro with the default material gets washed out by the game's bloom). **Used in:** `LobbySounds`, `IntroCountdown`. Verified 1.40.8.

## H8d Main Menu, Pause, Leaderboard, BetterSongSearch
- **Online button:** `MainFlowCoordinator.HandleMainMenuViewControllerDidFinish(MainMenuViewController, MainMenuViewController.MenuButton)` (private), `MenuButton.Multiplayer` = "Online". Prefix opens XC Multiplayer via `IXcPages.OpenFromMainMenu`. **Used in:** `Patches/OnlineButtonPatch`.
- **Pause:** `PauseController.Pause()` is the sole entry point (pause button, focus loss, start paused). Prefix skips it during multiplayer rounds; "Menu" calls `IReturnToMenuController.ReturnToMenu()`. **Used in:** `Patches/PausePatch`, `Gameplay/MultiplayerPauseMenu`.
- **Leaderboard:** `PlatformLeaderboardViewController.SetData(in BeatmapKey)` (right screen of the lobby, same as in solo selection). **Used in:** `Ui/XcLobbyFlowCoordinator.ShowRightScreen`.
- **BetterSongSearch 0.8.1** (optional, reflection + direct Harmony, internal types): `BetterSongSearch.UI.Manager.ShowFlow(bool)` opens BSS on top of the most recent FlowCoordinator and returns to it. In the XC lobby: prefix on `SelectedSongView.PlaySong(SongSearchSong)` (closes BSS via `BSSFlowCoordinator.Close(bool, bool)`, reports `SongSearchSong.GetCustomLevelIdString()`; for freshly downloaded songs, BSS's own reload runs first and calls `PlaySong` again afterward), postfix on `SelectedSongView.SetIsDownloaded(bool, bool)` renames `playButton` to "Select". Pre-selection in the song browser: `LevelSelectionFlowCoordinator.State(All, SongCore.Loader.CustomLevelsPack, BeatmapKey, level)`. **Used in:** `ModAdapters/BetterSongSearchAdapter`, `Ui/XcLevelSelectionFlowCoordinator.Open`. Verified 1.40.8.

## H8e Lobby Card, Difficulty, Counters+
- **Level metadata without loading:** `BeatmapLevel.GetDifficultyBeatmapData(BeatmapCharacteristicSO, BeatmapDifficulty)` → `BeatmapBasicData` (`notesCount`, `obstaclesCount`, `bombsCount`, `noteJumpMovementSpeed` (OST: 0 → `BeatmapDifficulty.DefaultNoteJumpMovementSpeed()`), `noteJumpStartBeatOffset`, `mappers`), `GetDifficulties(characteristic)`, `songDuration`, `beatsPerMinute`, `previewMediaData.GetCoverSpriteAsync()`. **Used in:** `LevelInfoSource`.
- **Lobby anchors:** `LobbySetupViewController._modifiersSelectionView` (`EditableModifiersSelectionView`) and `_startGameReadyButton`: XC elements are positioned between or below them (separate objects with `LayoutElement.ignoreLayout`, leaving the original layout untouched). Player list: cells have Rich Text disabled; XC enables it after `SetData` (for ping colors).
- **Segments:** `HMUI.TextSegmentedControl` (assembly `SegmentedControl.dll`, via BSML `text-segments`), `SetTexts`, `SelectCellWithNumber`.
- **Counters+ 2.3.11** (for 1.40.0, repo NuggoDEV/CountersPlus; optional): custom counter via the manifest feature `CountersPlus.CustomCounter` (`CounterLocation`, `ConfigDefaults`) and `CountersPlus.Counters.Custom.BasicCustomCounter` (`CounterInit`/`CounterDestroy`, `CanvasUtility.CreateTextFromSettings(Settings)`). Counters+ targets net48 (`ResolveAssemblyReferenceIgnoreTargetFrameworkAttributeVersionMismatch`). The file is only compiled if `Plugins/Counters+.dll` is present at build time. **Used in:** `ModAdapters/CountersPlusLiveCounter`. Verified 1.40.8.

## H6b Note Events (#3 Stage B)
- `BeatmapObjectManager.noteWasCutEvent` (`NoteWasCutDelegate(NoteController, in NoteCutInfo)`, `NoteCutInfo.allIsOK`), `noteWasMissedEvent`, `noteWasSpawnedEvent`, `noteWasDespawnedEvent`; `NoteData.time` (seconds), `lineIndex`, `noteLineLayer`, `colorType`, `gameplayType` (Bomb). `NoteController.Dissolve(float)` makes a note vanish for the spectator. **Used in:** `NoteEventSource`, `NoteReplay`. Verified 1.40.8.
- SongCore: folder of a custom level via `Loader.CustomLevelLoader._loadedBeatmapSaveData[levelId].customLevelFolderInfo.folderPath` (private, FieldAccessor). **Used in:** `SongCoreLibrary.FolderOf` (map sharing).

## H6c Level on Other Players' Lanes
- `IReadonlyBeatmapData.GetBeatmapDataItems<NoteData>(0)` / `<ObstacleData>(0)` (notes, bombs, walls: `time`, `duration`, `lineIndex`, `lineLayer`, `width`, `height`), `NoteCutDirectionExtensions.RotationAngle` + `NoteData.cutDirectionAngleOffset`, `AudioTimeSyncController.songTime`, `ColorManager.ColorForType(ColorType)` / `obstaclesColor`. **Used in:** `LaneNoteSource`.
- Note models: the base game has dedicated prefabs for remote players (`MultiplayerConnectedPlayerInstaller._multiplayerGameNoteControllerPrefab`, etc.), but they only exist in the Multiplayer scene. Therefore XC copies the mesh, materials, and property block of all `MeshRenderer`s under `NoteController.noteTransform` on the first local note jump (`BeatmapObjectManager.noteDidStartJumpEvent`); arrow/dot from `ColorNoteVisuals._arrowMeshRenderers` / `_circleMeshRenderers` (private), color via `_Color`, `_Cutout` set to 0. Verified 1.40.8.

## H8f Other Players' Sabers
- `SaberModelContainer._saberModelControllerPrefab` and `._saber` (private) of the local sabers; instantiated through the level `DiContainer` (`ColorManager` is injected), `SaberModelController.InitColor(SaberType)`, trail via `SaberModelController._saberTrail` (private) → `SaberTrail.Setup(Color, IBladeMovementData)` with a per-saber `SaberMovementData.AddNewData(top, bottom, TimeHelper.time)` each frame; blade endpoints from `Saber._saberBladeTopTransform` / `_saberBladeBottomTransform`. Saber mods that replace the prefab thus automatically apply to other players as well. **Used in:** `SaberModels`. Spectators only hide sabers parented under a `Saber` (`SpectatorView`). Verified 1.40.8.
- Random avatar for players without avatar data: `IAvatarSystem.__GetRandomizedMultiplayerAvatarsData()` with `UnityEngine.Random.InitState(seed from name)` (restoring RNG state afterward) so all clients see the same look. **Used in:** `VanillaAvatars.CreateRandomLookAsync`.
- `Addressables.LoadSceneAsync("MultiplayerGameplay", Additive, activateOnLoad: true)` (original countdown clips, `IntroCountdown` / Quest `xc_lobby_audio.cpp`; Zenject context suppressed while it loads, roots deactivated, scene unloaded right after). **Never load it with `activateOnLoad: false`:** a scene held or released un-activated blocks Unity's async operation queue, and the next `IAvatarSystem.InstantiateAvatar` never completes (remote players stayed placeholders; forced on a Quest 3 it hung in 3 of 3 cold starts). The clips have no other source: `MultiplayerCountdown*` are not addressable keys and `Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab` has no `MultiplayerIntroCountdown` component (the clips sit on the scene's instance). Verified 1.40.8 (PC + Quest).

## H8b Spectating (#3)
- Hide own sabers: `SaberModelController` (Main) → `gameObject.SetActive(false)` (model + trail), while `Saber` logic remains active. Notes hidden via Zen Mode (`GameplayModifiers.zenMode`). **Used in:** `Game/V1_40_8/SpectatorView`. Verified 1.40.8.
- Spectator panel input: in `StandardGameplay` the `EventSystem`, `VRInputModule` and `VRPointer` are components of one GameObject (`EventSystem`) inside the pause menu hierarchy, which is inactive in hierarchy unless the game is paused. Enabling the components there is not enough: an `EventSystem` that is inactive in hierarchy is not in `EventSystem.m_EventSystems`, `EventSystem.current` stays null and `VRInputModule.Process` never runs (lasers show, nothing is hovered or clicked). While spectating the object is re-parented to the scene root (`Transform.SetParent(null, false)`) and returned to its parent afterwards. `DeactivateVRControllersOnFocusCapture.LateUpdate` switches the menu controllers off every frame while the app has no input focus or the controller pose is invalid, and `VRPointer.Process` then disables itself; that is the game's own behaviour (headset off, system menu open) and only matters for unattended tests. **Used in:** PC `SpectatorView.LiftEventSystemOutOfPauseMenu`, Quest `MultiplayerBridge::ensureSpectatorPointersEnabled`. Verified 1.40.8 (PC and Quest); not re-checked on PC 1.44.1 / Quest 1.45.3.

## Third-Party Mods (Soft-Disable, #5)
| Mod | Target | Method | Verified |
|---|---|---|---|
| IntroSkip 4.0.6 | `IntroSkip.Installers.IntroSkipGameInstaller.InstallBindings()` (internal) | Harmony prefix by name (Affinity impossible without `typeof`), `XC.Multiplayer/Game/V1_40_8/ModAdapters/IntroSkipAdapter`. If the type is missing, the adapter stays inactive and the server blocks as usual | 1.40.8 |

## H9 Player Identity
- **Used in:** `XC.Multiplayer/Game/V1_40_8/PlatformUserSource` (behind `IPlatformUserSource`, sends name and platform ID in Hello; `[InjectOptional]` works in the App container).
- `IPlatformUserModel` (**PlatformUserModel.dll**): `Task<UserInfo> GetUserInfo(CancellationToken)`. `UserInfo`: `platform` (`Test, Steam, Oculus, PS4, PS5`), `platformUserId`, `userName`.

## H10 Pause
- `PauseController`: events `didPauseEvent`, `didStartToResumeEvent`, `didResumeEvent`, `didReturnToMenuEvent`, `event Action<Action<bool>> canPauseEvent`.
- `IGamePause`: `isPaused`, `didPauseEvent`, `willResumeEvent`, `didResumeEvent`.
- **Used in (`PausePatch`):** Prefix on `PauseController.Pause()` replaces the body in multiplayer without `IGamePause.Pause` (which stops song/audio/score) and without `BeatmapObjectManager.Hide/PauseAllBeatmapObjects`: sets `_pauseChangedStateTime` and `_paused` (private), `SaberManager.disableSabers = true`, `PauseMenuManager.ShowMenu()`. *Continue* runs through the original handlers (`IGamePause.WillResume/Resume` are then no-ops, `didResumeEvent` fires). Restart: `PauseMenuManager._restartButton` (private) is hidden in a postfix on `PauseMenuManager.Start`, and a prefix on `PauseMenuManager.RestartButtonPressed` (private, also blocks the R key) blocks it. Verified 1.40.8.
- Song time vs. audio: `AudioTimeSyncController.songTime = audioTime − (songTimeOffset + _audioLatency)` (private, audio latency calibration from settings). **Used in:** `SongStartGate.DriftSec`.

## H11 Score Submission (E4)
- `SiraUtil.Submissions.Submission` (bound at `Location.Player`): `Ticket DisableScoreSubmission(string source, string? subsource = null)`, `Remove(Ticket)`. No "Prolong" API in 3.2.1.

## Mod Infrastructure
| Member | Assembly | Used in | Verified |
|---|---|---|---|
| `[IPA.Plugin(RuntimeOptions.SingleStartInit)]`, `[IPA.Init]`, logger `IPA.Logging.Logger` | IPA.Loader | `XC.Core/Plugin`, `XC.Sample/Plugin` | BSIPA 4.3.6 |
| `IPA.Loader.PluginManager.EnabledPlugins`, `PluginMetadata.Id`, `.Assembly`, `.HVersion` | IPA.Loader | `ModuleRegistry` | BSIPA 4.3.6 |
| `IPA.Utilities.UnityGame.UserDataPath` | IPA.Loader | `Plugin` (config path) | BSIPA 4.3.6 |
| `SiraUtil.Zenject.Zenjector`: `Install<T>(Location, params object[])`, `Install(Location, Action<DiContainer>)`, `UseLogger(Logger?)`. `Location`: `App, Menu, StandardPlayer, …, Player, Singleplayer` | SiraUtil | `XC.Core/Plugin`, `ModuleRegistry` | 3.2.1 |
| `SiraUtil.Affinity`: `IAffinity`, `AffinityPatch(Type, string?, …)`, `AffinityPrefix`/`AffinityPostfix`. Bind patch class as `IAffinity` (`BindInterfacesTo<T>()`) | SiraUtil | `SongStartPatch`, `OnlineButtonPatch`, `ServerPlayerListPatch`, `PausePatch` | 3.2.1 |
| `SiraUtil.Logging.SiraLog`: `Info/Warn/Error/Debug(object)` | SiraUtil | `XC.Multiplayer`, `XC.Sample` | 3.2.1 |
| `Zenject.InstallerBase.InstallBindings()`, `DiContainer.Instantiate(Type)` | Zenject | `ModuleRegistry.RunInstaller` | 1.40.8 |

## Beat Saber 1.44.1 (Unity 6 `6000.0.40f1`) Verified Deltas
Verified on 2026-12-12 against **Beat Saber 1.44.1_20239** with BSIPA 4.3.7, SiraUtil 3.3.1, BSML 1.14.1, and SongCore 3.16.0 (`-p:GameVersion=1.44.1`, conditional symbol `BS_1_44_1`). All 7 Affinity/Harmony patches, all ~45 `FieldAccessor` targets, and all 3 Addressables keys (`MultiplayerIntroCountdown.prefab`, `MultiplayerLobbyGong.wav`, `MultiplayerGameplay`) are unchanged from `1.40.8`.

| Area | 1.40.8 | 1.44.1 (`BS_1_44_1`) | Handling in XC |
|---|---|---|---|
| Platform identity | `IPlatformUserModel` (`PlatformUserModel.dll`) | `OculusStudios.Platform.Core.IPlatform` (`user.userId`, `user.displayName`, `vendor`) in `OculusStudios.Platform.Core.dll` | Shared `IXcPlatformUserProvider` / `GamePlatformUserProvider` in `XC.Core` |
| Level start | `MenuTransitionsHelper.StartStandardLevel(...)` (20 args with `RecordingToolManager.SetupData?`) | 17 args taking `GameplayAdditionalInformation` (`BeatSaber.Destinations.dll`) | `#if BS_1_44_1` in `LevelLauncher` & `LevelStarter` |
| Multiplayer player interfaces | `IConnectedPlayer` (`BGNetCore.dll`), `GameServerPlayersTableView.SetData(List<IConnectedPlayer>, ...)` | `IBeatSaberConnectedPlayer : IConnectedPlayer` (`BeatSaber.Multiplayer.Core.dll`) with `compatibilityVersion`, `SetData(List<IBeatSaberConnectedPlayer>, ...)` | `#if BS_1_44_1` in `XcConnectedPlayer`, `XcBrowserEntry`, `LobbyPresenter` |
| Packet name clash | — | Global `KickPlayerPacket` in `BeatSaber.Multiplayer.Core.dll` | Fully qualified `XC.Protocol.Packets.Lobby.KickPlayerPacket` |
| Audio state enum | `AudioTimeSyncController.State` | `IAudioTimeSource.State` | `#if BS_1_44_1` in `SongStartGate` |
| Frame time helper | Static `TimeHelper.time` | Instance property `TimeHelper.Time` (DI-injectable) | Resolve `TimeHelper` from `DiContainer` in `SaberModels` |
| Spectator VR pointer | `VRPointer.EnabledLastSelectedPointer`, `VRInputModule.vrPointer` | `VRPointer.ShowLastSelectedPointer`, private `_vrPointer` | Reflection fallback + `FieldAccessor<VRInputModule, VRPointer>("_vrPointer")` in `SpectatorView` |
| Unity 6 `AudioClip.GetData` | `AudioClip.GetData(float[], int)` | Adds `GetData(Span<float>, int)` overload (references `netstandard 2.1` `Span<T>`) | Cached `Delegate.CreateDelegate` binding to `GetData(float[], int)` in `MicrophoneCapture` |

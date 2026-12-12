#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using HMUI;
using IPA.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// Writes our room state into the vanilla LobbySetupViewController (level bar,
    /// modifiers, Start/Ready button) and the vanilla player list.
    /// </summary>
    /// <remarks>
    /// Updates only when something visible changed (live scores arrive several times
    /// per second and must not rebuild the UI). Verified: 1.40.8.
    /// </remarks>
    internal sealed class LobbyPresenter
    {
        private readonly LobbySetupViewController _lobby;
        private readonly ServerPlayerListViewController _playerList;
        private readonly BeatmapCharacteristicCollection _characteristics;
        private readonly ILevelInfoSource _levels;
        private readonly XcLobbyPlayersDataModel _playersModel = new XcLobbyPlayersDataModel();
        private string _lastSignature = string.Empty;
        private bool? _setupAsHost;
        private string? _defaultCancelLabel;
        private string? _fallbackLevelId;

        public LobbyPresenter(LobbySetupViewController lobby, ServerPlayerListViewController playerList, BeatmapCharacteristicCollection characteristics, ILevelInfoSource levels)
        {
            _lobby = lobby;
            _playerList = playerList;
            _characteristics = characteristics;
            _levels = levels;
        }

        /// <summary>Forgets the last state so the next <see cref="Refresh"/> rewrites everything.</summary>
        public void Invalidate()
        {
            _lastSignature = string.Empty;
            _setupAsHost = null;
            _fallbackLevelId = null;
        }

        public void Refresh(RoomModel room)
        {
            string signature = Signature(room);
            if (signature == _lastSignature)
            {
                return;
            }

            _lastSignature = signature;
            if (_setupAsHost != room.IsHost)
            {
                _setupAsHost = room.IsHost;
                var mask = new BeatmapLevelSelectionMask(BeatmapDifficultyMask.All, GameplayModifierMask.All, SongPackMask.all);
                // Song and modifier views stay visible for clients too (in "suggestion"
                // style); hiding them would also hide the chosen song. Only the host's
                // clicks open the browser (XcLobbyFlowCoordinator).
                _lobby.Setup(mask, room.IsHost, true, true, false, false);
            }

            _lobby.SetLobbyState(LobbyStateFor(room));
            _lobby.SetLobbyPlayerData(LocalPlayerData(room));
            ApplyFallbackLevelBarIfMissing(room);
            // Hide vanilla's misleading "Spectator Mode Enabled. You can change this in the Multiplayer
            // menu on the left side." banner; XC replaces the left multiplayer tab with room settings.
            UnityEngine.GameObject? spectatorWarning = FieldAccessor<LobbySetupViewController, UnityEngine.GameObject>.Get(_lobby, "_spectatorWarningTextWrapper");
            if (spectatorWarning != null)
            {
                spectatorWarning.SetActive(false);
            }

            _lobby.SetStartGameEnabled(room.Phase != RoomPhase.Lobby ? CannotStartGameReason.AllPlayersNotInLobby
                : room.Selection == null && !room.IsQuickPlay ? CannotStartGameReason.NoSongSelected
                : CannotStartGameReason.None);
            _lobby.SetPlayersMissingLevelText(MissingLevelText(room));

            // Keep Beat Saber's native CANCEL button in the exact START button slot clickable for the host:
            // - during WaitingForMaps / Countdown -> "CANCEL" (fires CancelStart)
            // - while a round is Loading or Playing -> "END ROUND" (fires StopRound for everyone)
            Button startButton = FieldAccessor<LobbySetupViewController, Button>.Get(_lobby, "_startGameReadyButton");
            Button cancelButton = FieldAccessor<LobbySetupViewController, Button>.Get(_lobby, "_cancelGameUnreadyButton");
            TMPro.TMP_Text? cancelLabel = cancelButton != null ? cancelButton.GetComponentInChildren<TMPro.TMP_Text>(true) : null;
            if (cancelLabel != null && _defaultCancelLabel == null && !string.IsNullOrEmpty(cancelLabel.text))
            {
                _defaultCancelLabel = cancelLabel.text;
            }

            bool hostCanCancelStart = room.IsHost && room.Phase == RoomPhase.Lobby && room.StartStage != StartStage.None;
            bool hostCanEndRound = room.IsHost && (room.Phase == RoomPhase.Playing || room.Phase == RoomPhase.Loading);
            if ((hostCanCancelStart || hostCanEndRound) && cancelButton != null)
            {
                startButton.gameObject.SetActive(false);
                cancelButton.gameObject.SetActive(true);
                cancelButton.interactable = true;
                if (cancelLabel != null)
                {
                    cancelLabel.text = hostCanEndRound ? "END ROUND" : (_defaultCancelLabel ?? "CANCEL");
                }
            }
            else if (cancelLabel != null && _defaultCancelLabel != null && cancelLabel.text != _defaultCancelLabel)
            {
                cancelLabel.text = _defaultCancelLabel;
            }

            RefreshPlayerList(room);
        }

        /// <summary>Converts our level reference to the game's key (null if the characteristic is unknown).</summary>
        public BeatmapKey? ToBeatmapKey(LevelRef level)
        {
            BeatmapCharacteristicSO? characteristic = _characteristics.GetBeatmapCharacteristicBySerializedName(level.Characteristic);
            return characteristic == null ? (BeatmapKey?)null : new BeatmapKey(level.LevelId, characteristic, (BeatmapDifficulty)(int)level.Difficulty);
        }

        private LobbyPlayerData LocalPlayerData(RoomModel room)
        {
            var data = new LobbyPlayerData
            {
                isPartyOwner = room.IsHost,
                // During a round we are not part of, the lobby shows the vanilla spectator
                // hint instead of "Ready" (joining is offered in the XC bar, #6).
                isActive = room.Phase == RoomPhase.Lobby,
                isReady = room.LocalPlayer?.IsReady == true,
                isInLobby = true,
            };

            if (room.IsHost)
            {
                if (room.Selection != null && ToBeatmapKey(room.Selection.Level) is BeatmapKey key)
                {
                    data.SetBeatmapKey(key);
                    data.SetGameplayModifiers(ModifierMapper.ToGame(room.Selection.Modifiers, room.Selection.SongSpeed));
                }
            }
            else
            {
                // Non-host lower pickers represent the player's OWN suggestion (not the host's selection,
                // which is already displayed on the floating SongCard above). Leaving beatmapKey unset
                // makes Beat Saber show "No Beatmap Selected" and hide X until the player picks a suggestion.
                room.Suggestions.TryGetValue(room.LocalPlayerId, out Suggestion? ownSug);
                if (ownSug?.Level != null && ToBeatmapKey(ownSug.Level.Level) is BeatmapKey sugKey)
                {
                    data.SetBeatmapKey(sugKey);
                }

                if (room.Settings.PerPlayerModifiers && room.Options.TryGetValue(room.LocalPlayerId, out PlayerOptions? ownOpts) && ownOpts.HasModifiers)
                {
                    data.SetGameplayModifiers(ModifierMapper.ToGame(ownOpts.Modifiers, room.Selection?.SongSpeed ?? SongSpeed.Normal));
                }
                else if (ownSug != null && ownSug.HasModifiers)
                {
                    data.SetGameplayModifiers(ModifierMapper.ToGame(ownSug.Modifiers, ownSug.SongSpeed));
                }
            }

            return data;
        }

        private void RefreshPlayerList(RoomModel room)
        {
#if BS_1_44_1
            var players = new List<IBeatSaberConnectedPlayer>();
#else
            var players = new List<IConnectedPlayer>();
#endif
            var data = new List<KeyValuePair<string, ILobbyPlayerData>>();
            var fallbackSongNames = new List<string?>(room.Players.Count);
            int index = 0;
            foreach (RoomPlayer player in room.Players)
            {
                int id = player.Info.PlayerId;
                string name = room.ViolatesRules(id) ? $"{player.Info.Name} <color=#FF5A5A>(forbidden mods)</color>" : player.Info.Name;
                if (room.Selection != null)
                {
                    name += player.MapAvailability switch
                    {
                        MapAvailability.Ready => " <size=65%><color=#7CFC8A>Ready</color></size>",
                        MapAvailability.Downloading => $" <size=65%><color=#00E5FF>DL {(room.DownloadPercent.TryGetValue(id, out int p) ? p : 0)}%</color></size>",
                        MapAvailability.NeedsDownload => " <size=65%><color=#FFD54F>Needs DL</color></size>",
                        MapAvailability.MissingMods => " <size=65%><color=#FF5A5A>Missing mods</color></size>",
                        MapAvailability.Unavailable => " <size=65%><color=#FF9800>No map</color></size>",
                        _ => string.Empty,
                    };
                }

                if (room.RoundTripsMs.TryGetValue(id, out int roundTripMs))
                {
                    name += $" <size=65%><color=#{PingColor(roundTripMs)}>{RoundedPing(roundTripMs)} ms</color></size>";
                }
                var connected = new XcConnectedPlayer(id, name, id == room.LocalPlayerId, id == room.HostPlayerId, index++);
                players.Add(connected);
                var playerData = new LobbyPlayerData
                {
                    isPartyOwner = id == room.HostPlayerId,
                    isActive = true,
                    isReady = player.IsReady || id == room.HostPlayerId,
                    isInLobby = true,
                };

                // The vanilla cell shows these as the player's suggestion (host can "use" them).
                // The host's own row shows what is actually selected, like in vanilla; with
                // per-player options every row shows what that player will play.
                string? fallbackSongName = null;
                bool ownOptions = (room.Settings.PerPlayerDifficulty || room.Settings.PerPlayerModifiers) && room.Options.ContainsKey(id);
                if (room.Selection != null && ownOptions && room.SelectionFor(id) is LevelSelection played)
                {
                    if (ToBeatmapKey(played.Level) is BeatmapKey playedKey)
                    {
                        playerData.SetBeatmapKey(playedKey);
                    }

                    playerData.SetGameplayModifiers(ModifierMapper.ToGame(played.Modifiers, played.SongSpeed));
                    fallbackSongName = !string.IsNullOrEmpty(played.SongName) ? played.SongName : played.Level.LevelId;
                }
                else if (id == room.HostPlayerId && room.Selection != null)
                {
                    if (ToBeatmapKey(room.Selection.Level) is BeatmapKey selectedKey)
                    {
                        playerData.SetBeatmapKey(selectedKey);
                    }

                    playerData.SetGameplayModifiers(ModifierMapper.ToGame(room.Selection.Modifiers, room.Selection.SongSpeed));
                    fallbackSongName = !string.IsNullOrEmpty(room.Selection.SongName) ? room.Selection.SongName : room.Selection.Level.LevelId;
                }
                else if (room.Suggestions.TryGetValue(id, out Suggestion? suggestion))
                {
                    if (suggestion.Level != null && ToBeatmapKey(suggestion.Level.Level) is BeatmapKey key)
                    {
                        playerData.SetBeatmapKey(key);
                        fallbackSongName = !string.IsNullOrEmpty(suggestion.Level.SongName) ? suggestion.Level.SongName : suggestion.Level.Level.LevelId;
                    }

                    if (suggestion.HasModifiers)
                    {
                        playerData.SetGameplayModifiers(ModifierMapper.ToGame(suggestion.Modifiers, suggestion.SongSpeed));
                    }
                }

                fallbackSongNames.Add(fallbackSongName);
                data.Add(new KeyValuePair<string, ILobbyPlayerData>(connected.userId, playerData));
            }

            _playersModel.Set(room.LocalPlayerId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                room.HostPlayerId.ToString(System.Globalization.CultureInfo.InvariantCulture), data);
            GameServerPlayersTableView table = FieldAccessor<ServerPlayerListViewController, GameServerPlayersTableView>.Get(_playerList, "_gameServerPlayersTableView");
            TableView? innerTable = FieldAccessor<GameServerPlayersTableView, TableView>.Get(table, "_tableView");
            if (innerTable != null)
            {
                innerTable.selectionType = room.IsHost ? TableViewSelectionType.Single : TableViewSelectionType.None;
            }

            bool inLobby = room.Phase == RoomPhase.Lobby && room.StartStage == StartStage.None;
            table.SetData(players, _playersModel, room.IsHost, inLobby, true, true);

            // Enable full-row click selection + always-active kick button for the host, and fill in
            // network-provided song names when Beat Saber's BeatmapLevelsModel doesn't have the map.
            foreach (GameServerPlayerTableCell cell in table.GetComponentsInChildren<GameServerPlayerTableCell>(false))
            {
                if (cell.idx < 0 || cell.idx >= players.Count)
                {
                    continue;
                }

                bool isMe = players[cell.idx].isMe;
                EnsureRowHitbox(cell, enabled: room.IsHost && !isMe);

                if (room.IsHost)
                {
                    Button? kickButton = FieldAccessor<GameServerPlayerTableCell, Button>.Get(cell, "_kickPlayerButton");
                    if (kickButton != null)
                    {
                        kickButton.interactable = !isMe;
                    }
                }

                string? fallbackName = cell.idx < fallbackSongNames.Count ? fallbackSongNames[cell.idx] : null;
                if (!string.IsNullOrEmpty(fallbackName))
                {
                    CurvedTextMeshPro? suggestedText = FieldAccessor<GameServerPlayerTableCell, CurvedTextMeshPro>.Get(cell, "_suggestedLevelText");
                    if (suggestedText != null && string.IsNullOrEmpty(suggestedText.text))
                    {
                        suggestedText.text = fallbackName;
                    }
                }
            }

            // The vanilla cells have rich text off; the name carries the ping colour and the rule hint.
            foreach (TMP_Text text in table.GetComponentsInChildren<TMP_Text>(true))
            {
                if (!text.richText && text.text != null && text.text.IndexOf('<') >= 0)
                {
                    text.richText = true;
                    text.ForceMeshUpdate();
                }
            }
        }

        /// <summary>
        /// Beat Saber's LevelBar.Setup(BeatmapKey) silently returns early when BeatmapLevelsModel
        /// does not have the map installed locally, leaving the prefab placeholder ("!Not Defined! /
        /// !Not Defined! · Easy") or the previous song visible. Populate the bar from network metadata
        /// until the map finishes downloading locally.
        /// </summary>
        private void ApplyFallbackLevelBarIfMissing(RoomModel room)
        {
            LevelSelection? barSelection = room.IsHost
                ? room.Selection
                : (room.Suggestions.TryGetValue(room.LocalPlayerId, out Suggestion? ownSug) ? ownSug.Level : null);
            if (barSelection == null)
            {
                _fallbackLevelId = null;
                return;
            }

            EditableBeatmapSelectionView? selectionView = FieldAccessor<LobbySetupViewController, EditableBeatmapSelectionView>.Get(_lobby, "_beatmapSelectionView");
            LevelBar? levelBar = selectionView != null ? FieldAccessor<BeatmapSelectionView, LevelBar>.Get(selectionView, "_levelBar") : null;
            if (levelBar == null)
            {
                return;
            }

            BeatmapLevelsModel? levelsModel = FieldAccessor<LevelBar, BeatmapLevelsModel>.Get(levelBar, "_beatmapLevelsModel");
            if (levelsModel != null && levelsModel.GetBeatmapLevel(barSelection.Level.LevelId) != null)
            {
                _fallbackLevelId = null;
                return;
            }

            _fallbackLevelId = barSelection.Level.LevelId;

            CancellationTokenSource? cts = FieldAccessor<LevelBar, CancellationTokenSource>.Get(levelBar, "_cancellationTokenSource");
            cts?.Cancel();

            TextMeshProUGUI? noLevelText = FieldAccessor<BeatmapSelectionView, TextMeshProUGUI>.Get(selectionView!, "_noLevelText");
            if (noLevelText != null)
            {
                noLevelText.enabled = false;
            }

            levelBar.hide = false;

            Sprite? defaultArt = FieldAccessor<LevelBar, Sprite>.Get(levelBar, "_defaultArtworkImage");
            bool coverCached = XC.Multiplayer.Lobby.BeatSaverCoverCache.TryGetCached(barSelection.Level.LevelId, out Sprite? cachedCover);
            Sprite? displayArt = cachedCover ?? defaultArt;
            ImageView? artwork = FieldAccessor<LevelBar, ImageView>.Get(levelBar, "_songArtworkImageView");
            if (artwork != null && displayArt != null)
            {
                artwork.sprite = displayArt;
            }

            if (FieldAccessor<LevelBar, bool>.Get(levelBar, "_useArtworkBackground"))
            {
                ImageView? bgArt = FieldAccessor<LevelBar, ImageView>.Get(levelBar, "_artworkBackgroundImage");
                if (bgArt != null && displayArt != null)
                {
                    bgArt.sprite = displayArt;
                }
            }

            if (!coverCached && barSelection.Level.CustomLevelHash != null)
            {
                _ = LoadFallbackLevelBarCoverAsync(barSelection.Level.LevelId, levelBar);
            }

            GameObject? singleLine = FieldAccessor<LevelBar, GameObject>.Get(levelBar, "_singleLineSongInfoContainer");
            GameObject? multiLine = FieldAccessor<LevelBar, GameObject>.Get(levelBar, "_multiLineSongInfoContainer");
            if (singleLine != null)
            {
                singleLine.SetActive(true);
            }

            if (multiLine != null)
            {
                multiLine.SetActive(false);
            }

            string title = !string.IsNullOrEmpty(barSelection.SongName) ? barSelection.SongName : barSelection.Level.LevelId;
            string status;
            if (!room.IsHost)
            {
                status = "Suggested";
            }
            else
            {
                status = (room.LocalPlayer?.MapAvailability ?? MapAvailability.Unknown) switch
                {
                    MapAvailability.Downloading => $"Downloading {(room.DownloadPercent.TryGetValue(room.LocalPlayerId, out int pct) ? pct : 0)}%",
                    MapAvailability.NeedsDownload => "Downloads on start",
                    MapAvailability.MissingMods => "Missing mods",
                    MapAvailability.Unavailable => "Not installed",
                    _ => "Not installed",
                };
            }
            string subLine = string.IsNullOrEmpty(barSelection.SongAuthor) ? status : $"{barSelection.SongAuthor}  ·  {status}";

            TextMeshProUGUI? songNameText = FieldAccessor<LevelBar, TextMeshProUGUI>.Get(levelBar, "_songNameText");
            TextMeshProUGUI? authorNameText = FieldAccessor<LevelBar, TextMeshProUGUI>.Get(levelBar, "_authorNameText");
            if (songNameText != null)
            {
                songNameText.text = title;
            }

            if (authorNameText != null)
            {
                authorNameText.text = subLine;
            }

            if (FieldAccessor<LevelBar, bool>.Get(levelBar, "_showDifficultyAndCharacteristic"))
            {
                TextMeshProUGUI? diffText = FieldAccessor<LevelBar, TextMeshProUGUI>.Get(levelBar, "_difficultyText");
                if (diffText != null)
                {
                    diffText.text = ((BeatmapDifficulty)(int)barSelection.Level.Difficulty).Name();
                }

                ImageView? charIcon = FieldAccessor<LevelBar, ImageView>.Get(levelBar, "_characteristicIconImageView");
                if (charIcon != null)
                {
                    BeatmapCharacteristicSO? charSo = _characteristics.GetBeatmapCharacteristicBySerializedName(barSelection.Level.Characteristic);
                    charIcon.sprite = charSo != null ? charSo.icon : null;
                }
            }
        }

        private async System.Threading.Tasks.Task LoadFallbackLevelBarCoverAsync(string levelId, LevelBar levelBar)
        {
            try
            {
                Sprite? cover = await XC.Multiplayer.Lobby.BeatSaverCoverCache.GetCoverSpriteAsync(levelId);
                if (cover == null || levelBar == null)
                {
                    return;
                }

                if (!string.Equals(_fallbackLevelId, levelId, System.StringComparison.Ordinal))
                {
                    return;
                }

                BeatmapLevelsModel? levelsModel = FieldAccessor<LevelBar, BeatmapLevelsModel>.Get(levelBar, "_beatmapLevelsModel");
                if (levelsModel != null && levelsModel.GetBeatmapLevel(levelId) != null)
                {
                    return;
                }

                ImageView? artwork = FieldAccessor<LevelBar, ImageView>.Get(levelBar, "_songArtworkImageView");
                if (artwork != null)
                {
                    artwork.sprite = cover;
                }

                if (FieldAccessor<LevelBar, bool>.Get(levelBar, "_useArtworkBackground"))
                {
                    ImageView? bgArt = FieldAccessor<LevelBar, ImageView>.Get(levelBar, "_artworkBackgroundImage");
                    if (bgArt != null)
                    {
                        bgArt.sprite = cover;
                    }
                }
            }
            catch (System.Exception)
            {
                // Missing cover preview should never break the lobby bar.
            }
        }

        private const string RowHitboxName = "XcRowHitbox";

        /// <summary>
        /// Beat Saber's GameServerPlayerTableCell prefab has no raycast-target Graphic behind the row body,
        /// so clicking empty row space never reaches SelectableCell.OnPointerClick. Place a stretched
        /// HMUI.Touchable as the first sibling (behind buttons) so clicking anywhere on a remote row selects it.
        /// </summary>
        private static void EnsureRowHitbox(GameServerPlayerTableCell cell, bool enabled)
        {
            Transform? existing = cell.transform.Find(RowHitboxName);
            if (existing == null)
            {
                if (!enabled)
                {
                    return;
                }

                var hitbox = new GameObject(RowHitboxName, typeof(RectTransform), typeof(Touchable));
                var rect = (RectTransform)hitbox.transform;
                rect.SetParent(cell.transform, false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                hitbox.AddComponent<LayoutElement>().ignoreLayout = true;
                if (hitbox.TryGetComponent(out Touchable touchable))
                {
                    touchable.raycastTarget = true;
                }

                return;
            }

            existing.SetAsFirstSibling();
            existing.gameObject.SetActive(enabled);
        }

        // Rounded so small jitter does not rebuild the player list every 2 s.
        private const int PingRoundingMs = 5;

        private static int RoundedPing(int roundTripMs) => (roundTripMs + PingRoundingMs / 2) / PingRoundingMs * PingRoundingMs;

        private static string PingColor(int roundTripMs) => roundTripMs < 60 ? "7CFC8A" : roundTripMs < 120 ? "FFD54F" : "FF6B6B";

        private string MissingLevelText(RoomModel room)
        {
            var downloading = room.Players.Where(p => p.MapAvailability == MapAvailability.Downloading).Select(p => p.Info.Name).ToList();
            var missingMods = room.Players.Where(p => p.MapAvailability == MapAvailability.MissingMods).Select(p => p.Info.Name).ToList();
            var missing = room.Players.Where(p => p.MapAvailability == MapAvailability.Unavailable).Select(p => p.Info.Name).ToList();
            var text = new StringBuilder();
            if (downloading.Count > 0)
            {
                text.Append("Downloading: ").Append(string.Join(", ", downloading));
            }

            if (missingMods.Count > 0)
            {
                text.Append(text.Length > 0 ? "  ·  " : string.Empty).Append("Missing mods: ").Append(string.Join(", ", missingMods));
                if (room.Selection != null)
                {
                    IReadOnlyList<string> localMissing = _levels.MissingCapabilities(room.Selection.RequiredCapabilities);
                    if (localMissing.Count > 0)
                    {
                        text.Append(" (you need: ").Append(string.Join(", ", localMissing)).Append(')');
                    }
                }
            }

            if (missing.Count > 0)
            {
                text.Append(text.Length > 0 ? "  ·  " : string.Empty).Append("Missing the level: ").Append(string.Join(", ", missing));
            }

            return text.ToString();
        }

        /// <summary>
        /// Vanilla states drive the buttons: GameStarting hides the host's Start and makes the
        /// clients' Unready non-interactable (final countdown); LobbyCountdown still lets
        /// clients unready while maps download.
        /// </summary>
        private static MultiplayerLobbyState LobbyStateFor(RoomModel room)
        {
            if (room.Phase != RoomPhase.Lobby)
            {
                return ToLobbyState(room.Phase);
            }

            return room.StartStage switch
            {
                StartStage.Countdown => MultiplayerLobbyState.GameStarting,
                StartStage.WaitingForMaps => room.IsHost ? MultiplayerLobbyState.GameStarting : MultiplayerLobbyState.LobbyCountdown,
                _ => MultiplayerLobbyState.LobbySetup,
            };
        }

        private static MultiplayerLobbyState ToLobbyState(RoomPhase phase) => phase switch
        {
            RoomPhase.Loading => MultiplayerLobbyState.GameStarting,
            RoomPhase.Playing => MultiplayerLobbyState.GameRunning,
            _ => MultiplayerLobbyState.LobbySetup,
        };

        private static string Signature(RoomModel room)
        {
            var s = new StringBuilder();
            s.Append(room.HostPlayerId).Append('|').Append(room.Kind).Append('|').Append(room.Phase).Append('|').Append(room.StartStage).Append('|')
                .Append(room.PickerPlayerId).Append(room.Settings.PerPlayerDifficulty).Append(room.Settings.PerPlayerModifiers).Append('|');
            foreach (KeyValuePair<int, PlayerOptions> pair in room.Options)
            {
                s.Append('o').Append(pair.Key).Append(pair.Value.HasDifficulty).Append(pair.Value.Difficulty).Append(pair.Value.HasModifiers).Append((uint)pair.Value.Modifiers);
            }
            foreach (KeyValuePair<int, Suggestion> pair in room.Suggestions)
            {
                s.Append('s').Append(pair.Key).Append(pair.Value.Level?.Level.LevelId).Append(pair.Value.Level?.Level.Characteristic).Append(pair.Value.Level?.Level.Difficulty)
                    .Append(pair.Value.HasModifiers).Append((uint)pair.Value.Modifiers).Append(pair.Value.SongSpeed);
            }

            if (room.Selection != null)
            {
                s.Append(room.Selection.Level.LevelId).Append(room.Selection.Level.Characteristic).Append(room.Selection.Level.Difficulty)
                    .Append(room.Selection.SongName).Append(room.Selection.SongAuthor)
                    .Append((uint)room.Selection.Modifiers).Append(room.Selection.SongSpeed);
            }

            foreach (RoomPlayer p in room.Players)
            {
                s.Append('|').Append(p.Info.PlayerId).Append(p.Info.Name).Append(p.IsReady).Append(p.MapAvailability).Append(room.ViolatesRules(p.Info.PlayerId))
                    .Append(room.RoundTripsMs.TryGetValue(p.Info.PlayerId, out int roundTripMs) ? RoundedPing(roundTripMs) : -1)
                    .Append(p.MapAvailability == MapAvailability.Downloading && room.DownloadPercent.TryGetValue(p.Info.PlayerId, out int pct) ? pct / 5 : -1);
            }

            return s.ToString();
        }
    }
}

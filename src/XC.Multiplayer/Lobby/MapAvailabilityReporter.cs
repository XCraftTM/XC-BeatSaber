#nullable enable
using System.Collections.Generic;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Checks required mod capabilities (Vivify, Chroma, Noodle Extensions, Mapping Extensions, etc.)
    /// immediately on level selection — even before the map is installed — reports whether the player
    /// can play or needs a download, and downloads missing custom levels when the round starts
    /// (streaming live progress to the lobby scoreboard).
    /// </summary>
    internal sealed class MapAvailabilityReporter : XcModuleBehaviour<MultiplayerModule>
    {
        // Map sharing: how long to wait for another player's upload, and the largest archive.
        private const int ShareTimeoutMs = 90_000;
        private const long MaxSharedArchiveBytes = 60L * 1024 * 1024;

        private readonly MultiplayerSession _session;
        private readonly ILevelCatalog _catalog;
        private readonly ILevelInfoSource _levels;
        private readonly ISongLibrary _library;
        private readonly SiraUtil.Logging.SiraLog _log;
        private string? _reportedKey;
        private bool _awaitingEcho;
        private bool _downloadStarted;
        private System.Threading.CancellationTokenSource? _activeWork;

        public MapAvailabilityReporter(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILevelCatalog catalog,
            ILevelInfoSource levels, ISongLibrary library, SiraUtil.Logging.SiraLog log)
            : base(state)
        {
            _session = session;
            _catalog = catalog;
            _levels = levels;
            _library = library;
            _log = log;
        }

        protected override void OnModuleEnabled()
        {
            _session.Changed += OnSessionChanged;
            OnSessionChanged();
        }

        protected override void OnModuleDisabled()
        {
            _session.Changed -= OnSessionChanged;
            CancelActiveWork();
            _reportedKey = null;
            _awaitingEcho = false;
            _downloadStarted = false;
        }

        private void OnSessionChanged()
        {
            RoomModel? room = _session.Room;
            LevelSelection? selection = room?.Selection;
            if (room == null || selection == null)
            {
                CancelActiveWork();
                _reportedKey = null;
                _awaitingEcho = false;
                _downloadStarted = false;
                return;
            }

            // The server resets everybody to Unknown on a new selection, so report again then.
            string key = $"{room.Code}/{selection.Level.LevelId}/{selection.Level.Characteristic}/{selection.Level.Difficulty}";
            MapAvailability localAvailability = room.LocalPlayer?.MapAvailability ?? MapAvailability.Unknown;
            bool serverForgot = localAvailability == MapAvailability.Unknown;
            if (!serverForgot)
            {
                _awaitingEcho = false;
            }

            // Trigger download when the host starts (WaitingForMaps) or when joining a round already
            // loading/playing so late-joiners can Jump In or Watch a custom map without hitting "not installed".
            bool shouldDownloadNow = room.StartStage == StartStage.WaitingForMaps
                || room.Phase == RoomPhase.Loading
                || room.Phase == RoomPhase.Playing;
            if (key == _reportedKey && (!serverForgot || _awaitingEcho))
            {
                if (shouldDownloadNow && !_downloadStarted && localAvailability == MapAvailability.NeedsDownload && selection.Level.CustomLevelHash is string hash)
                {
                    _downloadStarted = true;
                    _activeWork ??= new System.Threading.CancellationTokenSource();
                    _ = DownloadAndVerifyAsync(selection, hash, key, _activeWork.Token);
                }

                return;
            }

            CancelActiveWork();
            _reportedKey = key;
            _awaitingEcho = true;
            _downloadStarted = false;
            _activeWork = new System.Threading.CancellationTokenSource();
            _ = CheckAvailabilityAsync(selection, key, shouldDownloadNow, _activeWork.Token);
        }

        private void CancelActiveWork()
        {
            _activeWork?.Cancel();
            _activeWork?.Dispose();
            _activeWork = null;
        }

        private async System.Threading.Tasks.Task CheckAvailabilityAsync(LevelSelection selection, string key, bool downloadImmediately, System.Threading.CancellationToken ct)
        {
            try
            {
                // 1. Check host-announced mod requirements FIRST (works even when the map is not installed yet).
                IReadOnlyList<string> missingFromSelection = _levels.MissingCapabilities(selection.RequiredCapabilities);
                if (missingFromSelection.Count > 0)
                {
                    _log.Info($"Missing required mod capabilities for {selection.SongName}: {string.Join(", ", missingFromSelection)}.");
                    if (!ct.IsCancellationRequested && key == _reportedKey)
                    {
                        _session.ReportMapAvailability(MapAvailability.MissingMods);
                    }

                    return;
                }

                // 2. Check if the map is already installed locally.
                bool available = await _catalog.IsAvailableAsync(selection.Level);
                if (ct.IsCancellationRequested || key != _reportedKey)
                {
                    return;
                }

                if (available)
                {
                    // Also check local SongCore requirements in case the host/bot omitted them.
                    IReadOnlyList<string> missingLocal = _levels.MissingCapabilities(_levels.RequiredCapabilities(selection.Level));
                    if (missingLocal.Count > 0)
                    {
                        _log.Info($"Missing local required mod capabilities for {selection.SongName}: {string.Join(", ", missingLocal)}.");
                        _session.ReportMapAvailability(MapAvailability.MissingMods);
                    }
                    else
                    {
                        _session.ReportMapAvailability(MapAvailability.Ready);
                    }

                    return;
                }

                // 3. Not installed locally: OST/DLC cannot be downloaded; custom maps download on Start.
                if (selection.Level.CustomLevelHash is string hash)
                {
                    if (downloadImmediately)
                    {
                        _downloadStarted = true;
                        await DownloadAndVerifyAsync(selection, hash, key, ct);
                    }
                    else
                    {
                        _session.ReportMapAvailability(MapAvailability.NeedsDownload);
                    }
                }
                else
                {
                    _session.ReportMapAvailability(MapAvailability.Unavailable);
                }
            }
            catch (System.OperationCanceledException)
            {
                // Selection changed, left room or module disabled.
            }
            catch (System.Exception ex)
            {
                _log.Warn($"Checking map availability failed: {ex.Message}");
                if (!ct.IsCancellationRequested && key == _reportedKey)
                {
                    _awaitingEcho = false;
                    _session.ReportMapAvailability(MapAvailability.Unavailable);
                }
            }
        }

        private async System.Threading.Tasks.Task DownloadAndVerifyAsync(LevelSelection selection, string hash, string key, System.Threading.CancellationToken ct)
        {
            try
            {
                _session.ReportDownloadProgress(0);
                _session.ReportMapAvailability(MapAvailability.Downloading);
                bool available = await TryDownloadAsync(hash, selection.Level, ct);
                if (ct.IsCancellationRequested || key != _reportedKey)
                {
                    return;
                }

                if (!available)
                {
                    _session.ReportMapAvailability(MapAvailability.Unavailable);
                    return;
                }

                IReadOnlyList<string> missingLocal = _levels.MissingCapabilities(_levels.RequiredCapabilities(selection.Level));
                if (missingLocal.Count > 0)
                {
                    _log.Info($"Downloaded {selection.SongName}, but missing required mod capabilities: {string.Join(", ", missingLocal)}.");
                    _session.ReportMapAvailability(MapAvailability.MissingMods);
                    return;
                }

                _session.ReportDownloadProgress(100);
                _session.ReportMapAvailability(MapAvailability.Ready);
            }
            catch (System.OperationCanceledException)
            {
                // Selection changed or cancelled.
            }
            catch (System.Exception ex)
            {
                _log.Warn($"Downloading map {hash} failed: {ex.Message}");
                if (!ct.IsCancellationRequested && key == _reportedKey)
                {
                    _session.ReportMapAvailability(MapAvailability.Unavailable);
                }
            }
        }

        private async System.Threading.Tasks.Task<bool> TryDownloadAsync(string hash, LevelRef level, System.Threading.CancellationToken ct)
        {
            try
            {
                _log.Info($"Downloading missing map {hash} from BeatSaver.");
                using var beatSaver = new BeatSaverClient();
                var progress = new DownloadProgressReporter(_session);
                string folder = await System.Threading.Tasks.Task.Run(() => beatSaver.DownloadAsync(hash, _library.CustomLevelsPath, progress, ct), ct);
                ct.ThrowIfCancellationRequested();
                await _library.RefreshAsync();
                ct.ThrowIfCancellationRequested();
                bool available = await _catalog.IsAvailableAsync(level);
                _log.Info($"Map {hash} {(available ? "is ready" : "was downloaded but is still not playable")} ({folder}).");
                return available;
            }
            catch (System.OperationCanceledException)
            {
                throw;
            }
            catch (System.Exception ex)
            {
                _log.Warn($"Download of {hash} from BeatSaver failed ({ex.Message}); asking the other players.");
                return await TryShareAsync(hash, level, ct);
            }
        }

        /// <summary>
        /// Map sharing: the server gets the map from a player who has it; it is then downloaded
        /// from the server and checked before SongCore sees it (Lobby/SharedMapArchive).
        /// </summary>
        private async System.Threading.Tasks.Task<bool> TryShareAsync(string hash, LevelRef level, System.Threading.CancellationToken ct)
        {
            if (!LevelRef.IsValidCustomHash(hash))
            {
                return false;
            }

            var answer = new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
            void OnStatus(string h, bool available)
            {
                if (string.Equals(h, hash, System.StringComparison.OrdinalIgnoreCase))
                {
                    answer.TrySetResult(available);
                }
            }

            using var timeoutCts = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(ct);
            using System.Threading.CancellationTokenRegistration cancelReg = ct.Register(() => answer.TrySetCanceled());
            _session.MapShareStatusReceived += OnStatus;
            try
            {
                _session.RequestMapShare(hash);
                System.Threading.Tasks.Task delay = System.Threading.Tasks.Task.Delay(ShareTimeoutMs, timeoutCts.Token);
                System.Threading.Tasks.Task finished = await System.Threading.Tasks.Task.WhenAny(answer.Task, delay);
                timeoutCts.Cancel();
                ct.ThrowIfCancellationRequested();
                if (finished != answer.Task || !answer.Task.Result)
                {
                    _log.Warn($"Nobody could share map {hash}.");
                    return false;
                }
            }
            finally
            {
                _session.MapShareStatusReceived -= OnStatus;
            }

            try
            {
                var progress = new DownloadProgressReporter(_session);
                byte[] archive = await _session.Api.DownloadSharedMapAsync(_session.Config.ServerUrl, hash, MaxSharedArchiveBytes, progress, ct);
                string target = System.IO.Path.Combine(_library.CustomLevelsPath, $"XC shared {hash}");
                await System.Threading.Tasks.Task.Run(() => SharedMapArchive.Unpack(archive, target), ct);
                ct.ThrowIfCancellationRequested();
                await _library.RefreshAsync();
                ct.ThrowIfCancellationRequested();
                bool available = await _catalog.IsAvailableAsync(level);
                _log.Info($"Shared map {hash} {(available ? "is ready" : "was unpacked but is not playable")} ({archive.Length} bytes).");
                return available;
            }
            catch (System.OperationCanceledException)
            {
                throw;
            }
            catch (System.Exception ex)
            {
                _log.Warn($"Shared map {hash} rejected or failed: {ex.Message}");
                return false;
            }
        }
    }
}

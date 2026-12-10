#nullable enable
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Tells the server whether the selected level is installed here and downloads
    /// missing custom levels from BeatSaver (Phase 3).
    /// </summary>
    internal sealed class MapAvailabilityReporter : XcModuleBehaviour<MultiplayerModule>
    {
        // Map sharing: how long to wait for another player's upload, and the largest archive.
        private const int ShareTimeoutMs = 90_000;
        private const long MaxSharedArchiveBytes = 60L * 1024 * 1024;

        private readonly MultiplayerSession _session;
        private readonly ILevelCatalog _catalog;
        private readonly ISongLibrary _library;
        private readonly SiraUtil.Logging.SiraLog _log;
        private string? _reportedKey;
        private bool _awaitingEcho;
        private System.Threading.CancellationTokenSource? _activeWork;

        public MapAvailabilityReporter(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILevelCatalog catalog,
            ISongLibrary library, SiraUtil.Logging.SiraLog log)
            : base(state)
        {
            _session = session;
            _catalog = catalog;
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
                return;
            }

            // The server resets everybody to Unknown on a new selection, so report again then.
            string key = $"{room.Code}/{selection.Level.LevelId}/{selection.Level.Characteristic}/{selection.Level.Difficulty}";
            bool serverForgot = room.LocalPlayer?.MapAvailability == MapAvailability.Unknown;
            if (!serverForgot)
            {
                _awaitingEcho = false;
            }

            if (key == _reportedKey && (!serverForgot || _awaitingEcho))
            {
                return;
            }

            CancelActiveWork();
            _reportedKey = key;
            _awaitingEcho = true;
            _activeWork = new System.Threading.CancellationTokenSource();
            _ = ReportAsync(selection.Level, key, _activeWork.Token);
        }

        private void CancelActiveWork()
        {
            _activeWork?.Cancel();
            _activeWork?.Dispose();
            _activeWork = null;
        }

        private async System.Threading.Tasks.Task ReportAsync(LevelRef level, string key, System.Threading.CancellationToken ct)
        {
            try
            {
                bool available = await _catalog.IsAvailableAsync(level);
                if (ct.IsCancellationRequested || key != _reportedKey)
                {
                    return;
                }

                if (!available && level.CustomLevelHash is string hash)
                {
                    _session.ReportMapAvailability(MapAvailability.Downloading);
                    available = await TryDownloadAsync(hash, level, ct);
                }

                // The selection may have changed while checking or downloading.
                if (!ct.IsCancellationRequested && key == _reportedKey)
                {
                    _session.ReportMapAvailability(available ? MapAvailability.Ready : MapAvailability.Unavailable);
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

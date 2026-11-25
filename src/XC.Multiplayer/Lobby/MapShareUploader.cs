#nullable enable
using System;
using System.Threading.Tasks;
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Map sharing, holder side: when the server asks, packs the room's map (map files only,
    /// see <see cref="SharedMapArchive"/>) and uploads it with the one-time token.
    /// </summary>
    internal sealed class MapShareUploader : XcModuleBehaviour<MultiplayerModule>
    {
        private readonly MultiplayerSession _session;
        private readonly ISongLibrary _library;
        private readonly SiraLog _log;

        public MapShareUploader(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ISongLibrary library, SiraLog log) : base(state)
        {
            _session = session;
            _library = library;
            _log = log;
        }

        protected override void OnModuleEnabled() => _session.MapUploadRequested += OnUploadRequested;

        protected override void OnModuleDisabled() => _session.MapUploadRequested -= OnUploadRequested;

        private void OnUploadRequested(string hash, string token)
        {
            string? folder = _library.FolderOf("custom_level_" + hash.ToUpperInvariant());
            if (folder == null)
            {
                _log.Warn($"Asked to share map {hash}, but it is not loaded here.");
                return;
            }

            _ = UploadAsync(hash, token, folder);
        }

        private async Task UploadAsync(string hash, string token, string folder)
        {
            try
            {
                byte[] archive = await Task.Run(() => SharedMapArchive.Pack(folder));
                await _session.Api.UploadSharedMapAsync(_session.Config.ServerUrl, hash, token, archive);
                _log.Info($"Shared map {hash} uploaded for the other players ({archive.Length} bytes).");
            }
            catch (Exception ex)
            {
                _log.Warn($"Sharing map {hash} failed: {ex.Message}");
            }
        }
    }
}

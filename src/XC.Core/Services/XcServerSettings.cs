#nullable enable
using System;
using XC.Core.Config;

namespace XC.Core.Networking
{
    /// <summary>
    /// Shared XC server configuration synchronized across XC Multiplayer and XC Voice
    /// (persisted in <c>UserData/XC/XC.Core.json</c>).
    /// </summary>
    public interface IXcServerSettings
    {
        /// <summary>Current shared XC server REST base URL.</summary>
        string ServerUrl { get; }

        /// <summary>When true, XC Voice mirrors <see cref="ServerUrl"/> automatically.</summary>
        bool SyncVoiceServer { get; }

        /// <summary>Raised whenever <see cref="ServerUrl"/> changes.</summary>
        event Action<string>? ServerUrlChanged;

        /// <summary>Raised whenever <see cref="SyncVoiceServer"/> changes.</summary>
        event Action<bool>? SyncVoiceServerChanged;

        /// <summary>Updates the shared server URL, persists <c>XC.Core.json</c>, and notifies subscribers.</summary>
        void SetServerUrl(string url);

        /// <summary>Updates whether Voice syncs with the shared Multiplayer server URL.</summary>
        void SetSyncVoiceServer(bool sync);

        /// <summary>
        /// Seeds the shared URL from an existing module config (e.g. <c>XC.Multiplayer.json</c>)
        /// if <c>XC.Core.json</c> still holds the untouched default URL.
        /// </summary>
        void SeedFromLegacyUrlIfDefault(string legacyUrl);
    }

    /// <summary>Default implementation backed by <see cref="CoreConfig"/> and <see cref="JsonConfigStore"/>.</summary>
    internal sealed class XcServerSettings : IXcServerSettings
    {
        private const string CoreConfigFile = "XC.Core";

        private readonly JsonConfigStore _store;
        private string _serverUrl;
        private bool _syncVoiceServer;
        private bool _migrated;

        public XcServerSettings(JsonConfigStore store)
        {
            _store = store;
            CoreConfig cfg = store.Load<CoreConfig>(CoreConfigFile);
            _serverUrl = NormalizeUrl(cfg.ServerUrl);
            _syncVoiceServer = cfg.SyncVoiceServer;
            _migrated = cfg.ServerUrlMigrated;
        }

        /// <inheritdoc />
        public string ServerUrl => _serverUrl;

        /// <inheritdoc />
        public bool SyncVoiceServer => _syncVoiceServer;

        /// <inheritdoc />
        public event Action<string>? ServerUrlChanged;

        /// <inheritdoc />
        public event Action<bool>? SyncVoiceServerChanged;

        /// <inheritdoc />
        public void SetServerUrl(string url)
        {
            string normalized = NormalizeUrl(url);
            if (string.Equals(_serverUrl, normalized, StringComparison.Ordinal))
            {
                return;
            }

            _serverUrl = normalized;
            _migrated = true;
            Save(cfg =>
            {
                cfg.ServerUrl = normalized;
                cfg.ServerUrlMigrated = true;
            });
            ServerUrlChanged?.Invoke(_serverUrl);
        }

        /// <inheritdoc />
        public void SetSyncVoiceServer(bool sync)
        {
            if (_syncVoiceServer == sync)
            {
                return;
            }

            _syncVoiceServer = sync;
            Save(cfg => cfg.SyncVoiceServer = sync);
            SyncVoiceServerChanged?.Invoke(_syncVoiceServer);
        }

        /// <inheritdoc />
        public void SeedFromLegacyUrlIfDefault(string legacyUrl)
        {
            if (_migrated)
            {
                return;
            }

            string normalized = NormalizeUrl(legacyUrl);
            _migrated = true;
            if (!string.Equals(_serverUrl, normalized, StringComparison.Ordinal))
            {
                _serverUrl = normalized;
                Save(cfg =>
                {
                    cfg.ServerUrl = normalized;
                    cfg.ServerUrlMigrated = true;
                });
                ServerUrlChanged?.Invoke(_serverUrl);
            }
            else
            {
                Save(cfg => cfg.ServerUrlMigrated = true);
            }
        }

        private void Save(Action<CoreConfig> mutate)
        {
            CoreConfig cfg = _store.Load<CoreConfig>(CoreConfigFile);
            mutate(cfg);
            _store.Save(CoreConfigFile, cfg);
        }

        private static string NormalizeUrl(string? url)
        {
            string trimmed = (url ?? string.Empty).Trim().TrimEnd('/');
            return string.IsNullOrEmpty(trimmed) ? CoreConfig.DefaultServerUrl : trimmed;
        }
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using IPA.Utilities;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.UI;
using XC.Multiplayer.Session;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// Fills the game's own server browser (GameServerBrowserViewController) with the public
    /// XC rooms (GET /rooms) and reports the player's choice.
    /// </summary>
    /// <remarks>
    /// The vanilla view in 1.40.8 has no logic of its own left (only serialized fields), so
    /// XC drives its list, loading indicator and "Create Server" button. Verified: 1.40.8.
    /// </remarks>
    internal sealed class ServerBrowserPresenter
    {
        private const float RefreshIntervalSec = 5f;

        private readonly MultiplayerSession _session;
        private readonly SiraLog _log;
        private readonly GameServersListTableView _list;
        private readonly LoadingControl _loading;
        private readonly Button _createButton;
        private readonly AutoRefresher _refresher;
        private readonly Dictionary<string, XcBrowserEntry> _entries = new Dictionary<string, XcBrowserEntry>();
        private string _shownSignature = string.Empty;
        private bool _loadingNow;

        private ServerBrowserPresenter(GameServerBrowserViewController view, MultiplayerSession session, SiraLog log)
        {
            View = view;
            _session = session;
            _log = log;
            _list = FieldAccessor<GameServerBrowserViewController, GameServersListTableView>.Get(view, "_gameServersListTableView");
            _loading = FieldAccessor<GameServerBrowserViewController, LoadingControl>.Get(view, "_mainLoadingControl");
            _createButton = FieldAccessor<GameServerBrowserViewController, Button>.Get(view, "_createServerButton");

            // Filtering is a vanilla feature (song packs); XC lists every public room.
            FieldAccessor<GameServerBrowserViewController, Button>.Get(view, "_filterServersButton").gameObject.SetActive(false);
            FieldAccessor<GameServerBrowserViewController, GameServersFilterText>.Get(view, "_filterText").gameObject.SetActive(false);
            FieldAccessor<GameServerBrowserViewController, LoadingControl>.Get(view, "_smallLoadingControl").gameObject.SetActive(false);
            HidePlaceholderTexts(view.transform);

            _list.joinButtonPressedEvent += OnJoinPressed;
            _createButton.onClick.AddListener(() => Finished?.Invoke(null));
            _loading.didPressRefreshButtonEvent += Reload;
            _refresher = view.gameObject.AddComponent<AutoRefresher>();
            _refresher.Init(RefreshIntervalSec, Reload);
        }

        /// <summary>The vanilla view controller.</summary>
        public GameServerBrowserViewController View { get; }

        /// <summary>Room code to join, or null for "Create Server".</summary>
        public event Action<string?>? Finished;

        /// <summary>Returns null (and logs) if the vanilla browser is missing.</summary>
        public static ServerBrowserPresenter? TryCreate(VanillaViews views, MultiplayerSession session, SiraLog log)
        {
            try
            {
                return new ServerBrowserPresenter(views.Get<GameServerBrowserViewController>(), session, log);
            }
            catch (Exception ex)
            {
                log.Warn($"Server browser not available: {ex.Message}");
                return null;
            }
        }

        /// <summary>Clears the list and loads it (call before presenting).</summary>
        public void Prepare()
        {
            _entries.Clear();
            _shownSignature = string.Empty;
            _list.SetData(Array.Empty<INetworkPlayer>(), true);
            Reload();
        }

        private async void Reload()
        {
            if (_loadingNow)
            {
                return;
            }

            _loadingNow = true;
            if (_list.NumberOfCells() == 0)
            {
                _loading.ShowLoading("Loading public rooms");
            }

            try
            {
                List<PublicRoom> rooms = await _session.GetPublicRoomsAsync();
                ShowRooms(rooms);
                if (rooms.Count == 0)
                {
                    _loading.ShowText("No public rooms right now.\nCreate one or try Quick Play.", true);
                }
                else
                {
                    _loading.Hide();
                }

                _log.Debug($"Server browser: {rooms.Count} public room(s).");
            }
            catch (Exception ex)
            {
                _loading.ShowText($"Could not load the rooms: {ex.Message}", true);
            }
            finally
            {
                _loadingNow = false;
            }
        }

        private void ShowRooms(List<PublicRoom> rooms)
        {
            var entries = new List<XcBrowserEntry>();
            foreach (PublicRoom room in rooms)
            {
                if (_entries.TryGetValue(room.Code, out XcBrowserEntry? entry))
                {
                    entry.Update(room);
                }
                else
                {
                    entry = new XcBrowserEntry(room);
                    _entries[room.Code] = entry;
                }

                entries.Add(entry);
            }

            // Reloading closes the opened detail cell (Join button), so only when needed.
            string signature = string.Join(";", entries.Select(e => e.Signature));
            if (signature != _shownSignature)
            {
                _shownSignature = signature;
                _list.SetData(entries.Cast<INetworkPlayer>().ToArray(), false);
            }
        }

        private void OnJoinPressed(INetworkPlayer entry)
        {
            string? code = (entry as XcBrowserEntry)?.Room.Code;
            _log.Info($"Server browser: joining {code}.");
            if (code != null)
            {
                Finished?.Invoke(code);
            }
        }

        /// <summary>The vanilla view has a text without localization in 1.40.8 ("!Not Defined!").</summary>
        private static void HidePlaceholderTexts(Transform root)
        {
            foreach (TMPro.TMP_Text text in root.GetComponentsInChildren<TMPro.TMP_Text>(true).Where(t => t.text.Contains("Not Defined")))
            {
                text.gameObject.SetActive(false);
            }
        }

        /// <summary>Reloads the list periodically while the browser is shown.</summary>
        private sealed class AutoRefresher : MonoBehaviour
        {
            private float _intervalSec;
            private Action? _reload;
            private float _next;

            public void Init(float intervalSec, Action reload)
            {
                _intervalSec = intervalSec;
                _reload = reload;
            }

            private void OnEnable() => _next = Time.unscaledTime + _intervalSec;

            private void Update()
            {
                if (Time.unscaledTime >= _next)
                {
                    _next = Time.unscaledTime + _intervalSec;
                    _reload?.Invoke();
                }
            }
        }
    }
}

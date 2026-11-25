#nullable enable
using System.ComponentModel;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using UnityEngine;
using UnityEngine.UI;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// The most important room actions as icons right of the title text, in the lobby and in
    /// the song browser (like MP+): public/private, new code, show/hide the code.
    /// </summary>
    /// <remarks>
    /// Parsed into the game's title view (top screen). Placed on the main screen above its top
    /// edge, the old icon row lay under the title view and could not be pressed in VR.
    /// </remarks>
    internal sealed class TitleIcons : INotifyPropertyChanged
    {
        private const string IconPath = "XC.Multiplayer:XC.Multiplayer.UI.Icons.";
        private const float GapRightOfTextUnits = 4f;
        private static readonly Vector2 BarSize = new Vector2(28f, 8f);

        private static readonly string[] Bound = { nameof(CanEdit), nameof(HasCode), nameof(PublicIcon), nameof(EyeIcon) };

        private readonly MultiplayerSession _session;
        private readonly LobbyViewState _view;
        private GameObject? _root;

        public TitleIcons(MultiplayerSession session, LobbyViewState view)
        {
            _session = session;
            _view = view;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Public/private and a new code: host of a custom room only.</summary>
        [UIValue("can-edit")]
        public bool CanEdit => _session.Room?.IsHost == true && !_session.Room.IsQuickPlay;

        [UIValue("has-code")]
        public bool HasCode => _session.Room?.IsQuickPlay == false;

        [UIValue("public-icon")]
        public string PublicIcon => IconPath + (_session.Room?.Settings.IsPublic == true ? "lock_open.png" : "lock_closed.png");

        [UIValue("eye-icon")]
        public string EyeIcon => IconPath + (_view.CodeVisible ? "eye.png" : "eye_off.png");

        /// <summary>Builds the icons inside the title view once.</summary>
        public void AttachTo(RectTransform titleView)
        {
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("XcTitleIcons", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(titleView, false);
            rect.SetAsLastSibling();   // drawn and hit after the title background
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = BarSize;
            _root.AddComponent<LayoutElement>().ignoreLayout = true;
            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(TitleIcons).Assembly, "XC.Multiplayer.UI.TitleIconsView.bsml"), _root, this);
            _root.SetActive(false);
        }

        /// <summary>Shows or hides the icons (the title view is shared with the rest of the game).</summary>
        public void SetVisible(bool visible)
        {
            if (_root != null && _root.activeSelf != visible)
            {
                _root.SetActive(visible);
            }
        }

        /// <summary>Moves the icons next to the title text, whose right edge is given in world space.</summary>
        public void PlaceRightOf(Vector3 textRightEdgeWorld)
        {
            if (_root == null)
            {
                return;
            }

            var rect = (RectTransform)_root.transform;
            Vector3 local = ((RectTransform)rect.parent).InverseTransformPoint(textRightEdgeWorld);
            rect.localPosition = new Vector3(local.x + GapRightOfTextUnits, local.y, 0f);
        }

        /// <summary>Re-reads the room (call on room and view changes).</summary>
        public void Refresh()
        {
            foreach (string property in Bound)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
            }
        }

        [UIAction("toggle-public")]
        private void TogglePublic() => _session.ChangeSettings(s => s.IsPublic = !s.IsPublic);

        [UIAction("reroll-code")]
        private void RerollCode() => _session.RerollCode();

        [UIAction("toggle-code")]
        private void ToggleCode() => _view.ToggleCode();
    }
}

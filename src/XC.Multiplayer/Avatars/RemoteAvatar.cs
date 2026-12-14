#nullable enable
using System;
using System.Collections.Generic;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.Protocol.Models;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Theme;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// One remote player: the game's avatar, the game's saber models in levels (thin bars until
    /// they are attached) and a pill-shaped XC.UI world-space name tag showing Platform icon,
    /// Player Name, and live Ping. Rendered behind Beat Saber's menu screens (<c>sortingOrder = -50</c>)
    /// so tags never bleed over lobby UI.
    /// </summary>
    internal sealed class RemoteAvatar
    {
        private const float SaberLengthMetres = 1.0f;
        private const float SaberThicknessMetres = 0.035f;
        private const float SmoothingPerSecond = 28f;
        private const float SaberRetryWindowSec = 2.5f;
        private const float TagWorldScale = 0.026f;
        private const int TagSortingOrder = -50;
        private static readonly Vector3 NameOffset = new Vector3(0f, 0.56f, 0f);   // cleanly above the game avatar's hair

        private readonly GameObject _root;
        private readonly Transform _head;
        private readonly Transform _left;
        private readonly Transform _right;
        private readonly GameObject? _leftBar;
        private readonly GameObject? _rightBar;
        private readonly GameObject _nameTagRoot;
        private readonly RectTransform _pillRect;
        private readonly XcIcon _platformIcon;
        private readonly XcText _nameText;
        private readonly GameObject _pingDivider;
        private readonly XcText _pingText;
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private Game.Abstractions.IAvatarView? _gameAvatar;
        private Game.Abstractions.IRemoteSaber? _leftSaber;
        private Game.Abstractions.IRemoteSaber? _rightSaber;
        private bool _sabersRequested;
        private AvatarLook? _ownLook;
        private bool _gameAvatarLoading;
        private int _gameAvatarAttempts;
        private bool _headAndBodyVisible = true;
        private string _shownName = string.Empty;
        private Platform _shownPlatform = (Platform)255;
        private int _shownPing = int.MinValue;

        public RemoteAvatar(string name, Platform platform, int pingMs, Material material, Color leftColor, Color rightColor, bool inLevel)
        {
            CreatedTime = Time.unscaledTime;
            _root = new GameObject("XC.Avatar." + name);
            _head = CreatePivot("Head");
            _left = CreatePivot("LeftSaber");
            _right = CreatePivot("RightSaber");
            if (inLevel)
            {
                // Levels only: thin bars until the game's saber models are attached.
                _leftBar = CreateSaberBar(_left, material, leftColor);
                _rightBar = CreateSaberBar(_right, material, rightColor);
            }

            (_nameTagRoot, _pillRect, _platformIcon, _nameText, _pingDivider, _pingText) = CreatePillNameTag(_root.transform);
            UpdateTag(name, platform, pingMs);
        }

        /// <summary>When this avatar was created (unscaled time).</summary>
        public float CreatedTime { get; }

        /// <summary>The root all parts (and the game avatar) hang under.</summary>
        public Transform Root => _root.transform;

        /// <summary>True once the game avatar is attached.</summary>
        public bool HasGameAvatar => _gameAvatar != null;

        /// <summary>True while one attempt to create the game avatar is running.</summary>
        public bool GameAvatarLoading => _gameAvatarLoading;

        /// <summary>How many attempts to create the game avatar were started so far.</summary>
        public int GameAvatarAttempts => _gameAvatarAttempts;

        public void BeginGameAvatarAttempt()
        {
            _gameAvatarLoading = true;
            _gameAvatarAttempts++;
        }

        public void EndGameAvatarAttempt() => _gameAvatarLoading = false;

        /// <summary>Updates the pill nametag's platform icon, player name, and live ping (no-op if unchanged).</summary>
        public void UpdateTag(string name, Platform platform, int pingMs)
        {
            // Bucket ping updates cleanly without per-frame churn
            int clampedPing = pingMs > 0 ? pingMs : 0;
            bool changed = false;

            if (!string.Equals(_shownName, name, StringComparison.Ordinal))
            {
                _shownName = name;
                _nameText.Text = name;
                changed = true;
            }

            if (_shownPlatform != platform)
            {
                _shownPlatform = platform;
                XcIconId iconId = platform == Platform.Oculus ? XcIconId.Meta : XcIconId.Steam;
                _platformIcon.SetIcon(iconId);
                _platformIcon.Color(p => platform == Platform.Oculus ? p.AccentSecondary : p.TextSecondary);
                changed = true;
            }

            if (_shownPing != clampedPing)
            {
                _shownPing = clampedPing;
                bool showPing = clampedPing > 0;
                if (_pingDivider.activeSelf != showPing)
                {
                    _pingDivider.SetActive(showPing);
                }

                _pingText.Visible(showPing);
                if (showPing)
                {
                    _pingText.Text = $"{clampedPing}ms";
                    _pingText.Color(p => clampedPing < 60 ? p.Success : (clampedPing < 120 ? p.Warning : p.Danger));
                }

                changed = true;
            }

            if (changed && _pillRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_pillRect);
            }
        }

        /// <summary>
        /// The look this player sent, to show instead of the default look. Applied right away
        /// when the game avatar is already there, otherwise as soon as it is attached.
        /// </summary>
        public void SetOwnLook(AvatarLook look)
        {
            _ownLook = look;
            _gameAvatar?.SetLook(look);
        }

        /// <summary>The look given to <see cref="SetOwnLook"/>; null while the default look is used.</summary>
        public AvatarLook? OwnLook => _ownLook;

        /// <summary>Uses the game's own avatar for head/body/hands, created with <paramref name="createdWith"/>.</summary>
        public void AttachGameAvatar(Game.Abstractions.IAvatarView view, AvatarLook createdWith)
        {
            _gameAvatar = view;
            _gameAvatar.SetVisible(_headAndBodyVisible);
            if (_ownLook != null && !ReferenceEquals(_ownLook, createdWith))
            {
                // The player's own look arrived while the avatar was still loading with the default one.
                _gameAvatar.SetLook(_ownLook);
            }
        }

        /// <summary>Shows or hides head/torso/nametag while keeping sabers visible (for POV spectating).</summary>
        public void SetHeadAndBodyVisible(bool visible)
        {
            _headAndBodyVisible = visible;
            _gameAvatar?.SetVisible(visible);
            if (_head.gameObject.activeSelf != visible)
            {
                _head.gameObject.SetActive(visible);
            }

            if (_nameTagRoot != null && _nameTagRoot.activeSelf != visible)
            {
                _nameTagRoot.SetActive(visible);
            }
        }

        /// <summary>Levels: the game's saber models instead of the bars (retries briefly during scene init).</summary>
        public void AttachSabers(Game.Abstractions.ISaberModels sabers)
        {
            if (HasGameSabers)
            {
                return;
            }

            if (_sabersRequested && Time.unscaledTime - CreatedTime > SaberRetryWindowSec)
            {
                return;
            }

            if (_leftSaber == null)
            {
                _leftSaber = sabers.Create(true, _left);
                if (_leftSaber != null && _leftBar != null)
                {
                    _leftBar.SetActive(false);
                }
            }

            if (_rightSaber == null)
            {
                _rightSaber = sabers.Create(false, _right);
                if (_rightSaber != null && _rightBar != null)
                {
                    _rightBar.SetActive(false);
                }
            }

            _sabersRequested = true;
        }

        /// <summary>True once the game's saber models are shown.</summary>
        public bool HasGameSabers => _leftSaber != null && _rightSaber != null;

        /// <summary>Places the avatar's play space in the local scene.</summary>
        public void SetAnchor(Vector3 position, Quaternion rotation)
        {
            _root.transform.SetPositionAndRotation(position, rotation);
        }

        public void SetVisible(bool visible) => _root.SetActive(visible);

        /// <summary>Moves head and hands towards <paramref name="pose"/> (local to the anchor).</summary>
        public void Apply(PlayerPose pose, float deltaTime, Transform viewer)
        {
            float t = 1f - Mathf.Exp(-SmoothingPerSecond * deltaTime);
            Follow(_head, pose.Head, t);
            Follow(_left, pose.LeftHand, t);
            Follow(_right, pose.RightHand, t);
            _gameAvatar?.SetPose(_head.localPosition, _head.localRotation, _left.localPosition, _left.localRotation, _right.localPosition, _right.localRotation);
            _leftSaber?.Update();
            _rightSaber?.Update();

            // The pill nametag floats above the head and turns toward the viewer.
            _nameTagRoot.transform.position = _head.position + NameOffset;
            Vector3 lookDir = _nameTagRoot.transform.position - viewer.position;
            if (lookDir.sqrMagnitude > 0.0001f)
            {
                _nameTagRoot.transform.rotation = Quaternion.LookRotation(lookDir);
            }
        }

        public void Destroy()
        {
            _gameAvatar?.Destroy();
            _leftSaber?.Destroy();
            _rightSaber?.Destroy();
            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                {
                    UnityEngine.Object.Destroy(_ownedMaterials[i]);
                }
            }

            _ownedMaterials.Clear();
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }
        }

        private static (GameObject Root, RectTransform PillRect, XcIcon PlatformIcon, XcText NameText, GameObject PingDivider, XcText PingText)
            CreatePillNameTag(Transform parent)
        {
            XcPalette p = XcThemeManager.Current;

            var tagGo = new GameObject("XC.AvatarNameTag", typeof(RectTransform));
            tagGo.layer = 5; // UI
            tagGo.transform.SetParent(parent, false);
            var tagRt = (RectTransform)tagGo.transform;
            tagRt.sizeDelta = new Vector2(64f, 10f);
            tagRt.localScale = Vector3.one * TagWorldScale;

            Canvas canvas = tagGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.scaleFactor = 1f;
            canvas.referencePixelsPerUnit = 10f;
            canvas.overrideSorting = true;
            canvas.sortingOrder = TagSortingOrder;

            tagGo.AddComponent<CanvasRenderer>();
            CanvasScaler scaler = tagGo.AddComponent<CanvasScaler>();
            scaler.referencePixelsPerUnit = 10f;
            scaler.dynamicPixelsPerUnit = 3.44f;
            CurvedCanvasSettings curved = tagGo.AddComponent<CurvedCanvasSettings>();
            curved.SetRadius(0f);

            CanvasGroup group = tagGo.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            // Pill container hugging its contents cleanly
            var pillGo = new GameObject("Pill", typeof(RectTransform));
            pillGo.layer = 5;
            pillGo.transform.SetParent(tagRt, false);
            var pillRt = (RectTransform)pillGo.transform;
            pillRt.anchorMin = pillRt.anchorMax = new Vector2(0.5f, 0.5f);
            pillRt.pivot = new Vector2(0.5f, 0.5f);
            pillRt.anchoredPosition = Vector2.zero;

            ImageView bg = pillGo.AddComponent<ImageView>();
            bg.sprite = XcUiAssets.GetRoundedRect(XcRadius.Pill);
            bg.type = Image.Type.Sliced;
            bg.material = XcUiAssets.NoGlowMaterial;
            bg.color = new Color(0.10f, 0.16f, 0.25f, 0.94f);
            bg.raycastTarget = false;

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(pillRt, false);
            var brt = (RectTransform)borderGo.transform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            borderGo.AddComponent<LayoutElement>().ignoreLayout = true;
            ImageView border = borderGo.AddComponent<ImageView>();
            border.sprite = XcUiAssets.GetRoundedOutline(XcRadius.Pill);
            border.type = Image.Type.Sliced;
            border.material = XcUiAssets.NoGlowMaterial;
            border.color = XcPalette.WithAlpha(p.AccentSecondary, 0.58f);
            border.raycastTarget = false;

            HorizontalLayoutGroup hlg = pillGo.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(4, 4, 2, 2);
            hlg.spacing = 1.8f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            ContentSizeFitter csf = pillGo.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var platIcon = new XcIcon(XcIconId.Steam, 3.4f, pillRt).Color(p.TextSecondary);

            var nameText = new XcText(string.Empty, XcTextStyle.Label, pillRt)
                .FontSize(3.6f)
                .Bold()
                .Wrap(false)
                .Align(TextAlignmentOptions.MidlineLeft)
                .Color(p.TextPrimary);

            var divGo = new GameObject("PingDivider", typeof(RectTransform));
            divGo.layer = 5;
            divGo.transform.SetParent(pillRt, false);
            LayoutElement divLe = divGo.AddComponent<LayoutElement>();
            divLe.preferredWidth = 0.35f;
            divLe.minWidth = 0.35f;
            divLe.preferredHeight = 3.2f;
            divLe.minHeight = 3.2f;
            divLe.flexibleWidth = 0f;
            ImageView divImg = divGo.AddComponent<ImageView>();
            divImg.sprite = XcUiAssets.WhiteSquare;
            divImg.material = XcUiAssets.NoGlowMaterial;
            divImg.color = XcPalette.WithAlpha(p.TextMuted, 0.45f);
            divImg.raycastTarget = false;

            var pingText = new XcText(string.Empty, XcTextStyle.Caption, pillRt)
                .FontSize(2.9f)
                .Bold()
                .Wrap(false)
                .Align(TextAlignmentOptions.MidlineLeft)
                .Color(p.Success);

            return (tagGo, pillRt, platIcon, nameText, divGo, pingText);
        }

        /// <summary>An empty pivot that follows one tracked point (head or hand).</summary>
        private Transform CreatePivot(string name)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(_root.transform, false);
            return pivot;
        }

        private GameObject CreateSaberBar(Transform pivot, Material material, Color color)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.Destroy(bar.GetComponent<Collider>());
            bar.transform.SetParent(pivot, false);
            bar.transform.localScale = new Vector3(SaberThicknessMetres, SaberThicknessMetres, SaberLengthMetres);
            bar.transform.localPosition = new Vector3(0f, 0f, SaberLengthMetres / 2f);
            var instance = new Material(material) { color = color };
            _ownedMaterials.Add(instance);
            bar.GetComponent<Renderer>().sharedMaterial = instance;
            return bar;
        }

        private static void Follow(Transform target, float[] t, float lerp)
        {
            var position = new Vector3(t[0], t[1], t[2]);
            var rotation = new Quaternion(t[3], t[4], t[5], t[6]);
            target.localPosition = Vector3.Lerp(target.localPosition, position, lerp);
            target.localRotation = Quaternion.Slerp(target.localRotation, rotation, lerp);
        }
    }
}

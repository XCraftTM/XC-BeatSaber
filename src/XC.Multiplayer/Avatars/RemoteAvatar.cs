#nullable enable
using System.Collections.Generic;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.FloatingScreen;
using TMPro;
using UnityEngine;
using XC.Multiplayer.UI;
using XC.Protocol.Models;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// One remote player: the game's avatar (or a head cube until it is loaded), the game's
    /// saber models in levels (thin bars as fallback) and a name tag. Poses are smoothed
    /// towards the latest sample.
    /// </summary>
    internal sealed class RemoteAvatar
    {
        private const float HeadSizeMetres = 0.22f;
        private const float SaberLengthMetres = 1.0f;
        private const float SaberThicknessMetres = 0.035f;
        private const float SmoothingPerSecond = 28f;
        private const float SaberRetryWindowSec = 2.5f;
        private static readonly Vector3 NameOffset = new Vector3(0f, 0.5f, 0f);   // above the game avatar's hair
        private static readonly Vector2 NameScreenSize = new Vector2(46f, 8f);

        private readonly GameObject _root;
        private readonly Transform _head;
        private readonly Transform _left;
        private readonly Transform _right;
        private readonly FloatingScreen _nameScreen;
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private Game.Abstractions.IAvatarView? _gameAvatar;
        private Game.Abstractions.IRemoteSaber? _leftSaber;
        private Game.Abstractions.IRemoteSaber? _rightSaber;
        private bool _sabersRequested;
        private bool _inLevel;
        private bool _gameAvatarRequested;
        private bool _headAndBodyVisible = true;

        public RemoteAvatar(string name, Material material, Color headColor, Color leftColor, Color rightColor, bool inLevel)
        {
            _inLevel = inLevel;
            CreatedTime = Time.unscaledTime;
            _root = new GameObject("XC.Avatar." + name);
            _head = CreatePart("Head", PrimitiveType.Cube, new Vector3(HeadSizeMetres, HeadSizeMetres, HeadSizeMetres), Vector3.zero, material, headColor);
            _left = CreatePart("LeftSaber", PrimitiveType.Cube, new Vector3(SaberThicknessMetres, SaberThicknessMetres, SaberLengthMetres),
                new Vector3(0f, 0f, SaberLengthMetres / 2f), material, leftColor);
            _right = CreatePart("RightSaber", PrimitiveType.Cube, new Vector3(SaberThicknessMetres, SaberThicknessMetres, SaberLengthMetres),
                new Vector3(0f, 0f, SaberLengthMetres / 2f), material, rightColor);

            _nameScreen = FloatingScreen.CreateFloatingScreen(NameScreenSize, false, Vector3.zero, Quaternion.identity);
            _nameScreen.transform.SetParent(_root.transform, false);
            TextMeshProUGUI text = BeatSaberUI.CreateText((RectTransform)_nameScreen.transform, TextSanitizer.EscapeRichText(name), Vector2.zero, NameScreenSize);
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = 3.8f;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
        }

        /// <summary>When this avatar was created (unscaled time).</summary>
        public float CreatedTime { get; }

        /// <summary>The root all parts (and the game avatar) hang under.</summary>
        public Transform Root => _root.transform;

        /// <summary>True once creating the game avatar was started (only tried once).</summary>
        public bool GameAvatarRequested => _gameAvatarRequested;

        public void MarkGameAvatarRequested() => _gameAvatarRequested = true;

        /// <summary>Uses the game's own avatar for head/body/hands; the head cube is hidden.</summary>
        public void AttachGameAvatar(Game.Abstractions.IAvatarView view)
        {
            _gameAvatar = view;
            _gameAvatar.SetVisible(_headAndBodyVisible);
            _head.GetChild(0).gameObject.SetActive(false);
            if (!_inLevel)
            {
                // Lobby: hands only, like the vanilla lobby.
                ShowBars(false);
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

            if (_nameScreen != null && _nameScreen.gameObject.activeSelf != visible)
            {
                _nameScreen.gameObject.SetActive(visible);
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
                if (_leftSaber != null)
                {
                    _left.GetChild(0).gameObject.SetActive(false);
                }
            }

            if (_rightSaber == null)
            {
                _rightSaber = sabers.Create(false, _right);
                if (_rightSaber != null)
                {
                    _right.GetChild(0).gameObject.SetActive(false);
                }
            }

            _sabersRequested = true;
        }

        /// <summary>True once the game's saber models are shown.</summary>
        public bool HasGameSabers => _leftSaber != null && _rightSaber != null;

        private void ShowBars(bool visible)
        {
            _left.GetChild(0).gameObject.SetActive(visible);
            _right.GetChild(0).gameObject.SetActive(visible);
        }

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

            // The name tag floats above the head and turns to the local player.
            _nameScreen.transform.position = _head.position + NameOffset;
            Vector3 lookDir = _nameScreen.transform.position - viewer.position;
            if (lookDir.sqrMagnitude > 0.0001f)
            {
                _nameScreen.transform.rotation = Quaternion.LookRotation(lookDir);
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
                    Object.Destroy(_ownedMaterials[i]);
                }
            }

            _ownedMaterials.Clear();
            if (_root != null)
            {
                Object.Destroy(_root);
            }
        }

        private Transform CreatePart(string name, PrimitiveType type, Vector3 scale, Vector3 meshOffset, Material material, Color color)
        {
            // The pivot follows the tracked point; the mesh is offset so a saber starts at the hand.
            var pivot = new GameObject(name).transform;
            pivot.SetParent(_root.transform, false);
            GameObject mesh = GameObject.CreatePrimitive(type);
            Object.Destroy(mesh.GetComponent<Collider>());
            mesh.transform.SetParent(pivot, false);
            mesh.transform.localScale = scale;
            mesh.transform.localPosition = meshOffset;
            var renderer = mesh.GetComponent<Renderer>();
            var instance = new Material(material) { color = color };
            _ownedMaterials.Add(instance);
            renderer.sharedMaterial = instance;
            return pivot;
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

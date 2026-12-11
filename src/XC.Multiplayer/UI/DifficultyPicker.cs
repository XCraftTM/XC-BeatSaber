#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Difficulty tabs between the modifier bar and the Start button (like the game's level details):
    /// the host switches the selected song's difficulty directly; guests see it.
    /// </summary>
    internal sealed class DifficultyPicker
    {
        private const float HeightUnits = 6f;
        private const float WidthUnits = 80f;

        private readonly MultiplayerSession _session;
        private readonly ILevelInfoSource _levels;
        private GameObject? _root;
        private RectTransform? _above;
        private RectTransform? _below;
        private RectTransform? _belowFallback;
        private float? _lastAnchoredY;
        private CanvasGroup? _group;
        private List<Difficulty> _shown = new List<Difficulty>();
        private string _shownKey = string.Empty;

        [UIComponent("segments")]
        private TextSegmentedControl _segments = null!;

        [UIObject("bg-panel")]
        private GameObject? _bgPanel = null;

        public DifficultyPicker(MultiplayerSession session, ILevelInfoSource levels)
        {
            _session = session;
            _levels = levels;
        }

        [UIValue("initial")]
        private List<object> Initial => new List<object> { "-" };

        /// <summary>
        /// Builds the tabs inside <paramref name="lobbyView"/>, centred in the gap between the
        /// modifier bar (<paramref name="above"/>) and the Start button (<paramref name="below"/>).
        /// </summary>
        public void Attach(RectTransform lobbyView, RectTransform above, RectTransform below, RectTransform? belowFallback = null)
        {
            if (_root != null)
            {
                return;
            }

            _above = above;
            _below = below;
            _belowFallback = belowFallback;
            _root = new GameObject("XcDifficultyPicker", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(lobbyView, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(WidthUnits, HeightUnits);
            _root.AddComponent<LayoutElement>().ignoreLayout = true;   // the vanilla layout stays untouched
            _group = _root.AddComponent<CanvasGroup>();
            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(DifficultyPicker).Assembly, "XC.Multiplayer.UI.DifficultyPickerView.bsml"), _root, this);
            MatchBackgroundStyle(above);
            _root.SetActive(false);
        }

        /// <summary>Copies the exact background sprite/color/gradient from Beat Saber's modifier bar above.</summary>
        private void MatchBackgroundStyle(RectTransform referenceBar)
        {
            if (_bgPanel == null)
            {
                return;
            }

            ImageView? target = _bgPanel.GetComponent<ImageView>();
            if (target == null)
            {
                return;
            }

            // Pick the largest background ImageView on the vanilla modifier bar (skip small icons).
            ImageView? source = referenceBar.GetComponentsInChildren<ImageView>(true)
                .Where(img => img != null && img.rectTransform.rect.width >= 30f || (img != null && img.gameObject.name.IndexOf("BG", StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderByDescending(img => img.rectTransform.rect.width * img.rectTransform.rect.height)
                .FirstOrDefault();
            if (source == null)
            {
                return;
            }

            target.sprite = source.sprite;
            target.material = source.material;
            target.color = source.color;
            target.type = source.type;
            target.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
            target.gradient = source.gradient;
            target.color0 = source.color0;
            target.color1 = source.color1;
        }

        private void Place()
        {
            if (_root == null || _above == null || _below == null || _above.rect.height <= 0f)
            {
                return;
            }

            var parent = (RectTransform)_root.transform.parent;
            float top = parent.InverseTransformPoint(_above.TransformPoint(new Vector3(0f, _above.rect.yMin, 0f))).y;
            RectTransform? activeBelow = _below.gameObject.activeInHierarchy
                ? _below
                : (_belowFallback != null && _belowFallback.gameObject.activeInHierarchy ? _belowFallback : null);
            if (activeBelow != null)
            {
                float bottom = parent.InverseTransformPoint(activeBelow.TransformPoint(new Vector3(0f, activeBelow.rect.yMax, 0f))).y;
                float y = (top + bottom) / 2f;
                _lastAnchoredY = y;
                _root.transform.localPosition = new Vector3(0f, y, 0f);
            }
            else if (_lastAnchoredY.HasValue)
            {
                _root.transform.localPosition = new Vector3(0f, _lastAnchoredY.Value, 0f);
            }
            else
            {
                _root.transform.localPosition = new Vector3(0f, top - HeightUnits, 0f);
            }
        }

        /// <summary>Hides the picker (e.g. when leaving the XC lobby).</summary>
        public void Hide()
        {
            if (_root != null)
            {
                _root.SetActive(false);
            }
        }

        /// <summary>Shows the difficulties of the room's selection (hidden without a selection or level).</summary>
        public void Refresh()
        {
            RoomModel? room = _session.Room;
            LevelSelection? selection = room?.Selection;
            if (_root == null || _segments == null)
            {
                return;
            }

            List<Difficulty> available = selection == null ? new List<Difficulty>()
                : _levels.Difficulties(selection.Level.LevelId, selection.Level.Characteristic).ToList();
            bool show = room != null && selection != null && available.Count > 0 && room.Phase == RoomPhase.Lobby;
            _root.SetActive(show);
            Place();
            if (!show)
            {
                _shownKey = string.Empty;
                return;
            }

            // With per-player difficulty everybody picks their own; otherwise the host picks for all.
            bool own = !room!.IsHost && room.Settings.PerPlayerDifficulty;
            Difficulty shown = own ? room.SelectionFor(room.LocalPlayerId)!.Level.Difficulty : selection!.Level.Difficulty;
            string key = $"{selection!.Level.LevelId}|{selection.Level.Characteristic}|{shown}|{own}|{string.Join(",", available)}";
            if (key != _shownKey)
            {
                _shownKey = key;
                _shown = available;
                _segments.SetTexts(available.Select(SongCard.DifficultyName).ToArray());
                int index = available.IndexOf(shown);
                _segments.SelectCellWithNumber(Math.Max(0, index));
            }

            // Host (for everybody) or, with per-player difficulty, each player for themselves.
            bool canChange = (room.IsHost || own) && room.StartStage == StartStage.None;
            _group!.interactable = canChange;
            _group.alpha = canChange ? 1f : 0.6f;
        }

        [UIAction("difficulty-selected")]
        private void OnSelected(SegmentedControl control, int index)
        {
            RoomModel? room = _session.Room;
            LevelSelection? selection = room?.Selection;
            if (room == null || selection == null || index < 0 || index >= _shown.Count)
            {
                return;
            }

            if (!room.IsHost)
            {
                if (room.Settings.PerPlayerDifficulty)
                {
                    PlayerOptions current = room.Options.TryGetValue(room.LocalPlayerId, out PlayerOptions? o) ? o : new PlayerOptions();
                    _session.SetOwnOptions(new PlayerOptions { HasDifficulty = true, Difficulty = _shown[index], HasModifiers = current.HasModifiers, Modifiers = current.Modifiers });
                }

                return;
            }

            if (_shown[index] == selection.Level.Difficulty)
            {
                return;
            }

            var nextLevel = new LevelRef { LevelId = selection.Level.LevelId, Characteristic = selection.Level.Characteristic, Difficulty = _shown[index] };
            _session.SelectLevel(new LevelSelection
            {
                Level = nextLevel,
                SongName = selection.SongName,
                SongAuthor = selection.SongAuthor,
                Mapper = selection.Mapper,
                Modifiers = selection.Modifiers,
                SongSpeed = selection.SongSpeed,
                RequiredCapabilities = _levels.RequiredCapabilities(nextLevel).ToList(),
            });
        }
    }
}

#nullable enable
using System.Linq;
using System.Text;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.FloatingScreen;
using TMPro;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Floating panel left of the track that shows the live ranking of the round.
    /// </summary>
    internal sealed class LiveScoreboard : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float RefreshIntervalSec = 0.25f;
        private const float FontSize = 4f;
        private static readonly Vector2 ScreenSize = new Vector2(50f, 40f);

        // Left of the notes, slightly turned towards the player, out of the way of the sabers.
        private static readonly Vector3 ScreenPosition = new Vector3(-2.4f, 1.6f, 3.0f);
        private static readonly Quaternion ScreenRotation = Quaternion.Euler(0f, -35f, 0f);

        private readonly MultiplayerSession _session;
        private FloatingScreen? _screen;
        private TextMeshProUGUI? _text;
        private float _nextRefreshTime;

        public LiveScoreboard(IXcModuleState<MultiplayerModule> state, MultiplayerSession session) : base(state)
        {
            _session = session;
        }

        public void Tick()
        {
            if (_text == null || Time.unscaledTime < _nextRefreshTime)
            {
                return;
            }

            _nextRefreshTime = Time.unscaledTime + RefreshIntervalSec;
            _text.text = BuildText();
        }

        protected override void OnModuleEnabled()
        {
            if (_session.Round == null || _session.Room == null)
            {
                return;   // a normal solo level: no scoreboard
            }

            _screen = FloatingScreen.CreateFloatingScreen(ScreenSize, false, ScreenPosition, ScreenRotation);
            _screen.name = "XC.Multiplayer.LiveScoreboard";
            _text = BeatSaberUI.CreateText((RectTransform)_screen.transform, string.Empty, Vector2.zero, ScreenSize);
            _text.fontSize = FontSize;
            _text.alignment = TextAlignmentOptions.TopLeft;
            _text.text = BuildText();
        }

        protected override void OnModuleDisabled()
        {
            if (_screen != null)
            {
                Object.Destroy(_screen.gameObject);
            }

            _screen = null;
            _text = null;
        }

        private string BuildText()
        {
            RoomModel? room = _session.Room;
            ActiveRound? round = _session.Round;
            if (room == null || round == null)
            {
                return string.Empty;
            }

            var text = new StringBuilder("<color=#00E5FF>XC</color> Live\n");
            var rows = round.Participants
                .Select(id => (Id: id, Score: id == room.LocalPlayerId ? round.LastScore : room.LiveScores.TryGetValue(id, out ScoreSnapshot? s) ? s : null))
                .OrderByDescending(r => r.Score?.Score ?? -1)
                .Select((r, index) => (Rank: index + 1, r.Id, r.Score));
            foreach ((int rank, int id, ScoreSnapshot? score) in rows)
            {
                bool highlight = id == room.LocalPlayerId || (round.IsSpectating && id == round.SpectateTargetId);
                string name = highlight ? $"<color=#00E5FF>{room.NameOf(id)}</color>" : room.NameOf(id);
                string values = score == null ? "–" : $"{score.Score}  {score.AccuracyBasisPoints / 100f:F1}%  {score.Combo}x";
                text.AppendLine($"{rank}. {name}  {values}");
            }

            return text.ToString();
        }
    }
}

#nullable enable
using System.Collections.Generic;
using System.Linq;
using SiraUtil.Logging;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// Shows the other players of the room as simple avatars (Phase 5). Bound once in the
    /// menu and once in levels; each instance owns the avatars of its scene.
    /// </summary>
    /// <remarks>
    /// Menu: ring around the player outside the menu screens, facing them. Level: beside the track,
    /// looking the same way as the player, so it feels like playing side by side.
    /// </remarks>
    internal sealed class AvatarRenderer : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float StalePoseSec = 3f;
        private const float MenuRadiusMetres = 4f;
        private const float LevelSideOffsetMetres = 3.4f;
        private const float LevelSlotSpacingMetres = 1.4f;
        private const float LevelForwardMetres = 2f;

        // Spectating (#3): the watched player stands in front-left, so the viewer sees
        // them from behind-right (PLAN.md #3).
        private static readonly Vector3 SpectateTargetAnchor = new Vector3(-0.6f, 0f, 1.1f);

        // The menu screens cover roughly ±65° in front; avatars stand around the player
        // outside of them, like the ring of the vanilla lobby.
        private static readonly float[] MenuAnglesDeg = { -80f, 80f, -110f, 110f, -140f, 140f, 180f, -165f, 165f };
        private static readonly string[] ShaderCandidates = { "Custom/SimpleLit", "Custom/Glowing", "Unlit/Color", "Sprites/Default", "UI/Default" };

        private readonly MultiplayerSession _session;
        private readonly Game.Abstractions.IVanillaAvatars _gameAvatars;
        private readonly SiraLog _log;
        private readonly bool _inLevel;
        private readonly Dictionary<int, RemoteAvatar> _avatars = new Dictionary<int, RemoteAvatar>();
        private Material? _material;
        private bool _active;

        public AvatarRenderer(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, Game.Abstractions.IVanillaAvatars gameAvatars,
            SiraLog log, bool inLevel) : base(state)
        {
            _session = session;
            _gameAvatars = gameAvatars;
            _log = log;
            _inLevel = inLevel;
        }

        public void Tick()
        {
            RoomModel? room = _session.Room;
            Camera? viewer = Camera.main;
            if (!_active || room == null || viewer == null || !_session.Config.ShowAvatars)
            {
                Clear();
                return;
            }

            List<int> remoteIds = room.Players.Select(p => p.Info.PlayerId).Where(id => id != room.LocalPlayerId).ToList();
            RemoveMissing(remoteIds);
            int? target = _inLevel && _session.Round?.IsSpectating == true ? _session.Round.SpectateTargetId : (int?)null;
            int slot = 0;
            foreach (int id in remoteIds)
            {
                UpdateAvatar(room, id, id == target ? -1 : slot++, viewer.transform);
            }
        }

        protected override void OnModuleEnabled() => _active = true;

        protected override void OnModuleDisabled()
        {
            _active = false;
            Clear();
        }

        private void UpdateAvatar(RoomModel room, int playerId, int slot, Transform viewer)
        {
            bool fresh = room.Poses.TryGetValue(playerId, out (PlayerPose Pose, float ReceivedTime) sample)
                && Time.unscaledTime - sample.ReceivedTime < StalePoseSec;
            if (!_avatars.TryGetValue(playerId, out RemoteAvatar? avatar))
            {
                if (!fresh)
                {
                    return;
                }

                avatar = new RemoteAvatar(room.NameOf(playerId), Material(), new Color(0f, 0.9f, 1f), new Color(0.9f, 0.15f, 0.2f), new Color(0.15f, 0.4f, 1f));
                _avatars[playerId] = avatar;
                _log.Info($"Avatar created for {room.NameOf(playerId)} ({(_inLevel ? "level" : "menu")}).");
            }

            if (!avatar.GameAvatarRequested && _gameAvatars.IsAvailable && room.AvatarLooks.TryGetValue(playerId, out AvatarLook? look))
            {
                avatar.MarkGameAvatarRequested();
                _ = AttachGameAvatarAsync(avatar, look, room.NameOf(playerId));
            }

            avatar.SetVisible(fresh);
            if (fresh)
            {
                (Vector3 position, Quaternion rotation) = Anchor(slot);
                avatar.SetAnchor(position, rotation);
                avatar.Apply(sample.Pose, Time.deltaTime, viewer);
            }
        }

        private async System.Threading.Tasks.Task AttachGameAvatarAsync(RemoteAvatar avatar, AvatarLook look, string name)
        {
            try
            {
                Game.Abstractions.IAvatarView? view = await _gameAvatars.CreateAsync(look, avatar.Root);
                if (view == null)
                {
                    return;
                }

                if (!_avatars.ContainsValue(avatar))
                {
                    view.Destroy();   // removed while loading
                    return;
                }

                avatar.AttachGameAvatar(view);
                _log.Info($"Game avatar shown for {name} ({(_inLevel ? "level" : "menu")}).");
            }
            catch (System.Exception ex)
            {
                _log.Warn($"Game avatar for {name} failed, keeping the simple one: {ex.Message}");
            }
        }

        private (Vector3, Quaternion) Anchor(int slot)
        {
            if (slot < 0)
            {
                return (SpectateTargetAnchor, Quaternion.identity);
            }

            if (_inLevel)
            {
                float side = slot % 2 == 0 ? -1f : 1f;
                float x = side * (LevelSideOffsetMetres + slot / 2 * LevelSlotSpacingMetres);
                return (new Vector3(x, 0f, LevelForwardMetres), Quaternion.identity);
            }

            float angle = MenuAnglesDeg[slot % MenuAnglesDeg.Length];
            Quaternion around = Quaternion.Euler(0f, angle, 0f);
            Vector3 position = around * new Vector3(0f, 0f, MenuRadiusMetres);

            // Face the local player: their forward (+z) points back to the origin.
            return (position, around * Quaternion.Euler(0f, 180f, 0f));
        }

        private Material Material()
        {
            if (_material != null)
            {
                return _material;
            }

            Shader? shader = ShaderCandidates.Select(Shader.Find).FirstOrDefault(s => s != null);
            _log.Info($"Avatar shader: {shader?.name ?? "none"}.");
            _material = new Material(shader);
            return _material;
        }

        private void RemoveMissing(List<int> remoteIds)
        {
            foreach (int id in _avatars.Keys.Where(id => !remoteIds.Contains(id)).ToList())
            {
                _avatars[id].Destroy();
                _avatars.Remove(id);
            }
        }

        private void Clear()
        {
            foreach (RemoteAvatar avatar in _avatars.Values)
            {
                avatar.Destroy();
            }

            _avatars.Clear();
        }
    }
}

#nullable enable
using System.Linq;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;

namespace XC.Multiplayer.Session
{
    /// <summary>Applies one server packet to the session / room model.</summary>
    internal static class SessionPacketHandler
    {
        public static void Apply(MultiplayerSession session, IXcPacket packet)
        {
            RoomModel? room = session.Room;
            switch (packet)
            {
                case RoomStatePacket state:
                    session.HandleRoomState(state);
                    return;
                case ErrorPacket error:
                    session.HandleError(error);
                    return;
                case LoadLevelPacket load:
                    session.HandleLoadLevel(load);
                    return;
                case LevelStartPacket start:
                    session.HandleLevelStart(start);
                    return;
                case ResultsPacket results:
                    session.HandleResults(results);
                    return;
                case XC.Protocol.Packets.Connection.PongPacket _:
                    return;
                case PlayerNoteEventsPacket notes:
                    session.HandleNoteEvents(notes);
                    return;
                case UploadMapSharePacket upload:
                    session.HandleMapUploadRequest(upload);
                    return;
                case MapShareStatusPacket shareStatus:
                    session.HandleMapShareStatus(shareStatus);
                    return;
                case PlayerPosePacket pose:
                    // 30 Hz per player: stored only, no Changed event (the UI does not need it).
                    room?.SetPose(pose.PlayerId, pose.Pose, UnityEngine.Time.unscaledTime);
                    return;
                case RoomCodeChangedPacket code:
                    session.HandleRoomCodeChanged(code.RoomCode);
                    return;
                case HostChangedPacket host:
                    session.HandleHostChanged(host.HostPlayerId);
                    return;
                case PlayerLeftPacket left:
                    session.HandlePlayerLeft(left.PlayerId);
                    return;
            }

            if (room == null)
            {
                return;
            }

            ApplyRoomPacket(room, packet);
            session.NotifyChanged();
        }

        private static void ApplyRoomPacket(RoomModel room, IXcPacket packet)
        {
            switch (packet)
            {
                case PlayerJoinedPacket joined:
                    room.AddOrUpdate(joined.Player);
                    break;
                case PlayerStateChangedPacket changed:
                    room.ApplyPlayerState(changed);
                    break;
                case SelectLevelPacket selected:
                    room.Selection = selected.Selection;
                    break;
                case RoomSettingsPacket settings:
                    room.Settings = settings.Settings;
                    break;
                case PlayerAvatarLookPacket look:
                    room.SetAvatarLook(look.PlayerId, look.Look);
                    break;
                case PlayerSuggestionPacket suggestion:
                    room.SetSuggestion(suggestion.PlayerId, suggestion.Suggestion);
                    break;
                case PickerChangedPacket picker:
                    room.PickerPlayerId = picker.PlayerId;
                    break;
                case PlayerOptionsPacket options:
                    room.SetOptions(options.PlayerId, options.Options);
                    break;
                case PlayerMapProgressPacket progress:
                    room.SetDownloadProgress(progress.PlayerId, progress.Percent);
                    break;
                case PlayerPingsPacket pings:
                    foreach ((int playerId, ushort roundTripMs) in pings.Pings)
                    {
                        room.SetRoundTrip(playerId, roundTripMs);
                    }

                    break;
                case RoomCountdownPacket countdown:
                    room.StartStage = countdown.Stage;
                    room.CountdownEndServerMs = countdown.EndServerMs;
                    break;
                case RoomRulesPacket rules:
                    room.ForbiddenModIds = rules.ForbiddenModIds.ToList();
                    break;
                case PlayerScorePacket score:
                    room.SetLiveScore(score.PlayerId, score.Score);
                    break;
            }
        }
    }
}

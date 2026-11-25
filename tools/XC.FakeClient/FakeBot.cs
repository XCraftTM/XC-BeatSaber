#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using XC.Core.Networking;
using XC.Core.Time;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;

namespace XC.FakeClient
{
    /// <summary>
    /// One simulated player. Reacts to server packets like a cooperative human:
    /// "has" every map, gets ready, loads, plays a fake song, reports a result.
    /// </summary>
    /// <remarks>Single-threaded: <see cref="Update"/> drives everything.</remarks>
    internal sealed class FakeBot : IDisposable
    {
        private const int ScoreSendIntervalMs = 250;
        private const int MinLoadDelayMs = 300;
        private const int MaxLoadDelayMs = 1500;
        private const int PointsPerSecond = 2_000;
        private const int PoseSendIntervalMs = 50;   // 20 Hz is enough for a test avatar

        private readonly Random _random;
        private readonly ConsoleNetworkLog _log;
        private readonly Dictionary<int, RoomPlayer> _players = new Dictionary<int, RoomPlayer>();
        private readonly bool _autoHost;
        private readonly int _songMs;
        private readonly int _minPlayersToStart;
        private readonly LevelSelection _hostSelection;

        private long? _sendLoadedAtLocalMs;
        private long? _startTimeServerMs;
        private long _nextScoreLocalMs;
        private bool _finishedRound;
        private int _hostPlayerId;
        private bool _hasSelection;
        private long _nextPoseLocalMs;

        public FakeBot(string name, int index, bool autoHost, int songSec, int minPlayersToStart, LevelSelection hostSelection, bool verbose)
        {
            Name = name;
            _autoHost = autoHost;
            _songMs = songSec * 1000;
            _minPlayersToStart = Math.Max(1, minPlayersToStart);
            _hostSelection = hostSelection;
            _random = new Random(index * 7919 + Environment.TickCount);
            _log = new ConsoleNetworkLog(name, verbose);
            Connection = new XcConnection(_log);
            Connection.PacketReceived += OnPacket;
        }

        public string Name { get; }

        public XcConnection Connection { get; }

        public RoomPhase Phase { get; private set; } = RoomPhase.Lobby;

        private bool _isQuickPlay;

        public bool InRoom { get; private set; }

        public bool IsHost => InRoom && _hostPlayerId == Connection.PlayerId;

        public int PlayerCount => _players.Count;

        public int RoundsPlayed { get; private set; }

        public ResultsPacket? LastResults { get; private set; }

        public List<ErrorCode> Errors { get; } = new List<ErrorCode>();

        /// <summary>Live scores of other players received during the last rounds.</summary>
        public int ReceivedScores { get; private set; }

        /// <summary>Live scores this bot sent.</summary>
        public int SentScores { get; private set; }

        /// <summary>Measured offset between the bot's local start and the server's start time (ms).</summary>
        public long? LastStartErrorMs { get; private set; }

        public void Connect(string host, int port)
        {
            var hello = new HelloPacket
            {
                ProtocolVersion = ProtocolInfo.ProtocolVersion,
                ModVersion = "fakeclient-" + typeof(FakeBot).Assembly.GetName().Version?.ToString(3),
                UserId = "fake-" + Name.ToLowerInvariant(),
                UserName = Name,
                Platform = Platform.Unknown,
            };
            hello.Capabilities.Add("XC.Multiplayer");
            Connection.Connect(host, port, hello);
        }

        /// <summary>Server URL and zip for map sharing (set by Program when --share-map is given).</summary>
        public (string BaseUrl, string Zip)? ShareMap { get; set; }

        private async System.Threading.Tasks.Task UploadSharedMapAsync(UploadMapSharePacket upload)
        {
            if (ShareMap is not (string baseUrl, string zip))
            {
                _log.Info($"Asked to share {upload.Hash}, but no --share-map was given.");
                return;
            }

            using var http = new System.Net.Http.HttpClient();
            using var content = new System.Net.Http.ByteArrayContent(System.IO.File.ReadAllBytes(zip));
            using var response = await http.PutAsync($"{baseUrl}/maps/{upload.Hash}?token={System.Uri.EscapeDataString(upload.Token)}", content);
            _log.Info($"Uploaded shared map {upload.Hash}: {(int)response.StatusCode}.");
        }

        /// <summary>Own difficulty for the room's level (per-player options).</summary>
        public void SetOwnDifficulty(Difficulty difficulty)
        {
            Connection.Send(new SetPlayerOptionsPacket { Options = new PlayerOptions { HasDifficulty = true, Difficulty = difficulty } });
            _log.Info($"Own difficulty: {difficulty}.");
        }

        private void OnPickerChanged(int playerId)
        {
            if (playerId != Connection.PlayerId)
            {
                return;
            }

            // Song selection modes: a bot whose turn it is picks its level right away.
            _log.Info("My turn to pick: selecting the level.");
            Connection.Send(new SelectLevelPacket { Selection = _hostSelection });
        }

        public void Suggest(string levelId, string songName) => Connection.Send(new SuggestPacket
        {
            Suggestion = new Suggestion { Level = HostSelection(levelId, songName), HasModifiers = true, Modifiers = ModifierFlags.NoFail },
        });

        public void SendAvatarLook(string encoded)
        {
            var look = new AvatarLook();
            foreach (string part in encoded.Split(';'))
            {
                string[] pieces = part.Split(':');
                byte[] data = Enumerable.Range(0, pieces[1].Length / 2).Select(i => Convert.ToByte(pieces[1].Substring(i * 2, 2), 16)).ToArray();
                look.Entries.Add((uint.Parse(pieces[0], System.Globalization.CultureInfo.InvariantCulture), data));
            }

            Connection.Send(new SetAvatarLookPacket { Look = look });
        }

        public void Join(string roomCode, string hostKey, string[] mods)
        {
            var modList = new ClientModsPacket();
            modList.ModIds.AddRange(mods.Where(m => m.Length > 0));
            Connection.Send(modList);
            Connection.Send(new JoinRoomPacket { RoomCode = roomCode, HostKey = hostKey });
        }

        public void Update()
        {
            Connection.Poll();
            long nowLocalMs = LocalClock.NowMs;

            if (_sendLoadedAtLocalMs != null && nowLocalMs >= _sendLoadedAtLocalMs)
            {
                _sendLoadedAtLocalMs = null;
                Connection.Send(new LevelLoadedPacket { Success = true });
            }

            if (_startTimeServerMs != null && !_finishedRound)
            {
                SimulatePlaying(nowLocalMs);
            }

            if (InRoom && nowLocalMs >= _nextPoseLocalMs)
            {
                _nextPoseLocalMs = nowLocalMs + PoseSendIntervalMs;
                PlayerPose pose = SimulatedPose(nowLocalMs / 1000.0);
                if (Notes != null && _startTimeServerMs != null && !_finishedRound)
                {
                    SwingAtNotes(pose, (Connection.ServerTimeMs - _startTimeServerMs.Value) / 1000.0);
                }

                Connection.Send(new PoseUpdatePacket { Pose = pose });
            }

            if (_autoHost && IsHost && Phase == RoomPhase.Lobby)
            {
                ActAsHost();
            }
        }

        public void Dispose()
        {
            Connection.Disconnect();
            Connection.Dispose();
        }

        private void OnPacket(IXcPacket packet)
        {
            switch (packet)
            {
                case RoomStatePacket state: ApplyRoomState(state); break;
                case PlayerJoinedPacket joined: _players[joined.Player.Info.PlayerId] = joined.Player; break;
                case PlayerLeftPacket left: _players.Remove(left.PlayerId); break;
                case HostChangedPacket host: _hostPlayerId = host.HostPlayerId; break;
                case PickerChangedPacket picker: OnPickerChanged(picker.PlayerId); break;
                case UploadMapSharePacket upload: _ = UploadSharedMapAsync(upload); break;
                case PlayerMapProgressPacket progress: _log.Info($"Download progress of player {progress.PlayerId}: {progress.Percent}%."); break;
                case PlayerOptionsPacket options:
                    _log.Info($"Options of player {options.PlayerId}: difficulty {(options.Options.HasDifficulty ? options.Options.Difficulty.ToString() : "room")}.");
                    break;
                case PlayerStateChangedPacket changed: ApplyPlayerState(changed); break;
                case SelectLevelPacket selected: OnLevelSelected(selected.Selection); break;
                case LoadLevelPacket load: OnLoadLevel(load); break;
                case LevelStartPacket start: OnLevelStart(start); break;
                case ResultsPacket results: OnResults(results); break;
                case ErrorPacket error: OnError(error); break;
                case RoomCountdownPacket countdown:
                    _log.Info(countdown.EndServerMs == 0 ? "Countdown stopped." : $"Countdown started ({(countdown.EndServerMs - Connection.ServerTimeMs) / 1000.0:0.0} s).");
                    break;
                case RoomCodeChangedPacket code: _log.Info($"Room code changed to {code.RoomCode}."); break;
                case PlayerScorePacket score: ReceivedScores++; break;
            }
        }

        /// <summary>Host bot: lists the room in the server browser.</summary>
        public void MakeRoomPublic()
        {
            Connection.Send(new RoomSettingsPacket { Settings = new RoomSettings { IsPublic = true } });
            _log.Info("Room made public.");
        }

        private void ApplyRoomState(RoomStatePacket state)
        {
            InRoom = true;
            Phase = state.Phase;
            _hostPlayerId = state.HostPlayerId;
            _players.Clear();
            foreach (RoomPlayer player in state.Players)
            {
                _players[player.Info.PlayerId] = player;
            }

            _log.Info($"Joined room {state.RoomCode} ({state.Kind}, {state.Players.Count} player(s), host {state.HostPlayerId}).");
            _isQuickPlay = state.Kind == RoomKind.QuickPlay;
            if (_isQuickPlay && state.Selection == null)
            {
                // Quick Play: ready right away, the server picks the level later.
                Connection.Send(new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Unknown });
            }
            if (state.Selection != null)
            {
                OnLevelSelected(state.Selection);
            }
        }

        private void ApplyPlayerState(PlayerStateChangedPacket changed)
        {
            if (_players.TryGetValue(changed.PlayerId, out RoomPlayer? player))
            {
                player.IsReady = changed.IsReady;
                player.MapAvailability = changed.MapAvailability;
            }

            // After a round the server clears ready flags; a bot simply gets ready again.
            if (changed.PlayerId == Connection.PlayerId && !changed.IsReady && _hasSelection && Phase == RoomPhase.Lobby
                && changed.MapAvailability == MapAvailability.Ready)
            {
                Connection.Send(new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            }
        }

        private void OnLevelSelected(LevelSelection selection)
        {
            _hasSelection = true;
            _log.Info($"Level selected: {selection.SongName} [{selection.Level.Difficulty}] ({selection.Modifiers}). Getting ready.");
            Connection.Send(new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
        }

        private void OnLoadLevel(LoadLevelPacket load)
        {
            Phase = RoomPhase.Loading;
            if (!load.ParticipantIds.Contains(Connection.PlayerId))
            {
                _log.Info("Round loading without me (not a participant).");
                return;
            }

            _sendLoadedAtLocalMs = LocalClock.NowMs + _random.Next(MinLoadDelayMs, MaxLoadDelayMs);
        }

        private void OnLevelStart(LevelStartPacket start)
        {
            Phase = RoomPhase.Playing;
            if (!start.ParticipantIds.Contains(Connection.PlayerId))
            {
                return;
            }

            if (_startTimeServerMs == start.StartTimeServerMs)
            {
                return;   // same round, only the participant list changed (someone joined mid-song)
            }

            _startTimeServerMs = start.StartTimeServerMs;
            _finishedRound = false;
            _nextNote = 0;
            _nextScoreLocalMs = long.MinValue;
            LastStartErrorMs = null;
            long waitMs = start.StartTimeServerMs - Connection.ServerTimeMs;
            _log.Info($"Song starts in {waitMs} ms (clock offset {Connection.Clock.OffsetMs} ms, spread {Connection.Clock.SpreadMs} ms, rtt {Connection.Clock.RoundTripMs} ms).");
        }

        /// <summary>Notes of the played map (--note-map), for note events; null = no events.</summary>
        public NoteMap? Notes { get; set; }

        private int _nextNote;

        /// <summary>Every note whose time has come: a good cut, every tenth a miss (live replay tests).</summary>
        private void SendNoteEvents(long songTimeMs)
        {
            if (Notes == null)
            {
                return;
            }

            var batch = new NoteEventsPacket();
            while (_nextNote < Notes.Notes.Count && Notes.Notes[_nextNote].NoteTimeSec * 1000f <= songTimeMs && batch.Events.Count < NoteEventsPacket.MaxEvents)
            {
                NoteEvent note = Notes.Notes[_nextNote];
                bool bomb = note.Color == 255;
                batch.Events.Add(new NoteEvent
                {
                    NoteTimeSec = note.NoteTimeSec,
                    LineIndex = note.LineIndex,
                    LineLayer = note.LineLayer,
                    Color = note.Color,
                    Result = _nextNote % 10 == 9 && !bomb ? NoteResult.Miss : NoteResult.GoodCut,
                    Score = 110,
                });
                _nextNote++;
            }

            if (batch.Events.Count > 0)
            {
                Connection.Send(batch);
                SentNoteEvents += batch.Events.Count;
            }
        }

        /// <summary>Note events sent so far.</summary>
        public int SentNoteEvents { get; private set; }

        private void SimulatePlaying(long nowLocalMs)
        {
            long songTimeMs = Connection.ServerTimeMs - _startTimeServerMs!.Value;
            if (songTimeMs < 0)
            {
                return;
            }

            if (LastStartErrorMs == null)
            {
                // How late this bot noticed the start (bounded by the update loop interval).
                LastStartErrorMs = songTimeMs;
            }

            if (songTimeMs >= _songMs)
            {
                FinishRound();
                return;
            }

            if (nowLocalMs >= _nextScoreLocalMs)
            {
                _nextScoreLocalMs = nowLocalMs + ScoreSendIntervalMs;
                Connection.Send(new ScoreUpdatePacket { Score = BuildScore(songTimeMs) });
                SentScores++;
                SendNoteEvents(songTimeMs);
            }
        }

        /// <summary>A gently moving player: head bobs and turns, hands swing like sabers.</summary>
        private static PlayerPose SimulatedPose(double t)
        {
            float bob = (float)(0.03 * Math.Sin(t * 2.0));
            float yaw = (float)(0.25 * Math.Sin(t * 0.7));
            float swing = (float)Math.Sin(t * 3.0);
            return new PlayerPose
            {
                Head = Transform(0f, 1.65f + bob, 0f, 0f, yaw, 0f),
                LeftHand = Transform(-0.3f, 1.1f + 0.15f * swing, 0.35f, -0.6f * swing, 0f, 0f),
                RightHand = Transform(0.3f, 1.1f - 0.15f * swing, 0.35f, 0.6f * swing, 0f, 0f),
            };
        }

        // Bot swings: the hand reaches the note in this time and the blade sweeps through it.
        private const double ReachSec = 0.45;
        private const double SwingBeforeSec = 0.2;
        private const double SwingAfterSec = 0.15;
        private const float SwingRad = 1.1f;

        // Game cut direction (0 up … 8 any) → rotation of the cut around the flight axis (degrees, like the game).
        private static readonly float[] CutAngleDeg = { 180f, 0f, -90f, 90f, -135f, 135f, -45f, 45f, 0f };

        /// <summary>
        /// With a note map the bot plays its notes: each hand moves to its next note of its
        /// colour and swings through it in the cut direction at the note's time (sync tests:
        /// the swings must line up with the notes on the bot's lane).
        /// </summary>
        private void SwingAtNotes(PlayerPose pose, double songSec)
        {
            for (byte color = 0; color <= 1; color++)
            {
                int index = NextNote(color, songSec - SwingAfterSec);
                if (index < 0)
                {
                    continue;
                }

                NoteEvent note = Notes!.Notes[index];
                double until = note.NoteTimeSec - songSec;
                float reach = (float)Math.Max(0.0, Math.Min(1.0, 1.0 - (until - SwingBeforeSec) / ReachSec));
                float[] rest = color == 0 ? pose.LeftHand : pose.RightHand;
                float x = (Math.Min(3, (int)note.LineIndex) - 1.5f) * 0.45f;
                float y = 0.85f + Math.Min(2, (int)note.LineLayer) * 0.35f;
                const float z = 0.55f;

                // Blade: wound up before the note, sweeping through it in the cut direction.
                float phase = (float)Math.Max(-1.0, Math.Min(1.0, -until / (until > 0 ? SwingBeforeSec : SwingAfterSec)));
                float pitch = reach * SwingRad * phase;
                float roll = CutAngleDeg[Math.Min(8, Math.Max(0, Notes.CutDirections[index]))] * (float)Math.PI / 180f;
                float[] q = Multiply(AxisAngle(0f, 0f, 1f, roll), AxisAngle(1f, 0f, 0f, pitch));
                float[] hand =
                {
                    Lerp(rest[0], x, reach), Lerp(rest[1], y, reach), Lerp(rest[2], z, reach),
                    q[0], q[1], q[2], q[3],
                };
                if (color == 0)
                {
                    pose.LeftHand = hand;
                }
                else
                {
                    pose.RightHand = hand;
                }
            }
        }

        private int NextNote(byte color, double fromSec)
        {
            var notes = Notes!.Notes;
            for (int i = 0; i < notes.Count; i++)
            {
                if (notes[i].Color == color && notes[i].NoteTimeSec >= fromSec)
                {
                    return i;
                }
            }

            return -1;
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        private static float[] AxisAngle(float x, float y, float z, float angle)
        {
            float s = (float)Math.Sin(angle / 2);
            return new[] { x * s, y * s, z * s, (float)Math.Cos(angle / 2) };
        }

        /// <summary>Quaternion product a·b (xyzw): b first, then a.</summary>
        private static float[] Multiply(float[] a, float[] b) => new[]
        {
            a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
            a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
            a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
            a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2],
        };

        /// <summary>Position + rotation from Euler angles (radians) as xyz + quaternion xyzw.</summary>
        private static float[] Transform(float x, float y, float z, float pitch, float yaw, float roll)
        {
            double cy = Math.Cos(yaw / 2), sy = Math.Sin(yaw / 2);
            double cp = Math.Cos(pitch / 2), sp = Math.Sin(pitch / 2);
            double cr = Math.Cos(roll / 2), sr = Math.Sin(roll / 2);
            return new[]
            {
                x, y, z,
                (float)(sp * cy * cr + cp * sy * sr),
                (float)(cp * sy * cr - sp * cy * sr),
                (float)(cp * cy * sr - sp * sy * cr),
                (float)(cp * cy * cr + sp * sy * sr),
            };
        }

        private const long MissIntervalMs = 4000;

        private ScoreSnapshot BuildScore(long songTimeMs) => new ScoreSnapshot
        {
            Score = (int)(songTimeMs * PointsPerSecond / 1000),
            AccuracyBasisPoints = (ushort)_random.Next(8_500, 9_800),
            // One simulated miss every MissIntervalMs (lane flash test); the combo restarts then.
            Combo = (int)(songTimeMs % MissIntervalMs / 500),
            Misses = (int)(songTimeMs / MissIntervalMs),
            SongTimeMs = (int)songTimeMs,
            EnergyPercent = 100,
        };

        private void FinishRound()
        {
            _finishedRound = true;
            var result = new PlayerResult
            {
                EndReason = LevelEndReason.Cleared,
                Score = _songMs / 1000 * PointsPerSecond + _random.Next(0, 1_000),
                AccuracyBasisPoints = (ushort)_random.Next(8_500, 9_800),
                Misses = _random.Next(0, 5),
                MaxCombo = _songMs / 500,
            };
            Connection.Send(new LevelFinishedPacket { Result = result });
            _log.Info($"Finished song with {result.Score} points.");
        }

        private void OnResults(ResultsPacket results)
        {
            Phase = RoomPhase.Lobby;
            _startTimeServerMs = null;
            _sendLoadedAtLocalMs = null;
            LastResults = results;
            RoundsPlayed++;
            string ranking = string.Join(", ", results.Results.Select((r, i) => $"{i + 1}. {r.PlayerName} {r.Score} ({r.EndReason})"));
            _log.Info($"Results: {(ranking.Length == 0 ? "(round cancelled)" : ranking)}");
        }

        private void OnError(ErrorPacket error)
        {
            Errors.Add(error.Code);
            _log.Warn($"Server error {error.Code}: {error.Message}");

            // A refused start request leaves the room in the lobby; try again later.
            if (Phase == RoomPhase.Loading && _sendLoadedAtLocalMs == null && (error.Code == ErrorCode.NotAllReady || error.Code == ErrorCode.MapNotReady))
            {
                Phase = RoomPhase.Lobby;
            }
        }

        private void ActAsHost()
        {
            if (!_hasSelection)
            {
                _hasSelection = true;
                Connection.Send(new SelectLevelPacket { Selection = _hostSelection });
                return;
            }

            bool everybodyReady = _players.Count >= _minPlayersToStart && _players.Values.All(p => p.IsReady);
            if (everybodyReady)
            {
                _log.Info("Everybody is ready, starting the round.");
                Connection.Send(new StartRequestPacket { Force = false });

                // Avoid sending start twice before LoadLevel arrives.
                Phase = RoomPhase.Loading;
            }
        }

        /// <summary>Selection the host bot makes (the default id is fake and only bots understand it).</summary>
        public static LevelSelection HostSelection(string levelId, string songName, Difficulty difficulty = Difficulty.Normal) => new LevelSelection
        {
            Level = new LevelRef { LevelId = levelId, Characteristic = "Standard", Difficulty = difficulty },
            SongName = songName,
            SongAuthor = "XC",
            Mapper = "FakeClient",
            Modifiers = ModifierFlags.NoFail,
        };
    }
}

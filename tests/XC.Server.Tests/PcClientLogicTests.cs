#nullable enable
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using ENet;
using XC.Core.Networking;
using XC.Multiplayer.Avatars;
using XC.Multiplayer.Gameplay;
using XC.Multiplayer.Session;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Serialization;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>
    /// Unit tests for game-independent PC client logic: straight <see cref="PlayerLayout.Lanes"/>
    /// placement, <see cref="RoomModel.TryGetDelayedPose"/> interpolation, spectator note queue
    /// and dynamic cut-delay calibration, and <see cref="XcConnection"/> 20s health check watchdog.
    /// </summary>
    public sealed class PcClientLogicTests
    {
        [Fact]
        public void RingLayout_Lanes_PlacesPlayersStraightSideBySideWithZeroCurve()
        {
            int[] ids = { 10, 20, 30, 40, 50 };
            // Slot order: idx 0 -> 0, idx 1 -> -1, idx 2 -> +1, idx 3 -> -2, idx 4 -> +2
            (float x20, float y20, float z20, float yaw20) = RingLayoutMath.LevelAnchor(PlayerLayout.Lanes, ids, 10, 20);
            (float x30, float y30, float z30, float yaw30) = RingLayoutMath.LevelAnchor(PlayerLayout.Lanes, ids, 10, 30);
            (float x40, float y40, float z40, float yaw40) = RingLayoutMath.LevelAnchor(PlayerLayout.Lanes, ids, 10, 40);
            (float x50, float y50, float z50, float yaw50) = RingLayoutMath.LevelAnchor(PlayerLayout.Lanes, ids, 10, 50);

            Assert.Equal(-RingLayoutMath.LanesSpacingMetres, x20, 4);
            Assert.Equal(RingLayoutMath.LanesSpacingMetres, x30, 4);
            Assert.Equal(-2f * RingLayoutMath.LanesSpacingMetres, x40, 4);
            Assert.Equal(2f * RingLayoutMath.LanesSpacingMetres, x50, 4);

            // Strictly straight line: y == 0, z == 0, yaw == 0 (Quaternion.identity) for every peer.
            foreach ((float _, float y, float z, float yaw) in new[] { (x20, y20, z20, yaw20), (x30, y30, z30, yaw30), (x40, y40, z40, yaw40), (x50, y50, z50, yaw50) })
            {
                Assert.Equal(0f, y, 4);
                Assert.Equal(0f, z, 4);
                Assert.Equal(0f, yaw, 4);
            }

            // Antisymmetry: A sees B at -x iff B sees A at +x.
            (float xBack, float _, float zBack, float yawBack) = RingLayoutMath.LevelAnchor(PlayerLayout.Lanes, ids, 20, 10);
            Assert.Equal(-x20, xBack, 4);
            Assert.Equal(0f, zBack, 4);
            Assert.Equal(0f, yawBack, 4);
        }

        [Fact]
        public void RingLayout_GalleryRemainsCircular_AndFrontRemainsOnFrontWings()
        {
            int[] ids = { 1, 2, 3 };

            (float gx, float _, float gz, float gyaw) = RingLayoutMath.LevelAnchor(PlayerLayout.Gallery, ids, 1, 2);
            Assert.True(Math.Abs(gx) > 1f);
            Assert.True(gz < 0f);
            Assert.NotEqual(0f, gyaw);

            (float fx, float _, float fz, float fyaw) = RingLayoutMath.LevelAnchor(PlayerLayout.Front, ids, 1, 2);
            Assert.Equal(RingLayoutMath.FrontInnerXMetres, fx, 4);
            Assert.Equal(RingLayoutMath.FrontBaseZMetres, fz, 4);
            Assert.True(Math.Abs(fyaw) > 90f);
        }

        [Fact]
        public void RoomModel_TryGetDelayedPose_InterpolatesPositionAndShortestPathQuaternion()
        {
            var room = new RoomModel(new RoomStatePacket { RoomCode = "TEST" }, localPlayerId: 1);
            // 0° yaw at t = 10.0s; 90° yaw (represented with negated hemisphere quaternion to test shortest-path Slerp) at t = 10.2s.
            float sin45 = (float)Math.Sin(Math.PI / 4.0);
            float cos45 = (float)Math.Cos(Math.PI / 4.0);

            room.SetPose(2, new PlayerPose
            {
                Head = new[] { 0f, 1.5f, 0f, 0f, 0f, 0f, 1f },
                LeftHand = new[] { -1f, 1.0f, 0f, 0f, 0f, 0f, 1f },
                RightHand = new[] { 1f, 1.0f, 0f, 0f, 0f, 0f, 1f },
            }, receivedTime: 10.0f);

            room.SetPose(2, new PlayerPose
            {
                Head = new[] { 2f, 1.7f, 4f, 0f, -sin45, 0f, -cos45 },
                LeftHand = new[] { 1f, 2.0f, 2f, 0f, sin45, 0f, cos45 },
                RightHand = new[] { 3f, 2.0f, -2f, 0f, sin45, 0f, cos45 },
            }, receivedTime: 10.2f);

            // Target time = 10.45 - 0.35 = 10.10 (exact midpoint alpha = 0.5).
            Assert.True(room.TryGetDelayedPose(2, delaySec: 0.35f, now: 10.45f, out PlayerPose mid));

            Assert.Equal(1.0f, mid.Head[0], 3);
            Assert.Equal(1.6f, mid.Head[1], 3);
            Assert.Equal(2.0f, mid.Head[2], 3);

            // Halfway between 0° and 90° around Y is 45°: q = (0, sin(22.5°), 0, cos(22.5°)).
            float expectedSin225 = (float)Math.Sin(Math.PI / 8.0);
            float expectedCos225 = (float)Math.Cos(Math.PI / 8.0);
            Assert.Equal(0f, mid.Head[3], 3);
            Assert.Equal(expectedSin225, Math.Abs(mid.Head[4]), 3);
            Assert.Equal(0f, mid.Head[5], 3);
            Assert.Equal(expectedCos225, Math.Abs(mid.Head[6]), 3);
            // Shortest path ensures sin & cos have the same sign (positive 45°, not 225°).
            Assert.True(mid.Head[4] * mid.Head[6] > 0f);

            // LeftHand midpoint position check.
            Assert.Equal(0.0f, mid.LeftHand[0], 3);
            Assert.Equal(1.5f, mid.LeftHand[1], 3);
            Assert.Equal(1.0f, mid.LeftHand[2], 3);
        }

        [Fact]
        public void RoomModel_TryGetDelayedPose_HandlesEmptyAndBoundaryTimes()
        {
            var room = new RoomModel(new RoomStatePacket { RoomCode = "TEST" }, localPlayerId: 1);
            Assert.False(room.TryGetDelayedPose(2, 0.35f, 10f, out _));

            var first = new PlayerPose { Head = new[] { 1f, 0f, 0f, 0f, 0f, 0f, 1f } };
            var second = new PlayerPose { Head = new[] { 5f, 0f, 0f, 0f, 0f, 0f, 1f } };
            room.SetPose(2, first, 10.0f);
            room.SetPose(2, second, 10.5f);

            // Wanted before oldest sample -> clamps to oldest.
            Assert.True(room.TryGetDelayedPose(2, 0.35f, 10.1f, out PlayerPose early));
            Assert.Equal(1f, early.Head[0], 4);

            // Wanted after newest sample -> clamps to newest.
            Assert.True(room.TryGetDelayedPose(2, 0.35f, 11.2f, out PlayerPose late));
            Assert.Equal(5f, late.Head[0], 4);
        }

        [Fact]
        public void NoteReplayQueue_HoldsEventsUntilNoteTime_AndDropsStaleAndMisses()
        {
            var queue = new NoteReplayQueue();
            var applied = new List<NoteEvent>();

            // Misses are ignored (notes fly past naturally).
            queue.Enqueue(new NoteEvent { NoteTimeSec = 10.0f, LineIndex = 1, LineLayer = 0, Color = 0, Result = NoteResult.Miss });
            Assert.Equal(0, queue.Count);

            // GoodCut arriving 0.35s early must NOT dissolve immediately.
            var cut = new NoteEvent { NoteTimeSec = 10.0f, LineIndex = 2, LineLayer = 1, Color = 1, Result = NoteResult.GoodCut };
            queue.Enqueue(cut);
            Assert.Equal(1, queue.Count);

            Assert.Equal(0, queue.DrainReady(9.65f, ev => { applied.Add(ev); return true; }));
            Assert.Equal(0, queue.DrainReady(9.97f, ev => { applied.Add(ev); return true; }));
            Assert.Empty(applied);
            Assert.Equal(1, queue.Count);

            // Right at NoteTimeSec - 0.02f it applies and leaves the queue.
            Assert.Equal(1, queue.DrainReady(9.985f, ev => { applied.Add(ev); return true; }));
            Assert.Single(applied);
            Assert.Equal(0, queue.Count);

            // Stale events older than 0.6f are dropped without applying.
            queue.Enqueue(new NoteEvent { NoteTimeSec = 5.0f, LineIndex = 0, LineLayer = 0, Color = 0, Result = NoteResult.BadCut });
            Assert.Equal(0, queue.DrainReady(5.65f, ev => { applied.Add(ev); return true; }));
            Assert.Equal(0, queue.Count);

            // Clear removes all queued events (used when switching spectate target).
            queue.Enqueue(cut);
            Assert.Equal(1, queue.Count);
            queue.Clear();
            Assert.Equal(0, queue.Count);
        }

        [Fact]
        public void SpectatorSyncCalibrator_ConvergesSmoothlyRejectsOutliersClampsAndResets()
        {
            var cal = new SpectatorSyncCalibrator();
            const float delay = 0.35f;

            // Suppose unadjusted spectator clock runs +0.20s ahead of the watched player's cuts.
            // Cut for note at 10.0s arrives when expectedLocalAtArrival = 9.65s, unadjusted = 9.85s.
            Assert.True(cal.RecordCut(noteTimeSec: 10.0f, unadjustedLocalSongTimeSec: 9.85f, currentLocalSongTimeSec: 9.85f, replayDelaySec: delay, timeScale: 1f));
            // First sample uses fast alpha = 0.6 -> 0.12s.
            Assert.Equal(0.12f, cal.BiasSec, 4);

            // Subsequent samples use EMA alpha = 0.25 and converge cleanly toward +0.20s without overshoot.
            for (int i = 1; i <= 20; i++)
            {
                float noteT = 10.0f + i;
                float unadjusted = noteT - delay + 0.20f;
                float current = unadjusted - cal.BiasSec;
                Assert.True(cal.RecordCut(noteT, unadjusted, current, delay, 1f));
            }

            Assert.InRange(cal.BiasSec, 0.195f, 0.201f);

            // Outliers > 2.0s are rejected and do not corrupt BiasSec.
            float beforeOutlier = cal.BiasSec;
            Assert.False(cal.RecordCut(noteTimeSec: 40.0f, unadjustedLocalSongTimeSec: 43.0f, currentLocalSongTimeSec: 42.8f, replayDelaySec: delay, timeScale: 1f));
            Assert.Equal(beforeOutlier, cal.BiasSec, 5);

            // Extreme bias clamps to [-1.5, +1.5].
            cal.Reset();
            Assert.Equal(0f, cal.BiasSec);
            Assert.False(cal.HasSamples);
            for (int i = 0; i < 30; i++)
            {
                cal.RecordCut(noteTimeSec: 20.0f + i, unadjustedLocalSongTimeSec: 20.0f + i - delay + 1.8f,
                    currentLocalSongTimeSec: 20.0f + i - delay + 0.3f, replayDelaySec: delay, timeScale: 1f);
            }

            Assert.Equal(SpectatorSyncCalibrator.MaxBiasSec, cal.BiasSec, 4);

            // Recovery from large bias flip: even when |cutError| > MaxOutlierSec (e.g. BiasSec = +1.5s
            // and true bias flips to -1.0s -> |cutError| = 2.5s), a valid measuredBias (-1.0s) is accepted
            // so the calibrator recovers smoothly instead of locking out permanently.
            for (int i = 0; i < 30; i++)
            {
                float noteT = 60.0f + i;
                float unadjusted = noteT - delay - 1.0f;
                float current = unadjusted - cal.BiasSec;
                Assert.True(cal.RecordCut(noteT, unadjusted, current, delay, 1f));
            }

            Assert.InRange(cal.BiasSec, -1.02f, -0.98f);

            // Reset returns to clean state when switching targets.
            cal.Reset();
            Assert.Equal(0f, cal.BiasSec);
            Assert.False(cal.HasSamples);
        }

        [Fact]
        public async Task XcConnection_HealthCheckWatchdog_DisconnectsWithTimeoutAfter20SecondsWithoutServerPackets()
        {
            EnetRuntime.EnsureInitialized(new SilentLog());
            int port = PickFreeUdpPort();
            var serializer = new PacketSerializer();

            using var server = new Host();
            var addr = new Address { Port = (ushort)port };
            addr.SetIP("127.0.0.1");
            server.Create(addr, 4, ProtocolInfo.ChannelCount);

            long fakeNowMs = 1_000;
            using var conn = new XcConnection(new SilentLog(), () => fakeNowMs);

            bool connected = false;
            ErrorPacket? disconnectReason = null;
            conn.Connected += () => connected = true;
            conn.Disconnected += reason => disconnectReason = reason;

            conn.Connect("127.0.0.1", port, new HelloPacket
            {
                ProtocolVersion = ProtocolInfo.ProtocolVersion,
                ModVersion = "test",
                UserId = "watchdog-user",
                UserName = "WatchdogBot",
            });

            // Complete handshake: reply only to Hello with Welcome, then go completely silent (ignore Pings).
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            bool sentWelcome = false;
            while (!connected && DateTime.UtcNow < deadline)
            {
                if (server.Service(0, out Event ev) > 0)
                {
                    if (ev.Type == EventType.Receive)
                    {
                        ev.Packet.Dispose();
                        if (!sentWelcome)
                        {
                            sentWelcome = true;
                            byte[] bytes = serializer.Encode(new WelcomePacket
                            {
                                PlayerId = 7,
                                ServerVersion = "test",
                                ServerTimeMs = fakeNowMs,
                            });
                            Packet pkt = default;
                            pkt.Create(bytes, PacketFlags.Reliable);
                            ev.Peer.Send((byte)DeliveryChannel.ReliableOrdered, ref pkt);
                            server.Flush();
                        }
                    }
                }

                conn.Poll();
                await Task.Delay(5);
            }

            Assert.True(connected);
            Assert.Equal(ConnectionState.Connected, conn.State);

            // At 19,999 ms with zero packets/pongs from the silent server -> still connected.
            fakeNowMs += XcConnection.HealthCheckTimeoutMs - 1;
            conn.Poll();
            Assert.Equal(ConnectionState.Connected, conn.State);
            Assert.Null(disconnectReason);

            // Past 20,000 ms without any packet or pong -> watchdog disconnects cleanly with Timeout.
            fakeNowMs += 2;
            conn.Poll();
            Assert.Equal(ConnectionState.Disconnected, conn.State);
            Assert.NotNull(disconnectReason);
            Assert.Equal(ErrorCode.Timeout, disconnectReason!.Code);
            Assert.Contains("20s", disconnectReason.Message);
        }

        [Fact]
        public async Task XcConnection_GracefulDisconnect_SuppressesHealthCheckWatchdogAndDisposesHost()
        {
            EnetRuntime.EnsureInitialized(new SilentLog());
            int port = PickFreeUdpPort();
            var serializer = new PacketSerializer();

            using var server = new Host();
            var addr = new Address { Port = (ushort)port };
            addr.SetIP("127.0.0.1");
            server.Create(addr, 4, ProtocolInfo.ChannelCount);

            long fakeNowMs = 1_000;
            using var conn = new XcConnection(new SilentLog(), () => fakeNowMs);

            bool connected = false;
            int disconnectEvents = 0;
            ErrorPacket? disconnectReason = null;
            conn.Connected += () => connected = true;
            conn.Disconnected += reason => { disconnectEvents++; disconnectReason = reason; };

            conn.Connect("127.0.0.1", port, new HelloPacket
            {
                ProtocolVersion = ProtocolInfo.ProtocolVersion,
                ModVersion = "test",
                UserId = "graceful-user",
                UserName = "GracefulBot",
            });

            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            bool sentWelcome = false;
            while (!connected && DateTime.UtcNow < deadline)
            {
                if (server.Service(0, out Event ev) > 0 && ev.Type == EventType.Receive)
                {
                    ev.Packet.Dispose();
                    if (!sentWelcome)
                    {
                        sentWelcome = true;
                        byte[] bytes = serializer.Encode(new WelcomePacket
                        {
                            PlayerId = 8,
                            ServerVersion = "test",
                            ServerTimeMs = fakeNowMs,
                        });
                        Packet pkt = default;
                        pkt.Create(bytes, PacketFlags.Reliable);
                        ev.Peer.Send((byte)DeliveryChannel.ReliableOrdered, ref pkt);
                        server.Flush();
                    }
                }

                conn.Poll();
                await Task.Delay(5);
            }

            Assert.True(connected);

            // Start graceful disconnect; advancing clock past 20s must NOT trigger the health check watchdog.
            conn.Disconnect();
            fakeNowMs += XcConnection.HealthCheckTimeoutMs + 5_000;
            conn.Poll();
            Assert.Null(disconnectReason);

            // Let server process the ENet disconnect ack so client receives clean Disconnect event.
            deadline = DateTime.UtcNow.AddSeconds(5);
            while (disconnectEvents == 0 && DateTime.UtcNow < deadline)
            {
                server.Service(0, out Event sev);
                if (sev.Type == EventType.Receive)
                {
                    sev.Packet.Dispose();
                }

                conn.Poll();
                await Task.Delay(5);
            }

            Assert.Equal(1, disconnectEvents);
            Assert.Equal(ConnectionState.Disconnected, conn.State);
            Assert.Null(disconnectReason);
        }

        [Fact]
        public void MidRoundEntryUsesOnlyScoringMembersUntilTheRosterArrives()
        {
            var state = new RoomStatePacket { Phase = RoomPhase.Playing };
            state.Players.Add(new RoomPlayer { Info = new PlayerInfo { PlayerId = 2 } });
            state.Players.Add(new RoomPlayer { Info = new PlayerInfo { PlayerId = 3 } });
            var room = new RoomModel(state, localPlayerId: 1);
            room.SetLiveScore(3, new ScoreSnapshot());
            room.SetLiveScore(3, new ScoreSnapshot());
            room.SetLiveScore(4, new ScoreSnapshot());
            Assert.Equal(new[] { 3 }, room.CurrentParticipants);
            room.AwaitingRoster = false;
            room.SetLiveScore(2, new ScoreSnapshot());
            Assert.Equal(new[] { 3 }, room.CurrentParticipants);
        }

        [Fact]
        public void RoomModel_Remove_PrunesCurrentParticipants()
        {
            var state = new RoomStatePacket { RoomCode = "SPEC" };
            state.Players.Add(new RoomPlayer { Info = new PlayerInfo { PlayerId = 1, Name = "Spec" } });
            state.Players.Add(new RoomPlayer { Info = new PlayerInfo { PlayerId = 2, Name = "Alice" } });
            state.Players.Add(new RoomPlayer { Info = new PlayerInfo { PlayerId = 3, Name = "Bob" } });
            var room = new RoomModel(state, localPlayerId: 1)
            {
                CurrentParticipants = new[] { 2, 3 },
            };

            room.Remove(2);
            Assert.Equal(new[] { 3 }, room.CurrentParticipants);
        }

        [Fact]
        public void HostRoomSettingsMemory_SanitizesMergesPreservesPublicAndDiffsRules()
        {
            var edited = new RoomSettings
            {
                MaxPlayers = 4,
                IsPublic = true,
                Layout = PlayerLayout.Front,
                SongSelection = SongPickMode.Vote,
                PerPlayerDifficulty = true,
                PerPlayerModifiers = true,
                CountdownSec = 99,
                SkipResults = true,
                ResultsTimeoutSec = 45,
                AllowScoreSubmission = true,
            };

            RoomSettings stored = HostRoomSettingsMemory.SanitizeForStorage(edited);
            Assert.False(stored.IsPublic);
            Assert.Equal(ProtocolInfo.MaxPlayersPerRoom, stored.MaxPlayers);
            Assert.Equal(RoomSettings.MaxCountdownSec, stored.CountdownSec);
            Assert.Equal(PlayerLayout.Front, stored.Layout);
            Assert.Equal(SongPickMode.Vote, stored.SongSelection);
            Assert.True(stored.PerPlayerDifficulty);
            Assert.True(stored.PerPlayerModifiers);
            Assert.True(stored.SkipResults);
            Assert.Equal(45, stored.ResultsTimeoutSec);
            Assert.True(stored.AllowScoreSubmission);

            // Only toggling IsPublic or MaxPlayers does NOT mark remembered fields changed.
            RoomSettings publicOnly = edited.Copy();
            publicOnly.IsPublic = !edited.IsPublic;
            publicOnly.MaxPlayers = 6;
            Assert.False(HostRoomSettingsMemory.HasRememberedFieldsChanged(edited, publicOnly));

            // Merging onto another host's private/public room preserves that room's IsPublic & MaxPlayers.
            var transferredRoom = new RoomSettings { IsPublic = true, MaxPlayers = 6 };
            RoomSettings? merged = HostRoomSettingsMemory.MergeForRoom(transferredRoom, stored);
            Assert.NotNull(merged);
            Assert.True(merged!.IsPublic);
            Assert.Equal(6, merged.MaxPlayers);
            Assert.Equal(PlayerLayout.Front, merged.Layout);
            Assert.Equal(SongPickMode.Vote, merged.SongSelection);
            Assert.True(merged.PerPlayerDifficulty);
            Assert.True(merged.PerPlayerModifiers);
            Assert.Equal(RoomSettings.MaxCountdownSec, merged.CountdownSec);
            Assert.True(merged.SkipResults);
            Assert.Equal(45, merged.ResultsTimeoutSec);
            Assert.True(merged.AllowScoreSubmission);

            // Second merge against already-matching room returns null (no redundant packet).
            Assert.Null(HostRoomSettingsMemory.MergeForRoom(merged, stored));

            // Blocked mods normalization + diffing (including explicit empty list clearing another host's rules).
            List<string> normalized = HostRoomSettingsMemory.NormalizeForbiddenMods(new[] { " IntroSkip ", "", "introskip", "NoodleExtensions" });
            Assert.Equal(new[] { "IntroSkip", "NoodleExtensions" }, normalized);
            Assert.Null(HostRoomSettingsMemory.BuildRulesToApply(new[] { "IntroSkip" }, null));
            Assert.Null(HostRoomSettingsMemory.BuildRulesToApply(new[] { "introskip", "NoodleExtensions" }, normalized));
            List<string>? toApply = HostRoomSettingsMemory.BuildRulesToApply(Array.Empty<string>(), normalized);
            Assert.Equal(new[] { "IntroSkip", "NoodleExtensions" }, toApply);
            List<string>? clearRules = HostRoomSettingsMemory.BuildRulesToApply(new[] { "IntroSkip" }, Array.Empty<string>());
            Assert.NotNull(clearRules);
            Assert.Empty(clearRules!);
        }

        private static int PickFreeUdpPort()
        {
            using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            return ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        }

        private sealed class SilentLog : IXcNetworkLog
        {
            public void Debug(string message) { }
            public void Info(string message) { }
            public void Warn(string message) { }
            public void Error(string message) { }
        }
    }
}

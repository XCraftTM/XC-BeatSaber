#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using XC.Core.Networking;
using XC.Protocol;
using XC.Protocol.Models;

namespace XC.FakeClient
{
    /// <summary>
    /// Entry point. "idle" keeps bots online for testing with the real game,
    /// "smoke" runs one automated round and returns exit code 0 (ok) or 1 (failed).
    /// </summary>
    internal static class Program
    {
        private const int UpdateIntervalMs = 5;
        private const int SmokeSongSec = 3;
        private const int MaxAcceptableStartErrorMs = 50;
        private const int MaxAcceptableClockSpreadMs = 10;

        private static async Task<int> Main(string[] args)
        {
            FakeClientOptions options;
            try
            {
                options = FakeClientOptions.Parse(args);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FormatException)
            {
                Console.Error.WriteLine(ex.Message);
                Console.Error.WriteLine(FakeClientOptions.Usage);
                return 2;
            }

            using var cancel = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };

            try
            {
                if (options.VoiceCode != null)
                {
                    return await VoiceBot.RunAsync(options, cancel.Token);
                }

                return options.Scenario switch
                {
                    "idle" => await RunIdleAsync(options, cancel.Token),
                    "smoke" => await RunSmokeAsync(options, cancel.Token),
                    _ => throw new ArgumentException($"Unknown scenario {options.Scenario}."),
                };
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"FAILED: {ex.Message}");
                return 1;
            }
        }

        private static async Task<int> RunIdleAsync(FakeClientOptions options, CancellationToken token)
        {
            (List<FakeBot> bots, _) = await ConnectAndJoinAsync(options, options.SongSec, minPlayersToStart: options.MinPlayers, token);
            Console.WriteLine("Bots are online. Press Ctrl+C to stop.");
            while (!token.IsCancellationRequested && bots.Any(b => b.Connection.State != ConnectionState.Disconnected))
            {
                UpdateAll(bots);
                await DelayAsync(token);
            }

            bots.ForEach(b => b.Dispose());
            return 0;
        }

        private static async Task<int> RunSmokeAsync(FakeClientOptions options, CancellationToken token)
        {
            if (options.Bots < 2)
            {
                throw new ArgumentException("The smoke scenario needs --bots 2 or more.");
            }

            (List<FakeBot> bots, string roomCode) = await ConnectAndJoinAsync(options, SmokeSongSec, minPlayersToStart: options.Bots, token);
            DateTime deadline = DateTime.UtcNow.AddSeconds(options.TimeoutSec);
            while (bots.Any(b => b.RoundsPlayed == 0))
            {
                if (DateTime.UtcNow > deadline || token.IsCancellationRequested)
                {
                    throw new TimeoutException("Round did not finish in time.");
                }

                UpdateAll(bots);
                await DelayAsync(token);
            }

            bool ok = VerifySmokeResult(bots, roomCode);
            bots.ForEach(b => b.Dispose());
            Console.WriteLine(ok ? "SMOKE TEST PASSED" : "SMOKE TEST FAILED");
            return ok ? 0 : 1;
        }

        private static bool VerifySmokeResult(List<FakeBot> bots, string roomCode)
        {
            var failures = new List<string>();
            FakeBot first = bots[0];
            if (first.LastResults == null || first.LastResults.Results.Count != bots.Count)
            {
                failures.Add($"expected {bots.Count} results, got {first.LastResults?.Results.Count ?? 0}");
            }
            else if (first.LastResults.Results.Any(r => r.EndReason != LevelEndReason.Cleared))
            {
                failures.Add("not every bot cleared the level");
            }

            foreach (FakeBot bot in bots)
            {
                Console.WriteLine($"  {bot.Name}: start error {bot.LastStartErrorMs} ms, clock spread {bot.Connection.Clock.SpreadMs} ms, rtt {bot.Connection.Clock.RoundTripMs} ms, errors [{string.Join(", ", bot.Errors)}], live scores sent {bot.SentScores} / received {bot.ReceivedScores}");
                if (bot.LastStartErrorMs == null || bot.LastStartErrorMs > MaxAcceptableStartErrorMs)
                {
                    failures.Add($"{bot.Name} started {bot.LastStartErrorMs} ms late");
                }

                if (bot.Connection.Clock.SpreadMs > MaxAcceptableClockSpreadMs)
                {
                    failures.Add($"{bot.Name} clock spread {bot.Connection.Clock.SpreadMs} ms");
                }

                if (bot.ReceivedScores == 0)
                {
                    failures.Add($"{bot.Name} received no live scores");
                }

                if (bot.Errors.Count > 0)
                {
                    failures.Add($"{bot.Name} received errors");
                }
            }

            Console.WriteLine($"Room {roomCode}: {(failures.Count == 0 ? "all checks passed" : string.Join("; ", failures))}");
            return failures.Count == 0;
        }

        private static async Task<(List<FakeBot> Bots, string RoomCode)> ConnectAndJoinAsync(FakeClientOptions options, int songSec, int minPlayersToStart, CancellationToken token)
        {
            using var api = new ServerApi(options.HttpUrl);
            ServerApi.StatusDto status = await api.GetStatusAsync();
            Console.WriteLine($"Server {options.HttpUrl}: version {status.Version}, protocol {status.ProtocolVersion} (mine {ProtocolInfo.ProtocolVersion}).");

            string roomCode = options.RoomCode ?? string.Empty;
            string hostKey = string.Empty;
            if (options.QuickPlayMask > 0)
            {
                roomCode = (await api.QuickPlayAsync(options.QuickPlayMask)).Code;
                Console.WriteLine($"Quick Play room {roomCode}.");
            }
            else if (roomCode.Length == 0)
            {
                ServerApi.CreatedRoomDto created = await api.CreateRoomAsync();
                roomCode = created.Code;
                hostKey = created.HostKey;
                Console.WriteLine($"Created room {roomCode}. Join it in the game with this code.");
            }

            string host = options.UdpHost ?? new Uri(options.HttpUrl).Host;
            int port = options.UdpPort ?? status.UdpPort;
            var bots = new List<FakeBot>();
            for (int i = 0; i < options.Bots; i++)
            {
                // Only the creator's bot gets the host key and acts as host.
                bool isCreator = i == 0 && hostKey.Length > 0;
                var bot = new FakeBot($"{options.NamePrefix}{i + 1}", i, autoHost: isCreator, songSec, minPlayersToStart,
                    FakeBot.HostSelection(options.LevelId, options.SongName,
                        options.NoteMapZip != null && Enum.TryParse(options.NoteDifficulty, true, out Difficulty noteDifficulty) ? noteDifficulty : Difficulty.Normal),
                    options.Verbose);
                if (options.NoteMapZip != null)
                {
                    bot.Notes = NoteMap.Load(options.NoteMapZip, options.NoteDifficulty);
                }

                if (options.ShareMapZip != null)
                {
                    bot.ShareMap = (options.HttpUrl, options.ShareMapZip);
                }

                bot.Connect(host, port);
                bots.Add(bot);
                await WaitUntilAsync(bots, () => bot.Connection.State == ConnectionState.Connected, "connect", token);
                if (options.AvatarLook != null)
                {
                    bot.SendAvatarLook(options.AvatarLook);
                }

                bot.Join(roomCode, isCreator ? hostKey : string.Empty, options.Mods);
                await WaitUntilAsync(bots, () => bot.InRoom, "join", token);
                if (isCreator && options.PublicRoom)
                {
                    bot.MakeRoomPublic();
                }

                if (options.OwnDifficulty != null)
                {
                    bot.SetOwnDifficulty((Difficulty)Enum.Parse(typeof(Difficulty), options.OwnDifficulty, true));
                }

                if (options.SuggestLevelId != null)
                {
                    bot.Suggest(options.SuggestLevelId, options.SongName);
                }
            }

            // Give the clock sync burst time to collect samples before playing.
            await WaitUntilAsync(bots, () => bots.All(b => b.Connection.Clock.IsSynchronized), "clock sync", token);
            return (bots, roomCode);
        }

        private static async Task WaitUntilAsync(List<FakeBot> bots, Func<bool> condition, string what, CancellationToken token)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException($"Timed out waiting for {what}.");
                }

                UpdateAll(bots);
                await DelayAsync(token);
            }
        }

        private static void UpdateAll(List<FakeBot> bots)
        {
            foreach (FakeBot bot in bots)
            {
                bot.Update();
            }
        }

        private static async Task DelayAsync(CancellationToken token)
        {
            try
            {
                await Task.Delay(UpdateIntervalMs, token);
            }
            catch (TaskCanceledException)
            {
                // Ctrl+C: loops check the token themselves.
            }
        }
    }
}

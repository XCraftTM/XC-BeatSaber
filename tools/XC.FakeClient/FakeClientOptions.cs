#nullable enable
using System;
using System.Globalization;

namespace XC.FakeClient
{
    /// <summary>Command line options of the fake client.</summary>
    internal sealed class FakeClientOptions
    {
        public string HttpUrl { get; private set; } = "http://127.0.0.1:5180";

        public string? UdpHost { get; private set; }

        public int? UdpPort { get; private set; }

        public string? RoomCode { get; private set; }

        public int Bots { get; private set; } = 1;

        public string NamePrefix { get; private set; } = "Bot";

        public int SongSec { get; private set; } = 20;

        public string Scenario { get; private set; } = "idle";

        public bool Verbose { get; private set; }

        public string LevelId { get; private set; } = "custom_level_XCFAKECLIENTDEMO";

        public string SongName { get; private set; } = "XC Demo (FakeClient)";

        public int MinPlayers { get; private set; } = 1;

        public string[] Mods { get; private set; } = new string[0];

        public string? SuggestLevelId { get; private set; }

        public string? AvatarLook { get; private set; }

        public int TimeoutSec { get; private set; } = 60;

        /// <summary>Join Quick Play with this difficulty mask instead of a room code (0 = not used).</summary>
        public int QuickPlayMask { get; private set; }

        /// <summary>Own difficulty every bot reports (per-player options), or null.</summary>
        public string? OwnDifficulty { get; private set; }

        /// <summary>Map zip (v2) whose notes the bots report as note events while playing (difficulty: --note-difficulty).</summary>
        public string? NoteMapZip { get; private set; }

        /// <summary>Difficulty for --note-map.</summary>
        public string NoteDifficulty { get; private set; } = "Normal";

        /// <summary>Zip file the bots upload when the server asks them to share the room's map.</summary>
        public string? ShareMapZip { get; private set; }

        /// <summary>The creating bot makes its room public (server browser).</summary>
        public bool PublicRoom { get; private set; }

        /// <summary>Standalone voice mode: join this voice lobby code instead of a game room.</summary>
        public string? VoiceCode { get; private set; }

        /// <summary>In standalone voice mode, stream a pulsed Opus sine tone.</summary>
        public bool VoiceTone { get; private set; }

        /// <summary>Sine frequency in Hz for --voice-tone (default 440 Hz).</summary>
        public int VoiceFreqHz { get; private set; } = 440;

        public static string Usage =>
@"XC.FakeClient - bot players for testing XC.Server

  --http <url>        Server REST base URL (default http://127.0.0.1:5180)
  --host <host>       UDP host (default: host of --http)
  --port <port>       UDP port (default: from GET /status)
  --room <code>       Join this room. Without it a new room is created and bot 1 is host.
  --bots <n>          Number of bots (default 1)
  --name <prefix>     Bot name prefix (default Bot)
  --song-sec <s>      Simulated song length in seconds (default 20)
  --scenario <name>   idle  = stay connected and auto-play every round (default)
                      smoke = create room, play one round with all bots, verify, exit 0/1
  --timeout <s>       Smoke scenario timeout (default 60)
  --level <id>        Level the host bot selects (default: a fake id only bots know)
  --song-name <name>  Display name for --level
  --min-players <n>   Host bot starts only with at least n players (idle mode, default 1)
  --mods <a,b>        Mod ids the bots report as enabled (room rules tests)
  --suggest <id>      After joining, suggest this level (Normal, No Fail) to the host
  --avatar-look <x>   Avatar look to send, ""hash:hex;hash:hex"" (from the harness 'avatar-look')
  --quickplay <mask>  Join Quick Play (difficulty mask: Easy=1 Normal=2 Hard=4 Expert=8 Expert+=16, 31 = all)
  --public            The creating bot makes its room public (server browser)
  --share-map <zip>   Upload this zip when the server asks to share the room's map
  --note-map <zip>    Send note events for the notes of this map (live replay tests)
  --note-difficulty <d> Difficulty for --note-map (default Normal)
  --own-difficulty <d> Every bot reports its own difficulty (Easy/Normal/Hard/Expert/ExpertPlus)
  --voice-code <code> Standalone voice bot: join this voice lobby code (4-32 chars)
  --voice-tone        With --voice-code: stream a pulsed Opus test tone (440 Hz)
  --voice-freq <hz>   Sine frequency for --voice-tone (default 440)
  --verbose           More logging";

        public static FakeClientOptions Parse(string[] args)
        {
            var options = new FakeClientOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Missing value for {args[i]}.");
                int NextInt() => int.Parse(Next(), CultureInfo.InvariantCulture);

                switch (args[i])
                {
                    case "--http": options.HttpUrl = Next().TrimEnd('/'); break;
                    case "--host": options.UdpHost = Next(); break;
                    case "--port": options.UdpPort = NextInt(); break;
                    case "--room": options.RoomCode = Next().ToUpperInvariant(); break;
                    case "--bots": options.Bots = Math.Max(1, NextInt()); break;
                    case "--name": options.NamePrefix = Next(); break;
                    case "--song-sec": options.SongSec = Math.Max(1, NextInt()); break;
                    case "--scenario": options.Scenario = Next(); break;
                    case "--timeout": options.TimeoutSec = Math.Max(5, NextInt()); break;
                    case "--verbose": options.Verbose = true; break;
                    case "--level": options.LevelId = Next(); break;
                    case "--song-name": options.SongName = Next(); break;
                    case "--min-players": options.MinPlayers = Math.Max(1, NextInt()); break;
                    case "--mods": options.Mods = Next().Split(','); break;
                    case "--suggest": options.SuggestLevelId = Next(); break;
                    case "--avatar-look": options.AvatarLook = Next(); break;
                    case "--quickplay": options.QuickPlayMask = NextInt(); break;
                    case "--public": options.PublicRoom = true; break;
                    case "--share-map": options.ShareMapZip = Next(); break;
                    case "--note-map": options.NoteMapZip = Next(); break;
                    case "--note-difficulty": options.NoteDifficulty = Next(); break;
                    case "--own-difficulty": options.OwnDifficulty = Next(); break;
                    case "--voice-code": options.VoiceCode = Next(); break;
                    case "--voice-tone": options.VoiceTone = true; break;
                    case "--voice-freq": options.VoiceFreqHz = Math.Max(100, Math.Min(4000, NextInt())); break;
                    default: throw new ArgumentException($"Unknown option {args[i]}.");
                }
            }

            return options;
        }
    }
}

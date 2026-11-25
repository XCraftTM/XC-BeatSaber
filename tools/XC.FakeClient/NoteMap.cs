#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using XC.Protocol.Models;

namespace XC.FakeClient
{
    /// <summary>
    /// Notes of a real map (v2 zip), so bots can send note events that match what the game
    /// spawns (live replay tests). Times are converted from beats to seconds with the BPM.
    /// </summary>
    internal sealed class NoteMap
    {
        private const int BombType = 3;
        private const byte BombColor = 255;

        private NoteMap(List<NoteEvent> notes, List<int> cutDirections)
        {
            Notes = notes;
            CutDirections = cutDirections;
        }

        /// <summary>Cut direction per entry of <see cref="Notes"/> (game numbering: 0 up, 1 down, 2 left, 3 right, 4–7 diagonals, 8 any).</summary>
        public List<int> CutDirections { get; }

        /// <summary>All notes and bombs, by time.</summary>
        public List<NoteEvent> Notes { get; }

        /// <summary>Reads Info.dat (BPM) and the difficulty file of <paramref name="difficulty"/> (Standard).</summary>
        public static NoteMap Load(string zipPath, string difficulty)
        {
            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            JsonElement info = Json(zip, "Info.dat");
            double bpm = info.GetProperty("_beatsPerMinute").GetDouble();
            string file = info.GetProperty("_difficultyBeatmapSets").EnumerateArray()
                .Where(s => s.GetProperty("_beatmapCharacteristicName").GetString() == "Standard")
                .SelectMany(s => s.GetProperty("_difficultyBeatmaps").EnumerateArray())
                .First(d => string.Equals(d.GetProperty("_difficulty").GetString(), difficulty, StringComparison.OrdinalIgnoreCase))
                .GetProperty("_beatmapFilename").GetString()!;

            JsonElement beatmap = Json(zip, file);
            double Seconds(double beat) => beat * 60.0 / bpm;
            IEnumerable<(NoteEvent Note, int Direction)> events;
            if (beatmap.TryGetProperty("_notes", out JsonElement v2))
            {
                events = v2.EnumerateArray().Select(n => (new NoteEvent
                {
                    NoteTimeSec = (float)Seconds(n.GetProperty("_time").GetDouble()),
                    LineIndex = (byte)n.GetProperty("_lineIndex").GetInt32(),
                    LineLayer = (byte)n.GetProperty("_lineLayer").GetInt32(),
                    Color = n.GetProperty("_type").GetInt32() == BombType ? BombColor : (byte)n.GetProperty("_type").GetInt32(),
                }, Int(n, "_cutDirection")));
            }
            else
            {
                // v3: colorNotes {b, x, y, c} and bombNotes {b, x, y}.
                NoteEvent V3(JsonElement n, byte color) => new NoteEvent
                {
                    NoteTimeSec = (float)Seconds(n.GetProperty("b").GetDouble()),
                    LineIndex = (byte)Int(n, "x"),
                    LineLayer = (byte)Int(n, "y"),
                    Color = color,
                };
                events = Array(beatmap, "colorNotes").Select(n => (V3(n, (byte)Int(n, "c")), Int(n, "d")))
                    .Concat(Array(beatmap, "bombNotes").Select(n => (V3(n, BombColor), 8)));
            }

            var sorted = events.OrderBy(n => n.Note.NoteTimeSec).ToList();
            var notes = sorted.Select(n => n.Note).ToList();
            var directions = sorted.Select(n => n.Direction).ToList();
            return new NoteMap(notes, directions);
        }

        private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : 0;

        private static IEnumerable<JsonElement> Array(JsonElement e, string name) =>
            e.TryGetProperty(name, out JsonElement v) ? v.EnumerateArray() : Enumerable.Empty<JsonElement>();

        private static JsonElement Json(ZipArchive zip, string name)
        {
            ZipArchiveEntry entry = zip.Entries.First(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
            using var reader = new StreamReader(entry.Open());
            return JsonDocument.Parse(reader.ReadToEnd()).RootElement.Clone();
        }
    }
}

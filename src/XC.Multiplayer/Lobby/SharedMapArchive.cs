#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Packs and safely unpacks maps that players pass to each other (not from BeatSaver).
    /// </summary>
    /// <remarks>
    /// Safety (idea from BeatUpRcelyte): a map from another player is not curated, so only
    /// plain map files are accepted (no AssetBundles, scripts or DLLs), the unpacked size is
    /// limited, paths cannot leave the target folder, and only mod requirements from an
    /// allowlist are accepted: some mods load AssetBundles from the map folder, which could
    /// run foreign code.
    /// </remarks>
    internal static class SharedMapArchive
    {
        /// <summary>Largest unpacked map in bytes.</summary>
        public const long MaxUnpackedBytes = 150L * 1024 * 1024;

        private static readonly HashSet<string> AllowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".dat", ".json", ".egg", ".ogg", ".wav", ".png", ".jpg", ".jpeg",
        };

        /// <summary>Requirements of maps that only change notes, lights and walls (no external assets).</summary>
        private static readonly HashSet<string> AllowedRequirements = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Chroma", "Noodle Extensions", "Mapping Extensions",
        };

        /// <summary>Zips the map files of <paramref name="folder"/> (flat, allowed file types only).</summary>
        public static byte[] Pack(string folder)
        {
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (string file in Directory.GetFiles(folder).Where(f => AllowedExtensions.Contains(Path.GetExtension(f))))
                {
                    zip.CreateEntryFromFile(file, Path.GetFileName(file), CompressionLevel.Optimal);
                }
            }

            return buffer.ToArray();
        }

        /// <summary>
        /// Checks and unpacks <paramref name="archive"/> into <paramref name="target"/>.
        /// Throws (and leaves nothing behind) if a rule is broken.
        /// </summary>
        public static void Unpack(byte[] archive, string target)
        {
            string root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
            using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
            List<ZipArchiveEntry> files = zip.Entries.Where(e => e.Name.Length > 0).ToList();
            Check(files, root);

            try
            {
                Directory.CreateDirectory(root);
                foreach (ZipArchiveEntry entry in files)
                {
                    entry.ExtractToFile(Path.Combine(root, entry.Name), overwrite: true);
                }

                CheckRequirements(root);
            }
            catch
            {
                Directory.Delete(root, recursive: true);
                throw;
            }
        }

        private static void Check(List<ZipArchiveEntry> files, string root)
        {
            if (files.Sum(e => e.Length) > MaxUnpackedBytes)
            {
                throw new InvalidOperationException("Shared map is too large.");
            }

            foreach (ZipArchiveEntry entry in files)
            {
                // Flat archives only: no sub folders, so no way out of the target folder either.
                if (entry.FullName != entry.Name || !Path.GetFullPath(Path.Combine(root, entry.Name)).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Shared map has a nested path: {entry.FullName}");
                }

                if (!AllowedExtensions.Contains(Path.GetExtension(entry.Name)))
                {
                    throw new InvalidOperationException($"Shared map contains a file type that is not allowed: {entry.Name}");
                }
            }

            if (!files.Any(e => string.Equals(e.Name, "Info.dat", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("Shared map has no Info.dat.");
            }
        }

        private static void CheckRequirements(string root)
        {
            string infoPath = Directory.GetFiles(root).First(f => string.Equals(Path.GetFileName(f), "Info.dat", StringComparison.OrdinalIgnoreCase));
            List<string> requirements = Requirements(JToken.Parse(File.ReadAllText(infoPath))).ToList();
            string? blocked = requirements.FirstOrDefault(r => !AllowedRequirements.Contains(r));
            if (blocked != null)
            {
                throw new InvalidOperationException($"Shared map requires '{blocked}', which is not allowed for maps from other players.");
            }
        }

        /// <summary>All entries of "_requirements"/"requirements" arrays anywhere in Info.dat (v2 and v4).</summary>
        private static IEnumerable<string> Requirements(JToken token) => (token is JContainer container ? container.Descendants() : Enumerable.Empty<JToken>())
            .OfType<JProperty>()
            .Where(p => (p.Name == "_requirements" || p.Name == "requirements") && p.Value is JArray)
            .SelectMany(p => ((JArray)p.Value).Values<string>())
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r!);
    }
}

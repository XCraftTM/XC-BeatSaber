#nullable enable
using System;
using System.IO;
using Newtonsoft.Json;

namespace XC.Core.Config
{
    /// <summary>
    /// Loads and saves one JSON file per module under UserData/XC/ (PLAN.md §3.2).
    /// </summary>
    /// <remarks>
    /// Broken or missing files fall back to defaults instead of throwing, because a
    /// typo in a config file must never stop the game from starting (AGENTS.md rule 11).
    /// Writes go to a temp file first so a crash cannot leave a half-written file.
    /// </remarks>
    public sealed class JsonConfigStore
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
        };

        private readonly string _directory;

        /// <summary>Creates a store rooted at <paramref name="directory"/> (e.g. &lt;game&gt;/UserData/XC).</summary>
        public JsonConfigStore(string directory)
        {
            _directory = directory;
        }

        /// <summary>Last load/save problem, for showing in the UI; null if none.</summary>
        public string? LastError { get; private set; }

        /// <summary>Loads <c>&lt;name&gt;.json</c> or returns a new default instance.</summary>
        public T Load<T>(string name) where T : class, new()
        {
            string path = PathFor(name);
            try
            {
                T result = File.Exists(path) ? JsonConvert.DeserializeObject<T>(File.ReadAllText(path), Settings) ?? new T() : new T();
                LastError = null;
                return result;
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                LastError = $"{name}.json could not be read ({ex.Message}); using defaults.";
                return new T();
            }
        }

        /// <summary>Saves <paramref name="value"/> to <c>&lt;name&gt;.json</c>; returns false on failure.</summary>
        public bool Save<T>(string name, T value)
        {
            string path = PathFor(name);
            try
            {
                Directory.CreateDirectory(_directory);
                string tempPath = path + ".tmp";
                File.WriteAllText(tempPath, JsonConvert.SerializeObject(value, Settings));
                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, destinationBackupFileName: null);
                }
                else
                {
                    File.Move(tempPath, path);
                }

                LastError = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                LastError = $"{name}.json could not be saved ({ex.Message}).";
                return false;
            }
        }

        private string PathFor(string name) => Path.Combine(_directory, name + ".json");
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IPA.Utilities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SiraUtil.Logging;
using XC.TestHarness.Commands;
using Zenject;

namespace XC.TestHarness
{
    /// <summary>
    /// Polls UserData/XC.TestHarness/commands for *.json files, executes them on the
    /// Unity main thread and writes the outcome to results/&lt;id&gt;.json.
    /// </summary>
    /// <remarks>
    /// File-based on purpose: the test runner on the homelab writes straight into the
    /// game folder (a volume of the Sealskin container), no network or port needed.
    /// One command per poll keeps actions and their UI effects in order.
    /// </remarks>
    internal sealed class HarnessHost : IInitializable, ITickable
    {
        public const string MenuContext = "menu";
        public const string GameplayContext = "gameplay";

        private const float PollIntervalSec = 0.1f;

        private readonly SiraLog _log;
        private readonly Dictionary<string, DiContainer> _contexts = new Dictionary<string, DiContainer>();
        private readonly CommandExecutor _executor;
        private readonly string _commandDir;
        private readonly string _resultDir;
        private float _nextPollTime;

        public HarnessHost(SiraLog log)
        {
            _log = log;
            string root = Path.Combine(UnityGame.UserDataPath, "XC.TestHarness");
            _commandDir = Path.Combine(root, "commands");
            _resultDir = Path.Combine(root, "results");
            ScreenshotDir = Path.Combine(root, "screenshots");
            _executor = new CommandExecutor(this, log);
        }

        /// <summary>Where screenshots are written.</summary>
        public string ScreenshotDir { get; }

        /// <summary>Scene containers that are alive right now, by name.</summary>
        public IReadOnlyDictionary<string, DiContainer> Contexts => _contexts;

        /// <summary>Last level result (set by start-level), reported by the state command.</summary>
        public JObject? LastLevelResult { get; set; }

        public void Initialize()
        {
            Directory.CreateDirectory(_commandDir);
            Directory.CreateDirectory(_resultDir);
            Directory.CreateDirectory(ScreenshotDir);
            _log.Info($"Harness ready, watching {_commandDir}");
        }

        public void Tick()
        {
            if (UnityEngine.Time.unscaledTime < _nextPollTime)
            {
                return;
            }

            _nextPollTime = UnityEngine.Time.unscaledTime + PollIntervalSec;
            string? file = Directory.GetFiles(_commandDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault();
            if (file != null)
            {
                Process(file);
            }
        }

        public void RegisterContext(string name, DiContainer container)
        {
            _contexts[name] = container;
            _log.Info($"Context '{name}' is active.");
        }

        public void UnregisterContext(string name, DiContainer container)
        {
            if (_contexts.TryGetValue(name, out DiContainer? current) && current == container)
            {
                _contexts.Remove(name);
                _log.Info($"Context '{name}' ended.");
            }
        }

        private void Process(string file)
        {
            HarnessCommand? command = null;
            JObject result;
            try
            {
                command = JsonConvert.DeserializeObject<HarnessCommand>(File.ReadAllText(file));
                File.Delete(file);
                if (command == null)
                {
                    throw new InvalidOperationException("Empty command.");
                }

                _log.Info($"Command {command.Id}: {command.Action} {command.Args.ToString(Formatting.None)}");
                result = new JObject { ["ok"] = true, ["data"] = _executor.Execute(command) };
            }
            catch (IOException)
            {
                // The runner may still be writing the file; try again next poll.
                return;
            }
            catch (Exception ex)
            {
                TryDelete(file);
                // Clicks run the button's handlers by reflection: the real error is the inner exception.
                Exception cause = ex is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : ex;
                _log.Warn($"Command {command?.Id} failed: {cause}");
                result = new JObject { ["ok"] = false, ["error"] = cause.Message };
            }

            string id = command?.Id ?? Path.GetFileNameWithoutExtension(file);
            result["id"] = id;
            WriteAtomically(Path.Combine(_resultDir, id + ".json"), result.ToString(Formatting.Indented));
        }

        private static void WriteAtomically(string path, string content)
        {
            string temp = path + ".tmp";
            File.WriteAllText(temp, content);
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            File.Move(temp, path);
        }

        private static void TryDelete(string file)
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // Ignored: the command will fail again and be reported.
            }
        }
    }
}

#nullable enable
using System;
using System.IO;
using System.Linq;
using HMUI;
using Newtonsoft.Json.Linq;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace XC.TestHarness.Commands
{
    /// <summary>
    /// Implements the harness actions. Every action returns a JSON object or throws
    /// with a message the runner shows. Actions: state, click, toggle, screenshot,
    /// log, pause, start-level. See docs/test-harness.md.
    /// </summary>
    internal sealed class CommandExecutor
    {
        private readonly HarnessHost _host;
        private readonly SiraLog _log;
        private readonly LevelStarter _levelStarter;

        public CommandExecutor(HarnessHost host, SiraLog log)
        {
            _host = host;
            _log = log;
            _levelStarter = new LevelStarter(host, log);
        }

        public JToken Execute(HarnessCommand command) => command.Action switch
        {
            "state" => State(),
            "click" => Click(command),
            "toggle" => SetToggle(command),
            "screenshot" => Screenshot(command),
            "log" => Mark(command),
            "pause" => Pause(),
            "start-level" => _levelStarter.Start(command),
            _ => throw new ArgumentException($"Unknown action '{command.Action}'."),
        };

        private JObject State()
        {
            return new JObject
            {
                ["contexts"] = new JArray(_host.Contexts.Keys.Cast<object>().ToArray()),
                ["flow"] = new JArray(Resources.FindObjectsOfTypeAll<FlowCoordinator>()
                    .Where(f => f.isActivated).Select(f => f.GetType().Name).Cast<object>().ToArray()),
                ["buttons"] = new JArray(UiScanner.VisibleButtons().Select(UiScanner.ButtonText)
                    .Where(t => t.Length > 0).Distinct().Cast<object>().ToArray()),
                ["toggles"] = new JArray(UiScanner.VisibleToggles()
                    .Select(t => new JObject { ["label"] = UiScanner.ToggleLabel(t), ["on"] = t.isOn }).ToArray<object>()),
                ["texts"] = new JArray(UiScanner.VisibleTexts().Cast<object>().ToArray()),
                ["lastLevelResult"] = _host.LastLevelResult,
            };
        }

        private JObject Click(HarnessCommand command)
        {
            string wanted = command.Text("text");
            int index = command.Args.Value<int?>("index") ?? 0;
            Button[] matches = UiScanner.VisibleButtons()
                .Where(b => string.Equals(UiScanner.ButtonText(b), wanted, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (matches.Length <= index)
            {
                throw new InvalidOperationException($"No visible button '{wanted}' (found {matches.Length}).");
            }

            matches[index].onClick.Invoke();
            return new JObject { ["clicked"] = wanted, ["candidates"] = matches.Length };
        }

        private JObject SetToggle(HarnessCommand command)
        {
            string label = command.Text("label");
            bool value = command.Args.Value<bool>("value");
            Toggle? toggle = UiScanner.VisibleToggles()
                .FirstOrDefault(t => UiScanner.ToggleLabel(t).StartsWith(label, StringComparison.OrdinalIgnoreCase));
            if (toggle == null)
            {
                throw new InvalidOperationException($"No visible toggle with label '{label}'.");
            }

            bool before = toggle.isOn;
            toggle.isOn = value;
            return new JObject { ["label"] = UiScanner.ToggleLabel(toggle), ["before"] = before, ["after"] = toggle.isOn };
        }

        private JObject Screenshot(HarnessCommand command)
        {
            string name = command.Text("file", DateTime.Now.ToString("HHmmss"));
            string path = Path.Combine(_host.ScreenshotDir, name + ".png");

            // Written at the end of the frame; the runner waits for the file.
            ScreenCapture.CaptureScreenshot(path);
            return new JObject { ["path"] = path };
        }

        private JObject Mark(HarnessCommand command)
        {
            string text = command.Text("text");
            _log.Info($"[MARK] {text}");
            return new JObject { ["logged"] = text };
        }

        private JObject Pause()
        {
            PauseController? pause = Resources.FindObjectsOfTypeAll<PauseController>().FirstOrDefault(p => p.isActiveAndEnabled);
            if (pause == null)
            {
                throw new InvalidOperationException("No active PauseController (not in a level?).");
            }

            pause.Pause();
            return new JObject { ["paused"] = true };
        }
    }
}

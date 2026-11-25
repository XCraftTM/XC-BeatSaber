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

        /// <summary>Error text the runner recognizes as "try again shortly".</summary>
        public const string BusyMessage = "busy: UI transition in progress";

        private static readonly string[] UiActions = { "click", "toggle", "set-string", "set-setting", "select-segment", "select-cell", "set-input", "select-level", "back", "click-cell-button" };

        public JToken Execute(HarnessCommand command)
        {
            // A human cannot click during a menu animation, and HMUI ignores some
            // presentations then, so UI actions wait until transitions are over.
            if (UiActions.Contains(command.Action) && Resources.FindObjectsOfTypeAll<ViewController>().Any(v => v.isInTransition))
            {
                throw new InvalidOperationException(BusyMessage);
            }

            return Dispatch(command);
        }

        private JToken Dispatch(HarnessCommand command) => command.Action switch
        {
            "state" => State(),
            "click" => Click(command),
            "toggle" => SetToggle(command),
            "screenshot" => Screenshot(command),
            "log" => Mark(command),
            "pause" => Pause(),
            "start-level" => _levelStarter.Start(command),
            "set-string" => SetString(command),
            "set-setting" => SetSetting(command),
            "select-segment" => SelectSegment(command),
            "select-cell" => SelectCell(command),
            "set-input" => SetInput(command),
            "select-level" => SelectLevel(command),
            "back" => Back(),
            "click-cell-button" => ClickCellButton(command),
            "avatar-look" => AvatarLook(),
            _ => throw new ArgumentException($"Unknown action '{command.Action}'."),
        };

        private JObject State()
        {
            return new JObject
            {
                ["contexts"] = new JArray(_host.Contexts.Keys.Cast<object>().ToArray()),
                ["flow"] = new JArray(Resources.FindObjectsOfTypeAll<FlowCoordinator>()
                    .Where(f => f.isActivated).Select(f => f.GetType().Name).Cast<object>().ToArray()),
                ["top"] = new JArray(Resources.FindObjectsOfTypeAll<FlowCoordinator>()
                    .Where(f => f.isActivated && f.topViewController != null).Select(f => f.topViewController.GetType().Name).Cast<object>().ToArray()),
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
                .Where(b => string.Equals(UiScanner.ButtonText(b), wanted, StringComparison.OrdinalIgnoreCase)
                    || (wanted.StartsWith("hint:", StringComparison.Ordinal) && UiScanner.ButtonText(b).StartsWith(wanted, StringComparison.OrdinalIgnoreCase)))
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

        /// <summary>Types into a BSML string-setting as if the keyboard's Enter was pressed.</summary>
        /// <summary>Sets a BSML list or increment setting by its label (value as shown, e.g. "Round robin" or "2").</summary>
        private JObject SetSetting(HarnessCommand command)
        {
            string label = command.Text("label");
            string value = command.Text("value");
            BeatSaberMarkupLanguage.Components.Settings.GenericSetting? setting = Resources
                .FindObjectsOfTypeAll<BeatSaberMarkupLanguage.Components.Settings.GenericSetting>()
                .Where(s => s.isActiveAndEnabled && s.gameObject.activeInHierarchy)
                .FirstOrDefault(s => UiScanner.Clean(s.GetComponentsInChildren<TMPro.TMP_Text>().Select(t => t.text).FirstOrDefault())
                    .StartsWith(label, StringComparison.OrdinalIgnoreCase));
            switch (setting)
            {
                case BeatSaberMarkupLanguage.Components.Settings.ListSetting list:
                    object? option = list.Values.Cast<object>().FirstOrDefault(o => string.Equals(o.ToString(), value, StringComparison.OrdinalIgnoreCase));
                    list.Value = option ?? throw new InvalidOperationException($"'{label}' has no option '{value}'.");
                    break;
                case BeatSaberMarkupLanguage.Components.Settings.IncrementSetting increment:
                    increment.Value = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                    break;
                default:
                    throw new InvalidOperationException($"No visible list/increment setting '{label}'.");
            }

            setting.ApplyValue();
            return new JObject { ["label"] = label, ["value"] = value };
        }

        /// <summary>Selects the segment with this text in a visible segmented control (e.g. difficulty tabs) like a click.</summary>
        private JObject SelectSegment(HarnessCommand command)
        {
            string wanted = command.Text("text");

            // Like a real click: select the cell itself. The control reacts to its cell's event, and
            // cells that mods add to a tab bar (BetterSongSearch's "Better Song Search") only react this way.
            foreach (HMUI.SegmentedControlCell cell in Resources.FindObjectsOfTypeAll<HMUI.SegmentedControlCell>().Where(c => c.isActiveAndEnabled))
            {
                TMPro.TMP_Text? label = cell.GetComponentInChildren<TMPro.TMP_Text>();
                if (label != null && string.Equals(UiScanner.Clean(label.text), wanted, StringComparison.OrdinalIgnoreCase))
                {
                    cell.SetSelected(true, HMUI.SelectableCell.TransitionType.Instant, cell, false);
                    return new JObject { ["selected"] = wanted, ["cell"] = cell.cellNumber };
                }
            }

            foreach (HMUI.TextSegmentedControl control in Resources.FindObjectsOfTypeAll<HMUI.TextSegmentedControl>().Where(c => c.isActiveAndEnabled))
            {
                TMPro.TMP_Text[] texts = control.GetComponentsInChildren<TMPro.TMP_Text>();
                int index = Array.FindIndex(texts, t => string.Equals(UiScanner.Clean(t.text), wanted, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    continue;
                }

                control.SelectCellWithNumber(index);
                // Fire the same event as a real click (the select call alone is silent).
                var handler = (MulticastDelegate?)typeof(HMUI.SegmentedControl)
                    .GetField("didSelectCellEvent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(control);
                handler?.DynamicInvoke(control, index);
                return new JObject { ["selected"] = wanted, ["index"] = index };
            }

            throw new InvalidOperationException($"No visible segment '{wanted}'.");
        }

        private JObject SetString(HarnessCommand command)
        {
            string label = command.Text("label");
            string value = command.Text("value");
            BeatSaberMarkupLanguage.Components.Settings.StringSetting? setting = Resources
                .FindObjectsOfTypeAll<BeatSaberMarkupLanguage.Components.Settings.StringSetting>()
                .Where(s => s.isActiveAndEnabled && s.gameObject.activeInHierarchy)
                .FirstOrDefault(s => label.Length == 0 || UiScanner.Clean(s.GetComponentsInChildren<TMPro.TMP_Text>()
                    .Select(t => t.text).FirstOrDefault()).StartsWith(label, StringComparison.OrdinalIgnoreCase));
            if (setting == null)
            {
                throw new InvalidOperationException($"No visible string setting '{label}'.");
            }

            setting.EnterPressed(value);
            return new JObject { ["value"] = value };
        }

        private System.Threading.Tasks.Task<MultiplayerAvatarsData>? _avatarLookTask;

        /// <summary>
        /// The local player's real avatar data as hex ("hash:hex;…"), for bots in avatar tests.
        /// Asynchronous in the game, so the first call starts it and later calls return it.
        /// </summary>
        private JObject AvatarLook()
        {
            if (_avatarLookTask == null)
            {
                if (!_host.Contexts.TryGetValue(HarnessHost.MenuContext, out Zenject.DiContainer? menu))
                {
                    throw new InvalidOperationException("Not in the main menu.");
                }

                var collection = menu.Resolve<BeatSaber.AvatarCore.AvatarSystemCollection>();
                string selected = menu.Resolve<PlayerDataModel>().playerData.selectedAvatarSystemTypeId;
                _avatarLookTask = collection.GetMultiplayerAvatarsData(selected);
            }

            if (!_avatarLookTask.IsCompleted)
            {
                return new JObject { ["ready"] = false };
            }

            string hex = string.Join(";", _avatarLookTask.Result.multiplayerAvatarsData
                .Select(e => e.avatarTypeIdentifierHash + ":" + BitConverter.ToString(e.data).Replace("-", string.Empty)));
            return new JObject { ["ready"] = true, ["look"] = hex };
        }

        /// <summary>
        /// Clicks a button of a table cell that has no text (e.g. the vanilla player list's
        /// "use suggested level" button), found by the cell's text and the button's field name.
        /// </summary>
        private JObject ClickCellButton(HarnessCommand command)
        {
            string text = command.Text("text");
            string field = command.Text("field");
            TableCell? cell = Resources.FindObjectsOfTypeAll<TableCell>().FirstOrDefault(c => c.isActiveAndEnabled
                && c.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => UiScanner.Clean(t.text).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0));
            if (cell == null)
            {
                throw new InvalidOperationException($"No visible table cell containing '{text}'.");
            }

            System.Reflection.FieldInfo? info = cell.GetType().GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (!(info?.GetValue(cell) is Button button) || !button.interactable)
            {
                throw new InvalidOperationException($"Button {field} not found or not interactable in the cell '{text}'.");
            }

            button.onClick.Invoke();
            return new JObject { ["clicked"] = field, ["cell"] = cell.GetType().Name };
        }

        /// <summary>Presses the screen system's back button (calls the active flow coordinator's handler).</summary>
        private JObject Back()
        {
            // The deepest active flow coordinator owns the back button, like in the game.
            FlowCoordinator? top = Resources.FindObjectsOfTypeAll<FlowCoordinator>()
                .Where(f => f.isActivated)
                .FirstOrDefault(f => f.childFlowCoordinator == null || !f.childFlowCoordinator.isActivated);
            if (top == null)
            {
                throw new InvalidOperationException("No active flow coordinator.");
            }

            System.Reflection.MethodInfo handler = typeof(FlowCoordinator).GetMethod("BackButtonWasPressed",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            handler.Invoke(top, new object[] { top.topViewController });
            return new JObject { ["flowCoordinator"] = top.GetType().Name };
        }

        /// <summary>Types into the visible game input field (e.g. the vanilla server code entry).</summary>
        private JObject SetInput(HarnessCommand command)
        {
            HMUI.InputFieldView? field = Resources.FindObjectsOfTypeAll<HMUI.InputFieldView>().FirstOrDefault(f => f.isActiveAndEnabled);
            if (field == null)
            {
                throw new InvalidOperationException("No visible input field.");
            }

            field.SetText(command.Text("value"));

            // SetText does not notify listeners; typing does (it enables e.g. the "Ok" button).
            field.onValueChanged.Invoke(field);
            return new JObject { ["value"] = field.text };
        }

        /// <summary>Selects a level by id in the visible vanilla song browser.</summary>
        private JObject SelectLevel(HarnessCommand command)
        {
            string levelId = command.Text("levelId");
            LevelCollectionNavigationController? browser = Resources.FindObjectsOfTypeAll<LevelCollectionNavigationController>().FirstOrDefault(c => c.isActiveAndEnabled);
            if (browser == null || !_host.Contexts.TryGetValue(HarnessHost.MenuContext, out Zenject.DiContainer? menu))
            {
                throw new InvalidOperationException("No visible song browser.");
            }

            BeatmapLevel level = menu.Resolve<BeatmapLevelsModel>().GetBeatmapLevel(levelId)
                ?? throw new InvalidOperationException($"Level '{levelId}' not found.");
            browser.SelectLevel(level);
            return new JObject { ["selected"] = levelId, ["now"] = browser.beatmapLevel?.levelID };
        }

        /// <summary>Selects the first visible table cell whose texts contain <c>text</c>.</summary>
        private JObject SelectCell(HarnessCommand command)
        {
            string wanted = command.Text("text");
            foreach (TableView table in Resources.FindObjectsOfTypeAll<TableView>().Where(t => t.isActiveAndEnabled))
            {
                TableCell? cell = table.visibleCells.FirstOrDefault(c => c.GetComponentsInChildren<TMPro.TMP_Text>()
                    .Any(t => UiScanner.Clean(t.text).IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0));
                if (cell != null)
                {
                    table.SelectCellWithIdx(cell.idx, callbackTable: true);
                    return new JObject { ["selected"] = wanted, ["index"] = cell.idx };
                }
            }

            // Not visible: search BSML list data and scroll there (lists can be long).
            foreach (BeatSaberMarkupLanguage.Components.CustomListTableData list in Resources
                .FindObjectsOfTypeAll<BeatSaberMarkupLanguage.Components.CustomListTableData>().Where(l => l.isActiveAndEnabled))
            {
                int index = list.Data.ToList().FindIndex(d => (d.Text ?? string.Empty).IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0);
                if (index >= 0)
                {
                    list.TableView.ScrollToCellWithIdx(index, TableView.ScrollPositionType.Center, false);
                    list.TableView.SelectCellWithIdx(index, callbackTable: true);
                    return new JObject { ["selected"] = list.Data[index].Text, ["index"] = index, ["scrolled"] = true };
                }
            }

            throw new InvalidOperationException($"No table cell containing '{wanted}'.");
        }

        private JObject Screenshot(HarnessCommand command)
        {
            string name = command.Text("file", DateTime.Now.ToString("HHmmss"));
            string path = Path.Combine(_host.ScreenshotDir, name + ".png");

            // Optional view direction (degrees): turns the camera for this one frame.
            float yaw = command.Args.Value<float?>("yaw") ?? 0f;
            float pitch = command.Args.Value<float?>("pitch") ?? 0f;
            if (yaw != 0f || pitch != 0f)
            {
                Camera? camera = Camera.main;
                if (camera == null)
                {
                    throw new InvalidOperationException("No main camera.");
                }

                new GameObject("XC.Harness.TurnedScreenshot").AddComponent<TurnedScreenshot>().Run(camera.transform, yaw, pitch, path);
                return new JObject { ["path"] = path };
            }

            // Written at the end of the frame; the runner waits for the file.
            ScreenCapture.CaptureScreenshot(path);
            return new JObject { ["path"] = path };
        }

        /// <summary>Turns the camera after everything else moved it, captures the frame, turns it back.</summary>
        private sealed class TurnedScreenshot : MonoBehaviour
        {
            private Transform? _camera;
            private Quaternion _turn;
            private string _path = string.Empty;
            private int _frames;

            public void Run(Transform camera, float yaw, float pitch, string path)
            {
                _camera = camera;
                _turn = Quaternion.Euler(pitch, yaw, 0f);
                _path = path;
            }

            private void LateUpdate()
            {
                if (_camera == null)
                {
                    Destroy(gameObject);
                    return;
                }

                // Two frames turned so bloom/trails settle, the second one is captured.
                Quaternion original = _camera.rotation;
                _camera.rotation = _turn * original;
                if (++_frames == 2)
                {
                    StartCoroutine(CaptureAndRestore(original));
                }
                else
                {
                    StartCoroutine(Restore(original));
                }
            }

            private System.Collections.IEnumerator Restore(Quaternion original)
            {
                yield return new WaitForEndOfFrame();
                if (_camera != null)
                {
                    _camera.rotation = original;
                }
            }

            private System.Collections.IEnumerator CaptureAndRestore(Quaternion original)
            {
                yield return new WaitForEndOfFrame();
                Texture2D shot = RenderMainCamera() ?? ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(_path, shot.EncodeToPNG());
                Destroy(shot);
                if (_camera != null)
                {
                    _camera.rotation = original;
                }

                Destroy(gameObject);
            }

            /// <summary>
            /// Renders the turned main camera itself. Desktop camera mods (Camera2 on the Windows
            /// PC) show their own cameras in the window, so a screen capture missed the turn.
            /// </summary>
            private Texture2D? RenderMainCamera()
            {
                Camera? camera = _camera != null ? _camera.GetComponent<Camera>() : null;
                if (camera == null)
                {
                    return null;
                }

                var target = RenderTexture.GetTemporary(UnityEngine.Screen.width, UnityEngine.Screen.height, 24);
                RenderTexture? previousTarget = camera.targetTexture;
                RenderTexture? previousActive = RenderTexture.active;
                try
                {
                    camera.targetTexture = target;
                    camera.Render();
                    RenderTexture.active = target;
                    var shot = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                    shot.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    shot.Apply();
                    return shot;
                }
                finally
                {
                    camera.targetTexture = previousTarget;
                    RenderTexture.active = previousActive;
                    RenderTexture.ReleaseTemporary(target);
                }
            }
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

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HMUI;
using Newtonsoft.Json.Linq;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.EventSystems;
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

        private static readonly string[] UiActions = { "click", "toggle", "set-string", "set-setting", "select-segment", "vr-click-segment", "select-cell", "set-input", "select-level", "back", "click-cell-button" };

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
            "vr-click-segment" => VrClickSegment(command),
            "select-cell" => SelectCell(command),
            "set-input" => SetInput(command),
            "select-level" => SelectLevel(command),
            "back" => Back(),
            "click-cell-button" => ClickCellButton(command),
            "avatar-look" => AvatarLook(),
            "layout" => Layout(command),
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

        /// <summary>
        /// Reports every visible view controller with its screen rect and the bounding box of its
        /// visible graphics (both in the view controller's own UI units), so scenarios and layout
        /// work can verify numerically that nothing spills over the screen or into the title bar.
        /// </summary>
        private static JObject Layout(HarnessCommand command)
        {
            string objectName = command.Text("name", string.Empty);
            if (objectName.Length > 0)
            {
                return ObjectRects(objectName);
            }

            var views = new JArray();
            foreach (ViewController view in Resources.FindObjectsOfTypeAll<ViewController>()
                .Where(v => v.isActivated && v.gameObject.activeInHierarchy))
            {
                var rect = (RectTransform)view.transform;
                Rect screen = rect.rect;
                bool any = false;
                Vector2 min = Vector2.zero;
                Vector2 max = Vector2.zero;
                var corners = new Vector3[4];
                foreach (UnityEngine.UI.Graphic graphic in view.GetComponentsInChildren<UnityEngine.UI.Graphic>(false))
                {
                    // Raycast-only helpers (fully transparent) are not part of what the player sees.
                    if (!graphic.isActiveAndEnabled || graphic.color.a <= 0.01f)
                    {
                        continue;
                    }

                    if (!VisibleBounds(graphic.rectTransform, rect, corners, out Vector2 low, out Vector2 high))
                    {
                        continue;
                    }

                    min = any ? Vector2.Min(min, low) : low;
                    max = any ? Vector2.Max(max, high) : high;
                    any = true;
                }

                views.Add(new JObject
                {
                    ["view"] = view.GetType().Name,
                    ["screen"] = view.screen != null ? view.screen.name : string.Empty,
                    ["width"] = Round(screen.width),
                    ["height"] = Round(screen.height),
                    ["contentLeft"] = Round(min.x),
                    ["contentRight"] = Round(max.x),
                    ["contentBottom"] = Round(min.y),
                    ["contentTop"] = Round(max.y),
                    ["screenLeft"] = Round(screen.xMin),
                    ["screenRight"] = Round(screen.xMax),
                    ["screenBottom"] = Round(screen.yMin),
                    ["screenTop"] = Round(screen.yMax),
                });
            }

            return new JObject { ["views"] = views };
        }

        /// <summary>
        /// Bounds of <paramref name="target"/> in <paramref name="view"/> space, cut down to what
        /// its <see cref="UnityEngine.UI.RectMask2D"/> ancestors (scroll viewports) let through.
        /// Returns false when nothing of it is visible.
        /// </summary>
        private static bool VisibleBounds(RectTransform target, RectTransform view, Vector3[] corners, out Vector2 min, out Vector2 max)
        {
            Bounds(target, view, corners, out min, out max);
            for (Transform? current = target.parent; current != null && current != view; current = current.parent)
            {
                if (current is RectTransform maskRect && current.TryGetComponent(out UnityEngine.UI.RectMask2D mask) && mask.isActiveAndEnabled)
                {
                    Bounds(maskRect, view, corners, out Vector2 maskMin, out Vector2 maskMax);
                    min = Vector2.Max(min, maskMin);
                    max = Vector2.Min(max, maskMax);
                }
            }

            return min.x < max.x && min.y < max.y;
        }

        private static void Bounds(RectTransform target, RectTransform view, Vector3[] corners, out Vector2 min, out Vector2 max)
        {
            target.GetWorldCorners(corners);
            min = view.InverseTransformPoint(corners[0]);
            max = min;
            foreach (Vector3 corner in corners)
            {
                Vector2 local = view.InverseTransformPoint(corner);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }
        }

        /// <summary>
        /// Rects of the visible objects called <paramref name="objectName"/>, each together with its
        /// parent chain up to the owning view controller, in that view controller's UI units.
        /// </summary>
        private static JObject ObjectRects(string objectName)
        {
            var objects = new JArray();
            var corners = new Vector3[4];
            foreach (RectTransform target in Resources.FindObjectsOfTypeAll<RectTransform>()
                .Where(r => r.name == objectName && r.gameObject.activeInHierarchy))
            {
                ViewController? view = target.GetComponentInParent<ViewController>();
                if (view == null)
                {
                    continue;
                }

                var chain = new JArray();
                for (Transform? current = target; current != null && current != view.transform; current = current.parent)
                {
                    if (!(current is RectTransform rect))
                    {
                        continue;
                    }

                    rect.GetWorldCorners(corners);
                    Vector2 bottomLeft = view.transform.InverseTransformPoint(corners[0]);
                    Vector2 topRight = view.transform.InverseTransformPoint(corners[2]);
                    chain.Add(new JObject
                    {
                        ["name"] = current.name,
                        ["left"] = Round(bottomLeft.x),
                        ["right"] = Round(topRight.x),
                        ["bottom"] = Round(bottomLeft.y),
                        ["top"] = Round(topRight.y),
                    });
                }

                objects.Add(new JObject { ["view"] = view.GetType().Name, ["chain"] = chain });
            }

            return new JObject { ["objects"] = objects };
        }

        private static float Round(float value) => Mathf.Round(value * 10f) / 10f;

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

        /// <summary>
        /// Simulates a real VR laser pointer raycast through <see cref="EventSystem.RaycastAll"/>
        /// (running Beat Saber's active <c>VRGraphicRaycaster</c>s) at the target segmented-control cell,
        /// verifying that the cell is actually hit and interactable before dispatching a real pointer click.
        /// </summary>
        private JObject VrClickSegment(HarnessCommand command)
        {
            string wanted = command.Text("text");
            EventSystem? eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                throw new InvalidOperationException("No active EventSystem for VR raycast.");
            }

            foreach (HMUI.TextSegmentedControl control in Resources.FindObjectsOfTypeAll<HMUI.TextSegmentedControl>().Where(c => c.isActiveAndEnabled && c.gameObject.activeInHierarchy))
            {
                foreach (HMUI.SegmentedControlCell cell in control.cells)
                {
                    if (cell == null || !cell.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    TMPro.TMP_Text? label = cell.GetComponentInChildren<TMPro.TMP_Text>();
                    if (label == null || !string.Equals(UiScanner.Clean(label.text), wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!cell.interactable)
                    {
                        throw new InvalidOperationException($"Segment '{wanted}' found but cell.interactable is false.");
                    }

                    var cellRect = (RectTransform)cell.transform;
                    Vector3 flatWorld = cellRect.TransformPoint(cellRect.rect.center);
                    Vector3 targetWorld = flatWorld;

                    Canvas? canvas = cell.GetComponentInParent<Canvas>();
                    if (canvas != null)
                    {
                        Canvas rootCanvas = canvas.rootCanvas;
                        CurvedCanvasSettings? curve = canvas.GetComponent<CurvedCanvasSettings>() ?? rootCanvas.GetComponent<CurvedCanvasSettings>();
                        if (curve != null && Math.Abs(curve.radius) >= 0.1f)
                        {
                            var rootRect = (RectTransform)rootCanvas.transform;
                            float scaledRadius = curve.radius * rootRect.lossyScale.z;
                            Vector3 inRoot = Quaternion.Inverse(rootRect.rotation) * (flatWorld - rootRect.position);
                            float angle = inRoot.x / scaledRadius;
                            Vector3 curvedLocal = new Vector3(
                                scaledRadius * Mathf.Sin(angle),
                                inRoot.y,
                                scaledRadius * (Mathf.Cos(angle) - 1f));
                            targetWorld = rootRect.rotation * curvedLocal + rootRect.position;
                        }
                    }

                    Vector3 origin = new Vector3(0f, 1.4f, 0f);
                    Vector3 direction = (targetWorld - origin).normalized;
                    var pointer = new PointerEventData(eventSystem)
                    {
                        button = PointerEventData.InputButton.Left,
                        pointerCurrentRaycast = new RaycastResult
                        {
                            worldPosition = origin,
                            worldNormal = direction,
                            depth = 10,
                        },
                    };

                    var hits = new List<RaycastResult>();
                    eventSystem.RaycastAll(pointer, hits);

                    // Sort like VRInputModule (nearest distance, then highest sortingLayer, sortingOrder, depth).
                    hits.Sort((a, b) =>
                    {
                        if (!Mathf.Approximately(a.distance, b.distance))
                        {
                            return a.distance.CompareTo(b.distance);
                        }

                        if (a.sortingLayer != b.sortingLayer)
                        {
                            return b.sortingLayer.CompareTo(a.sortingLayer);
                        }

                        if (a.sortingOrder != b.sortingOrder)
                        {
                            return b.sortingOrder.CompareTo(a.sortingOrder);
                        }

                        return b.depth.CompareTo(a.depth);
                    });

                    RaycastResult topHit = hits.FirstOrDefault(h => h.gameObject != null);
                    if (topHit.gameObject == null)
                    {
                        throw new InvalidOperationException($"VR raycast toward '{wanted}' (world={targetWorld}, canvas={canvas?.name ?? "null"}) returned 0 hits.");
                    }

                    HMUI.SegmentedControlCell? hitCell = topHit.gameObject.GetComponentInParent<HMUI.SegmentedControlCell>();
                    if (hitCell != cell)
                    {
                        string hitSummary = string.Join(", ", hits.Take(5).Select(h => $"{h.gameObject?.name}(mod={h.module?.GetType().Name},d={h.distance:F2},order={h.sortingOrder},depth={h.depth})"));
                        throw new InvalidOperationException($"VR raycast toward '{wanted}' missed cell (top hit: '{topHit.gameObject.name}', hits: [{hitSummary}]).");
                    }

                    pointer.pointerCurrentRaycast = topHit;
                    ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                    ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                    ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                    return new JObject
                    {
                        ["selected"] = wanted,
                        ["index"] = cell.cellNumber,
                        ["hitObject"] = topHit.gameObject.name,
                        ["raycaster"] = topHit.module?.gameObject.name ?? string.Empty,
                    };
                }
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

            // Optional view direction / offset: turns (and optionally shifts) the camera for two frames.
            float yaw = command.Args.Value<float?>("yaw") ?? 0f;
            float pitch = command.Args.Value<float?>("pitch") ?? 0f;
            float dx = command.Args.Value<float?>("dx") ?? 0f;
            float dy = command.Args.Value<float?>("dy") ?? 0f;
            float dz = command.Args.Value<float?>("dz") ?? 0f;
            if (yaw != 0f || pitch != 0f || dx != 0f || dy != 0f || dz != 0f)
            {
                Camera? camera = Camera.main;
                if (camera == null)
                {
                    throw new InvalidOperationException("No main camera.");
                }

                new GameObject("XC.Harness.TurnedScreenshot")
                    .AddComponent<TurnedScreenshot>()
                    .Run(camera.transform, yaw, pitch, new Vector3(dx, dy, dz), path);
                return new JObject { ["path"] = path };
            }

            // Written at the end of the frame; the runner waits for the file.
            ScreenCapture.CaptureScreenshot(path);
            return new JObject { ["path"] = path };
        }

        /// <summary>Turns (and optionally offsets) the camera after everything else moved it, captures via ScreenCapture, then restores.</summary>
        private sealed class TurnedScreenshot : MonoBehaviour
        {
            private Transform? _camera;
            private Quaternion _turn;
            private Vector3 _offset;
            private string _path = string.Empty;
            private int _frames;

            public void Run(Transform camera, float yaw, float pitch, Vector3 offset, string path)
            {
                _camera = camera;
                _turn = Quaternion.Euler(pitch, yaw, 0f);
                _offset = offset;
                _path = path;
            }

            private void LateUpdate()
            {
                if (_camera == null)
                {
                    Destroy(gameObject);
                    return;
                }

                // Hold the turned pose for two frames so bloom/UI settle; schedule CaptureScreenshot
                // on the second frame (unlike CaptureScreenshotAsTexture, this handles HDR/DXVK cleanly).
                Vector3 originalPos = _camera.position;
                Quaternion originalRot = _camera.rotation;
                _camera.position = originalPos + _offset;
                _camera.rotation = _turn * originalRot;
                if (++_frames == 2)
                {
                    ScreenCapture.CaptureScreenshot(_path);
                    StartCoroutine(RestoreAndDestroy(originalPos, originalRot));
                }
                else
                {
                    StartCoroutine(Restore(originalPos, originalRot));
                }
            }

            private System.Collections.IEnumerator Restore(Vector3 originalPos, Quaternion originalRot)
            {
                yield return new WaitForEndOfFrame();
                if (_camera != null)
                {
                    _camera.position = originalPos;
                    _camera.rotation = originalRot;
                }
            }

            private System.Collections.IEnumerator RestoreAndDestroy(Vector3 originalPos, Quaternion originalRot)
            {
                yield return new WaitForEndOfFrame();
                if (_camera != null)
                {
                    _camera.position = originalPos;
                    _camera.rotation = originalRot;
                }

                Destroy(gameObject);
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

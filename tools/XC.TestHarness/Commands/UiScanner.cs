#nullable enable
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace XC.TestHarness.Commands
{
    /// <summary>Finds visible, usable UI elements (buttons, toggles) by their text.</summary>
    internal static class UiScanner
    {
        private const int LabelSearchDepth = 4;

        public static List<Button> VisibleButtons() =>
            Resources.FindObjectsOfTypeAll<Button>()
                .Where(b => b.isActiveAndEnabled && b.gameObject.activeInHierarchy && b.interactable)
                .ToList();

        public static List<Toggle> VisibleToggles() =>
            Resources.FindObjectsOfTypeAll<Toggle>()
                .Where(t => t.isActiveAndEnabled && t.gameObject.activeInHierarchy)
                .ToList();

        /// <summary>Text shown on a button (its TextMeshPro child), or "".</summary>
        public static string ButtonText(Component button)
        {
            TMP_Text? text = button.GetComponentsInChildren<TMP_Text>().FirstOrDefault(t => t.isActiveAndEnabled);
            string label = Clean(text?.text);
            if (label.Length > 0)
            {
                return label;
            }

            // Icon buttons have no text: name them by their tooltip ("hint:Leave the room").
            HMUI.HoverHint? hint = button.GetComponent<HMUI.HoverHint>();
            return hint == null ? string.Empty : "hint:" + Clean(hint.text);
        }

        /// <summary>
        /// Label of a toggle: the first text found when walking up the hierarchy,
        /// because BSML puts the label next to the switch, not inside it.
        /// </summary>
        public static string ToggleLabel(Toggle toggle)
        {
            Transform? current = toggle.transform;
            for (int depth = 0; depth < LabelSearchDepth && current != null; depth++)
            {
                TMP_Text? text = current.GetComponentsInChildren<TMP_Text>()
                    .FirstOrDefault(t => t.isActiveAndEnabled && Clean(t.text).Length > 1);
                if (text != null)
                {
                    return Clean(text.text);
                }

                current = current.parent;
            }

            return string.Empty;
        }

        /// <summary>All visible texts (for assertions on what the screen shows).</summary>
        public static List<string> VisibleTexts() =>
            Resources.FindObjectsOfTypeAll<TMP_Text>()
                .Where(t => t.isActiveAndEnabled && t.gameObject.activeInHierarchy)
                .Select(t => Clean(t.text))
                .Where(t => t.Length > 0)
                .Distinct()
                .ToList();

        /// <summary>Removes rich text tags (&lt;color=…&gt;) and surrounding whitespace.</summary>
        public static string Clean(string? text) =>
            text == null ? string.Empty : System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", string.Empty).Trim();
    }
}
